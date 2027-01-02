"""Teaches an ARC to walk as a recipe says, with Emote's Soft Actor-Critic. The same command goes on with a run that was stopped.

    python train.py recipes/<name>.json --data <folder ARES-GameDataExtract wrote> --emote <folder of Emote's source>
"""

import argparse
import csv
import hashlib
import json
import os
import shutil
import signal
import subprocess
import sys
import time
from pathlib import Path

HERE = Path(__file__).resolve().parent


def arguments():
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("recipe", type=Path, help="what to learn: settings, rewards and seed")
    parser.add_argument("--data", type=Path, required=True, help="the folder ARES-GameDataExtract wrote from your copy of the game")
    parser.add_argument("--emote", type=Path, default=HERE / "emote", help="the source of https://github.com/EmbarkStudios/emote")
    parser.add_argument("--out", type=Path, help="where the run is kept (runs/<name of the recipe> by default)")
    parser.add_argument("--tool", nargs="+", help="how to start ARES-WalkTraining (by default it is built from the source)")
    parser.add_argument("--threads", type=int, default=max(1, (os.cpu_count() or 4) - 2), help="how many threads move the ARCs")
    parser.add_argument("--device", help="cuda (also for AMD), cpu or xpu; the graphics card by default when PyTorch knows it")
    parser.add_argument("--minutes", type=float, help="stop after so many minutes of learning; the run can go on later")
    parser.add_argument("--targets", type=Path, help="numbers of a walk to score every saved walk against")
    parser.add_argument("--pause-for", nargs="*", default=[], metavar="PROGRAM", help="stand aside while one of these programs runs, such as a game")
    parser.add_argument("--from", dest="start", type=Path, help="start with the walk of another run instead of knowing nothing (its folder)")
    return parser.parse_args()


def tool_of(given):
    if given:
        return given
    # Every time, so that it is never older than its source. It takes seconds when nothing changed.
    project = HERE.parent / "src/Ares.WalkTraining.Tool"
    subprocess.run(["dotnet", "build", "-c", "Release", "-v", "q", "-nologo", str(project)], check=True)
    return ["dotnet", str(project / "bin/Release/net10.0/ARES-WalkTraining.dll")]


options = arguments()
sys.path[:0] = [str(HERE), str(options.emote.resolve())]
sys.dont_write_bytecode = True
try:
    import emote  # noqa: F401
except ImportError as problem:
    sys.exit(f"Emote can't be used from {options.emote}: {problem}. WalkTraining/README.md says how to get it.")

import torch  # noqa: E402

from field import BEGAN, DONE, FELL, Field, Gone  # noqa: E402
from learner import Learner  # noqa: E402
from memory import Memory  # noqa: E402
from pause import Pause  # noqa: E402
from rewards import Rewards  # noqa: E402


