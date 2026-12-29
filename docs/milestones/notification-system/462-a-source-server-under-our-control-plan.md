# #462: A source server under this project's control, so the source refresh is tested without GitHub

**Status:** In progress (T2)
**GitHub issue:** #462
**Tiers required:** T1, T2
**Depends on:** none. T2 was blocked by #438, #469, #472, until it passed on 2026-12-21. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Wait for the release, then `checklist.md` → *Released*.** Every step but the closing one is done: T1 passed
on 2026-12-20, T2 on 2026-12-21 with one failure excepted under #548, and the changelog was written on
2026-12-22. Every Verification row is ✅, and *Waiting for release* is complete (2026-12-22). At the close, step
6 deletes the Knowledgebase entry.

**Why the dependency check is met.** `checklist.md` → *Waiting for release* asks that every blocking issue in
the dependency map has reached *Waiting for release*. This issue depends on nothing; #438, #469 and #472 only
blocked its T2. By the developer's decision of 2026-12-22, a T2 block holds an issue back only until that T2
has passed, which it did for #462 on 2026-12-21, and for #438 and #469 alike, which move to *Waiting for
release* together on the same reasoning. #472 has also reached *Waiting for release* itself (`e91ec973`, merged
in `f48be4ff`).
The one decision below was answered on 2026-12-19, revised on 2026-12-20, and no question is open.
The plan is built against `5bd5bb58` (2026-12-19). Reviewed again before execution on 2026-12-20, against the
issue, the code (unchanged since `5bd5bb58`) and the documents it cites; two findings were answered and folded in:
step 8's failure checks (*What tells the fallback apart*), and how a document starts and waits for the server
(step 4, *Readiness*).

---

## What this changes

The issue body covers the motivation. `startup-and-degradation/07` downloads from `raw.githubusercontent.com`
because the bundled manifest names it, so its step 2 passes or fails by whether GitHub answers, and ADR 029
counts it as failing whatever a run reads. A source server in a Docker image this project owns lets the test
decide when the upstream is up, down or misbehaving, and ask it what it received. #329 (retry) and #331
(conditional requests) will extend the same server; their behaviour is not built here.

`startup-and-degradation/07` is not in the smoke set, so this issue blocks the T2 of #424, which wrote it, and
of #503, which changed it.

---

## Cross-check against the authoritative sources

Done 2026-12-19, per `process.md` → Planning, step 3.

### ADRs and rules

- **ADR 010**: the server is a C# project under `tools/`. `tools/` holds developer utilities never referenced by
  a `src/` project and never built into the application's image (`CLAUDE.md` → *Project structure*); the
  application's `docker/Dockerfile` copies each `src/` project explicitly, so a new `tools/` project is not in
  it.
- **ADR 019**: any package the server or its tests need is declared once in `Directory.Packages.props`. The
  server is a minimal ASP.NET Core application on the shared framework, and its tests use
  `Microsoft.AspNetCore.Mvc.Testing`, already declared; no new package is expected.
- **ADR 006**: the new test project carries `[assembly: DoNotParallelize]`.
- **`docs/testing-policy.md`**: a test's result depends only on the project and the state the test sets up,
  never on the network or an upstream service, which is this issue's reason. The paired-project rule gives the
  tool a `tests/` counterpart, as `DbInspector` and `TestProbe` have.
- **`CLAUDE.md` → *Project structure***: every project carries a `CVE/` folder (`.gitkeep`), listed in
  `Quotinator.slnx`.
- **The T2 README**: *A test that needs a defective input must own that input*, which the server's control
  endpoint is; *a negative assertion needs a positive control in the same run*, which the server's request
  record gives step 1 (decision of the issue, item 4).

### Item 6: what the issue asked to confirm first

Read from the code on 2026-12-19:

- **`Quotinator__IncludeDefaultSources=false` removes the bundled entries from the refresh: holds.**
  `SeedBatchesBuilder.Build` builds no bundled batch when it is `false` (`SeedBatchesBuilder.cs:26`), and the
  refresh, startup's and `POST /admin/sources/refresh`'s alike (`QuotinatorDatabaseInitializer.RefreshSourcesAsync`),
  reads only the batches built at startup.
