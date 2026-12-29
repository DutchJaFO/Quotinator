# #472: Every successful Reset leaves a reseed recommendation, whichever route ran it

**Status:** In progress (T2)
**GitHub issue:** #472
**Tiers required:** T1, T2
**Depends on:** none. T2 was blocked by #438 and #469, whose fixes this branch now carries. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Waiting for release; nothing to do until #472 ships in a tagged release.** Then `checklist.md` → *Before
closing an issue* → *Released*, which includes step 5, deleting the Knowledgebase entry. Every other step is done: T2
passed on 2026-12-22, with one excepted failure owned by #548 in the shared smoke-set run (step 9), and the
changelog entry is written (step 10). The issue's Definition of done has its four boxes ticked (2026-12-22), the
closing-comment box left for *Released*. The *Waiting for release* checklist is complete (2026-12-22): no
dependency, the scope unchanged, the boyscout pass done in step 7, and the one process gap found (Knowledgebase
entries deleted before their issue closed) resolved by restoring this issue's entry and reporting the others. The one decision below was answered on 2026-12-19, the plan was reviewed against the
issue, the code and ADRs 025 to 027 on 2026-12-20, and no question is open. The plan is built against `5bd5bb58`
(2026-12-19).

---

## What this changes

The issue body covers it. A Reset through `POST /api/v1/admin/database/reset` leaves one active
`reseedrecommended` notification; the same Reset run from a notification's **Reset the database** action, or
from the degraded page's, leaves none, so the operator is left with an empty database and nothing saying why.

`notifications-and-changelog/01` step 9, a smoke step, asserts the recommendation after the notification's
**Confirm** and fails until this lands, so this issue blocks the T2 of every issue `overview.md` lists against
it.

---

## Cross-check against the authoritative sources

Done 2026-12-19, per `process.md` → Planning, step 3.

### ADRs

- **ADR 027**: a Reset recreates the database, `System_Notification` included, so the recommendation is written
  after `ResetAsync` returns, never before. The endpoint's own comment says so (`AdminEndpoints.cs`, before the
  `NotificationSeeding` call).
- **ADR 026**: the recommendation's title and body are static, *the database holds no quotes*, translated through
  `NotificationTranslations`. Nothing about its content changes; only which routes write it.
- **ADR 025**: a backup belongs to the composer. Unaffected: the Reset's backup is taken inside `ResetAsync` on
  both routes, and the endpoint's `BackupSkipped` audit entry stays the endpoint's, since only it can pass
  `allowNoBackup`.
- **`CLAUDE.md` → *Endpoint side-effect policy***: a reseed is recommended, never performed. Unchanged.
- **`CLAUDE.md` → *Before adding a helper … relocate rather than duplicate***: the two routes hold copies of the
  same post-Reset steps, and the missing recommendation is those copies having drifted. That is decision A.

### The code, as it stands

Line numbers below are as at `5bd5bb58`.

After a successful Reset, the endpoint (`AdminEndpoints.cs`, `/database/reset`, from line 356) does four things,
in this order:

1. marks the database healthy (`dbHealth.MarkHealthy()`);
2. dismisses the `DatabaseReset` notifications (`DismissByTriggerAsync(DatabaseReset, Reset)`);
3. writes the reseed recommendation (`NotificationSeeding.SeedWhileUnresolvedAsync` at line 375, with a
   `ReseedRecommendedMetadataDto` (`AfterReset`, `NotApplicable`) and the `ReseedAfterReset` texts);
4. records the current app version (`appVersionTracker.RecordCurrentAsync`), non-fatally.

Then it runs `conditionChecks.RunReportingFailuresAsync()`.

`NotificationActionExecutor`'s `DatabaseReset` case (`NotificationActionExecutor.cs`, line 160) marks the
database healthy, dismisses the `DatabaseReset` notifications and records the current app version, but writes no
reseed recommendation. Its `ExecuteAsync` records the result and runs the condition checks itself, after every
case.

`DatabaseRepairActions.razor.cs:161`, the degraded page's control, runs its Reset through
`ActionExecutor.ExecuteAsync(NotificationDismissTrigger.DatabaseReset)`, so it shares the executor's gap and its
fix.