class Run:
    def __init__(self, recipe, out, tool):
        self.recipe, self.out, self.tool = recipe, out, tool
        self.device = torch.device(options.device or ("cuda" if torch.cuda.is_available() else "cpu"))
        torch.manual_seed(recipe["seed"])
        self.phase = -1
        self.decisions, self.minutes, self.updates = 0, 0.0, 0
        self.pause = Pause(options.pause_for)
        kept = self.load()
        self.field = self.open_field(kept.get("levels", {}))
        self.learner = Learner(recipe, self.field, self.device)
        if kept:
            self.learner.load(kept["learner"])
        self.rewards = Rewards(self.field.report_names, self.field.seconds)
        self.sums, self.summed = {}, 0
        self.judging = None
        self.stopped = False

    def stop(self, *_):
        self.stopped = True

    def open_field(self, levels):
        recipe = self.recipe
        phase = self.phase_at(self.decisions)
        self.phase = recipe["phases"].index(phase)
        # Going on, others than at the start come up, and everybody is as far as they were.
        seed = recipe["seed"] + self.updates
        return Field(self.tool, options.data, recipe.get("lesson", {}), {**phase["exercise"], "levels": levels}, recipe["pupils"], options.threads, seed)

    def phase_at(self, decisions):
        """The part of the recipe that counts now: each says from how many millions of decisions on."""
        return [phase for phase in self.recipe["phases"] if phase.get("from", 0) * 1e6 <= decisions][-1]

    def batches(self):
        """What Emote's Trainer goes through: lets the ARCs walk, and gives batches of what happened in between."""
        recipe, field, learner = self.recipe, self.field, self.learner
        learning = recipe["learning"]
        rows = max(64, int(learning["memory"] * 1e6 / field.count))
        memory = Memory(rows, field, self.device)
        actions, before = None, torch.zeros(field.count, field.actions, device=self.device)
        begun = time.monotonic()
        saved = logged = begun
        last = (self.decisions, begun)
        field.start_step(None)
        while True:
            field.finish_step()
            felt, seen, reports, states = (self.upload(table) for table in (field.felt, field.seen, field.reports, field.states))
            state = states[:, 0]
            phase = self.phase_at(self.decisions)
            if actions is not None:
                parts = self.rewards.parts(reports, state, felt, actions, before)
                counts = state != BEGAN
                memory.end(actions, self.rewards.total(parts, phase["rewards"]), (state != FELL).float(), counts)
                before = torch.where(counts.unsqueeze(1), actions, 0)
                self.decisions += field.count
                self.note(parts, reports, states, counts)

            now = time.monotonic()
            self.minutes += (now - begun) / 60
            begun = now
            if self.stopped or self.decisions >= recipe["decisions"] * 1e6 or (options.minutes and self.minutes >= self.until):
                self.save()
                return
            if now - logged > 20:
                self.log((self.decisions - last[0]) / (now - last[1]))
                logged, last = now, (self.decisions, now)
            if now - saved > recipe.get("saveMinutes", 5) * 60:
                self.save()
                saved = now
            if self.recipe["phases"].index(phase) != self.phase:
                self.phase = self.recipe["phases"].index(phase)
                field.change(phase["exercise"])
            if name := self.pause.wanted():
                # Everything is on the disk before, and next to nothing stays on the graphics card.
                self.save()
                print(f"standing aside while {name} runs", flush=True)
                del memory, felt, seen, reports, states, state
                torch.cuda.empty_cache()
                self.pause.wait(lambda: self.stopped)
                if self.stopped:
                    return
                print("going on", flush=True)
                memory, actions = Memory(rows, field, self.device), None
                begun = saved = logged = time.monotonic()
                last = (self.decisions, begun)
                field.start_step(None)
                continue

            memory.add(felt, seen, self.styled(reports, states))
            learner.policy.scale.learn(felt)
            actions = learner.act(felt, seen)
            field.start_step(actions.cpu().numpy())
            if memory.filled >= learning.get("warmUp", 20):
                for _ in range(learning["updates"]):
                    self.updates += 1
                    yield learner.batch(memory)
                    learner.learned()

    def styled(self, reports, states):
        """How much each is to look like the made-up walk now: that one only walks, and only over level ground."""
        elsewhere = self.recipe.get("style", {}).get("elsewhere", 0.3)
        return torch.where(reports[:, self.field.report_names["wanted"]] > 0, torch.where(states[:, 1] < 0, 1.0, elsewhere), 0.0)

    def upload(self, table):
        return torch.from_numpy(table).to(self.device)

    def note(self, parts, reports, states, counts):
        """Sums up for the log, on the GPU."""
        for name, value in parts.items():
            self.sums[name] = self.sums.get(name, 0) + (value * counts).mean()
        names = self.field.report_names
        goes = (reports[:, names["wanted"]] > 0) & counts
        for name in ("along", "wanted"):
            self.sums[name] = self.sums.get(name, 0) + (reports[:, names[name]] * goes).sum() / goes.sum().clamp(min=1)
        self.sums["level"] = self.sums.get("level", 0) + states[:, 3].float().mean()
        self.sums["falls"] = self.sums.get("falls", 0) + (states[:, 0] == FELL).float().sum()
        self.sums["tries"] = self.sums.get("tries", 0) + ((states[:, 0] == FELL) | (states[:, 0] == DONE)).float().sum()
        self.summed += 1

    def log(self, speed):
        mean = {name: float(value) / self.summed for name, value in self.sums.items()}
        falls, tries = (float(self.sums[name]) for name in ("falls", "tries"))
        row = {"minutes": round(self.minutes, 2), "decisions": self.decisions, "per second": round(speed), "updates": self.updates, "phase": self.phase,
               "fell of tries": round(falls / max(tries, 1), 3), **{name: round(value, 4) for name, value in mean.items() if name not in ("falls", "tries")}, **self.learner.numbers()}
        self.sums, self.summed = {}, 0
        append(self.out / "log.csv", row)
        print(f"{row['minutes']:7.1f} min {self.decisions / 1e6:7.2f} M  {speed:7.0f}/s  fell {row['fell of tries']:.2f}  {mean['along']:4.0f} of {mean['wanted']:4.0f} cm/s  "
              + " ".join(f"{name} {row[name]:.3g}" for name in ("entropy", "alpha", "q") if name in row), flush=True)

    def save(self):
        """The whole state to go on with, which stays on this computer, and the walk as plain numbers, which the raid can read."""
        state = {"learner": self.learner.state(), "decisions": self.decisions, "minutes": self.minutes, "updates": self.updates, "levels": self.field.levels()}
        torch.save(state, self.out / "state.new")
        os.replace(self.out / "state.new", self.out / "state.pt")
        name = f"{self.decisions / 1e6:08.2f}"
        walk = self.out / "walks" / f"{name}.json"
        walk.parent.mkdir(exist_ok=True)
        walk.write_text(json.dumps(self.recipe.get("lesson", {}), indent=2))
        weights = self.learner.walk().astype("<f4")
        assert len(weights) == self.field.layout["weights"], f"{len(weights)} weights, but the raid reads {self.field.layout['weights']}"
        weights.tofile(walk.with_suffix(".weights"))
        print(f"saved {walk}", flush=True)
        self.judge(walk)

    def judge(self, walk):
        """Scores a saved walk beside the learning, if it is told against what. One at a time; while one is still being measured the next is left out."""
        if not options.targets or (self.judging and self.judging.poll() is None):
            return
        self.judging = subprocess.Popen([*self.tool, "measure", "--data", str(options.data), "--walk", str(walk), "--targets", str(options.targets), "--seeds", "2", "--threads", "2",
                                         "--table", str(self.out / "scores.csv")], stdout=subprocess.DEVNULL)

    def load(self):
        """What this run kept when it stopped, or the run it starts from."""
        file = (options.start if options.start and not (self.out / "state.pt").exists() else self.out) / "state.pt"
        self.until = options.minutes or 0
        if not file.exists():
            return {}
        state = torch.load(file, map_location=self.device, weights_only=True)
        if file.parent == self.out:
            self.decisions, self.minutes, self.updates = state["decisions"], state["minutes"], state["updates"]
            print(f"going on after {self.minutes:.1f} minutes, {self.decisions / 1e6:.2f} million decisions", flush=True)
        self.until += self.minutes
        return state

    def close(self):
        self.field.close()
        if self.judging:
            self.judging.wait()