- **A manifest entry can name a file that exists only as a download: does not hold.**
  `ManifestSeedPlanner.PlanSeed` drops every listed entry whose local file does not exist
  (`ManifestSeedPlanner.cs:62`), before `SourceCacheUpdater` sees its `downloadUrl`. Reported as the issue asks:
  decision A. The fixture does not need it, since it carries a local copy as every test here does.

### What the refresh does with each upstream state

`SourceCacheUpdater.ResolveOneAsync`: with the network not allowed, `uptodate`; with it allowed and a download
that succeeds and validates, `updated`; a non-success status (`:230`) or content that fails validation, `failed`,
falling back to a valid cached copy when one exists. A refused connection is the `HttpRequestException` path,
also `failed`. So all four states the issue lists are distinguishable in the refresh's own response, and the
cached copy is what a `failed` refresh keeps serving.

`SourceCacheUpdaterTests` prove these paths in-process, against a fake `HttpMessageHandler`, with two gaps
(read 2026-12-20): no test answers a non-success status, so `:230` is never exercised, and every failure test
starts with a cached copy, so the fallback to the local file (`:186`) is never exercised. Step 11 closes both.

### Elsewhere in the repository

- `docs/knowledgebase/a-source-refresh-test-fails-when-github-does-not-answer.md`, about the test suite, not
  the application, and never in a release.
- `scripts/testing/test-env.csx` has no network option.
- The T2 README's tool table (line 1262 on) gains the server.

---

## Decisions

### A. A manifest entry for a file that exists only as a download

**Answered 2026-12-19: a separate issue.** Filed as #543, with its Knowledgebase entry: an entry with a
`downloadUrl` and no local file is planned, downloaded when the refresh is on, and left out with a warning when
it has no copy at all.

**Revised 2026-12-20 (developer): this issue does not depend on #543.** This project's tests always carry a
local copy of what they download, so that no automated test depends on an external connection; the download is
what is mocked. The fixture follows that rule (step 7). With a local copy that holds a different quote from the
served file, every state of item 7 is still told apart: the served file's quote can only arrive by download.
#543 moved to v1.9.0 the same day, since it does not affect notifications.

---

## Scope changes

Against the issue as filed, each recorded on the issue in a comment:

- **Item 6's second confirmation did not hold.** A manifest entry cannot name a file that exists only as a
  download. Reported as the issue asks, and filed as #543 (decision A). The fixture carries a local copy instead,
  which this project's tests always do, so this issue does not depend on #543.
- **A sixth server test, `Mode_ReportsTheCurrentMode`.** A document waits on `GET /control/mode` before setting a
  mode (step 4, *Readiness*), so the endpoint has its own test, red first with the issue's five.
- **Two `SourceCacheUpdaterTests` beyond the issue's list** (step 11): a download answered with an error status,
  and a failed download with no cached copy. Each covers behaviour that held before this issue, so each is proven
  by mutation rather than red first.
- **The Knowledgebase entry** this issue's condition had is deleted when the issue closes (step 6), not at the
  fix.
- **Out of scope, filed:** the application's image runs as root, #545 (step 2).

## Process gap check

Done 2026-12-22, at *Waiting for release*:

- **The Knowledgebase entry was deleted at the fix (step 6), while the issue is open.** `docs/knowledgebase.md`
  → *Retention* deletes an entry only when its issue closes. By the developer's decision, the entry, its README
  row and its `Quotinator.slnx` line were restored on `feature/notification-system` in `23949979`, and
  `checklist.md` → *Released* now carries the deletion as a close-time step (`e310e1c5`).
- **A T2 document run from a worktree.** Every document's paths name the main checkout, and each run here
  replaced them with this worktree's path, by the developer's decision. `docs/automated-testing/README.md` does
  not say a run may do this; #469 raised it with the developer, so it is not raised again here.
- **A T2 run that broke the run rule.** This branch's first run sent several commands in one message, added to
  a command, and ran diagnostics the document does not; the developer ruled it invalid, and it was rerun as
  written (step 14). The rule is documented, so no document changes.

---

## Steps

### 1. Confirm decision A

**Status:** ✅ Done: answered on 2026-12-19; #543 filed; revised on 2026-12-20, so this issue does not depend on it.

### 2. Create the two projects

