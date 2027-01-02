"""The ARCs that learn: a process of ARES-WalkTraining moves them, and this talks to it through a file both have in memory."""

import json
import mmap
import os
import subprocess
import tempfile
from pathlib import Path

import numpy as np
import torch

GOES, FELL, DONE, BEGAN = range(4)

# Where the values are in what an ARC feels, as WalkLesson lists its senses for a body with four legs.
UP = slice(0, 3)
VELOCITY = slice(3, 6)
SPIN = slice(6, 9)
FEET = slice(9, 21)
TOUCHES = slice(118, 122)
FOOT_HEIGHTS = slice(126, 130)
FEET_UNIT, VELOCITY_UNIT, HEIGHT_UNIT = 500.0, 500.0, 100.0


class Gone(RuntimeError):
    """The process that moves them has ended."""


class Field:
    """Everybody takes a decision at the same time: start_step(actions), and some time later finish_step()."""

    def __init__(self, tool, data, lesson, exercise, count, threads, seed):
        # Nothing of it has to outlive the run, so it is kept in memory where the system has a folder for that.
        shared = Path("/dev/shm")
        self._folder = tempfile.TemporaryDirectory(prefix="ares-walk-", dir=shared if shared.is_dir() and os.access(shared, os.W_OK) else None)
        folder = Path(self._folder.name)
        (folder / "lesson.json").write_text(json.dumps(lesson))
        (folder / "exercise.json").write_text(json.dumps(exercise))
        command = [*tool, "field", "--data", str(data), "--share", str(folder / "field"), "--lesson", str(folder / "lesson.json"), "--exercise", str(folder / "exercise.json"),
                   "--count", str(count), "--threads", str(threads), "--seed", str(seed)]
        self._process = subprocess.Popen(command, stdin=subprocess.PIPE, stdout=subprocess.PIPE, text=True, bufsize=1)
        answer = self._process.stdout.readline()
        if not answer.startswith("{"):
            raise RuntimeError(f"ARES-WalkTraining did not start: {answer}{self._process.stdout.read(2000)}")
        layout = self.layout = json.loads(answer)
        self.count, self.actions, self.features, self.points = (layout[name] for name in ("count", "actions", "features", "points"))
        self._file = open(folder / "field", "r+b")
        self._memory = mmap.mmap(self._file.fileno(), layout["bytes"])
        self._actions = self._table(None, self.actions, np.float32)
        self.felt = self._table("featuresAt", self.features, np.float32)
        self.seen = self._table("pointsAt", self.points * layout["pointValues"], np.float32)
        self.reports = self._table("reportsAt", layout["reports"], np.float32)
        # How each goes on, the kind of ground it is on (-1 for level ground), the kind it learns on (-1 for none) and its level there.
        self.states = self._table("statesAt", 4, np.int32)
        self.report_names = {name[0].lower() + name[1:]: at for name, at in layout["reportNames"].items()}
        self._waits = False
        self.seconds = 1 / lesson.get("decisionsPerSecond", 15)

    def _table(self, at, values, kind):
        """A table of the file by what the layout calls its start; the first one is at the start of the file."""
        return np.frombuffer(self._memory, dtype=kind, count=self.count * values, offset=self.layout[at] if at else 0).reshape(self.count, values)

    def resting_feet(self):
        """Where its feet are from its body while it stands, in centimetres: ahead, to the right and up. Only before anybody decided anything."""
        self.start_step(None)
        self.finish_step()
        return torch.from_numpy(self.felt[:, FEET].mean(0).reshape(-1, 3) * FEET_UNIT)

    def levels(self):
        """The levels of everybody, by the kind of ground each learns on."""
        return {name: self.states[self.states[:, 2] == kind, 3].tolist() for kind, name in enumerate(self.layout["groundNames"]) if (self.states[:, 2] == kind).any()}

    def start_step(self, actions):
        if actions is not None:
            self._actions[:] = actions
        self._ask("")

    def finish_step(self):
        self._answer()

    def change(self, exercise):
        """What they are told to do from their next try on."""
        self._ask(json.dumps(exercise))
        self._answer()

    def _ask(self, line):
        assert not self._waits
        try:
            self._process.stdin.write(line + "\n")
            self._process.stdin.flush()
        except OSError as problem:
            raise Gone("ARES-WalkTraining stopped") from problem
        self._waits = True

    def _answer(self):
        if self._process.stdout.readline() == "":
            raise Gone("ARES-WalkTraining stopped")
        self._waits = False

    def close(self):
        try:
            self._process.stdin.close()
        except OSError:
            pass  # It was gone before.
        self._process.wait(timeout=30)
        self._folder.cleanup()
