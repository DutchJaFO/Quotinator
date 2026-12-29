# #438: The wait-page document checks only what is guaranteed, and an in-process test proves the server answers before initialisation finishes

**Status:** In progress (T2)
**GitHub issue:** #438
**Tiers required:** T1, T2
**Depends on:** none. T2 was blocked by #469, #472, whose fixes landed on 2026-12-20. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Wait for the release.** Every step is done: T2 ran on 2026-12-21 against `954de28e`, with one excepted failure
owned by #548 (step 10), and the changelog entry is written (step 11). The *Waiting for release* checklist is
worked through, and its dependency rule is met: #469 (`1bf72529`) and #472 (`e91ec973`) have both reached
*Waiting for release*. The developer decided on 2026-12-22 that #438 and #469 move there together, since T2 was
their only hold on each other.

The issue's Definition of done is ticked except its closing comment:
- **Boxes 1 to 3** describe defects #327 fixed before this issue's work, which this issue re-verified. The
  developer ruled on 2026-12-22 that they may be ticked on that basis, and each says so on the issue.
- **Box 4, no regression,** rests on the shared full run on the merged code (step 8).

The issue closes after the release ships, with the verification table as its closing comment. Every decision
below was answered on 2026-12-19, decision B revised on 2026-12-20 after review, and no question is open. The
plan is built against `5bd5bb58` (2026-12-19).

---

## What this changes

The issue body names two documents that no longer matched the product. Its comment of 2026-11-21, from #503,
adds the larger part: `startup-and-degradation/03` passes or fails by whether its requests land in the seconds
before seeding finishes, and ADR 029 counts a step whose result varies between runs of the same build as
failing. The developer's ruling in that comment is that callers wait for `/api/v1/health` to answer `200`
before anything else, that no other endpoint is guaranteed to answer during startup, and that no delay is
added to the application to widen the window. The document is rewritten to check only what is guaranteed.

The document is in the smoke set, so it is in every issue's T2 scope, and this issue blocks the T2 of every
issue `overview.md` lists against it.

---

## Cross-check against the authoritative sources

Done 2026-12-19, per `process.md` → Planning, step 3.

### ADRs

- **ADR 029** decides what this issue fixes: a step that varies is failing, and the remedy is to make it
  deterministic, never to accept a reading. It also decides that the document is not weakened to what a build
  produces: the window bodies leave the document only because they are proven elsewhere, deterministically
  (decision B), not because they vary.
- **ADR 010**: the replacement for `startup-window.csx` is a `dotnet-script` file under `scripts/testing/`.
- No ADR governs startup ordering. #280 and #419 are recorded in `StartupWaitMiddleware`'s and `Program.cs`'s
  own comments.

### The issue's two original defects are already fixed

Both were fixed by #327 while it converted the suite to single commands, after this issue was filed:

| Defect | Fixed in | How the document reads now |
|---|---|---|
| Doc 03 step 1 requested `/version` with `--expect 200` | `033382cb` (2026-10-21), *correct 03, whose step 1 contradicted its own expectation* | `startup-window.csx` requires `503` from all five requests, and step 2 asserts `/version`'s *starting up* problem title |
| Doc 03 never sent a browser's `Accept`, so `autoRefresh=True` could never hold | `1e25c03b` (2026-10-21), *give http.csx an --accept header* | the `page` request sends `Accept: text/html`, and step 2 asserts the HTML, the refresh and no external assets |
| Doc 19's `$expectedInLog` and its sample predated `Season` | `8af8eb9c` (2026-11-01), then #503's rewrite (`81423d97`, `7d54ef24`) | the document reads no log; its preview, reseed and Reset reads each assert `Season`/`seasons` |

They are re-verified here rather than taken on that record (decision A).

### What the in-process tests already prove, and what they do not

`StartupWaitMiddlewareTests` (11 tests) prove the middleware alone: a gated request during startup answers
`503` and never reaches its handler, `/health` is exempt, `/version` is gated, the body follows `Accept`, the
refusal carries `Retry-After`. They hand the middleware a `StartupPhaseState` directly, so they say nothing
about the order the application starts in.