**Status:** ✅ Done 2026-12-20: both projects build with 0 warnings, 0 errors; the server's image builds and its
`Config.User` reads `app`; no `src/` project names it.

- `tools/Quotinator.Tools.SourceServer/`: a minimal ASP.NET Core application, its `Dockerfile` (SDK build stage,
  `aspnet` runtime, `USER app`), `README.md`, `CVE/.gitkeep`. Non-root as `docker/Dockerfile.tests` is; the
  application's own image has no `USER` line and so runs as root (found 2026-12-20, reviewing this plan before
  execution), which this issue does not change: filed as #545 (v1.9.0).
- `tests/Quotinator.Tools.SourceServer.Tests/`: MSTest, `[assembly: DoNotParallelize]`, `CVE/.gitkeep`.
- Both in `Quotinator.slnx` (projects, and their `CVE` folders as solution folders), and in `.editorconfig`'s
  IDE0008/IDE0090 scoped lists.

### 3. Write the server's tests, red first

**Status:** ✅ Done 2026-12-20. Signatures first: `SourceServerMode` and the control types (`ModeRequest`,
`ModeResponse`, `ReceivedRequestDto`, `ReceivedRequestsResponse`) with no endpoint mapped. All six red on the
assertion, not the build: `dotnet test tests/Quotinator.Tools.SourceServer.Tests --configuration Release` read
`Failed: 6, Passed: 0`, each on an expected `200` met by the empty server's `404`.

`SourceServerTests`, through `WebApplicationFactory` against the server, the issue's five:

- `ServedPath_Normally_ReturnsTheFixture`
- `ServedPath_ErrorStatusSet_AnswersThatStatus`
- `ServedPath_UnusableBodySet_AnswersItWith200`
- `Requests_ReportsEachRequestToTheServedPath`
- `Requests_ControlEndpointCalls_AreNotCounted`
- `Mode_ReportsTheCurrentMode`

Each red against an empty server project before step 4. The sixth is this plan's own, not the issue's: it is
what a document waits on (step 4, *Readiness*).

### 4. Build the server

**Status:** ✅ Done 2026-12-20. All six `SourceServerTests` green (`Passed: 6`), and the solution builds with 0
warnings, 0 errors. The first green run failed one test on the test itself, not the server:
`ServedPath_UnusableBodySet_AnswersItWith200` asserted `ThrowsExactly<JsonException>`, and `JsonDocument.Parse`
throws its subclass `JsonReaderException`; corrected to `Throws<JsonException>`, which is what the test means.
Checked live against the image: started with `docker run` and the fixture directory mounted read-only, the
readiness wait read `{"mode":"normal"}`, a served file answered `200` and was recorded, and after `docker stop`
and `docker start` the wait read `normal` again and the record was empty. The README carries *Using it from a T2
document*.

- **The served path:** `GET /sources/{file}` answers the file of that name from a fixture directory given at
  start (`--fixtures <dir>`, mounted into the container). An unknown name answers `404`.
- **Up or down by container state** (item 2): nothing in the server simulates *down*; the test stops the
  container.
- **`POST /control/mode`** (item 3), a JSON body: `{"mode":"normal"}`, `{"mode":"status","status":503}` or
  `{"mode":"unusable"}`, the last answering `200` with a body that is not quote JSON. It applies to every served
  path until changed.
- **`GET /control/requests`** (item 4): every request to a served path since start, each with its method, path,
  headers and time, in order; control calls are not recorded. Headers are kept so #331 can assert a conditional
  request without changing the record's shape.
- **`GET /control/mode`**: the current mode, `{"mode":"normal"}` and so on, not recorded as a request.
- The modes are an enum, and the request record a type, so #329 and #331 add to them rather than reshape them.
- **State is in memory.** The mode and the request record start empty, at `normal`, on every start, so
  `docker stop` then `docker start` resets both. A document sets a mode only after the server is ready.
- **Readiness** (found 2026-12-20, reviewing this plan before execution): `test-env.csx` is the application's
  recipe (its `Quotinator__*` settings, `/data` and key-ring mounts, and its wait on `/api/v1/health`), so it
  cannot start the server. A document starts it with a plain `docker run` on its network, publishing its port,
  with the fixture directory mounted read-only and passed as `--fixtures`, and waits for it, after the first run
  and after every `docker start`, with
  `TestProbe wait-field --url http://localhost:<port>/control/mode --field mode --in normal`.
