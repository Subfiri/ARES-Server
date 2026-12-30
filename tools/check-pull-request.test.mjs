// Tests of check-pull-request.mjs against a made-up GitHub. Run with: node --test tools/check-pull-request.test.mjs
import assert from "node:assert/strict";
import { readFileSync } from "node:fs";
import { createServer } from "node:http";
import { test } from "node:test";
import {
    CONFLICTS_LABEL, DATA_LABEL, LIVE_TEST_LABEL, RULES_START, STATUS, WAIVED_LABEL, WORK_LABEL, addedLines, check, connect, findPull, fixedComment, isGameData,
    labelConflicts, labelsOf, mentionedNumbers, parseDescription, parseNumbers, problemsOf, withoutComments,
} from "./check-pull-request.mjs";

const repository = "owner/ares";
const template = readFileSync(new URL("../.github/pull_request_template.md", import.meta.url), "utf8");

/** The template as an author fills it in. */
function describe({ what = "Doors creak now.", ticks = ["fix", "not yet"], tables = "", tests = "The Raid tests, all pass.", usedBy = "RaidWorld" } = {}) {
    let body = template.replace("## Kind", `${what}\n\n## Kind`)
        .replace("Tables or maps that changed:", `Tables or maps that changed: ${tables}`)
        .replace("## Seen in the game", `${tests}\n\n## Seen in the game`) + `\n${usedBy}\n`;
    for (const tick of ticks) {
        assert.ok(body.includes(`\n[ ] ${tick}\n`), tick);
        body = body.replace(`\n[ ] ${tick}\n`, `\n[x] ${tick}\n`);
    }
    return body;
}

const patchOf = lines => `@@ -0,0 +1,${lines.length} @@\n${lines.map(line => `+${line}`).join("\n")}`;
const file = (filename, lines) => ({ filename, additions: lines.length, patch: patchOf(lines) });
const code = count => Array.from({ length: count }, (_, i) => `if (door${i}.IsOpen) { Close(door${i}); }`);
const data = count => Array.from({ length: count }, (_, i) => `    new("DA_Item_${i}", "/Game/Items/DA_Item_${i}", ${i}),`);
const small = [file("Raid/src/Doors.cs", code(5))];

const problems = (body, { files = small, hasIssue = false } = {}) => problemsOf({ description: parseDescription(body), files, hasIssue });

test("a filled-in description has no problems", () => {
    assert.deepEqual(problems(describe()), []);
    assert.deepEqual(problems(describe().replaceAll("\n", "\r\n")), []);
    assert.deepEqual(problems(describe({ ticks: ["gameplay", "own play", "not yet"] })), []);
    assert.deepEqual(problems(describe({ ticks: ["extractor", "a full extraction ran on every map without an error", "can't be seen in the game"], tables: "none" })), []);
});

test("the untouched template and an empty description miss everything", () => {
    for (const body of [template, "", null, undefined, "I made doors creak."]) {
        assert.equal(problems(body).length, 3); // what changes, kind, tests
    }
});

test("a hint without its comment signs is no answer", () => {
    assert.equal(problems(template.replaceAll("<!--", "").replaceAll("-->", "")).length, 3);
});

test("tests and docs need neither a look at the game nor a user", () => {
    for (const kind of ["tests", "docs or build"]) assert.deepEqual(problems(describe({ ticks: [kind], usedBy: "" })), []);
    assert.equal(problems(describe({ ticks: ["tests", "fix"], usedBy: "" })).length, 2);
});

test("gameplay needs a source and extraction needs a full run", () => {
    assert.match(problems(describe({ ticks: ["gameplay", "not yet"] })).join(), /^\*\*Gameplay only/);
    const extractor = problems(describe({ ticks: ["extractor", "not yet"] }));
    assert.equal(extractor.length, 2);
    assert.ok(extractor.every(problem => problem.startsWith("**Extractor only")));
});

test("seen in the game needs a picture and one answer", () => {
    const seen = extra => problems(describe({ ticks: ["fix", "yes"], what: `Doors creak. ${extra}` }));
    assert.match(seen("").join(), /no screenshot or clip/);
    assert.match(seen("![door](door.png) <!-- https://github.com/user-attachments/assets/1 -->").join(), /no screenshot or clip/);
    for (const picture of ["![door](https://example.org/door)", "https://github.com/user-attachments/assets/12ab", '<img width="10" src="https://example.org/1">']) {
        assert.deepEqual(seen(picture), [], picture);
    }
    assert.match(seen("See https://example.org/clip").join(), /no screenshot or clip/);
    assert.deepEqual(problems(describe({ ticks: ["fix", "yes"] }).replace("[x] yes", "[x] yes, https://example.org/clip")), []);
    assert.match(problems(describe({ ticks: ["fix", "yes", "not yet"] })).join(), /tick one box/);
});