Refusals already write nothing on the endpoint (`AdminEndpointsTests.Reset_WhenRefused_WritesNoReseedRecommendation`);
the executor returns before its success steps on a refusal or an intact-schema failure.

### Tests the issue names

`NotificationActionExecutorTests.ExecuteAsync_DatabaseReset_CallsResetAndMarksHealthyAndDismissesMatchingNotifications`
covers the action without checking for a recommendation, and `AdminEndpointsTests.Reset_Success_WritesReseedRecommendation`
covers only the endpoint. `StartupResilienceTests` drives the repair control in
`Startup_DatabaseFileCorrupt_RepairActionRecoversToHealthy` and `…RepairActionNotificationsSayWhichLayerShowedIt`,
the same way the new test does, but neither checks for a recommendation.

### Knowledgebase

`a-reset-from-a-notification-leaves-no-reseed-recommendation.md` describes this bug, linked from
`notifications-and-changelog/01` step 9. It was never in a release.

---

## Decisions

### A. Where the recommendation is written

**Answered 2026-12-19: one shared completion step.** What follows a successful Reset is extracted into one
service in `Quotinator.Api` that both the endpoint and the executor call, so the two routes cannot drift again.
It runs, in the endpoint's order: mark the database healthy, dismiss the `DatabaseReset` notifications, write
the reseed recommendation, and record the current app version, non-fatally. The endpoint keeps its response
mapping, its override audit entry and its condition checks; the executor keeps its result, its result record and
its condition checks.

Rejected: copying the `NotificationSeeding` call into the executor, which leaves the other three steps duplicated
and the next one free to drift; and writing the recommendation inside `ResetAsync`, which would put an
Api-level notification decision into the Core initializer.

---

## Steps

### 1. Confirm decision A

**Status:** ✅ Done: answered on 2026-12-19.

### 2. Add the touched C# files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done 2026-12-20. Every existing file named below was already in both lists; only the two new
files were added.

`.editorconfig`, both lists, each file not already there: `AdminEndpoints.cs`, `NotificationActionExecutor.cs`,
`Program.cs`, the new `ResetCompletion.cs` and `ResetCompletionTests.cs`, `NotificationActionExecutorTests.cs`,
`StartupResilienceTests.cs`, and every test that constructs `NotificationActionExecutor` directly.

### 3. Write the failing tests

**Status:** ✅ Done 2026-12-20. Both red tests confirmed red against `bc9d3ea8`, each on its own claim:
`ExecuteAsync_DatabaseReset_Success_WritesReseedRecommendation` failed *Expected collection to contain exactly one
element*, actual count 0; `Startup_DatabaseFileCorrupt_RepairActionLeavesAReseedRecommendation` passed both
preconditions (`/health` `503` before, `200` after the repair) and failed the same way, the listing having answered
`200`. The control's mutation proof is below.

The issue's tests, each confirmed red against the current code where it should be:

- `NotificationActionExecutorTests.ExecuteAsync_DatabaseReset_Success_WritesReseedRecommendation`: one active
  `reseedrecommended` notification after a completed Reset. Red.
- `NotificationActionExecutorTests.DatabaseReset_WhenRefused_WritesNoReseedRecommendation`: none after a refused
  Reset. It holds today, since the executor never writes a recommendation, so it is proven by mutation before any
  code changes: a temporary write of a `ReseedRecommended` notification at the top of the executor's
  `DatabaseReset` case turns it red, and reverting that write turns it green. Both runs are recorded here. It must
  stay green after step 4.

  **Proven 2026-12-20** on `bc9d3ea8` plus the new test, `dotnet test tests/Quotinator.Api.Tests --configuration
  Release --filter "FullyQualifiedName~NotificationActionExecutorTests.DatabaseReset_WhenRefused_WritesNoReseedRecommendation"`:

  | Run | Executor | Result |
  |---|---|---|
  | 1 | As committed | Passed |
  | 2 | `await notificationWriter.WriteAsync(NotificationType.ActionRequired, "mutation", null, metadataKind: NotificationMetadataKind.ReseedRecommended);` added above `ResetAsync` | Failed: `Expected collection to be empty`, expected count 0, actual count 1 |
  | 3 | Mutation reverted with `git checkout`, `git diff` on the file empty | Passed |
