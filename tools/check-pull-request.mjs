// Checks a pull request against the rules in CONTRIBUTING.md ("Pull requests") and looks at the results of its CI runs.
// With problems it turns the pull request into a draft and lists them in one comment. Whether the rules are met is
// reported as the commit status "pull request rules"; CI's own checks report the rest.
// .github/workflows/pull-requests.yml runs it with a token that can write, so it only reads the pull request through
// GitHub's API: it never runs anything from it, and nothing the author wrote ends up in the log or in the comment.
// It also sets the labels, see labelsOf.
// Usage, with GITHUB_REPOSITORY=<owner/name> and GITHUB_TOKEN=<token>:
//   RUN_ID=<id> node tools/check-pull-request.mjs            writes numbers=[<pull request of that workflow run>] to GITHUB_OUTPUT
//   PR_NUMBERS="<number>, …" node tools/check-pull-request.mjs  checks a list typed by hand and writes it there in the same form
//   PR_NUMBER=<number> node tools/check-pull-request.mjs     checks that pull request as it is now
//   CONFLICTS=true node tools/check-pull-request.mjs         sets the label "conflicts" on all open pull requests
import { appendFileSync, readFileSync } from "node:fs";
import { setTimeout } from "node:timers/promises";
import { pathToFileURL } from "node:url";

/** The rules leave pull requests opened before this alone, and results of runs started before it don't count. */
export const RULES_START = "2026-12-28T11:00:00Z";
export const MAX_ADDED_LINES = 1000;
/** A maintainer sets this label when the check is wrong about a pull request. */
export const WAIVED_LABEL = "rules waived";
export const LIVE_TEST_LABEL = "needs live test";
export const WORK_LABEL = "needs work";
export const DATA_LABEL = "typed-out data";
export const CONFLICTS_LABEL = "conflicts";
/** The label for each type a title can start with, see "Commit messages" in CONTRIBUTING.md. */
const KIND_LABELS = new Map([
    ["feat", "enhancement"], ["fix", "bug"], ["docs", "documentation"], ["test", "tests"], ["build", "build"], ["ci", "build"], ["chore", "build"],
    ["refactor", "cleanup"], ["style", "cleanup"], ["perf", "cleanup"],
]);
/** The label for each top folder. */
const AREA_LABELS = new Map([
    ["Host", "area: host"], ["Raid", "area: raid"], ["GameDataExtract", "area: extractor"], ["Structs", "area: structs"], ["Common", "area: common"],
    ["content", "area: content"],
]);

/** The name to require in the branch protection. */
export const STATUS = "pull request rules";

// The workflows whose failures count, with the jobs the comment may name: a pull request can rename its own jobs.
const WORKFLOWS = [
    { file: "ci.yml", name: "CI", jobs: ["build", "inspect", "test"] },
    { file: "commits.yml", name: "Commit messages", jobs: ["check"] },
];
const FAILURES = new Set(["failure", "timed_out"]);
const RETRY_HINT = "If a failed check has nothing to do with your change, just mark the pull request as ready for review again: that runs all checks once more.";

const COMMENT_AUTHOR = "github-actions[bot]";
const OPEN_MARKER = "<!-- ares-pull-request-check: open -->";
const FIXED_MARKER = "<!-- ares-pull-request-check: fixed -->";
const MAX_ISSUES_LOOKED_UP = 10;
// GitHub allows a workflow's token 1,000 requests an hour, and 80 writes a minute.
const MAX_NUMBERS_BY_HAND = 50;
const MAX_CONFLICT_WRITES = 100;
const CONFLICT_ROUNDS = 6;

