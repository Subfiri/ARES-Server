// Shows how far ReSharper's inspections are, in place of the thousands of files they name. The files follow at the end, in
// a part of GitHub's log that stays closed, with the time each one came up.
// Usage: dotnet jb inspectcode ... | node tools/inspection-progress.mjs [--cached]
//   --cached  the run has a cache, so nobody knows beforehand how many files it still has to analyze
import { execFileSync } from "node:child_process";
import { createInterface } from "node:readline";

const cached = process.argv.includes("--cached");
const sources = execFileSync("git", ["ls-files", "*.cs"], { encoding: "utf8" }).split("\n").length - 1;
/** The files a build makes and the settings come in bursts, so only the repository's own sources count. */
const isSource = file => file.endsWith(".cs") && !/(?:\.g|AssemblyInfo|AssemblyAttributes)\.cs$/.test(file);
/** The part of a run without a cache that goes into analyzing, the inspections themselves are quick. */
const ANALYZING = 0.97;

const start = Date.now();
const files = [];
let analyzed = 0;
let inspected = 0;

const clock = seconds => `${Math.floor(seconds / 60)}:${String(Math.floor(seconds % 60)).padStart(2, "0")}`;
const elapsed = () => (Date.now() - start) / 1000;
const show = text => console.log(`${clock(elapsed())}  ${text}`);
// Never 100 %: writing the report comes after the last file.
const percent = part => `${Math.min(Math.floor(part * 100), 99)} %`;

function progress() {
    if (!files.length) return "loading the solution";
    if (cached) return inspected ? `inspecting, ${percent(inspected / sources)}` : `${analyzed} changed or affected files analyzed`;
    const done = Math.min(analyzed / sources, 1) * ANALYZING + Math.min(inspected / sources, 1) * (1 - ANALYZING);
    const left = elapsed() * (1 - done) / done;
    return done < 0.1 ? percent(done) : `${percent(done)}, about ${clock(left)} left`;
}

show(cached ? "A quick look with a cache, about 2 to 6 minutes" : "A look without a cache, about 8 to 14 minutes");
const timer = setInterval(() => show(progress()), 15_000);

for await (const line of createInterface({ input: process.stdin })) {
    const [, step, file] = /^(Analyzing|Inspecting) (.+)$/.exec(line) ?? [];
    if (!step) {
        if (line.trim()) console.log(line);
        continue;
    }
    files.push(`${clock(elapsed())}  ${line}`);
    if (step === "Inspecting") inspected++;
    else if (isSource(file)) analyzed++;
}

clearInterval(timer);
show("done");
console.log(["::group::The files in their order", ...files, "::endgroup::"].join("\n"));