- `StartupResilienceTests.Startup_DatabaseFileCorrupt_RepairActionLeavesAReseedRecommendation`: a host started on
  a file that is not a database, the degraded page's route taken by resolving `INotificationActionExecutor` from
  that host and executing `DatabaseReset`; afterwards `/health` reads `200` and `GET /api/v1/notifications`
  lists one active `reseedrecommended`. Red.
- `notifications-and-changelog/01` step 9 already asserts the recommendation after **Confirm**, and fails today
  (#503 step 7).

### 4. Extract the shared completion step

**Status:** ✅ Done 2026-12-20. Every test in rows 1 to 4 passes: 92 of 92 in `ResetCompletionTests`,
`NotificationActionExecutorTests`, `AdminEndpointsTests.Reset_*` and `StartupResilienceTests` `RepairAction*`, the two
`AdminEndpointsTests` named below unchanged. `ResetCompletionTests` were written after the class, so each was proven
by mutation of `ResetCompletion.cs`, run alone and reverted before the next; the class read as written, and all 92
passed, once the last was reverted:

| Test | Mutation | Result |
|---|---|---|
| `CompleteAsync_MarksTheDatabaseHealthy` | `MarkHealthy()` removed | Failed: `Expected condition to be true`, actual false |
| `CompleteAsync_DismissesTheNotificationsAResetResolves` | `DismissByTriggerAsync` removed | Failed: expected `[DatabaseReset]`, actual `[]` |
| `CompleteAsync_WritesOneReseedRecommendation` | `SeedWhileUnresolvedAsync` skipped | Failed: expected count 1, actual 0 |
| `CompleteAsync_RecordsTheCurrentVersion` | `RecordCurrentAsync` skipped | Failed: expected `[(Quotinator.Api, 1.8.3)]`, actual `[]` |
| `CompleteAsync_WhenTheVersionCannotBeRecorded_LogsItAndDoesNotThrow` | `LogWarning` skipped | Failed: expected count 1, actual 0 |
| the same test | `throw;` added after `LogWarning` | Failed: `InvalidOperationException` escaped |
| `CompleteAsync_Twice_WritesOneReseedRecommendation` | `SeedWhileUnresolvedAsync` given a reader that sees no active notification | Failed: expected count 1, actual 2 |

- New `ResetCompletion` in `src/Quotinator.Api/Services/`, registered as a singleton, with one method run after
  a successful Reset. Singleton because `NotificationActionExecutor` is one (`Program.cs`), and a scoped service
  captured by it would fail scope validation in Development and live silently as long as the application in
  Production, where that validation is off by default; every dependency it takes is already a singleton. The
  method runs the four steps of decision A, in that order. Its own tests, `ResetCompletionTests`: the
  database marked healthy, the `DatabaseReset` notifications dismissed, one recommendation written, the version
  recorded; a version-recording failure logged and not thrown, as both routes do today; and a second call
  writing no second recommendation, which `SeedWhileUnresolvedAsync`'s dedupe provides.
- `AdminEndpoints.cs` `/database/reset` calls it in place of its four steps; the comments explaining each step
  move with it.
- `NotificationActionExecutor`'s `DatabaseReset` case calls it in place of its three; the executor takes
  `ResetCompletion` in place of the dependencies only those steps used.
- `AdminEndpointsTests.Reset_Success_WritesReseedRecommendation` and `Reset_WhenRefused_WritesNoReseedRecommendation`
  pass unchanged, which shows the endpoint's behaviour did not move.

### 5. At closing: delete the Knowledgebase entry

**Status:** ⬜ A closing step, run when #472 closes (`checklist.md` → *Before closing an issue* → *Released*),
not before. It carries no Verification row: the deletion is a close-time step, not a requirement verified now
(developer decision, 2026-12-22). Row 6 checks what holds now, that no test document links the entry.

**The entry was deleted too early, and is restored (developer decision, 2026-12-22).** `3b331673` deleted it in
this branch while #472 was open, as #419, #420, #422, #423 and #490 had done with theirs, but
`docs/knowledgebase.md` → *Retention* deletes an entry for a condition that never reached a release when its
issue closes, not when its fix lands. The file, its README row and its `Quotinator.slnx` line are restored as they
were before `3b331673`.

**Done 2026-12-20, and standing:** `notifications-and-changelog/01` step 9's *On failure* no longer names #472 or
the entry, and says what a missing recommendation would mean: a regression in what a Reset from a notification
leaves. With the fix in, a failure there is not the condition the entry describes.

- When #472 closes, delete `docs/knowledgebase/a-reset-from-a-notification-leaves-no-reseed-recommendation.md`,
  its row in `docs/knowledgebase/README.md` and its line in `Quotinator.slnx`. Deleted rather than retired: no
  release carried the condition (`docs/knowledgebase.md` → *Retention*).

### 6. Run `notifications-and-changelog/01`

**Status:** ✅ Done 2026-12-20, against `quotinator:local` built from `3b331673` (image config `f73275b27ce6`), with
the substitution below. Steps 1 to 10 and the cleanup passed, each command run alone. Step 9 found both the
Reset's result record and the reseed recommendation, which the 2026-12-13 run did not, and step 10 read no
exception since the restart and one `JsonReaderException` from its control. The document's `Observed effect`
now holds this run's reading.

Against `quotinator:local` built from this branch, each command as written but for one substitution (developer
decision, 2026-12-20): every `C:\repos\Quotinator`, the main checkout, is replaced by this worktree,
`C:\repos\Quotinator\.claude\worktrees\issue-472-47e9b2`, so fixtures, data and output are this branch's. The
run record says the substitution was made. Every step and the cleanup pass,
step 9 finding both the Reset's result record and the recommendation. Its reading replaces the document's
`Observed effect`, measured against this branch's commit: steps 1 to 10 and the cleanup, step 9 listing the
recommendation, and step 10's reading, which the 2026-12-13 run never reached.

### 7. Full build and test run

**Status:** ✅ Done 2026-12-20, on `3b331673`. Windows: the build and the test run each 0 warnings, 0 errors,
5,368 of 5,368 tests passing across 12 projects. Linux, `quotinator:tests` built from the same commit: 5,368 of
5,368, 0 warnings, 0 errors. Boyscout: every touched C# file is already in both scoped lists, and the build is
clean. Step 6's document edits came after; `RepositoryStructureTests` pass on them, 70 of 70.

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors; then the Linux run, `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

### 8. T1

**Status:** ✅ Done 2026-12-20. The developer started the application in Visual Studio on
`feature/notification-system` at `e935bb27`, which carries this branch, on .NET 11. It started twice and reached
*Quotinator ready* both times: once on an existing database, migrated from Data v3 to v30 and App v5 to v9, and
once with none, which created the baseline and seeded 795 quotes.

The developer starts the application in Visual Studio and confirms it starts without error. T1 is only about
the application starting (developer rule, 2026-12-20). The extra test this step used to ask for, a degraded
page's Reset leaving the reseed offered, belongs to automated testing: it is held at unit tier by
`StartupResilienceTests.Startup_DatabaseFileCorrupt_RepairActionLeavesAReseedRecommendation`.

### 9. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done (2026-12-22), with one excepted failure owned by #548

**The smoke set ran once, shared by #438, #462, #469 and #472 (developer decision, 2026-12-21)**, whose
branches carry identical code since `e935bb27`; this branch differs only in this plan and
`startup-and-degradation/06`. Its record is #469's, committed in `17ea02ef` on `claude/issue-469-409f9d`
(that plan's step 10 and row 11): every document against `quotinator:local` built from `954de28e`, on
2026-12-21, with `C:\repos\Quotinator` replaced by #469's worktree. Every smoke document passed except
`startup-and-degradation/01`, whose step 3 failed, reading 4 `thrown: SocketException` lines where 2 are
expected: an excepted failure under #503's decision I, owned by #548 for this milestone (developer decision,
2026-12-21). Its steps 4 onward are unverified on that build.

**This branch ran only what is its own, on 2026-12-22**, with step 6's substitution:

| Run | Build | Result |
|---|---|---|
| *#472's canary*, steps 1 to 6 of this branch's `startup-and-degradation/06` | `quotinator:canary-472`, from `5844d6c4` | Red where it must be: every command passed until the reseed check, which failed. After **Confirm** the notifications held only the Reset's result record, `totalCount=1`. Container, folders, image and worktree removed |
| `startup-and-degradation/06`, every step and the cleanup | `quotinator:local`, from `a4861ad7` (image `4968f5ce2403`) | Pass. After **Confirm**, `reseedrecommended`, *The database holds no quotes*, active, offering `backupthenreseed`, beside the result record, `totalCount=2`. `0` exceptions since Cancel; the control answered `422` and logged one `JsonReaderException`; `0` since the control |

The document's `Observed effect` holds this branch's reading. #469's record also rewrote it, for the run of the
document before the reseed check; where the two meet, this branch's reading is the one for the document as it
now stands.

The smoke set, which includes `notifications-and-changelog/01`, `database-lifecycle/03` (the endpoint's
recommendation) and every `startup-and-degradation/` smoke document that runs a Reset, against a build of this
branch, which carries #438's and #469's fixes since `e935bb27`. Every step passes (ADR 029), or this issue stays
`In progress`. Each command is run with step 6's substitution, and the run record says so.

**A degraded page's Reset is read at T2 too (developer decision, 2026-12-21).** No T2 document read it:
`startup-and-degradation/06` is the only one that drives that Reset, and step 6 checked only its result record.
Step 6 now also reads `/api/v1/notifications` after **Confirm** and requires `reseedrecommended` among them, the
same check `notifications-and-changelog/01` step 9 makes. Red first: the document's *#472's canary*, run before
the smoke set against `5844d6c4` (the commit before step 4's fix) as `quotinator:canary-472`, must fail on that
check. The run record gives the canary's reading.

### 10. Changelog

**Status:** ✅ Done 2026-12-22. One `unreleased.fixed` entry in `en`, `nl` and `de`, saying released versions were
never affected, since the recommendation (#304), the notification's Reset (#348) and the degraded page's repair
control (#350) are all unreleased. #472 is in each file's `unreleased.issues`. No `highlights` entry: the
existing highlight on the reload recommendation already promises it after a reset, and this fix makes that true
for every route. `CHANGELOG.md` regenerated, and nothing else. `Quotinator.Changelog.Tests` (42 of 42) and the
Api project's changelog tests (28 of 28) pass.

`unreleased.fixed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep, with #472 in `unreleased.issues`.
An operator sees the change, so whether it also earns a `highlights` entry is decided when it is written, per
`CLAUDE.md`'s changelog rules. Written at *Waiting for release*, after step 9.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | A Reset run from a notification's action leaves one active reseed recommendation | Unit test | `NotificationActionExecutorTests.ExecuteAsync_DatabaseReset_Success_WritesReseedRecommendation`, red before step 4 |
| 2 | ✅ | A refused Reset from the action writes none | Unit test | `NotificationActionExecutorTests.DatabaseReset_WhenRefused_WritesNoReseedRecommendation` passes before and after step 4 |
| 3 | ✅ | The degraded page's repair leaves a recommendation | Unit test | `StartupResilienceTests.Startup_DatabaseFileCorrupt_RepairActionLeavesAReseedRecommendation`, red before step 4 |
| 4 | ✅ | Both routes run the same completion step, and the endpoint's behaviour is unchanged | Unit test | `ResetCompletionTests` pass; `AdminEndpointsTests.Reset_Success_WritesReseedRecommendation` and `.Reset_WhenRefused_WritesNoReseedRecommendation` pass unchanged |
| 5 | ✅ | `notifications-and-changelog/01` passes, step 9 finding the recommendation after **Confirm** | Live | Step 6's record |
| 6 | ✅ | No test document links the Knowledgebase entry | Live | `git grep -n "a-reset-from-a-notification-leaves-no-reseed-recommendation" -- docs/automated-testing` prints nothing and exits `1`; `RepositoryStructureTests` pass |
| 7 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors |
| 8 | ✅ | T1: the application starts | Live | Step 8, the developer's confirmation |
| 9 | ❌ | T2 passes: the smoke set, every step green | Live | Step 9's record, citing #469's shared run in `17ea02ef`; `startup-and-degradation/01` step 3 failed as an excepted failure owned by #548. Set back 2026-12-29 (#473); see *Next action* |
| 10 | ✅ | A degraded page's Reset leaves the recommendation, read live | Live | `startup-and-degradation/06` step 6's `notifications-after-confirm.json` check fails against `quotinator:canary-472` and passes against this branch; step 9's record |