const template = readFileSync(new URL("../.github/pull_request_template.md", import.meta.url), "utf8");
const trimmedLines = text => text.split(/\r\n|\r|\n/).map(line => line.trim());
// People write "## Tests:" or "**fix**" too.
const plain = text => text.replace(/[*_]/g, "").replaceAll("’", "'").trim().replace(/[\s:#]+$/, "").toLowerCase();
const headingOf = line => /^#{1,6}\s/.test(line) ? plain(line.replace(/^#+/, "")) : undefined;
// The template's boxes are no list, as GitHub counts those of a list as open tasks. Older descriptions have them in one.
const boxOf = line => {
    const box = /^(?:[-*+] )?\[([ x])\] (.*)$/i.exec(line);
    return box && { ticked: box[1] !== " ", label: plain(box[2]) };
};
/** The template's headings, each with the labels of its boxes. */
const choices = new Map();
for (const line of trimmedLines(template)) {
    if (headingOf(line)) choices.set(headingOf(line), []);
    else if (boxOf(line)) [...choices.values()].at(-1).push(boxOf(line).label);
}
// Also without the comment signs, so that a hint does not count as an answer when only those were removed.
const templateLines = new Set(trimmedLines(template).flatMap(line => [line, line.replace("<!--", "").replace("-->", "").trim()]));

/** Removes HTML comments. One that is never closed hides everything after it, as it does on GitHub. */
export function withoutComments(text) {
    let result = "";
    let position = 0;
    while (true) {
        const start = text.indexOf("<!--", position);
        if (start < 0) return result + text.slice(position);
        result += text.slice(position, start);
        const end = text.indexOf("-->", start + 4);
        if (end < 0) return result;
        position = end + 3;
    }
}

/**
 * What the author filled in: per section of the template, which of its boxes are ticked, whether there is anything of
 * their own (a ticked box they added counts) and whether that has a link.
 */
export function parseDescription(body) {
    const text = withoutComments(body ?? "");
    const sections = new Map([...choices.keys()].map(heading => [heading, { ticked: new Set(), answered: false, linked: false }]));
    let heading;
    for (const line of trimmedLines(text)) {
        if (choices.has(headingOf(line))) {
            heading = headingOf(line);
            continue;
        }
        const section = sections.get(heading);
        if (!section) continue;
        if (/https:\/\/\w/i.test(line)) section.linked = true;
        const box = boxOf(line);
        const choice = box && choices.get(heading).find(label => box.label.startsWith(label));
        if (choice) {
            if (box.ticked) section.ticked.add(choice);
        } else if (box ? box.ticked : !templateLines.has(line) && /[\p{L}\p{N}]/u.test(line)) {
            section.answered = true;
        }
    }
    const named = start => sections.get([...choices.keys()].find(name => name.startsWith(start)));
    return {
        text,
        what: named("what changes"),
        kind: named("kind"),
        gameplay: named("gameplay only"),
        extractor: named("extractor only"),
        tests: named("tests"),
        seen: named("seen in the game"),
        usedBy: named("used by"),
    };
}

// A picture or an uploaded file. A link to a clip elsewhere counts in "Seen in the game", whatever the site.
const showsPicture = text => /!\[[^\]\n]{0,300}\]\(https:\/\/|<(?:img|video)\s[^>\n]{0,300}src=.https:\/\/|https:\/\/github\.com\/user-attachments\/assets\/\w/i.test(text);

export const needsLiveTest = description => description.kind.ticked.has("gameplay") && description.seen.ticked.has("not yet");

function descriptionProblems({ text, what, kind, gameplay, extractor, tests, seen, usedBy }) {
    const problems = [];
    const has = name => kind.ticked.has(name);
    if (!what.answered) problems.push("**What changes** is empty. A few sentences are enough.");
    if (!kind.ticked.size) problems.push("**Kind**: please tick at least one box.");
    if (has("gameplay") && !gameplay.ticked.size) {
        problems.push("**Gameplay only**: please tick how you know that the official game does this.");
    }
    if (has("extractor") && !extractor.ticked.size) {
        problems.push("**Extractor only**: please run a full extraction on every map and tick the box once it ran without an error.");
    }
    if (has("extractor") && !extractor.answered) {
        problems.push("**Extractor only**: please write which tables or maps changed, or \"none\".");
    }
    if (!tests.answered) problems.push("**Tests** is empty. Please write what you ran and the result.");
    if (has("gameplay") || has("extractor") || has("fix")) {
        if (seen.ticked.size !== 1) {
            problems.push("**Seen in the game**: please tick one box. \"Not yet\" is completely fine.");
        } else if (seen.ticked.has("yes") && !seen.linked && !showsPicture(text)) {
            problems.push("**Seen in the game** says \"yes\", but there is no screenshot or clip. Please add one there, or tick \"not yet\".");
        }
        if (!usedBy.answered) {
            problems.push("**Used by** is empty. Please write what uses this code already, or which pull request will.");
        }
    }
    return problems;
}

const isTest = path => /(?:^|\/)tests\/|\.test\.mjs$/.test(path);
const isGenerated = path => /^docs\/content-map\/(?:README\.md|overview\.svg|categories\/)/.test(path);
// The two places in Structs where names of the game belong: the names code treats specially, and the replicated classes.
const holdsNames = path => /\/GameNames[^/]*\.cs$|^Structs\/src\/[^/]+\/Replication\//.test(path);

/**
 * Whether the lines added to a C# file are game data typed out: many asset paths or names in literals ("/Game/…",
 * "BP_…"), and next to no logic. The numbers come from comparing data-only pull requests with real features.
 */
export function isGameData(file) {
    if (!file.filename.endsWith(".cs") || holdsNames(file.filename)) return false;
    let code = 0;
    let names = 0;
    let logic = 0;
    for (const added of (file.patch ?? "").split("\n")) {
        const line = added.slice(1).trim();
        if (added[0] !== "+" || !line || line.startsWith("//") || /^[[\](){};,]+$|^(?:using|namespace) /.test(line)) continue;
        code++;
        if (/"(?:[^"]{0,200}\/Game\/|[A-Z]{1,4}_[A-Za-z0-9])/.test(line)) names++;
        if (/^(?:if|for|foreach|while|switch|return|throw|else)\b|=>|\bawait\b/.test(line)) logic++;
    }
    return names >= 5 && (names >= code * 0.04 || names >= 25) && logic < code * 0.05;
}