`StartupReadinessTests` prove that `QuotinatorWebApplicationFactory` hands back a client only once startup is
complete (#313). That guarantee is why no in-process test sees the running application during
initialisation: `CreateHost` waits on `StartupPhaseState.IsComplete` (`QuotinatorWebApplicationFactory.cs:114`).

So the one thing only `startup-and-degradation/03` proves today is #280's: the application listens before
initialisation runs (`Program.cs:964`, `await app.StartAsync()`, then initialisation, then `MarkComplete()` at
`:1046`). Its canary shows it: a build from before #280 refuses connections until seeded and then answers
`200`. A rewritten document that tolerates refusals before the first answer would pass that build. Decision B
keeps #280 proven.

### Elsewhere in the repository

- `docs/automated-testing/README.md`: the smoke table (line 58), the degraded-state rule citing doc 03 for
  `/version`'s startup gate (line 505), and the tool table row for `startup-window.csx` (line 1262). Lines 1310
  and 1451 map the previous suite's sections and stay as written.
- `scripts/testing/startup-window.csx` is used by doc 03 alone (`grep -rn startup-window docs scripts`).
- No Knowledgebase entry names this issue.

---

## Decisions

### A. The two original defects

**Answered 2026-12-19: re-verify them in this plan.** Each gets a verification row checked against the
documents as they stand when this issue is done, not only #327's record of having fixed them.

### B. Keeping #280 proven

**Answered 2026-12-19, revised 2026-12-20: a new in-process test, probing from inside initialisation.** The
test stubs `IDatabaseInitializer` and `IQuoteService` (`FakeQuoteService`), so nothing depends on a database or
on timing. The stub, `StartupWindowProbe`, implements `IDatabaseInitializer` by delegating every member to
`NoOpDatabaseInitializer.Instance`, except `InitialiseAsync`. That method runs while the startup window is
open, by definition: it takes the `TestServer` from `IServer`, sends `GET /api/v1/health` and
`GET /api/v1/quotes/random` (`Accept: application/json`), and records both answers. The factory then returns as
it does today, once startup is complete. The test checks the recorded answers (`503` with `starting`, and
`503`), then reads both endpoints again and expects `200`. The rewritten document names this test, with
`StartupWaitMiddlewareTests`, under *Explicitly not covered here*.

`QuotinatorWebApplicationFactory` is not changed. An opt-in to return before startup completes was considered
and rejected: every layer of #313's guard counts any construction of the factory as guarded, so a flag would
reopen the route that sealing the class closed, and nothing would notice.

### C. What the document asserts about `/health` from container start

**Answered 2026-12-19: refusals only before the first answer.** A script polls `/health` from container start.
A refused connection is allowed only until its first answer. After that every answer is `503` with
`{"status":"starting"}` or `200` with `healthy`, never a refusal and never another status, and never a `503`
after a `200`. It must reach `200` within a limit. The script replaces `startup-window.csx`.

---

## Scope changes

Against the issue as filed:

- **The two original defects were fixed before this issue's work**, by #327 (`033382cb`, `1e25c03b`, `8af8eb9c`),
  and by #503's rewrite of doc 19. This issue re-verified them (decision A, rows 1 and 2) rather than fixing them.
- **Doc 03 no longer reads the startup window**, by the comment of 2026-11-21 (#503's added scope), which is on the
  issue. The issue's expected behaviour, step 1 expecting `503` from `/version` and sending a browser `Accept`, is
  proven in-process by `StartupWaitMiddlewareTests` instead.
- **Beyond that comment:** a new in-process test, `StartupWindowTests`, keeps #280 proven (decision B), and
  `startup-health-watch.csx` replaces `startup-window.csx` (decision C). The comment names only
  `StartupWaitMiddlewareTests`.
- **Doc 19's observed sample is not refreshed:** after #503's rewrite the document reads no log, so there is no
  sample left to refresh. It asserts `Season`/`seasons` on its preview, reseed and Reset reads instead.
- **Doc 19 was never red.** The issue's own table marks it ⚠️, passing against a stale list.

## Process gap check

Done 2026-12-22, at *Waiting for release*:

- **A T2 document run from a worktree.** Every document's paths name the main checkout, and each run here
  replaced them with the worktree's path, by the developer's decision. `docs/automated-testing/README.md` does not
  say a run may do this. Raised with the developer by #469, not changed here.
- **T2 recorded from another issue's run.** Step 10 cites #469's run of identical code, by the developer's
  decision. No process document says one issue's T2 may rest on another's run. Raised with the developer, not
  changed here.
- **Not a gap: a later run replaced doc 03's three-run record.** `17ea02ef` rewrote doc 03's *Observed effect*
  to one run, as `docs/automated-testing/README.md` requires ("replaced by this run's reading rather than added
  to"). The three runs that show the step repeats stay in step 7 of this plan.

---

## Steps

### 1. Confirm decisions A to C

**Status:** ✅ Done: all three answered on 2026-12-19.

### 2. Add the touched C# files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done, 2026-12-20

`.editorconfig`: `tests/Quotinator.Api.Tests/Startup/StartupWindowTests.cs` (new), in both lists. The factory
is not touched (decision B). The `.csx` script is not compiled by the build.

### 3. Re-verify the two original defects

**Status:** ✅ Done, 2026-12-22: what could be read held on 2026-12-20, doc 03's half of row 1 included after
step 6, and doc 19 passed in step 10's run.

Decision A. Read both documents as they stand and run verification rows 1 and 2. Doc 03's half of row 1 is
read again after step 6, against the rewritten document.

**Read 2026-12-20:** `StartupWaitMiddlewareTests.VersionIsGatedDuringStartup` and
`.BodyIsTheWaitPage_WhenHtmlIsAccepted` pass (2/2). In `import-and-staged-actions/19-per-file-import-report.md`,
`entityTypes.Season` matches (line 57) and `seasons=` matches (lines 67, 77); `expectedInLog` matches nothing.
The patterns were searched with the Grep tool rather than `Select-String`, the same match over the same file.

**Read 2026-12-22,** after `feature/notification-system` was merged in (`d5ac533f`): the same three patterns
match the same lines, and `expectedInLog` still matches nothing. Doc 19 passed in step 10's run.

### 4. Write the in-process test, red first

**Status:** ✅ Done, 2026-12-20

`tests/Quotinator.Api.Tests/Startup/StartupWindowTests.cs`, through the unchanged factory, with
`StartupWindowProbe` and `FakeQuoteService` registered (decision B). The probe records each answer, or the
exception that stopped it:

- `Health_WhileInitialisationRuns_Answers503Starting`: the recorded `/health` answer
- `GatedRead_WhileInitialisationRuns_Answers503`: the recorded `GET /api/v1/quotes/random`,
  `Accept: application/json`
- `HealthAndGatedRead_OnceInitialisationCompletes_Answer200`: reads both again through the factory's client.
  The positive control: without it, the first two pass against an application that never finishes starting.

**Red first:** with `Program.cs`'s initialisation temporarily moved ahead of `await app.StartAsync()`, the
build #280 replaced, the probe finds the `TestServer` not yet started and records that, so the first two fail
naming it rather than hanging; restored, all three pass. The temporary change is never committed.

The factory is built with `preparedDatabase: true`, its documented use for a host that replaces the
initialiser: without the schema, the rest of startup logs missing-table warnings unrelated to the window.

**Red, 2026-12-20:** with `await app.StartAsync()` moved to just after `initialisationSequence.CompleteAsync()`,
before `MarkComplete()`: `Health_WhileInitialisationRuns_Answers503Starting` and
`GatedRead_WhileInitialisationRuns_Answers503` fail, each with *The request sent while initialisation ran was
not answered: InvalidOperationException: The server has not been started or no web application was
configured*; `HealthAndGatedRead_OnceInitialisationCompletes_Answer200` passes. 2 failed, 1 passed, no hang.

**Green, 2026-12-20:** `Program.cs` restored (`git checkout`); `StartupWindowTests`, `StartupReadinessTests`,
`WebApplicationFactoryUsageGuardTests` and `UnguardedFactoryRuntimeGuardTests` pass, 77/77. The test project
builds with 0 warnings, 0 errors.

### 5. Replace `startup-window.csx` with a `/health` watcher

**Status:** ✅ Done, 2026-12-20

`scripts/testing/startup-health-watch.csx`, decision C:

- `--port <port>` (required), `--out <file>` (required), `--limit <seconds>` (default 120).
- Polls `GET /api/v1/health` from the moment it starts. A refused connection before the first answer is
  waited through. After the first answer, each answer must be `503` with `status=starting` or `200` with
  `status=healthy`; a refusal, any other status or body, or a `503` after a `200` fails at once, naming it.
  It stops at the first `200`, and fails if the limit passes first.
- Writes a JSON record to `--out`: the number of refusals before the first answer, the first answer's status,
  the number of `503`s, and the final status. Prints the same.
- Exits `0` on a pass and `1` otherwise. With no arguments it prints its usage and exits `1`, which the
  document uses to compile it before the container starts, as it does today.

`startup-window.csx` is deleted. The README's tool table row names the new script and what it does. In
`Quotinator.slnx`, the `startup-window.csx` entry is replaced by `startup-health-watch.csx`, under the same
folder.

**Written 2026-12-20.** A refusal is counted as any attempt that draws no answer: a refused connection, a reset,
or a timeout of the 5-second request limit, since Docker's published port can accept and then drop a connection
before the application binds. The record names it `noAnswerBeforeFirst`, and adds `failure`, `null` on a pass.
Since the watch stops at the first `200`, no `503` can follow one. Run with no arguments: usage, exit `1`. The
no-listener control (row 8): exit `1`, *http://localhost:18499/api/v1/health did not answer within the 5s
limit.*, two attempts, as Windows takes about two seconds to report a refused localhost connection. That run
wrote its record to the main checkout's `.claude\temp`, as the command reads; re-run the same day with
`C:\repos\Quotinator` replaced by this worktree's path (the developer's decision for every run from a worktree),
it gave the same reading. Doc 03 names
the old script until step 6 rewrites it; no test reads a document's script links.

### 6. Rewrite `startup-and-degradation/03`

**Status:** ✅ Done, 2026-12-20

- **Title:** from container start, `/health` answers without refusing once it has answered, and reaches ready;
  every endpoint then answers.
- **Header:** `**Deterministic:** yes`; `Traces to` keeps #280 and #419 and adds #438.
- **Preconditions:** its own container on a new volume, as now, so startup seeds.
- **Determinism:** nothing depends on how fast the machine seeds. A fast start gives the watcher fewer `503`s
  or none; every reading passes the same rules. *What varies* goes.
- **Explicitly not covered here:** what the application answers during the window, each with the test that
  proves it: `StartupWaitMiddlewareTests` (the refusal, `Retry-After`, the body per `Accept`, `/version` gated,
  `/health` exempt) and `StartupWindowTests` (the application answers while initialisation runs). Plus what the
  database holds once seeded, as now.
- **Step 1:** compile the watcher (usage, exit `1`), clear the output, `test-env.csx create --no-wait`, run the
  watcher. Expected: exit `0`, the record's final status `200`.
- **Step 2:** every endpoint the document read before, now after ready: `/health` `200` `healthy`; `/version`
  `200`, `status=ready`, a `database` block; `/` with `Accept: text/html` `200` and `text/html`;
  `GET /quotes/random` `200`; `POST /admin/database/reset?allowNoBackup=true` `200`.
- **Observed effect:** measured afresh by step 7; the window table goes.
- **Canary:** no pre-fix build applies: a build from before #280 passes this document, and that difference is
  now `StartupWindowTests`'s, whose red run is step 4. The positive controls the run produces: the watcher
  against a port nothing listens on exits `1` at the limit, so a pass is not the absence of an answer; and
  step 2's reads, which fail on an application that is not ready.
- **Cleanup:** as now.

README line 505's reference becomes `StartupWaitMiddlewareTests.VersionIsGatedDuringStartup`, which is where
`/version`'s startup gate is now proven. The smoke table's title follows the document's.

**Written 2026-12-20.** Step 1 also reads the record's `finalStatus=200` with TestProbe. Until step 7 measures
it, the Observed effect carries no `**Measured**` marker, so the document is listed under *Observed effects
awaiting measurement* (36 → 37 of 88), as `TheAwaitingMeasurementList_MatchesTheUnmeasuredDocuments` requires;
step 7 removes the row. The Canary keeps the 2026-11-01 pre-fix readings, labelled as taken against the
previous steps, since they are the evidence for what the in-process tests now prove. Cleanup also deletes the
no-listener control's record. Read with the Grep tool: `api/v1/version` matches only step 2 (line 74);
`**Deterministic:** yes` matches and `What varies` nothing; `StartupWaitMiddlewareTests` and
`StartupWindowTests` both match under *Explicitly not covered here*; `startup-window` matches nothing in the
suite, `scripts/testing` or the solution. `RepositoryStructureTests` and the suite tests pass, 148/148.

### 7. Run the rewritten document

**Status:** ✅ Done, 2026-12-20

Against `quotinator:local` built from this branch, each command as written, one at a time: three runs from step
1, each passing every step and its cleanup with the same result, which shows the step no longer varies. Then
the canary's no-listener control. Recorded here, per run: the watcher's record. Every path under
`C:\repos\Quotinator` is run with this worktree's path in its place, nothing else in the command changed, and
the record says so.

**Run 2026-12-20**, under the Docker lock, against `quotinator:local` built from this worktree at `aa464c93`.
Every command was run one at a time as the document writes it, with `C:\repos\Quotinator` replaced by
`C:\repos\Quotinator\.claude\worktrees\issue-438-0e911f` and nothing else changed. All three runs passed every
step and their cleanup:

| Run | No answer before the first | First status | `503` *starting* | Final status |
|---|---|---|---|---|
| 1 | 0 | `503` | 195 | `200` |
| 2 | 0 | `503` | 150 | `200` |
| 3 | 0 | `503` | 150 | `200` |

No refusal came after a first answer in any run. Step 2 read the same in all three: `/health` `healthy`,
`/version` `status=ready` with a `database` block (795 quotes, schema 9), the page `text/html; charset=utf-8`,
the quote read and the reset `200`. The no-listener control, then: exit `1`, *did not answer within the 5s
limit*. The document's Observed effect records the readings with `**Measured 2026-12-20**`, and its row leaves
*Observed effects awaiting measurement* (37 → 36 of 88).

### 8. Full build and test run

**Status:** ✅ Done, 2026-12-20

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors; then the Linux run, `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

**Windows, 2026-12-20, at `aa464c93`:** the build reports 0 warnings, 0 errors; the test run passes every test
in all 12 projects, 5,362 in total (`Quotinator.Api.Tests` 1,531), none failed, 0 warnings, 0 errors. The only
C# file the issue touches, `StartupWindowTests.cs`, is in both scoped lists and builds clean, so the boyscout
pass has nothing to change.

**Linux, 2026-12-20:** under the Docker lock, `quotinator:tests` built from this worktree at `aa464c93`
(`docker build -f docker/Dockerfile.tests -t quotinator:tests .`, run from the worktree, so the build context is
the worktree's), then `docker run --rm quotinator:tests`: the same 5,362 tests pass in the same 12 projects,
none failed, 0 warnings, 0 errors.

**Shared run on the merged code, reported 2026-12-22:** run by the session coordinating #503, on
`feature/notification-system` at `b82d62e2`, which contains this branch up to `307a9e56` (merged in `a92bfd58`).
Windows: the build reports 0 warnings, 0 errors, and all 5,387 tests pass in 13 projects. Linux, as a non-root
user: the same 5,387 tests pass. Both 0 warnings, 0 errors. By the developer's decision, this one run serves
every issue merged there.

### 9. T1

**Status:** ✅ Done

The developer starts the application in Visual Studio and confirms it starts without error.

**2026-12-20:** the developer started the application in Visual Studio on `feature/notification-system` at
`e935bb27`, which contains this branch up to `d5fca97e` along with #462, #469 and #472, on .NET 11. It ran twice,
once on an existing database (Data migrated v3 to v30, App v5 to v9) and once with no database (fresh baseline,
795 quotes seeded). Both runs reached *Quotinator ready*.

### 10. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done (2026-12-21), with one excepted failure owned by #548

The smoke set, which includes the rewritten document and `import-and-staged-actions/19`, against a build of the
branch once #469 and #472 have landed. Their smoke steps fail until then, and each of them is T2-blocked by
this issue in turn: the three wait for each other's fixes to land, not for each other's T2. Every step passes
(ADR 029), or this issue stays `In progress`.

**Run 2026-12-21, one shared run for #438, #462, #469 and #472**, by the developer's decision. Their branches
carry identical code since `e935bb27`. This branch, at `d5ac533f`, differs from it only in this plan
(`git diff --stat e935bb27 HEAD`). #469 ran it, against `quotinator:local` built from `954de28e`, each command
as written, one per message, with `C:\repos\Quotinator` replaced by #469's worktree. The record is #469's plan,
step 10, committed as `17ea02ef`. The smoke set's results there:

| Document | Result |
|---|---|
| `api-surface/01`, `02` | Pass |
| `database-lifecycle/03` | Pass |
| `import-and-staged-actions/01`, `14`, `19`, `32` | Pass |
| `notifications-and-changelog/01`, `07` | Pass |
| `startup-and-degradation/01` | Steps 1 and 2 pass. Step 3 fails, **excepted, owned by #548**: 4 `thrown: SocketException` lines where 2 are expected. Steps 4 onward unverified |
| `startup-and-degradation/03`, `05`, `06`, `08`–`15` | Pass; `06` on a full rerun, after a Docker engine restart cut off the first attempt with no failing step |

This issue's two documents: `startup-and-degradation/03` passed every step and its cleanup, the watcher reading
0 / `503` / 141 / `200`. `import-and-staged-actions/19` passed every step. `17ea02ef` also rewrites doc 03's
*Observed effect* to that one run; the three runs that show the step no longer varies are step 7's record above.

### 11. Changelog

**Status:** ✅ Done, 2026-12-22

Internal: `unreleased.changed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep, with #438 in
`unreleased.issues`; no highlight. Written at *Waiting for release*, after step 10.

One entry in each file, at the end of `unreleased.changed`, and #438 added to `unreleased.issues` in all three.
`CHANGELOG.md` regenerated with `scripts/changelog.csx --format keepachangelog --max-releases 3`; the add-on
changelogs are left for the release. `dotnet test --configuration Release --filter
"FullyQualifiedName~Changelog" -m:1`: 108 tests pass in 5 projects, none failed.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | Defect 1 stays fixed: no read of the startup window expects `200` from `/version`, and the browser case sends a browser's `Accept` | Unit test + Live | `StartupWaitMiddlewareTests.VersionIsGatedDuringStartup` and `.BodyIsTheWaitPage_WhenHtmlIsAccepted` pass; after step 6, `Select-String -Path docs/automated-testing/startup-and-degradation/03-*.md -Pattern 'api/v1/version'` matches only step 2, which follows the watcher's `200` |
| 2 | ✅ | Defect 2 stays fixed: `import-and-staged-actions/19` checks `Season` and carries no expected-type list | Live | `Select-String -Path docs/automated-testing/import-and-staged-actions/19-*.md -Pattern 'entityTypes.Season','seasons='` matches both; `-Pattern 'expectedInLog'` returns nothing; the document passes in step 10's smoke run |
| 3 | ✅ | The application answers while initialisation runs: `/health` `starting` and a gated read `503`, both `200` once it completes | Unit test | `StartupWindowTests` (3) pass; the first two red with initialisation moved ahead of `StartAsync` (step 4) |
| 4 | ✅ | The factory is unchanged and still waits for startup | Unit test + Live | `git diff 5bd5bb58 -- tests/Quotinator.Api.Tests/QuotinatorWebApplicationFactory.cs` is empty; `StartupReadinessTests` and `WebApplicationFactoryUsageGuardTests` pass |
| 5 | ✅ | Doc 03 declares itself deterministic and names no variable | Live | `Select-String -Path docs/automated-testing/startup-and-degradation/03-*.md -Pattern '^\*\*Deterministic:\*\* yes'` matches; `-Pattern 'What varies'` returns nothing |
| 6 | ✅ | Doc 03 names where the window is proven | Live | `Select-String -Path docs/automated-testing/startup-and-degradation/03-*.md -Pattern 'StartupWaitMiddlewareTests','StartupWindowTests'` matches both, under `## Explicitly not covered here` |
| 7 | ✅ | Doc 03 passes three runs of the same build with the same result | Live | Step 7's record: three runs, every step and the cleanup passing, each watcher record ending `200` with no refusal after the first answer |
| 8 | ✅ | The watcher fails when nothing answers | Live | `dotnet script scripts/testing/startup-health-watch.csx -- --port 18499 --out C:\repos\Quotinator\.claude\temp\qt-startup-03-nolistener.json --limit 5`, with nothing on that port, exits `1` naming the limit |
| 9 | ✅ | `startup-window.csx` is gone and nothing names it, the solution included | Live | `Select-String -Path docs/automated-testing/*.md, docs/automated-testing/*/*.md, scripts/testing/*.csx, Quotinator.slnx -Pattern 'startup-window'` returns nothing |
| 10 | ✅ | The suite's index, smoke set and tool table hold | Unit test | `RepositoryStructureTests` and `AutomatedTestingSuiteTests` pass |
| 11 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors: step 8's record, last at `b82d62e2` |
| 12 | ✅ | T1: the application starts | Live | Step 9, the developer's confirmation |
| 13 | ❌ | T2 passes: the smoke set, every step green | Live | Step 10's record; `startup-and-degradation/01` step 3 failed as an excepted failure owned by #548. Set back 2026-12-29 (#473); see *Next action* |