test("the boxes are no tasks for GitHub, and count in a list as well", () => {
    assert.doesNotMatch(template, /^\s*(?:[-*+]|\d+[.)]) \[/m);
    const inList = body => body.replace(/^\[(?=[ x]\] )/gm, "- [");
    assert.equal(problems(inList(template)).length, 3); // what changes, kind, tests
    assert.deepEqual(problems(inList(describe({ ticks: ["gameplay", "own play", "not yet"] }))), []);
});

test("boxes count with a capital X, another list sign or a remark, unknown boxes don't", () => {
    const kinds = body => [...parseDescription(body).kind.ticked];
    assert.deepEqual(kinds("## kind\n* [X] Gameplay (doors)\n  - [x] fix"), ["gameplay", "fix"]);
    assert.deepEqual(kinds("## Kind\n- [x] everything\n- [ ] fix"), []);
    assert.deepEqual(kinds("### Kind:\n- [x] **fix**"), ["fix"]);
    assert.ok(parseDescription("## Tests ##\n- [x] tests of Raid pass").tests.answered);
    assert.ok(!parseDescription("## Tests\n- [ ] tests of Raid pass").tests.answered);
    assert.deepEqual([...parseDescription("## Seen in the game\n- [x] can’t be seen in the game").seen.ticked], ["can't be seen in the game"]);
});

test("size counts neither tests nor generated files, and an issue settles it", () => {
    const large = [file("Raid/src/Doors.cs", code(1001))];
    assert.match(problems(describe(), { files: large }).join(), /adds 1001 lines/);
    assert.deepEqual(problems(describe(), { files: large, hasIssue: true }), []);
    assert.equal(addedLines([file("Raid/tests/Ares.Raid.Tests/DoorTests.cs", code(2000)), file("docs/content-map/README.md", code(2000)), ...small]), 5);
    assert.deepEqual(problems(describe(), { files: [file("Raid/src/Doors.cs", code(1000))] }), []);
});

test("game data typed out is found, features that name some assets are not", () => {
    const typedOut = file("Structs/src/Ares.Structs.Game/Items.cs", data(40));
    assert.match(problems(describe(), { files: [typedOut] }).join(), /game data typed out/);
    assert.deepEqual(problems(describe(), { files: [typedOut, file("Raid/src/Doors.cs", code(40))] }), []);
    assert.ok(!isGameData(file("Raid/src/Doors.cs", [...data(10), ...code(10)])));
    assert.ok(!isGameData(file("Raid/src/Doors.cs", data(4))));
    assert.ok(!isGameData(file("Structs/src/Ares.Structs.Game/GameNames.Doors.cs", data(40))));
    assert.ok(!isGameData(file("Structs/src/Ares.Structs.Game/Replication/TypePaths.cs", data(40))));
    assert.ok(!isGameData({ filename: "Raid/src/Huge.cs", additions: 30000 })); // GitHub leaves out very large patches
    assert.ok(!isGameData({ ...file("Raid/src/Doors.cs", data(40)), patch: patchOf(data(40)).replaceAll("\n+", "\n-") }));
});

test("only numbers of this repository count as issues", () => {
    const text = `#12, (#13) other/repo#14 &#15; a#16 https://github.com/${repository}/issues/17 https://github.com/other/repo/issues/18 #12 Owner/ARES#19`;
    assert.deepEqual(mentionedNumbers(text, repository), [12, 13, 17, 19]);
    assert.equal(mentionedNumbers(Array.from({ length: 500 }, (_, i) => `#${i + 1}`).join(" "), repository).length, 10);
});

test("comments are removed, also when they never end", () => {
    assert.equal(withoutComments("a<!-- b -->c<!-->d-->e"), "ace");
    assert.equal(withoutComments("a<!-- b"), "a");
});

test("huge hostile descriptions are read quickly", () => {
    const start = performance.now();
    for (const piece of ["<!--", "<!-- -->", "#", "# ", "- [x] ", "- [x] fix\n", "https://", "![", "<img ", "\n## Kind", "#1", "\u202e", "/Game/", "\""]) {
        const body = piece.repeat(65536 / piece.length);
        problems(body);
        problems(`## Kind\n- [x] fix\n## Seen in the game\n- [x] yes\n## Tests\n${body}`);
        mentionedNumbers(body, repository);
        isGameData({ filename: "a.cs", additions: 1, patch: `+${body}` });
    }
    assert.ok(performance.now() - start < 5000);
});