const linesOf = files => files.reduce((sum, file) => sum + file.additions, 0);
const counted = files => files.filter(file => !isTest(file.filename) && !isGenerated(file.filename));

/** The added lines that count for the size of a pull request: everything but tests and generated files. */
export const addedLines = files => linesOf(counted(files));

const isMostlyGameData = files => linesOf(counted(files).filter(isGameData)) > addedLines(files) * 0.75;

function changeProblems(files, hasIssue) {
    const problems = [];
    const added = addedLines(files);
    if (added > MAX_ADDED_LINES && !hasIssue) {
        problems.push(`It adds ${added} lines, not counting tests. Above about ${MAX_ADDED_LINES}, please agree on the approach in an issue first and link it in the description, or split the pull request.`);
    }
    if (isMostlyGameData(files)) {
        problems.push("Most of the added code is game data typed out. ARES reads that from each operator's installation, so please extend ARES-GameDataExtract instead. If this is a mistake, say so in a comment.");
    }
    return problems;
}

/** The numbers of the issues or pull requests of this repository that a text mentions. */
export function mentionedNumbers(text, repository) {
    const short = [`https://github.com/${repository}/issues/`, `${repository}#`]
        .reduce((result, long) => result.replaceAll(long.toLowerCase(), " #"), text.toLowerCase());
    return [...new Set([...short.matchAll(/(?<![\w/&])#(\d{1,9})\b/g)].map(match => Number(match[1])))].slice(0, MAX_ISSUES_LOOKED_UP);
}

export const problemsOf = ({ description, files, hasIssue }) => [...descriptionProblems(description), ...changeProblems(files, hasIssue)];

/**
 * Which labels a pull request should have (true) and which not (false). All others stay as they are: those of
 * maintainers, and those of a kind or area once it has one, so that a correction by hand stays.
 */
export function labelsOf({ pull, files, needsWork }) {
    const current = pull.labels.map(label => label.name);
    if (isMostlyGameData(files) && !current.includes(WAIVED_LABEL)) {
        return new Map([[DATA_LABEL, true], [WORK_LABEL, false], [CONFLICTS_LABEL, false]]);
    }
    const labels = new Map([[DATA_LABEL, false], [WORK_LABEL, needsWork]]);
    if (pull.mergeable != null) labels.set(CONFLICTS_LABEL, !pull.mergeable); // GitHub may not know it yet

    const description = parseDescription(pull.body);
    // Without a kind the template isn't filled in, as in old pull requests, and the label can only be a maintainer's.
    if (description.kind.ticked.size) labels.set(LIVE_TEST_LABEL, needsLiveTest(description));

    const addFirst = (group, found) => {
        if (![...group.values()].some(label => current.includes(label))) for (const label of found) labels.set(label, true);
    };
    const type = /^([a-z]+)(?:\([^()]+\))?!?: +\S/.exec(pull.title)?.[1];
    addFirst(KIND_LABELS, KIND_LABELS.has(type) ? [KIND_LABELS.get(type)] : []);
    const changed = counted(files).length ? counted(files) : files;
    const folders = new Set(changed.map(file => file.filename.split("/")[0]));
    addFirst(AREA_LABELS, [...AREA_LABELS].filter(([folder]) => folders.has(folder)).map(([, label]) => label));
    return labels;
}

/** The pull requests in a list typed by hand. Refuses anything but numbers with commas or spaces between them. */
export function parseNumbers(text) {
    if (!/^\d{1,7}(?:[ ,]+\d{1,7})*$/.test(text.trim())) throw new Error("Only numbers with commas or spaces between them, please.");
    const numbers = [...new Set(text.match(/\d+/g).map(Number))];
    if (numbers.length > MAX_NUMBERS_BY_HAND) throw new Error(`At most ${MAX_NUMBERS_BY_HAND} pull requests at a time.`);
    return numbers;
}

export function openComment(problems, isDraft, repository) {
    return [
        OPEN_MARKER,
        isDraft
            ? "Thanks for the pull request! Something is left to do before a review, so it is a draft for now:"
            : "Thanks for the pull request! Something is left to do before a review. Please turn it into a draft until this is done:",
        "",
        ...problems.map(problem => `- ${problem}`),
        "",
        ...problems.some(problem => problem.includes("is empty")) ? ["Text inside a `<!-- hint -->` is invisible, so please write below it.", ""] : [],
        ...problems.some(problem => problem.includes(" failed: ")) ? [RETRY_HINT, ""] : [],
        "Edit the description or push a change, and this comment is updated. Once nothing is left, mark the pull request as ready for review. "
            + `The rules are in [CONTRIBUTING.md](https://github.com/${repository}/blob/main/CONTRIBUTING.md#pull-requests).`,
    ].join("\n");
}

export const fixedComment = [
    FIXED_MARKER,
    "Everything is done, thank you! If this pull request is still a draft, mark it as ready for review whenever you like. "
        + "All checks then run once more, with the inspections that drafts skip.",
].join("\n");

/** GitHub's API with the workflow's token. */
export function connect({ token, api = "https://api.github.com", graphql = "https://api.github.com/graphql" }) {
    async function request(method, url, body) {
        const response = await fetch(url, {
            method,
            headers: { authorization: `Bearer ${token}`, accept: "application/vnd.github+json", "x-github-api-version": "2022-11-28" },
            body: body && JSON.stringify(body),
        });
        if (!response.ok) {
            throw Object.assign(new Error(`${method} ${new URL(url).pathname} answered ${response.status}`), { status: response.status });
        }
        return response.status === 204 ? undefined : response.json();
    }
    return {
        get: path => request("GET", api + path),
        send: (method, path, body) => request(method, api + path, body),
        async all(path) {
            const items = [];
            for (let page = 1; ; page++) {
                const found = await request("GET", `${api}${path}?per_page=100&page=${page}`);
                items.push(...found);
                if (found.length < 100) return items;
            }
        },
        async query(query, variables) {
            const answer = await request("POST", graphql, { query, variables });
            if (answer.errors?.length) throw new Error(answer.errors[0].message);
            return answer.data;
        },
    };
}

async function isIssue(github, repository, number) {
    try {
        return !(await github.get(`/repos/${repository}/issues/${number}`)).pull_request;
    } catch (error) {
        if (error.status === 404 || error.status === 410) return false;
        throw error;
    }
}

async function mentionsIssue(github, repository, text) {
    for (const number of mentionedNumbers(text, repository)) {
        if (await isIssue(github, repository, number)) return true;
    }
    return false;
}

/** Turns the pull request into a draft; false when GitHub refuses that to the workflow's token. */
async function convertToDraft(github, pull, log) {
    try {
        await github.query("mutation($id: ID!) { convertPullRequestToDraft(input: { pullRequestId: $id }) { clientMutationId } }", { id: pull.node_id });
        return true;
    } catch (error) {
        log(`::warning::Could not turn the pull request into a draft: ${error.message}`);
        return false;
    }
}

/** Adds and removes labels where they differ from the current ones. False when not all of it worked. */
async function changeLabels(github, repository, number, current, wanted, log) {
    const path = `/repos/${repository}/issues/${number}/labels`;
    const missing = [...wanted].filter(([name, on]) => on && !current.includes(name)).map(([name]) => name);
    const surplus = [...wanted].filter(([name, on]) => !on && current.includes(name)).map(([name]) => name);
    try {
        let unknown = [];
        if (missing.length) {
            // GitHub refuses all labels of a request, or creates a grey one, when one of them does not exist.
            const known = (await github.all(`/repos/${repository}/labels`)).map(label => label.name);
            unknown = missing.filter(name => !known.includes(name));
            for (const name of unknown) log(`::warning::This repository has no label "${name}".`);
            const labels = missing.filter(name => known.includes(name));
            if (labels.length) await github.send("POST", path, { labels });
        }
        for (const name of surplus) {
            await github.send("DELETE", `${path}/${encodeURIComponent(name)}`).catch(error => {
                if (error.status !== 404) throw error; // somebody else has just removed it
            });
        }
        return !unknown.length;
    } catch (error) {
        log(`::warning::Could not change the labels of #${number}: ${error.message}`);
        return false;
    }
}

/** The open pull requests to main, without those whose data is typed out: there can be hundreds of them. */
async function openPulls(github, repository) {
    const pulls = [];
    for (let after = null; ;) {
        const { search } = await github.query(`query($search: String!, $after: String) {
            search(query: $search, type: ISSUE, first: 100, after: $after) {
                pageInfo { hasNextPage endCursor }
                nodes { ... on PullRequest { number mergeable labels(first: 100) { nodes { name } } } }
            }
        }`, { search: `repo:${repository} is:pr is:open base:main -label:"${DATA_LABEL}"`, after });
        for (const { number, mergeable, labels } of search.nodes) {
            const current = labels.nodes.map(label => label.name);
            if (!current.includes(DATA_LABEL)) pulls.push({ number, mergeable, current }); // the search can be a bit behind
        }
        if (!search.pageInfo.hasNextPage) return pulls;
        after = search.pageInfo.endCursor;
    }
}

/**
 * Sets the label "conflicts" on all open pull requests. After a push to main GitHub works out anew which ones can be
 * merged, and only once somebody asks, so this asks again until it knows. What stays unknown keeps its label.
 */
export async function labelConflicts(github, repository, { log = console.log, wait = seconds => setTimeout(seconds * 1000) } = {}) {
    const known = new Set();
    let writes = 0;
    for (let round = 1; ; round++) {
        let pulls;
        try {
            pulls = (await openPulls(github, repository)).filter(({ number }) => !known.has(number));
        } catch (error) {
            log(`::warning::Could not list the open pull requests, the next push to main tries again: ${error.message}`);
            return;
        }
        for (const { number, mergeable, current } of pulls) {
            if (mergeable === "UNKNOWN") continue;
            known.add(number);
            const conflicts = mergeable === "CONFLICTING";
            if (current.includes(CONFLICTS_LABEL) === conflicts) continue;
            if (writes === MAX_CONFLICT_WRITES) {
                log(`::warning::Stopped after ${writes} changes, the next push to main goes on.`);
                return;
            }
            if (writes++) await wait(1);
            log(`#${number} ${conflicts ? "has conflicts" : "has no conflicts any more"}`);
            if (!await changeLabels(github, repository, number, current, new Map([[CONFLICTS_LABEL, conflicts]]), log)) return;
        }
        const unknown = pulls.filter(({ mergeable }) => mergeable === "UNKNOWN").length;
        if (!unknown) return;
        if (round === CONFLICT_ROUNDS) {
            log(`GitHub does not know yet whether ${unknown} pull requests have conflicts, they stay as they are.`);
            return;
        }
        await wait(20);
    }
}

/**
 * The open pull request to main that a workflow run belongs to, while the run's commit is still its newest. GitHub does
 * not say it for pull requests from forks, so it is looked up by the run's repository and branch.
 */
export async function findPull(github, repository, runId) {
    const run = await github.get(`/repos/${repository}/actions/runs/${runId}`);
    if (!run.head_repository) return undefined; // the fork was deleted
    const head = encodeURIComponent(`${run.head_repository.owner.login}:${run.head_branch}`);
    const pulls = await github.get(`/repos/${repository}/pulls?state=open&base=main&head=${head}`);
    return pulls.find(pull => pull.head.sha === run.head_sha && pull.head.repo?.id === run.head_repository.id)?.number;
}

/** When a pull request was last marked as ready for review, or undefined if it never was a draft. */
async function lastMarkedReady(github, issue) {
    return (await github.all(`${issue}/events`)).filter(event => event.event === "ready_for_review").map(event => event.created_at).sort().at(-1);
}

/**
 * What the newest run of each workflow says about the pull request's newest commit: the failures as problems, and
 * whether all of them passed. Runs from before it was last marked as ready don't count: that started new ones, and an
 * old failure must not turn it into a draft again.
 */
async function runResults(github, repository, pull, issue) {
    const readyAt = pull.draft ? undefined : await lastMarkedReady(github, issue);
    const since = readyAt > RULES_START ? readyAt : RULES_START;
    const failures = [];
    let passed = true;
    for (const { file, name, jobs } of WORKFLOWS) {
        const { workflow_runs: runs } = await github.get(
            `/repos/${repository}/actions/workflows/${file}/runs?head_sha=${pull.head.sha}&event=pull_request&per_page=100`);
        const newest = runs.filter(run => run.head_branch === pull.head.ref && run.head_repository?.id === pull.head.repo?.id)
            .sort((a, b) => b.run_number - a.run_number)[0];
        const finished = newest?.status === "completed" && newest.run_started_at >= since;
        passed &&= finished && newest.conclusion === "success";
        if (!finished || !FAILURES.has(newest.conclusion)) continue;
        const { jobs: ran } = await github.get(`/repos/${repository}/actions/runs/${newest.id}/jobs?per_page=100`);
        const failed = jobs.filter(job => ran.some(({ name, conclusion }) => name === job && FAILURES.has(conclusion)));
        const link = `[see the run](https://github.com/${repository}/actions/runs/${newest.id})`;
        failures.push(`**${name}** failed: ${[...failed.map(job => `\`${job}\``), link].join(", ")}.`);
    }
    return { failures, passed };
}

async function ruleProblems(github, repository, pull, loadFiles) {
    if (pull.labels.some(label => label.name === WAIVED_LABEL)) return [];
    const description = parseDescription(pull.body);
    const files = await loadFiles();
    return problemsOf({
        description,
        files,
        hasIssue: addedLines(files) > MAX_ADDED_LINES && await mentionsIssue(github, repository, description.text),
    });
}

/**
 * Checks one pull request as it is now, whatever started this: so nothing is lost when a newer run takes the place of a
 * waiting one.
 */
export async function check(github, repository, number, log = console.log) {
    const pull = await github.get(`/repos/${repository}/pulls/${number}`);
    if (pull.state !== "open" || pull.base.ref !== "main") {
        log("This is not an open pull request to main.");
        return;
    }
    let loading;
    const loadFiles = () => loading ??= github.all(`/repos/${repository}/pulls/${number}/files`);
    const needsWork = await checkRules(github, repository, pull, loadFiles, log);
    let files;
    try {
        files = await loadFiles();
    } catch (error) {
        log(`::warning::Could not read the changed files, so the labels stay as they are: ${error.message}`);
        return;
    }
    await changeLabels(github, repository, number, pull.labels.map(label => label.name), labelsOf({ pull, files, needsWork }), log);
}

/** Reports the status and writes the comment. True while the comment lists something to do. */
async function checkRules(github, repository, pull, loadFiles, log) {
    async function report(state, description) {
        log(description);
        await github.send("POST", `/repos/${repository}/statuses/${pull.head.sha}`, {
            state, description, context: STATUS, target_url: `https://github.com/${repository}/blob/main/CONTRIBUTING.md#pull-requests`,
        });
    }
    if (pull.user.login === "dependabot[bot]") {
        await report("success", "Nothing to check on a dependency update.");
        return false;
    }

    const issue = `/repos/${repository}/issues/${pull.number}`;
    const comment = (await github.all(`${issue}/comments`)).find(({ user, body }) => user?.login === COMMENT_AUTHOR
        && (body.startsWith(OPEN_MARKER) || body.startsWith(FIXED_MARKER)));
    const wasOpen = comment?.body.startsWith(OPEN_MARKER) ?? false;
    if (pull.draft && !wasOpen) {
        await report("success", "Drafts are checked once they are ready for review.");
        return false;
    }

    const isOld = pull.created_at < RULES_START;
    const broken = isOld ? [] : await ruleProblems(github, repository, pull, loadFiles);
    const { failures, passed } = await runResults(github, repository, pull, issue);
    const problems = [...broken, ...failures];
    for (const problem of problems) log(problem);
    if (broken.length) await report("failure", "Something is left to do, see the comment in the pull request.");
    else await report("success", isOld ? "Opened before the rules." : "Everything is there.");

    let current = comment;
    async function write(body) {
        if (!current) current = await github.send("POST", `${issue}/comments`, { body });
        else if (current.body !== body) current = await github.send("PATCH", `/repos/${repository}/issues/comments/${current.id}`, { body });
    }
    if (problems.length) {
        // The comment comes first: a draft without one would look like the author's own choice to the next run.
        const refused = openComment(problems, false, repository);
        if (pull.draft || current?.body !== refused) await write(openComment(problems, true, repository));
        if (!pull.draft && !await convertToDraft(github, pull, log)) await write(refused);
        return true;
    }
    if (!wasOpen) return false;
    if (!passed && comment.body.includes(RETRY_HINT)) return true; // about failed checks: it stays until their new runs have passed
    await write(fixedComment);
    return false;
}