- **The server's `README.md` documents these concepts for reuse**, under *Using it from a T2 document*: how a
  document starts it and waits for it, that state resets on restart so a mode is set after the wait, that *down*
  is the container stopped, and how the request record serves as the positive control for a "nothing was
  requested" assertion. The same pattern serves any later dependency a T2 document needs to control.

### 5. Put the application and the server on one network

**Status:** ✅ Done 2026-12-20. Checked against `quotinator:local`: `docker network create qt-net-check`, then
`test-env.csx -- create --name qt-net-check-app --image quotinator:local --network qt-net-check` echoed
`docker run -d --name qt-net-check-app --network qt-net-check ...`, and `docker inspect` named `qt-net-check` as
its network; container and network removed. Row 4 is still verified by step 10's runs.

`test-env.csx` gains `--network <name>` on `create` and `reenter`, passed to `docker run` as is, so the
application reaches the server by container name. Creating and removing the network stays the document's,
through `docker network create` and `docker network rm`, as a bind directory is the document's today. The usage
comment documents it.

### 6. Delete the Knowledgebase entry, as a closing step

**Status:** ⏸ A closing step, done when #462 closes. By the developer's decision of 2026-12-22, deleting an
issue's Knowledgebase entry is a close-time step in `checklist.md` → *Released*, not a Verification row. The
entry, its README row and its `Quotinator.slnx` line were removed on 2026-12-20 (`1e2e3219`), while the issue was
open, which `docs/knowledgebase.md` → *Retention* does not allow; by the developer's decision they were restored
on `feature/notification-system` in `23949979`. The T2 document's Knowledgebase link went in step 8 and stays
gone.

At the close: delete `docs/knowledgebase/a-source-refresh-test-fails-when-github-does-not-answer.md`, its row in
`docs/knowledgebase/README.md` and its line in `Quotinator.slnx`, then confirm that
`git grep -n a-source-refresh-test-fails-when-github-does-not-answer -- . ":!docs/milestones"` returns nothing
(the milestone docs name the file, so they are excluded) and that `RepositoryStructureTests` pass. Deleted rather
than retired: it describes the test suite, and no release carried it (`docs/knowledgebase.md` → *Retention*).

### 7. The fixture

**Status:** ✅ Done 2026-12-20, with quote A `46200000-0000-4000-8000-00000000000a` and quote B
`46200000-0000-4000-8000-00000000000b`. Two more fixtures than listed below, the bodies step 8 sends to
`POST /control/mode` (`source-server-mode-status-503.json`, `source-server-mode-unusable.json`): `http.csx`
sends a JSON body only from a file (`--json-file`), and a fixture keeps the body out of PowerShell's quoting.

In `docs/automated-testing/startup-and-degradation/fixtures/`:

- `source-server/remote-quotes.json`: a valid quote file with one quote, B, of a fixed id that no bundled file
  carries, served by the server.