const allLabels = [
    "enhancement", "bug", "documentation", "tests", "build", "cleanup", "area: host", "area: raid", "area: extractor", "area: structs", "area: common",
    "area: content", LIVE_TEST_LABEL, WORK_LABEL, DATA_LABEL, CONFLICTS_LABEL,
];

/** A GitHub that holds one pull request and remembers what was written to it. */
function fakeGitHub({ pull, comments = [], files = small, issues = {}, refuseDraft = false, failing = () => false, labels = allLabels }) {
    const state = {
        pull: {
            number: 7, node_id: "PR_7", state: "open", draft: false, created_at: "2027-01-05T10:00:00Z", user: { login: "someone" }, title: "", labels: [],
            mergeable: null, base: { ref: "main" }, head: { sha: "c0ffee", ref: "doors", repo: { id: 42 } }, ...pull,
        },
        comments: comments.map((comment, i) => ({ id: i + 1, user: { login: "github-actions[bot]" }, ...comment })),
        runs: [],
        events: [],
        status: undefined,
        writes: [],
    };
    const issue = `/repos/${repository}/issues/7`;
    return Object.assign(state, {
        /** Adds a workflow run of the newest commit; its failed job is named after "fails". */
        ran(file, conclusion, at, { fails, ...more } = {}) {
            const id = state.runs.length + 1;
            state.runs.push({
                id, run_number: id, file, status: conclusion ? "completed" : "in_progress", conclusion, run_started_at: at,
                head_sha: state.pull.head.sha, head_branch: state.pull.head.ref, head_repository: { id: 42 },
                jobs: [{ name: "build", conclusion: "success" }, { name: fails, conclusion }], ...more,
            });
        },
        async get(path) {
            if (failing(path)) throw Object.assign(new Error("failed"), { status: 403 });
            if (path === `/repos/${repository}/pulls/7`) return structuredClone(state.pull);
            const runsOf = /\/actions\/workflows\/([\w-]+)\.yml\/runs\?head_sha=(\w+)&event=pull_request&/.exec(path);
            if (runsOf) return { workflow_runs: state.runs.filter(run => run.file === runsOf[1] && run.head_sha === runsOf[2]).reverse() };
            const jobsOf = /\/actions\/runs\/(\d+)\/jobs\?/.exec(path);
            if (jobsOf) return { jobs: state.runs.find(run => run.id === Number(jobsOf[1])).jobs };
            const found = issues[path.split("/").at(-1)];
            if (!found) throw Object.assign(new Error("not found"), { status: 404 });
            return found;
        },
        async all(path) {
            return structuredClone({
                [`${issue}/comments`]: state.comments,
                [`${issue}/events`]: state.events,
                [`/repos/${repository}/pulls/7/files`]: files,
                [`/repos/${repository}/labels`]: labels.map(name => ({ name })),
            }[path]);
        },
        async send(method, path, body) {
            if (path === `/repos/${repository}/statuses/${state.pull.head.sha}`) {
                assert.equal(body.context, STATUS);
                assert.ok(body.description.length <= 140);
                state.status = body.state;
                return;
            }
            state.writes.push(`${method} ${path.replace(`/repos/${repository}/issues`, "")}`);
            if (path.includes("/labels") && failing(path)) throw new Error("failed");
            if (path.includes("/comments")) {
                if (failing(path)) throw new Error("failed");
                let comment = state.comments.find(({ id }) => path.endsWith(`/comments/${id}`));
                if (method === "POST") state.comments.push(comment = { id: state.comments.length + 1, user: { login: "github-actions[bot]" } });
                return structuredClone(Object.assign(comment, body));
            }
            if (method === "POST") state.pull.labels.push(...body.labels.map(name => ({ name })));
            else state.pull.labels = state.pull.labels.filter(label => !path.endsWith(encodeURIComponent(label.name)));
        },
        async query(query, variables) {
            assert.match(query, /convertPullRequestToDraft/);
            assert.deepEqual(variables, { id: "PR_7" });
            if (refuseDraft) throw new Error("Resource not accessible by integration");
            state.writes.push("draft");
            state.pull.draft = true;
        },
    });
}

const run = async github => {
    const log = [];
    github.writes.length = 0;
    github.status = undefined;
    await check(github, repository, 7, line => log.push(line));
    const isLabel = write => write.includes("/labels");
    return {
        passed: github.status === "success",
        status: github.status,
        log: log.join("\n"),
        writes: github.writes.filter(write => !isLabel(write)),
        labelWrites: github.writes.filter(isLabel),
        labels: github.pull.labels.map(label => label.name),
    };
};

const old = "2026-12-28T10:59:59Z";
const at = minute => `2027-01-05T11:${String(minute).padStart(2, "0")}:00Z`;