def append(path, row):
    new = not path.exists()
    with path.open("a", newline="") as file:
        writer = csv.DictWriter(file, row.keys())
        if new:
            writer.writeheader()
        writer.writerow(row)


def main():
    recipe = json.loads(options.recipe.read_text())
    out = options.out or HERE / "runs" / options.recipe.stem
    out.mkdir(parents=True, exist_ok=True)
    kept = out / "recipe.json"
    if kept.exists() and hashlib.sha256(kept.read_bytes()).digest() != hashlib.sha256(options.recipe.read_bytes()).digest():
        sys.exit(f"{out} holds a run of another recipe. Give another folder with --out, or delete that one.")
    shutil.copyfile(options.recipe, kept)
    run = Run(recipe, out, tool_of(options.tool))

    # Asked to stop, it ends after the decision it is at and saves. What a script starts in the background ignores Ctrl+C unless told otherwise.
    for name in ("SIGINT", "SIGTERM", "SIGBREAK"):
        if hasattr(signal, name):
            signal.signal(getattr(signal, name), run.stop)
    try:
        run.learner.train(run.batches())
    except Gone:
        # What asks this to stop often asks the process that moves the ARCs too, and that one is faster.
        if not run.stopped:
            raise
        run.save()
    finally:
        run.close()


main()
