# Contributing to ARES-Server

Contributions from people and AI coding agents are welcome. This file is the entry point for both;
every rule below applies to both. Read the [README](README.md) first.

## Client integrity rules

ARES works with the unmodified game. Contributions that break these rules are not accepted:

- Never patch, inject into or hook the game client, its launcher, game content, DLLs or process
  memory. Do not call native functions in the client or change its live objects. Do not substitute
  modified Wine/Proton DLLs.
- Nothing players run may read or write the game's process memory, attach a debugger, inject code
  or hook the client.
- Never bypass certificate pinning, signature verification, authentication or anti-cheat.
- Connect the game through its existing configuration options. Never substitute a client listen
  host or a map preview for a real server, and never advertise a game server that is not ready.
- Do not claim that something is safe from bans without evidence.
- Do not add game files, extracted assets, memory dumps, packet captures or other raw game data.
  Decoded game formats and protocol belong in ARES-Server's Structs component as typed C#; the game's data
  tables are read from each operator's installation by ARES-GameDataExtract and never committed.

## Architecture boundaries

| Component | May depend on | Rules |
| --- | --- | --- |
| Structs | nothing; no third-party packages, no ASP.NET or `Microsoft.Extensions` | Decoded game formats and protocol only (structures, schemas, codecs, wire formats), nothing ARES-specific: other community projects use it too. Everything is a C# type (structs, records, classes, enums), never JSON, text or binary blobs, and no data tables read from the game installation (those are game data, see [docs/game-data.md](docs/game-data.md)). Members whose meaning is not understood yet are named `Unknown…`. Only the supported game build. |
| Common | Structs | Logic that Host and Raid both use (identity tokens, the allocation contract, shared game rules and helpers). Code only one of them needs belongs in that component. |
| Host | Structs, Common | Never references Raid; talks to it only through the allocation contract in Common. Secrets come from files, never from the command line, and are never logged. |
| Raid | Structs, Common | Never references Host. Each raid owns its state and configuration; no mutable static state. |
| SamplePlugins | Structs, Common, Host, Raid | Example [plugins](docs/plugins.md). Nothing references them but tests, and no release or default holds them. Each folder must also build on its own against an installed ARES. |
| WalkTraining | Structs, Common, Raid | Teaches ARCs to walk and measures how they do. Nothing references it, and no release holds it. It never holds the body, a walk or a model of the game: those come from each person's own extracted game data. |

ARES behaves like the official game. Rules it doesn't have, such as raids without PvP, belong in a [plugin](docs/plugins.md); ARES only
offers the hook. A hook that is released keeps its name, parameters and meaning.

Game names that code treats specially live in Structs (`GameNames`, resolved against the loaded game data
at startup); ids and values come from the game data or Structs. The other components reference them instead
of repeating them as literals. The build rejects references outside the "May depend on" column, and
each component's `ArchitectureTests` check the compiled assemblies' references.

## Workflow