test("a pull request that is fine passes without a comment", async () => {
    const github = fakeGitHub({ pull: { body: describe() } });
    for (const conclusion of [null, "success"]) {
        github.ran("ci", conclusion, at(1));
        github.ran("commits", conclusion, at(1));
        const { passed, writes } = await run(github);
        assert.ok(passed);
        assert.deepEqual(writes, []);
    }
});

test("a failed check makes a draft, and marking it ready with new runs gets it out for good", async () => {
    const github = fakeGitHub({ pull: { body: describe() } });
    github.ran("commits", "success", at(1));
    github.ran("ci", "failure", at(1), { fails: "test" });
    let result = await run(github);
    assert.deepEqual(result.writes, ["POST /7/comments", "draft"]);
    assert.ok(result.passed); // the rules are met; CI's own checks are the red ones
    assert.match(github.comments[0].body, /- \*\*CI\*\* failed: `test`, \[see the run\]\(https:\/\/github\.com\/owner\/ares\/actions\/runs\/2\)\./);
    assert.match(github.comments[0].body, /has nothing to do with your change/);

    // Marked as ready: the old failure is still the newest run for a moment, then the new runs start and pass.
    github.pull.draft = false;
    github.events.push({ event: "ready_for_review", created_at: at(5) });
    assert.deepEqual((await run(github)).writes, []);
    github.ran("ci", null, at(5));
    github.ran("commits", "success", at(5));
    assert.deepEqual((await run(github)).writes, []);
    Object.assign(github.runs[2], { status: "completed", conclusion: "success" });
    assert.deepEqual((await run(github)).writes, ["PATCH /comments/1"]);
    assert.equal(github.comments[0].body, fixedComment);
    assert.equal(github.pull.draft, false);

    // It fails again after that: the same comment.
    github.ran("ci", "failure", at(9), { fails: "inspect" });
    assert.deepEqual((await run(github)).writes, ["PATCH /comments/1", "draft"]);
    assert.equal(github.comments.length, 1);
});

test("a fix pushed to the draft is enough for the comment", async () => {
    const github = fakeGitHub({ pull: { body: describe() } });
    github.ran("commits", "failure", at(1), { fails: "check" });
    await run(github);
    assert.match(github.comments[0].body, /\*\*Commit messages\*\* failed: `check`/);
    github.pull.head.sha = "beef";
    github.ran("commits", "success", at(2));
    assert.deepEqual((await run(github)).writes, []); // CI is still missing
    github.ran("ci", "success", at(2));
    assert.deepEqual((await run(github)).writes, ["PATCH /comments/1"]);
    assert.equal(github.comments[0].body, fixedComment);
});

test("only real failures of the newest run of this branch's newest commit count", async () => {
    const writes = async (...runs) => {
        const github = fakeGitHub({ pull: { body: describe() } });
        for (const [conclusion, more] of runs) github.ran("ci", conclusion, at(1), { fails: "test", ...more });
        return (await run(github)).writes;
    };
    for (const conclusion of ["cancelled", "skipped", "neutral", "action_required", "stale", "startup_failure", null]) {
        assert.deepEqual(await writes([conclusion]), [], conclusion);
    }
    assert.deepEqual(await writes(["failure"], ["success"]), []);
    assert.deepEqual(await writes(["failure", { head_sha: "older" }]), []);
    assert.deepEqual(await writes(["failure", { head_repository: { id: 1 } }]), []);
    assert.deepEqual(await writes(["failure", { file: "other" }]), []);
    assert.deepEqual(await writes(["timed_out"]), ["POST /7/comments", "draft"]);
});

test("old pull requests are sent back for failures from now on only", async () => {
    const github = fakeGitHub({ pull: { body: "", created_at: old } });
    github.ran("ci", "failure", old, { fails: "test" });
    assert.deepEqual((await run(github)).writes, []);
    github.ran("ci", "failure", at(1), { fails: "test" });
    const { passed, writes } = await run(github);
    assert.ok(passed);
    assert.deepEqual(writes, ["POST /7/comments", "draft"]);
    assert.doesNotMatch(github.comments[0].body, /What changes/);
});

test("rules and failed checks share the comment", async () => {
    const github = fakeGitHub({ pull: { body: describe({ tests: "" }) } });
    github.ran("ci", "failure", at(1), { fails: "build" });
    assert.ok(!(await run(github)).passed);
    assert.equal(github.comments.length, 1);
    assert.match(github.comments[0].body, /\*\*Tests\*\* is empty[^]*\*\*CI\*\* failed/);
});