- `source-server-local-quotes.json`: the local copy, copied to `{dataDir}/imports/remote-quotes.json` (the
  manifest resolves an entry's file next to itself, `ManifestSeedPlanner.cs:54`). A valid quote file with one
  quote, A, of a different fixed id that neither the served file nor any bundled file carries.
- `source-server-manifest.json`: copied to `{dataDir}/imports/manifest.json`, one entry, `remote-quotes.json`,
  with `downloadUrl` `http://qt-source-07:8080/sources/remote-quotes.json`.

Used with `Quotinator__IncludeDefaultSources=false`, so no request leaves the project.

### 8. Rewrite `startup-and-degradation/07`

**Status:** ✅ Written 2026-12-20; proven by step 10's runs. The server publishes `20407` (the category-4
scheme, as `database-lifecycle/02`'s third container takes `20302`); the network is `qt-net-07`; the served file
is copied to `.claude/temp/qt-source-07` and that directory mounted, so the run reads the fixture from the
checkout it runs in. The exception check is its own step 5. Step 10's first run stopped there (2026-12-20): step
4's unusable body is rejected by `SourceQuoteFileReader.TryParse`, which parses it and catches the
`JsonReaderException`, and the exception logger records that throw, so the zero-check found one. The behaviour
is correct, and the check now excludes `JsonReaderException` too, with its positive control reading exactly one
before the malformed upload and at least two after (answered by the developer). The document is not yet measured, so its
*Observed effect* states the effect and its row is under the index's *Observed effects awaiting measurement*
until step 10 records the reading.

`**Deterministic:** yes`, `Traces to` #424 and #462. Preconditions: the server image built
(`docker build -f tools/Quotinator.Tools.SourceServer/Dockerfile -t quotinator-source-server:local .`), a network,
the server `qt-source-07` on it, started and waited for as step 4's *Readiness* says, publishing its port to the
host for the control endpoints, and two application
containers on it, each on a bind directory holding the fixture manifest and local copy and run with
`Quotinator__IncludeDefaultSources=false`. Steps, item 7's four states:

1. **Setting absent** (`--unset Quotinator__AutoUpdateSources`, confirmed absent as now): after startup, and after
   a forced refresh reading `uptodate`, `GET /control/requests` lists none. Nothing at `imports/download`. Quote A
   answers `200` and quote B `404`: the local copy was loaded and nothing was downloaded.
2. **Setting on, server up** (`--env Quotinator__AutoUpdateSources=true`): startup downloads the file; the server
   lists the request; a forced refresh reads `updated`; `GET /api/v1/quotes/{B's id}` answers `200`, which only
   the download can have supplied. This is step 1's positive control: the same request record that read none can
   read one, and the same quote that answered `404` answers `200`.
3. **Server down** (`docker stop qt-source-07`): a forced refresh reads `failed` with a `lastRefreshedAtUtc`;
   `imports/download/remote-quotes.json` still holds quote B's id; `/health` `200`; quote B still answers `200`.
4. **Server answering an error status, then an unusable body** (`docker start` and the readiness wait, then each
   mode through `POST /control/mode`): each forced refresh reads `failed` with a `lastRefreshedAtUtc`, the server lists the
   request, the cached file still holds quote B's id, and quote B still answers `200`.

**What tells the fallback apart in steps 3 and 4** (found 2026-12-20, reviewing this plan before execution): a
refresh never touches the database (`AdminEndpoints.cs:562`), so quote B answering `200` shows only that the
application still serves what it loaded, and holds whichever file a failed refresh fell back to. A `failed` result
carries a `lastRefreshedAtUtc` only when it fell back to a valid cached copy, and none when it fell back to the
local file (`SourceCacheUpdater.cs:184-186`); that field, with the cached file still holding quote B, is what shows
the cached copy is kept. Quote B's `200` stays as a check of its own.

Plus the exception check the document makes today, with its malformed-upload control, and a cleanup that removes
both containers, the server, the network and the directories. Its *Canary*: the commit before #424, on which the
refresh is on by default, so step 1 finds a request at the server. The Knowledgebase link and the network
paragraph in *Determinism* go.

### 9. Index and tool table

**Status:** ✅ Done 2026-12-20: the tool table names `SourceServer` and links its README; the document's title,
and so its index row, is unchanged. All 70 `RepositoryStructureTests` pass.

`docs/automated-testing/README.md`'s tool table gains the server, linking its README's *Using it from a T2
document*; the document's index row follows its title.
`RepositoryStructureTests` hold the index and solution.

### 10. Run the document

**Status:** ✅ Done 2026-12-20, under the Docker lock the parent session hands out, with both images rebuilt from
this branch first (`quotinator:local` at `b738bcdb`; the source server's layers were all cached, its code unchanged
since `46533489`). The first attempt stopped at the document's step 5, recorded under step 8, and was re-run
from the start after `45f82495`.

Three runs, every step and cleanup passing, with the same readings in each:

| Document step | Reading, each run |
|---|---|
| 1 | `AutoUpdateSources` absent from the environment; 0 requests after startup and after the refresh; `uptodate`; no `imports/download`; quote A `200`, quote B `404` |
| 2 | 1 request, `GET /sources/remote-quotes.json`, at startup; the cached file holds quote B; `updated`; 2 requests; quote B `200` |
| 3 | `failed`, with the `lastRefreshedAtUtc` of step 2's refresh; the cached file holds quote B; health `200`; quote B `200` |
| 4 | `503` set: `failed`, same `lastRefreshedAtUtc`, 1 request since the restart; unusable body set: the same, 2 requests; the cached file holds quote B; health `200`; quote B `200` |
| 5 | 0 unexplained exceptions; 1 `JsonReaderException` before the upload, `422`, 2 after |
| Cleanup | 0 `[Runtime - Exception]` on `qt-startup-07` |

The document's *Observed effect* and *Canary* now carry these readings, and its row is gone from the index's
awaiting list (back to 36 of 88).

The canary, `29b55805` built as `quotinator:canary-424` from a temporary `git worktree`, step 1 with
`--image quotinator:canary-424`: the environment showed `AutoUpdateSources` absent, and the server recorded
`GET /sources/remote-quotes.json` at startup, so `--length-equals requests=0` failed with 1. The image and the
worktree were removed in the cleanup.

Paths: every command ran as the document writes it, without substituting this worktree's path for
`C:\repos\Quotinator`. That applies to the three runs, the canary and the first attempt. Their scratch
directories therefore sat under the main checkout's `.claude/temp`: `qt-startup-07`, `qt-startup-07b`,
`qt-source-07` and `qt-startup-07-out`. Everything else came from this worktree: both images were built with
`.` as the context, the fixtures were copied from this worktree's
`docs/automated-testing/startup-and-degradation/fixtures`, and every script and tool ran from here. No other
main-checkout file was read or written, and the cleanup removed those directories. The canary's image came
from its own worktree, `.claude/temp/canary-424` inside this one. Later runs substitute this worktree's path
and record that they did, per the developer's decision of 2026-12-20.

Against `quotinator:local` and `quotinator-source-server:local` built from this branch, each command as written:
three runs, each passing every step and its cleanup with the same readings, which shows it no longer varies. Then
the canary against the commit before #424 (`29b55805`), under a distinct tag, step 1 only, which must find a
request at the server. Recorded here.

### 11. Cover the refresh's two untested failures

**Status:** ✅ Done 2026-12-20. Both tests pass against the code as it stands (25 of 25 in
`SourceCacheUpdaterTests`); each mutation was applied, read, and reverted, leaving `src/` unchanged:

- Status check replaced by `if (false)`: `ResolveAsync_ErrorStatus_FallsBackToCachedCopyAndLogsWarning` red on
  `Assert.AreEqual(SourceRefreshOutcome.Failed, …)`; the other 24 green.
- No-cache fallback returning `targetPath`: `ResolveAsync_DownloadFailsWithNoCachedCopy_FallsBackToLocalFile` red
  on the effective file path, and so is the existing `ResolveAsync_UnregisteredConverterName_FailsClosedAndLogsWarning`,
  against the text below: that test reaches the same fallback line through a converter failure rather than a
  download failure. The other 23 green. The new test is the one that covers the download failure and the null
  `LastRefreshedAtUtc`.

The test file's `var` declarations were converted with `dotnet format style` (three passes) when it joined the
scoped lists; the project builds with 0 warnings.

Two tests in `tests/Quotinator.Data.Tests/Import/SourceCacheUpdaterTests.cs`, against the existing fake
`HttpMessageHandler`, with a new helper `RespondWithStatus(HttpStatusCode status, string body)`:

- `ResolveAsync_ErrorStatus_FallsBackToCachedCopyAndLogsWarning`: a stale, valid cached copy; the fake answers
  `503` with a non-empty body. The result reads `Failed`, the effective file is the cached copy, its content is
  unchanged, and a `Warning` names the status `503`.
- `ResolveAsync_DownloadFailsWithNoCachedCopy_FallsBackToLocalFile`: no cached copy; the request throws. The
  result reads `Failed` with `LastRefreshedAtUtc` null, and the effective file is the entry's own `FilePath`.

Both cover behaviour that holds before this issue, so neither can be red against the code before it. Per
`docs/testing-policy.md` → *Red first means signatures first*, each is proven by mutation, recorded here:

- Remove the `IsSuccessStatusCode` check (`SourceCacheUpdater.cs:230`): the error body is cached and the first
  test reads `Updated`, red.
- Make the no-cache fallback (`:186`) return the target path instead of `file.FilePath`: the second test is red.

Each mutation is reverted, and the rest of `SourceCacheUpdaterTests` stays green under it. The test file joins
`.editorconfig`'s IDE0008/IDE0090 scoped lists when it is first touched.

### 12. Full build and test run

**Status:** ✅ Done 2026-12-20, at `b738bcdb`. `dotnet build --configuration Release`: 0 warnings, 0 errors.
`dotnet test --configuration Release --verbosity normal -m:1`: 0 warnings, 0 errors, all 13 projects passed,
5,367 tests, 0 failed (`Quotinator.Tools.SourceServer.Tests` 6 of 6). The Linux run, `quotinator:tests` built from
this branch: `docker run --rm` exited 0, 0 warnings, 0 errors; its per-project counts were not captured by the
filter used, so its result is read from the exit code. `RepositoryStructureTests` 70 of 70 after step 10's
document edits. The boyscout pass covered only the C# files this issue touched, all in the scoped
`.editorconfig` lists.

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors; then the Linux run, `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

### 13. T1

**Status:** ✅ Done 2026-12-20, by the developer, in Visual Studio, on `feature/notification-system` at
`e935bb27` (this branch and #438, #469 and #472 merged; .NET 11). Two starts, both reaching "Quotinator ready":
one on an existing database, migrated Data v3→v30 and App v5→v9, and one with no database, the fresh baseline,
seeded with 795 quotes. Reported to this session by the parent session.

The developer starts the application in Visual Studio and confirms it starts without error.

### 14. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done (2026-12-21), with one excepted failure owned by #548

Two runs make up this record: this branch's own, below, and the shared run that finished the scope.

**The shared run.** By the developer's decision, one run on `954de28e` covered #438, #462, #469 and #472,
whose branches carry identical code since `e935bb27`; this branch adds only plan commits. #469 ran it, and its
plan's step 10 holds the full record (`17ea02ef`). Every smoke document passed except
`startup-and-degradation/01`, which failed at step 3 with the same reading as below, excepted under #548.

**`startup-and-degradation/07`, this issue's own document,** is cited from #469's rerun, not the shared run, whose
run of it was not one command per message. The rerun ran exactly as written, one command per message, against
`quotinator:local` and `quotinator-source-server:local`, both built from `17ea02ef` (only documentation
changed since `954de28e`). It passed every step and its cleanup; #469 records it in `e4b0075f`.

**The failure, excepted.** `startup-and-degradation/01` step 3 reads 4 `thrown: SocketException` lines where
2 are expected. By the developer's decision of 2026-12-21, #548, which owns that doubled log line, joins
#503's decision I for the duration of this milestone. Decision I keeps the stop rule, so the document was not
rerun, and its steps 4 onward are unverified in both runs.

**This branch's own run**, on `95c77c52`, both images (`quotinator:local`, `quotinator-source-server:local`) rebuilt from it. Every
command ran as written, one at a time, with one agreed substitution: `C:\repos\Quotinator` became this
worktree's path, `C:\repos\Quotinator\.claude\worktrees\issue-462-32395e`.

| Document | Result |
|---|---|
| `api-surface/01` | ✅ |
| `api-surface/02` | ✅ |
| `import-and-staged-actions/01` | ✅ |
| `import-and-staged-actions/14` | ✅ |
| `import-and-staged-actions/19` | ✅ |
| `import-and-staged-actions/32` | ✅ |
| `database-lifecycle/03` | ✅ both variants |
| `startup-and-degradation/03` | ✅ |
| `startup-and-degradation/01` | ❌ step 3 |
| the other 12 smoke documents and `startup-and-degradation/07` | not run here; the shared run covered them |

**The failure here.** `log --since-mark before-stop.mark --pattern "thrown: SocketException" --exactly 2`
read `occurrences: 4`. An earlier run the same night, ruled invalid for running commands other than as
written, read the same, and its log showed each stop logging its two exceptions (one per listening port)
twice each as *thrown*. The document's last reading, 2026-12-06, was 2. The run stopped there, before #548
was excepted. The cleanup ran as written: the read since `degraded.mark` and the browser `--close` each exited `1`,
because step 3 never wrote that mark and step 4 never opened a session; the container and directories were
removed.

**Finding, not edited.** `import-and-staged-actions/01`'s *Observed effect* still reads "Apply a batch that
does not exist | 200"; its step 8 expects `404` and read `404`. That table is #469's subject, and the shared
run updated every document's *Observed effect*.

The smoke set plus `startup-and-degradation/07`, against a build of the branch once #438, #469 and #472 have
landed, whose smoke steps fail until then. Every step passes (ADR 029), or this issue stays
`In progress`.

### 15. Changelog

**Status:** ✅ Done 2026-12-22. One `unreleased.changed` entry in `changelog.en.json`, `nl.json` and `de.json`,
with #462 added to `unreleased.issues`, and no highlight; `CHANGELOG.md` regenerated. Written on top of
`feature/notification-system` at `6371952e`, merged into this branch first by the developer's decision, so the
`issues` line #469 had already changed does not conflict.

Internal: `unreleased.changed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep, with #462 in
`unreleased.issues`; no highlight. Written at *Waiting for release*, after step 14.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | The server serves the fixture normally, an error status when set, and an unusable body with `200` when set, and reports its current mode | Unit test | `SourceServerTests.ServedPath_Normally_ReturnsTheFixture`, `.ServedPath_ErrorStatusSet_AnswersThatStatus`, `.ServedPath_UnusableBodySet_AnswersItWith200`, `.Mode_ReportsTheCurrentMode`, each red before step 4 |
| 2 | ✅ | The server reports each request to a served path, and not its control calls | Unit test | `SourceServerTests.Requests_ReportsEachRequestToTheServedPath`, `.Requests_ControlEndpointCalls_AreNotCounted`, each red before step 4 |
| 3 | ✅ | The server is a `tools/` project, never referenced from `src/`, with its paired test project | Unit test + Live | `RepositoryStructureTests` pass; `Select-String -Path src/*/*.csproj -Pattern 'SourceServer'` returns nothing |
| 4 | ✅ | `test-env.csx` attaches a container to a named network | Live | Step 5's check: `docker inspect` on a container `test-env.csx` created with `--network qt-net-check` names that network; step 10's runs: the application on `qt-net-07` reaches `qt-source-07` by container name, one request recorded at the server |
| 5 | ✅ | With the setting absent nothing reaches the server and the local copy is loaded | Live | Step 10's record: `GET /control/requests` empty after startup and after a forced refresh reading `uptodate`; quote A `200`, quote B `404` |
| 6 | ✅ | With the setting on and the server up, the file is downloaded and its quote served | Live | Step 10's record: one request at the server, `updated`, quote B `200` |
| 7 | ✅ | With the server down, an error status or an unusable body, the refresh fails and keeps the cached copy, the application stays healthy and the downloaded quote is still served | Live | Step 10's record: three `failed` refreshes, each with a non-empty `lastRefreshedAtUtc`; `imports/download/remote-quotes.json` holds quote B's id; `/health` `200`, quote B `200` after each |
| 8 | ✅ | The document is deterministic: no request leaves the project, and three runs read the same | Live | `Select-String -Path docs/automated-testing/startup-and-degradation/07-*.md -Pattern '^\*\*Deterministic:\*\* yes'` matches and `-Pattern 'githubusercontent'` returns nothing; step 10's three runs agree |
| 9 | ✅ | The document can fail: on the build before #424 step 1 finds a request at the server | Live | Step 10's canary record |
| 10 | ✅ | A download answered with an error status fails, keeps the cached copy and logs the status; a failed download with no cached copy falls back to the local file | Unit test | `SourceCacheUpdaterTests.ResolveAsync_ErrorStatus_FallsBackToCachedCopyAndLogsWarning`, `.ResolveAsync_DownloadFailsWithNoCachedCopy_FallsBackToLocalFile`, each red under step 11's mutation, recorded there |
| 11 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors |
| 12 | ✅ | T1: the application starts | Live | Step 13, the developer's confirmation |
| 13 | ❌ | T2 passes: the smoke set and `startup-and-degradation/07`, every step green | Live | Step 14's record; `startup-and-degradation/01` step 3 failed as an excepted failure owned by #548. Set back 2026-12-29 (#473); see *Next action* |