1. Pick an [issue](https://github.com/NobodyByName/ARES-Server/issues), or open one if there is none for it yet.
   Comment on it to have it assigned to you; one that is assigned to somebody else is taken. If you stop working
   on it, say so there. For larger changes, agree on the approach in the issue first, and write `Closes #` and its
   number in your pull request.
2. Fork the repository and work on a branch with focused commits.
3. Run the checks below; all of them must pass.
4. Open a pull request and fill in its description, see [Pull requests](#pull-requests). For tests with the
   game, give the game build, the platform and the flow you followed.

Tests with the game start from a fresh launch at the normal main menu and use normal Dam
matchmaking. Direct-start URLs, scripted travel, map previews and client listen hosts do not count.

## Pull requests

- One pull request is one feature, or one fix, with everything it needs to work: extraction, Host, Raid and tests
  together, not one pull request each. Several commits in it are welcome, best one per step. Two changes that work
  without each other are two pull requests.
- At most 5 open at a time per person, drafts included.
- No game data typed out as code. ARES-GameDataExtract reads it from each operator's installation, see the
  [client integrity rules](#client-integrity-rules).

"Ready for review" means that you think it is finished: the description is filled in, the checks below pass, and you
have read the whole change once yourself. Keep it a draft until then.

A check looks at the description and at the changed files once a pull request is ready for review. If something is
missing, or CI or the check of the commit messages fails, it turns the pull request into a draft and says why in a
comment. Edit the description or push a change, and the comment is updated; when nothing is left, mark the pull request
as ready again, which runs all checks once more. The check can be wrong, most of all about game data. Say so in a
comment, and a maintainer takes a look.

Labels are set by themselves: the kind from the type in the title (as in [commit messages](#commit-messages)), the area
from the changed files, and what is still open, such as `needs work` or `conflicts`.

## Commit messages

Commits follow [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/), with the
[type's emoji](https://gist.github.com/parmentf/359667bf23e08a1bd8241fbf47ecdef0) before the description:

```text
feat(raid): ✨ Add the down, kill and revive operator commands
```

| Type | Emoji | For |
| --- | --- | --- |
| `feat` | ✨ | A new feature |
| `fix` | 🐛 | A bug fix |
| `docs` | 📚 | Documentation only |
| `style` | 💎 | Formatting, no change in behavior |
| `refactor` | 🔨 | Restructured code, neither a feature nor a fix |
| `perf` | 🚀 | Better performance |
| `test` | 🚨 | Tests only |
| `build` | 📦 | Build system or dependencies |
| `ci` | 👷 | CI workflows |
| `chore` | 🔧 | Anything else |

The scope is optional: the component or area, such as `host` or `raid`. Mark a breaking change with `!`
before the colon, a `BREAKING CHANGE:` footer, or both.

Turn on the hook that checks each message as you commit, once per clone (CI checks them too):

```sh
git config core.hooksPath .githooks
```

## Checks

```sh
dotnet build
dotnet test
dotnet format --verify-no-changes
dotnet tool restore
dotnet jb inspectcode ARES-Server.slnx --severity=HINT --no-build --format=Text --output=artifacts/inspections.txt
```

The inspections are ReSharper's, the ones Rider shows, and must report nothing, hints included
(`artifacts/inspections.txt` lists no issue). CI runs the same checks on every pull request; drafts are only
built and tested, without the inspections.

Tests that need the real game data run when `ARES_GAMEDATA_DIR` names a folder written by
ARES-GameDataExtract (see [docs/game-data.md](docs/game-data.md)); without it they are skipped, and the logic tests run on
small made-up data.

The Host tests need a MongoDB replica set (see the [README](README.md)) on `127.0.0.1:27017`; set
`ARES_TEST_MONGODB_URI`, or `ARES_TEST_MONGODB_URI_FILE` to a file holding the URI, to use another one. Each
test creates its own database, so MongoDB needs the open-file limit it recommends (64000): with a limit of
1024, the default in some Docker installations, it stops partway through the run. With Docker, add
`--ulimit nofile=64000:64000`.

Code style is defined in `.editorconfig` (dotnet/runtime conventions; explicit types instead of
`var`) and enforced at build time; warnings are errors. Fix the code instead of suppressing
warnings. `dotnet format` applies most style fixes.

## Releases

A maintainer makes a release by hand: **Actions**, **Release**, **Run workflow**, on `main`. A push never publishes anything.
Without **Publish a pre-release**, the run only builds the packages, with the version `dev`, and keeps them for a week at
the end of its page, to try them. With it, the packages become a pre-release, whose notes are the `## Unreleased` section
of [CHANGELOG.md](CHANGELOG.md) (`tools/release-notes.sh` prints them). Write there what changes for operators. After a
release, rename that section to the released version and start a new empty `## Unreleased`.

`tools/package.sh dev linux-x64 artifacts` builds the Linux package and `tools/package.sh dev win-x64 artifacts` the Windows
one, on either system. `tools/try-package.sh <archive> dev` unpacks one on the system it is for and checks that its programs
run. In the workflow, each package is built twice, from two checkouts that must give identical packages.

## Reporting issues

Include:

- the ARES components and their versions (or commit): `--version` prints them for ARES-Host and
  ARES-Raid, and ARES-Launcher shows its version and the game's Steam build id below the server list;
- your platform (on Linux, also the Proton version);
- how the servers run: same PC, local network or internet;
- the steps from game launch, what happened and what you expected;
- the ARES-Host log, as a [copy without personal data](Host/README.md#sharing-a-log).

Never post operator tokens, identity keys or other secret files, nor a log as it is: it holds the
names and addresses of everybody who played. Report security problems privately through the repository's security
advisories ("Report a vulnerability"), not in a public issue.

## License

By contributing, you agree that your contributions are licensed under the GNU General Public
License, version 3 or (at your option) any later version (`GPL-3.0-or-later`), like the rest of
this repository.