test("the pull request of a run is found by its fork, branch and newest commit", async () => {
    const actual = { id: 5, head_sha: "c0ffee", head_branch: "feat/a&b #1", head_repository: { id: 42, owner: { login: "someone" } } };
    const asked = [];
    const find = (run, pulls) => findPull({
        async get(path) {
            asked.push(path);
            return path.endsWith("/actions/runs/5") ? run : pulls;
        },
    }, repository, 5);
    const pull = { number: 7, head: { sha: "c0ffee", repo: { id: 42 } } };
    assert.equal(await find(actual, [pull]), 7);
    assert.equal(asked[1], `/repos/${repository}/pulls?state=open&base=main&head=someone%3Afeat%2Fa%26b%20%231`);
    assert.equal(await find(actual, [{ ...pull, head: { ...pull.head, sha: "newer" } }]), undefined);
    assert.equal(await find(actual, [{ ...pull, head: { ...pull.head, repo: null } }]), undefined);
    assert.equal(await find(actual, []), undefined);
    assert.equal(await find({ ...actual, head_repository: null }, [pull]), undefined);
});

test("the rules pass on drafts, old and dependency pull requests", async () => {
    for (const pull of [{ draft: true }, { created_at: old }, { user: { login: "dependabot[bot]" } }]) {
        const { passed, writes, labels } = await run(fakeGitHub({ pull: { body: "", title: "fix(raid): 🐛 Doors", labels: [{ name: LIVE_TEST_LABEL }], ...pull } }));
        assert.ok(passed, JSON.stringify(pull));
        assert.deepEqual(writes, []);
        assert.deepEqual(labels, [LIVE_TEST_LABEL, "bug", "area: raid"]); // they get labels too, and keep one set by hand
    }
    for (const pull of [{ state: "closed" }, { base: { ref: "other" } }]) {
        const { status, writes, labels } = await run(fakeGitHub({ pull: { body: "", ...pull } }));
        assert.equal(status, undefined);
        assert.deepEqual([...writes, ...labels], []);
    }
    assert.equal((await run(fakeGitHub({ pull: { body: "", created_at: RULES_START } }))).passed, false);
});

test("from problems to ready with one comment", async () => {
    const github = fakeGitHub({ pull: { body: template } });
    let result = await run(github);
    assert.ok(!result.passed);
    assert.deepEqual(result.writes, ["POST /7/comments", "draft"]);
    assert.match(github.comments[0].body, /it is a draft for now/);

    // A new push changes nothing: still red, nothing written again.
    result = await run(github);
    assert.ok(!result.passed);
    assert.deepEqual(result.writes, []);

    github.pull.body = describe({ tests: "" });
    result = await run(github);
    assert.ok(!result.passed);
    assert.deepEqual(result.writes, ["PATCH /comments/1"]);

    github.pull.body = describe();
    result = await run(github);
    assert.ok(result.passed);
    assert.deepEqual(result.writes, ["PATCH /comments/1"]);
    assert.equal(github.comments[0].body, fixedComment);

    github.pull.draft = false;
    assert.deepEqual(await run(github).then(({ passed, writes }) => ({ passed, writes })), { passed: true, writes: [] });

    // A later problem uses the same comment.
    github.pull.body = "";
    result = await run(github);
    assert.deepEqual(result.writes, ["PATCH /comments/1", "draft"]);
    assert.equal(github.comments.length, 1);
});

test("when GitHub refuses the draft, the comment asks for it and the check stays red", async () => {
    const github = fakeGitHub({ pull: { body: template }, refuseDraft: true });
    const { passed, writes, log } = await run(github);
    assert.ok(!passed);
    assert.deepEqual(writes, ["POST /7/comments", "PATCH /comments/1"]);
    assert.match(github.comments[0].body, /Please turn it into a draft/);
    assert.match(log, /::warning::Could not turn/);
    assert.deepEqual((await run(github)).writes, []);
});

test("without its comment a pull request is not turned into a draft", async () => {
    const github = fakeGitHub({ pull: { body: template }, failing: path => path.endsWith("/comments") });
    await assert.rejects(run(github));
    assert.equal(github.status, "failure");
    assert.equal(github.pull.draft, false);
});

test("the label follows \"not yet\"", async () => {
    const github = fakeGitHub({ pull: { body: describe({ ticks: ["gameplay", "game files", "not yet"] }) } });
    let result = await run(github);
    assert.deepEqual(result.labels, [LIVE_TEST_LABEL, "area: raid"]);
    assert.deepEqual(result.labelWrites, ["POST /7/labels"]);
    assert.deepEqual((await run(github)).labelWrites, []);
    github.pull.body = describe({ ticks: ["gameplay", "game files", "yes"], what: "![door](https://example.org/door)" });
    result = await run(github);
    assert.deepEqual(result.labels, ["area: raid"]);
    assert.deepEqual(result.labelWrites, [`DELETE /7/labels/${encodeURIComponent(LIVE_TEST_LABEL)}`]);
    github.pull.labels.push({ name: LIVE_TEST_LABEL });
    github.pull.body = describe({ ticks: ["fix", "not yet"] });
    assert.deepEqual((await run(github)).labels, ["area: raid"]);
});