if (process.argv[1] && import.meta.url === pathToFileURL(process.argv[1]).href) {
    const { RUN_ID, PR_NUMBERS, PR_NUMBER, CONFLICTS, GITHUB_REPOSITORY, GITHUB_TOKEN, GITHUB_OUTPUT, GITHUB_API_URL, GITHUB_GRAPHQL_URL } = process.env;
    if (!GITHUB_REPOSITORY || !GITHUB_TOKEN) throw new Error("GITHUB_REPOSITORY and GITHUB_TOKEN are needed.");
    const github = connect({ token: GITHUB_TOKEN, api: GITHUB_API_URL, graphql: GITHUB_GRAPHQL_URL });
    // A workflow sets the variables that don't apply to an empty text.
    if (/^\d+$/.test(RUN_ID ?? "")) {
        const number = await findPull(github, GITHUB_REPOSITORY, RUN_ID);
        console.log(number ? `Pull request #${number}` : "No open pull request to main has this run's commit as its newest.");
        appendFileSync(GITHUB_OUTPUT, `numbers=${JSON.stringify(number ? [number] : [])}\n`);
    } else if (PR_NUMBERS) {
        appendFileSync(GITHUB_OUTPUT, `numbers=${JSON.stringify(parseNumbers(PR_NUMBERS))}\n`);
    } else if (/^\d+$/.test(PR_NUMBER ?? "")) {
        await check(github, GITHUB_REPOSITORY, Number(PR_NUMBER));
    } else if (CONFLICTS) {
        await labelConflicts(github, GITHUB_REPOSITORY);
    } else {
        throw new Error("RUN_ID, PR_NUMBERS, PR_NUMBER or CONFLICTS is needed.");
    }
}