/** The labels that labelsOf adds to a pull request without any, or with "current". */
const added = ({ title = "", files = small, current = [], ...more }) => [...labelsOf({
    pull: { title, body: "", mergeable: null, labels: current.map(name => ({ name })), ...more }, files, needsWork: false,
})].filter(([, on]) => on).map(([name]) => name);

test("the kind comes from the title, the area from the files", () => {
    const kind = title => added({ title, files: [] });
    for (const [title, label] of [
        ["feat(raid): ✨ Doors", "enhancement"], ["fix!: 🐛 Doors", "bug"], ["docs: 📚 Doors", "documentation"], ["test: 🚨 Doors", "tests"],
        ["ci: 👷 Doors", "build"], ["chore(deps)!: Doors", "build"], ["perf: 🚀 Doors", "cleanup"], ["style: 💎 Doors", "cleanup"],
    ]) assert.deepEqual(kind(title), [label], title);
    for (const title of ["Doors", "Fix: Doors", "feature: Doors", "constructor: Doors", "fix:", "revert fix: Doors", "fix(: Doors"]) assert.deepEqual(kind(title), [], title);

    const area = (...paths) => added({ files: paths.map(path => file(path, code(1))) });
    assert.deepEqual(area("Raid/src/A.cs", "Host/src/A.cs", "Raid/src/B.cs"), ["area: host", "area: raid"]);
    assert.deepEqual(area("GameDataExtract/src/A.cs", "Structs/tests/A.cs", "docs/content-map/README.md"), ["area: extractor"]);
    assert.deepEqual(area("Structs/tests/A.cs", "Common/tests/A.cs"), ["area: structs", "area: common"]);
    assert.deepEqual(area("content/quests.json"), ["area: content"]);
    assert.deepEqual(area("README.md", "tools/a.mjs", "docs/content-files/a.md"), []);
});

test("a kind or area set by hand stays, and so does every other label", async () => {
    const title = "feat(raid): ✨ Doors";
    assert.deepEqual(added({ title, current: ["bug", "area: host", "good first issue"] }), []);
    assert.deepEqual(added({ title, current: ["bug"] }), ["area: raid"]);
    assert.deepEqual(added({ title, current: ["area: host"] }), ["enhancement"]);
    const labels = ["bug", "area: host", "help wanted", "question"];
    const { labels: after, labelWrites } = await run(fakeGitHub({ pull: { title, body: describe(), labels: labels.map(name => ({ name })) } }));
    assert.deepEqual(after, labels);
    assert.deepEqual(labelWrites, []);
});

test("\"needs work\" is there as long as the comment lists something", async () => {
    const github = fakeGitHub({ pull: { body: describe({ tests: "" }) } });
    const needsWork = async () => (await run(github)).labels.includes(WORK_LABEL);
    assert.ok(await needsWork());
    github.pull.body = describe();
    assert.ok(!await needsWork());
    github.pull.draft = false;
    github.ran("ci", "failure", at(1), { fails: "test" });
    github.ran("commits", "success", at(1));
    assert.ok(await needsWork());
    github.pull.draft = false;
    github.events.push({ event: "ready_for_review", created_at: at(5) });
    assert.ok(await needsWork()); // the new runs are not there yet
    github.ran("ci", "success", at(5));
    github.ran("commits", "success", at(5));
    assert.ok(!await needsWork());
});

test("typed-out data gets no label but that one", async () => {
    const files = [file("Structs/src/Ares.Structs.Game/Items.cs", data(40))];
    const github = fakeGitHub({ pull: { title: "feat: ✨ Items", body: "", mergeable: false, labels: [{ name: CONFLICTS_LABEL }, { name: "question" }] }, files });
    assert.deepEqual((await run(github)).labels, ["question", DATA_LABEL]);
    github.pull.labels.push({ name: WAIVED_LABEL });
    assert.deepEqual((await run(github)).labels, ["question", WAIVED_LABEL, CONFLICTS_LABEL, "enhancement", "area: structs"]);
});

test("the check also knows about conflicts, unless GitHub doesn't", async () => {
    const github = fakeGitHub({ pull: { body: describe(), mergeable: false } });
    const conflicts = async () => (await run(github)).labels.includes(CONFLICTS_LABEL);
    assert.ok(await conflicts());
    github.pull.mergeable = null;
    assert.ok(await conflicts());
    github.pull.mergeable = true;
    assert.ok(!await conflicts());
});

test("a missing label or a refused write is only a warning", async () => {
    const pull = { title: "fix: 🐛 Doors", body: describe() };
    let result = await run(fakeGitHub({ pull, labels: ["bug"] }));
    assert.ok(result.passed);
    assert.deepEqual(result.labels, ["bug"]);
    assert.match(result.log, /::warning::This repository has no label "area: raid"\./);
    result = await run(fakeGitHub({ pull, failing: path => path.includes("/labels") }));
    assert.ok(result.passed);
    assert.match(result.log, /::warning::Could not change the labels of #7/);
});

test("files that can't be read cost a pull request without rules only its labels", async () => {
    for (const pull of [{ draft: true }, { created_at: old }, { user: { login: "dependabot[bot]" } }, { labels: [{ name: WAIVED_LABEL }] }]) {
        const github = fakeGitHub({ pull: { body: "", ...pull } });
        const { all } = github;
        github.all = async path => {
            if (path.endsWith("/files")) throw new Error("failed");
            return all(path);
        };
        const { passed, log, labelWrites } = await run(github);
        assert.ok(passed);
        assert.deepEqual(labelWrites, []);
        assert.match(log, /::warning::Could not read the changed files/);
    }
});

/** Runs labelConflicts on lists of [number, mergeable, ...labels], one list for each time it asks. */
async function sweep(rounds, { refuse } = {}) {
    const result = { writes: [], waited: [], log: [], asked: 0 };
    await labelConflicts({
        async query(query, { search, after }) {
            assert.equal(search, `repo:${repository} is:pr is:open base:main -label:"${DATA_LABEL}"`);
            const round = rounds[Math.min(result.asked, rounds.length - 1)];
            const start = Number(after);
            const nodes = round.slice(start, start + 100).map(([number, mergeable, ...labels]) => ({ number, mergeable, labels: { nodes: labels.map(name => ({ name })) } }));
            const hasNextPage = start + 100 < round.length;
            if (!hasNextPage) result.asked++;
            return { search: { nodes, pageInfo: { hasNextPage, endCursor: String(start + 100) } } };
        },
        all: async () => allLabels.map(name => ({ name })),
        async send(method, path, body) {
            result.writes.push(`${method} ${/\/issues\/(\d+)\/labels/.exec(path)[1]}`);
            assert.equal(body?.labels[0] ?? decodeURIComponent(path.split("/").at(-1)), CONFLICTS_LABEL);
            if (refuse) throw Object.assign(new Error("refused"), { status: refuse });
        },
    }, repository, { log: line => result.log.push(line), wait: async seconds => result.waited.push(seconds) });
    return result;
}

test("a push to main labels the conflicts, once GitHub knows them", async () => {
    const { writes, waited, asked } = await sweep([
        [[1, "CONFLICTING"], [2, "MERGEABLE", CONFLICTS_LABEL], [3, "UNKNOWN", CONFLICTS_LABEL], [4, "UNKNOWN"], [5, "CONFLICTING", CONFLICTS_LABEL, "bug"], [6, "MERGEABLE"], [7, "CONFLICTING", DATA_LABEL]],
        [[1, "CONFLICTING"], [2, "MERGEABLE"], [3, "MERGEABLE", CONFLICTS_LABEL], [4, "UNKNOWN"]],
        [[4, "CONFLICTING"]],
    ]);
    assert.deepEqual(writes, ["POST 1", "DELETE 2", "DELETE 3", "POST 4"]);
    assert.deepEqual(waited, [1, 20, 1, 20, 1]);
    assert.equal(asked, 3);
});

test("what GitHub never says stays as it is", async () => {
    const { writes, asked, log } = await sweep([[[1, "UNKNOWN", CONFLICTS_LABEL], [2, "UNKNOWN"]]]);
    assert.deepEqual(writes, []);
    assert.equal(asked, 6);
    assert.match(log.join(), /does not know yet whether 2 pull requests/);
});

test("many conflicts are written slowly and not all at once, and a refusal ends it", async () => {
    const many = Array.from({ length: 250 }, (_, i) => [i + 1, "CONFLICTING"]);
    const { writes, waited, log } = await sweep([many]);
    assert.equal(writes.length, 100);
    assert.equal(waited.length, 99);
    assert.match(log.at(-1), /::warning::Stopped after 100/);
    assert.equal((await sweep([many], { refuse: 403 })).writes.length, 1);
    const gone = [[1, "MERGEABLE", CONFLICTS_LABEL], [2, "MERGEABLE", CONFLICTS_LABEL]];
    assert.equal((await sweep([gone], { refuse: 404 })).writes.length, 2); // already removed by somebody else
    const last = await sweep([[...many.map(([number]) => [number, "MERGEABLE"]), [251, "CONFLICTING"]]]);
    assert.deepEqual(last.writes, ["POST 251"]);
});

test("a list typed by hand is only numbers", () => {
    assert.deepEqual(parseNumbers(" 12, 34 56,12\n"), [12, 34, 56]);
    for (const text of ["", " ", "12;34", "#12", "12\n34", "1-5", "[1]", "12, $(id)", "12345678", "1,", "-1", "1.5"]) assert.throws(() => parseNumbers(text), /Only numbers/, text);
    const numbers = count => Array.from({ length: count }, (_, i) => i + 1).join(",");
    assert.equal(parseNumbers(numbers(50)).length, 50);
    assert.throws(() => parseNumbers(numbers(51)), /At most 50/);
});

test("a maintainer can waive the rules", async () => {
    const github = fakeGitHub({ pull: { body: "" } });
    await run(github);
    github.pull.labels.push({ name: WAIVED_LABEL });
    assert.ok((await run(github)).passed);
    assert.equal(github.comments[0].body, fixedComment);
});

test("a large change needs an issue, another pull request is none", async () => {
    const files = [file("Raid/src/Doors.cs", code(1500))];
    const issues = { 12: { number: 12 }, 13: { number: 13, pull_request: {} } };
    const passes = async what => (await run(fakeGitHub({ pull: { body: describe({ what }) }, files, issues }))).passed;
    assert.ok(await passes("Agreed in #12."));
    assert.ok(!await passes("Split from #13, see #99."));
    assert.ok(!await passes("Creaking doors. <!-- #12 -->"));
});

test("a comment by somebody else with the marker is ignored", async () => {
    const comments = [{ user: { login: "someone" }, body: "<!-- ares-pull-request-check: open -->" }];
    const draft = await run(fakeGitHub({ pull: { body: "", draft: true }, comments }));
    assert.ok(draft.passed);
    const ready = fakeGitHub({ pull: { body: "" }, comments });
    assert.deepEqual((await run(ready)).writes, ["POST /7/comments", "draft"]);
    assert.equal(ready.comments[0].body, comments[0].body);
});

test("nothing the author wrote reaches the log or the comment", async () => {
    const hostile = "HOSTILE $(touch x) `id` ${{ github.token }}\n::set-output name=a::b\n::error::HOSTILE @everyone \u0000 '; exit 0; \"";
    const github = fakeGitHub({
        pull: { title: hostile, body: `${hostile}\n## Kind\n- [x] ${hostile}\n- [x] fix ${hostile}`, head: { sha: "c0ffee", ref: hostile, repo: { id: 42 } } },
        files: [file(`Raid/src/${hostile}.cs`, data(1200))],
    });
    github.ran("ci", "failure", at(1), { fails: hostile, name: hostile, display_title: hostile });
    const { passed, log } = await run(github);
    assert.ok(!passed);
    for (const text of [log, github.comments[0].body]) assert.doesNotMatch(text, /HOSTILE|touch|set-output|everyone/);
});

test("the connection pages lists, sends JSON and reports refusals", async () => {
    const seen = [];
    const server = createServer(async (request, response) => {
        let body = "";
        for await (const chunk of request) body += chunk;
        seen.push([request.method, request.url, request.headers.authorization, body]);
        const url = new URL(request.url, "http://localhost");
        if (url.pathname === "/none") return response.writeHead(404).end("{}");
        if (url.pathname === "/graphql") return response.end(JSON.stringify({ data: null, errors: [{ message: "Resource not accessible by integration" }] }));
        if (request.method === "DELETE") return response.writeHead(204).end();
        return response.end(JSON.stringify(Array(url.searchParams.get("page") === "1" ? 100 : 3).fill({})));
    });
    await new Promise(resolve => server.listen(0, "127.0.0.1", resolve));
    try {
        const api = `http://127.0.0.1:${server.address().port}`;
        const github = connect({ token: "test", api, graphql: `${api}/graphql` });
        assert.equal((await github.all("/files")).length, 103);
        await assert.rejects(github.get("/none"), { status: 404 });
        await assert.rejects(github.query("mutation", {}), /not accessible/);
        assert.equal(await github.send("DELETE", "/label"), undefined);
        assert.deepEqual(seen[0], ["GET", "/files?per_page=100&page=1", "Bearer test", ""]);
        assert.deepEqual(JSON.parse(seen[3][3]), { query: "mutation", variables: {} });
    } finally {
        server.close();
    }
});
