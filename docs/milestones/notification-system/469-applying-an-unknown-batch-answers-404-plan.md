# #469: Applying a batch that does not exist answers 404 and changes nothing

**Status:** In progress (T2)
**GitHub issue:** #469
**Tiers required:** T1, T2
**Depends on:** none. T2 was blocked by #438, #472, until it passed on 2026-12-21. Blocks #547. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Waiting for release.** The dependency gate (`checklist.md` → *Waiting for release*) is met: #472 reached
*Waiting for release* in `e91ec973`. #438 and #469 move there together, by the developer's decision of
2026-12-22: their only hold on each other was T2, which has passed for both, so neither holds the other back.
Every step of this plan is done; step 6, deleting the Knowledgebase entry, is a closing step. T2 passed on 2026-12-21, with one excepted failure owned by #548 (step 10), and the changelog entry is
written (step 11). Steps 2 to 11 are done:
- an unknown batch answers `404` and changes nothing;
- a malformed id answers `422`;
- the Knowledgebase entry is restored, to be deleted when #469 closes (step 6);
- `import-and-staged-actions/01` passes on this branch;
- the full suite passes on Windows and Linux;
- T1 passed on 2026-12-20.

No question is open. The plan is built against `3595421d` (2026-12-20).

---

## What this changes

The issue body covers it. `POST /api/v1/import/actions/apply` answers `200` for a `batchId` that names no batch,
and runs its success path, which dismisses a reseed recommendation that is still true. It answers `200` for a
malformed `batchId` too. Its alias, `POST /api/v1/import?batchId=`, looks the batch up first and answers `404`.

`import-and-staged-actions/01` step 8, a smoke step, asserts the `404` and fails until this lands, so this issue
blocks the T2 of every issue `overview.md` lists against it.

---

## Cross-check against the authoritative sources

Done 2026-12-19, per `process.md` → Planning, step 3.

### ADRs

- **ADR 022**: a condition the code has checked is returned as an outcome, never thrown. *The batch does not
  exist* is checked by a lookup, so `TryApplyBatchAsync` returns it as an outcome, and `ApplyBatchAsync` passes
  it on. The alias's
  `ImportBatchNotFoundException` (`SqliteQuoteImportService.cs:158`) is that same condition thrown; changing it
  is not this issue's (the alias already answers correctly), and #404 (v1.9.0) owns the class of refusals
  reported by throwing.
- **ADR 016**: the outcome type carries the `Result` suffix and its enum lives in an `Enums/` folder. Both are
  `Quotinator.Data`'s (decision C), beside the decide path's `ImportActionDecideResult` and
  `ImportActionDecideOutcome`.
- **ADR 004 / ADR 018**: `Quotinator.Data` stays domain-agnostic. `Import_Batch` and `Import_Action` are both
  `Quotinator.Data`'s tables, so a batch's existence and its applied status are generic, and the check adds no
  Quotinator concept to the generic layer.
- **ADR 026**: no notification's text changes. The fix only stops a dismissal that should not happen.
- **ADR 012**: the lookup by `batchId` goes through the existing `IImportBatchRepository.GetByIdAsync`, whose
  id comparison is already case-insensitive; doc 01 step 8 applies in both casings.

### The code, as it stands

- `ImportEndpoints.cs:343`: answers `200` whenever `ApplyBatchAsync` returns `null`.
- `SqliteImportActionService.ApplyBatchAsync` (`:436`): `null` from `TryApplyBatchAsync` runs the success path:
  marks the batch applied, dismisses the `Reseed` and the batch's `ImportReviewResolved` notifications, and
  purges when asked.
- `ImportActionResolutionCoordinator.TryApplyBatchAsync` returns `null` both when every action is decided and
  when the batch has no actions. The issue leaves to the fix whether that stays correct at that level. It does
  not: the ambiguity is in the generic contract, so any other consumer of `Quotinator.Data`'s stage/decide/apply
  workflow is told an unknown batch applied. Decision C moves the lookup into the coordinator, and with it
  marking the batch applied, which `SqliteImportActionService.MarkImportBatchAppliedAsync` does today.
  `TryApplyBatchAsync_NoActionsForBatch_ReturnsNullWithoutInvokingCallback` is replaced (step 3).
- **The coordinator's own tests apply batches that have no `Import_Batch` row**: `ImportActionResolutionCoordinatorTests`
  stages actions under `"BATCH-1"`, not a GUID, and inserts no batch row. After the move every apply test there
  would read `BatchNotFound`, so each one stages its actions under a real batch row first. The service tests
  already do (`PlanAndStageAsync` inserts one).
- **A reversed batch's row is soft-deleted** (Quotinator's reverse callback deletes it), and
  `IImportBatchRepository.GetByIdAsync` excludes soft-deleted rows. Applying a reversed batch therefore answers
  `BatchNotFound`, where today it answers `200` and dismisses the recommendation without marking anything. This
  agrees with *soft-deleted rows are invisible by default* (`CLAUDE.md`): `GET /import/batches/{id}` answers the
  same batch with `404` already.
- **Every staged batch has an `Import_Batch` row:** both producers insert one, the seed
  (`QuotinatorDatabaseInitializer.cs:1012`) and an import (`SqliteQuoteImportService.cs:73`). So *exists* means
  *has a row*, and a batch emptied by `purgeOnSuccess` still exists. Review rows whose batch row is gone are
  #369's orphaned rows, which offer only discard; refusing to apply them agrees with that.
- **`TryApplyBatchAsync`'s callers:** `SqliteImportActionService.ApplyBatchAsync` only.
- **`ApplyBatchAsync`'s callers:** the endpoint; `SqliteQuoteImportService` twice, after its own lookup; the
  seed (`QuotinatorDatabaseInitializer.cs:848`), on a batch it has just inserted; `NotificationActionExecutor`
  (`:250`) and `ImportReview.razor.cs` (`:262`), each on the batch of a review row it holds, and each ignoring
  the result today.

### Messages and documents

- `ErrorImportBatchNotFound`, *No import batch exists with that id.*, is the alias's message, and the `404`
  reuses it.
- `ErrorInvalidEntityFilterId`, *{0} must be a valid identifier.*, already says what a malformed id means; the
  `422` reuses it through `IApiLocalizer.Format` with `batchId`, rather than adding a second key for the same
  sentence. #544 owns making every route answer a malformed id this way, and may rename the key when it does.
- `docs/api-endpoints.md` line 48 and the endpoint's `WithDescription` name neither answer.
- The Knowledgebase entry `applying-a-batch-that-does-not-exist-answers-200.md` describes this bug, and was
  never in a release.

---

## Decisions

### A. A malformed `batchId`

**Answered 2026-12-19:** *we treat all invalid input parameters the same.* Every other invalid input parameter
answers `422`: the pagination contract, the numeric query parameters, a missing `batchId`, and a malformed GUID
in an entity filter. So a malformed `batchId` answers `422`, and a well-formed one that names no batch `404`.

### B. The other routes that answer a malformed id with `404`

**Answered 2026-12-19: a separate issue.** The alias, `/import/actions/{id}/decide` and `/undo`, the shared
`EntityLookup` behind every masterdata `GET /{id}`, the two import file-resource routes and the notification
route all answer a malformed id with `404`. Filed as #544 with its Knowledgebase entry, and moved to v1.9.0 the same day, since it does not affect
notifications. This
issue changes `/import/actions/apply` only, so for now the alias answers a malformed `batchId` with `404` and
this route with `422`, until #544 lands.

### C. The check belongs to the generic layer

**Answered 2026-12-20:** `Quotinator.Data` is a generic library that has to work without Quotinator, so a
feature other applications can use is made as generic as possible. A batch's existence, and marking it applied,
belong in `Quotinator.Data`'s coordinator, and both move there in this issue. `SqliteImportActionService` keeps
Quotinator's own part of the success path: dismissing notifications.

The purge of an applied batch is generic for the same reason, and is written twice today, in
`SqliteImportActionService` (`purgeOnSuccess`) and in the seed. It is not needed to fix this issue, so it moves
in #547 (v1.9.0), which depends on this one. Until then it stays where it is.

---

## Scope changes

Against the issue as filed, each recorded on the issue in a comment:

- **Where the check lives.** The issue places the fix at the endpoint and the service. By decision C, telling an
  unknown batch apart and marking a batch applied both move into `Quotinator.Data`'s coordinator, and a batch
  that applies is now marked `Applied` inside the apply transaction, where it stayed `Staged` before. Five
  coordinator tests cover this, beyond the four the issue lists.
- **A malformed `batchId`.** The issue asks for a clear error; by decision A it is `422`, naming `batchId`.
- **`ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour`** is listed in the issue as red before
  the fix. It guards behaviour the fix must keep, so it passed before and after (step 3), which is what it is
  for; it was never meant to be red.
- **Out of scope, filed:** every other route that answers a malformed id with `404` is #544 (decision B), and
  moving the purge of an applied batch into the generic layer is #547 (decision C).

## Process gap check

Done 2026-12-22, at *Waiting for release*:

- **The Knowledgebase entry was deleted at the fix (step 6), while the issue is open.** `docs/knowledgebase.md`
  → Retention deletes an entry only when its issue closes. By the developer's decision, the entry, its README
  row and its `Quotinator.slnx` line were restored on `feature/notification-system` in `23949979`, to be deleted
  when #469 closes.
- **A T2 document run from a worktree.** Every document's paths name the main checkout, and each run here
  replaced them with this worktree's path, by the developer's decision. `docs/automated-testing/README.md` does
  not say a run may do this. Raised with the developer, not changed here.
- **Two runs broke the run rule** (one command per message): 03, which cannot run that way and is #473's, and
  07's first run, rerun as written. The rule is documented, so neither needs a document change.

---

## Steps

### 1. Confirm decisions A, B and C

**Status:** ✅ Done: A and B answered on 2026-12-19, #544 filed; C answered on 2026-12-20, #547 filed.

### 2. Add the touched C# files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done (2026-12-20): the two new files added to both lists. Every other file named here was already in
both, and so were the twelve test setups that construct the coordinator and gained its new argument
(`ConflictResolutionTests`, `DatabaseInitializerTests`, `FileResourceCaptureTests`, `ImportActionPlannerTests`,
`QuotinatorTestInitializer`, `SourceCacheWiringTests`, `ImportBatchesTests`, `SeriesUniverseNameResolverTests`,
`QuoteImportServiceTests`, `SqliteQuoteServiceConversationTests`, `SqliteQuoteServiceSearchTests`,
`SqliteQuoteServiceTests`, `SqliteQuoteServiceUnicodeSearchTests`). `Program.cs` is untouched: the container
resolves the coordinator's new parameter from the registered `IImportBatchRepository`.

`.editorconfig`, both lists, each file not already there: `IImportActionCoordinator.cs`,
`ImportActionResolutionCoordinator.cs`, `ImportEndpoints.cs`, `SqliteImportActionService.cs`,
`IImportActionService.cs`, `NotificationActionExecutor.cs`, `ImportReview.razor.cs`,
`QuotinatorDatabaseInitializer.cs`, `SqliteQuoteImportService.cs`, `Program.cs` if the coordinator's
registration changes, the new result and enum files, `ImportActionResolutionCoordinatorTests.cs`,
`ImportActionEndpointsTests.cs`, `SqliteImportActionServiceTests.cs`, and every test fake of
`IImportActionService` the signature change touches.

### 3. Write the failing tests

**Status:** ✅ Done (2026-12-20). Signatures first: the coordinator and the service return
`ImportActionApplyBatchResult`, still reading an unknown batch as `Applied` and still answering `200`, so the
solution built with 0 warnings and 0 errors and each test below failed on its assertion, not on compilation.

| Test | Against the current code |
|---|---|
| `TryApplyBatchAsync_NoBatchRow_ReturnsBatchNotFoundWithoutInvokingCallback` | ❌ red: outcome `Applied`, expected `BatchNotFound` |
| `TryApplyBatchAsync_MalformedBatchId_ReturnsBatchNotFound` | ❌ red: outcome `Applied`, expected `BatchNotFound` |
| `TryApplyBatchAsync_ExistingBatchWithNoActions_ReturnsAppliedAndMarksTheBatchApplied` | ❌ red: row status `Staged`, expected `Applied` |
| `TryApplyBatchAsync_EveryActionDecided_MarksTheBatchApplied` | ❌ red: row status `Staged`, expected `Applied` |
| `TryApplyBatchAsync_SomeActionsStillPending_LeavesTheBatchStaged` | ✅ passes, as expected; its mutation is step 4's |
| `ApplyBatch_UnknownBatch_Returns404WithTheAliasMessage` | ❌ red: `200`, expected `404` |
| `ApplyBatch_MalformedBatchId_ReturnsAClearError` | ❌ red: `200`, expected `422` |
| `ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation` | ❌ red: outcome `Applied`, expected `BatchNotFound` |
| `ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour` | ✅ passes, as expected; run again on the fix in step 4 |

The seven existing coordinator apply tests now stage under a real batch row created as production creates it,
and pass. `TryApplyBatchAsync_CallbackThrows_RollsBackAndLeavesActionsDecided` also asserts the row is still
`Staged` after the rollback. The endpoint's apply tests use a well-formed id, since from step 5 `BATCH-1` is
refused before the service is called.

While a failing endpoint test's host shuts down, it logs an `Error` line, `no such table: System_AppVersion`.
Results are unaffected, and no passing test logs it. Step 5 checks whether it stops once these tests pass.

The issue's tests, and the coordinator's, each confirmed red against the current code unless it says otherwise.

At the coordinator (`Quotinator.Data.Tests`), against a real database:

- `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_NoBatchRow_ReturnsBatchNotFoundWithoutInvokingCallback`:
  replaces `TryApplyBatchAsync_NoActionsForBatch_ReturnsNullWithoutInvokingCallback`. An id with no
  `Import_Batch` row reads `BatchNotFound`, the callback never runs, and no row is written.
- `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_MalformedBatchId_ReturnsBatchNotFound`: an id that
  is not a GUID reads `BatchNotFound`, since no batch can have it.
- `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_ExistingBatchWithNoActions_ReturnsAppliedAndMarksTheBatchApplied`:
  a batch row with no actions reads `Applied`, and its row reads `Status = Applied` with `AppliedAt` set.
- `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_EveryActionDecided_MarksTheBatchApplied`: the row
  reads `Applied` once the batch applies.
- `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_SomeActionsStillPending_LeavesTheBatchStaged`: the
  row stays `Staged` while anything is pending. It passes against the current code, where the coordinator writes
  no batch row at all; it is the control that the marking sits inside the success path, proven on the fix by
  moving the marking outside it and watching it fail.
- Every existing apply test in the class stages its actions under a real batch row, in place of `"BATCH-1"`.

At the service and the endpoint:

- `ImportActionEndpointsTests.ApplyBatch_UnknownBatch_Returns404WithTheAliasMessage`: the fake reports the
  batch not found; `404`, `detail` the alias's message.
- `ImportActionEndpointsTests.ApplyBatch_MalformedBatchId_ReturnsAClearError`: `batchId=not-a-guid`; `422`,
  `detail` naming `batchId`, and the service is never called.
- `SqliteImportActionServiceTests.ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation`: applying an
  id with no batch row reports `BatchNotFound`, the recording notification writer receives no dismissal of any
  kind, and no `Import_Batch` row exists for the id afterwards. The recording writer, as its siblings use it,
  rather than a real notification row (answered 2026-12-20): it catches any dismissal, not one row's.
- `SqliteImportActionServiceTests.ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour`: a
  batch whose actions were purged applies as now: reported applied, recommendation dismissed. It passes
  against the current code, the control that the lookup did not break the purged case; it is red only against
  a fix that answers `404` for every empty batch, and that is checked in step 4 by running it on the fix.

`ApplyBatch_EveryActionDecided_Returns200` keeps its meaning with the fake reporting *applied*. Its fake today
returns `null`, which is why it cannot tell the two cases apart.

### 4. Return the outcome from the coordinator, and pass it through the service

**Status:** ✅ Done (2026-12-20).

- The coordinator looks the batch up first, via a private `FindBatchAsync` (parse the id, then
  `IImportBatchRepository.GetByIdAsync`), and returns `BatchNotFound` when that finds nothing.
- It marks the batch applied in the actions' transaction through `SqliteUnitOfWork`'s joining constructor. When
  nothing is left to apply, it marks the batch on its own.
- `IImportActionCoordinator.BatchExistsAsync` exposes the same lookup. The service calls it before
  `ClearStaleAddTargetsAsync`.
- `MarkImportBatchAppliedAsync` is deleted.

Results on the fix:

- `ImportActionResolutionCoordinatorTests`: 31 of 31 pass.
- `SqliteImportActionServiceTests`, `QuoteImportServiceTests` and `ImportBatchesTests`: 174 of 174 pass. This
  includes the control `ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour`, so the lookup did
  not break the purged case.
- The two endpoint tests stay red until step 5.

Mutation for `TryApplyBatchAsync_SomeActionsStillPending_LeavesTheBatchStaged`: marking the batch applied
before the pending check, outside the success path, makes it fail (row status not `Staged`). Reverted, it passes.

- New `ImportActionApplyBatchResult` (`Quotinator.Data/Import/`) with an `ImportActionApplyBatchOutcome`
  (`Quotinator.Data/Enums/`): `Applied`, `StillPending`, `BatchNotFound`, and the pending ids for
  `StillPending`. It replaces the nullable `IReadOnlyList<Guid>?` on `IImportActionCoordinator.TryApplyBatchAsync`
  and the nullable `ImportActionBatchStatusResponse?` on `IImportActionService.ApplyBatchAsync`; the response
  type stays what the endpoint's `422` body is built from.
- `ImportActionResolutionCoordinator` takes `IImportBatchRepository`. `TryApplyBatchAsync` parses the id and
  looks the batch up before reading its actions. Not found, or not a GUID: returns `BatchNotFound` and nothing
  else runs. Pending: `StillPending`, as now. Otherwise it applies what is decided, marks the batch row
  `Applied` with `AppliedAt`, and returns `Applied`. Where actions were applied, the marking joins their
  transaction, so a batch is never marked applied without its actions or the other way round; where none
  were left, it is written on its own.
- `SqliteImportActionService.ApplyBatchAsync` asks the coordinator whether the batch exists before
  `ClearStaleAddTargetsAsync`, which writes, so that an unknown batch changes nothing: the lookup is a
  coordinator method both use, not a second copy in the service. `MarkImportBatchAppliedAsync` is deleted. On
  `Applied` the service runs the rest of the success path as now: the notification dismissals, and the purge
  until #547 moves it.
- Callers: the endpoint maps the three outcomes (step 5); `SqliteQuoteImportService` and the seed map
  `StillPending` and `Applied` as now, and never see `BatchNotFound`, having just looked the batch up or written
  it; `NotificationActionExecutor` and `ImportReview.razor.cs` keep ignoring the outcome, since neither reports
  an apply's result today and on `BatchNotFound` nothing is dismissed.

### 5. The endpoint's answers, and the documentation

**Status:** ✅ Done (2026-12-20).

- `/actions/apply` refuses a malformed id with `422` before calling the service, and maps `BatchNotFound` to
  `404` with the alias's message. `WithDescription` and `docs/api-endpoints.md` line 48 state both.
- The endpoint declares no `.Produces` responses, so none was added.
- T2 doc 01's step 8 *On failure* now names a regression of the unknown-batch check.
- `ImportActionEndpointsTests` and `OpenApiSpecEndpointTests` pass, 85 of 85. The `System_AppVersion` log line
  from step 3 no longer appears.
- Row 6's second check used `\|` under `-E`, which matches a literal `|` and found nothing. It is corrected to
  `404|422`, and passes.

- `ImportEndpoints.cs`, `/actions/apply`: missing `batchId` `422` as now; malformed `422` with
  `localizer.Format(ApiMessages.InvalidEntityFilterId, "batchId")`, before the service is called; `BatchNotFound`
  `404` with `ApiMessages.ImportBatchNotFound`; `StillPending` `422` as now; `Applied` `200`.
- `WithDescription` and `docs/api-endpoints.md` line 48 state the `404` and the malformed `422`, in the same
  commit (`CLAUDE.md` → *Keeping API documentation in sync*). `.Produces<ProblemDetails>(404)` is added if the
  endpoint declares its responses.
- `import-and-staged-actions/01` step 8 already asserts `--expect 404`. Its *On failure* stops naming #469 and
  the Knowledgebase entry, and says what a `200` would mean: a regression of the unknown-batch check.

### 6. Delete the Knowledgebase entry, as a closing step

**Status:** ⏸ A closing step, done when #469 closes. By the developer's decision of 2026-12-22, deleting an
issue's Knowledgebase entry is a close-time step in `checklist.md` → *Released*, not a Verification row. The
entry, its README row and its `Quotinator.slnx` line were removed on 2026-12-20, while the issue was open, which
`docs/knowledgebase.md` → *Retention* does not allow; by the developer's decision they were restored on
`feature/notification-system` in `23949979`. The T2 document's link went in step 5 and stays gone.

At the close: delete `docs/knowledgebase/applying-a-batch-that-does-not-exist-answers-200.md`, its row in
`docs/knowledgebase/README.md` and its line in `Quotinator.slnx`, then confirm that
`git grep -n applying-a-batch-that-does-not-exist-answers-200 -- . ":!docs/milestones"` returns nothing (the
milestone docs name the file, so they are excluded) and that `RepositoryStructureTests` pass. Deleted rather
than retired: no release carried the condition (`docs/knowledgebase.md` → *Retention*), as #422 and #423 did
with theirs.

### 7. Run `import-and-staged-actions/01`

**Status:** ✅ Done (2026-12-20).

Against `quotinator:local` built from this branch, each command as written: every step and the cleanup pass,
step 8's unknown batch answering `404` with the action still `Pending`. The malformed case is not added to the
document: the endpoint test proves it, and the document's subject is the review workflow.

**Record.** Run against `quotinator:local` built from `836f7107` in this worktree. The document's absolute paths
name the main checkout; by the developer's decision every one was run with this worktree's path in its place,
the fixtures and test tools being identical to the base branch's. Every step and both cleanup commands passed:

- steps 2 to 7 read as the document's *Observed effect* table;
- step 8: `422` with one `pendingActionIds` entry in both cases, then **`404`** for the batch that does not exist,
  and this batch's one action still `Pending`;
- steps 9 to 11: `204`, nothing pending, `200` on apply, both actions `Applied`, the kept text read in either
  case, `404` for an unknown quote;
- step 12: 0 `[Runtime - Exception]` lines before the malformed upload, which then answered `422` with one
  `JsonReaderException` logged.

### 8. Full build and test run

**Status:** ✅ Done (2026-12-20).

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors; then the Linux run, `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

**Record.** All at `836f7107`, from this worktree:

- **Windows:** the build reported 0 warnings and 0 errors. The test run passed 5,367 of 5,367 tests across 12
  projects, with 0 warnings and 0 errors, and `dotnet test` exited `0`.
- **Linux:** the test image built from this worktree, and its run passed the same 5,367, with 0 warnings and 0
  errors.
- **Boyscout:**
  - every touched C# file is already on both the `IDE0008` and `IDE0090` lists, and the build flags nothing;
  - no log call in a touched `src/` file lacks its `[Subsystem - Phase]` prefix.

The Windows restore logs six *Failed to load prune package data from PrunePackageData folder* messages. They come
from the installed SDK, not this branch: each falls back to the targeting packs. They are not warnings, and the
build and tests are unaffected. At the developer's request their cause is being checked in a session of its own.

### 9. T1

**Status:** ✅ Done (2026-12-20).

The developer starts the application in Visual Studio and confirms it starts without error.

The developer ran it on `feature/notification-system` at `e935bb27`, which holds this branch merged with #438,
#462 and #472, on .NET 11. It ran twice. The first run used an existing database, migrating Data v3 to v30 and
App v5 to v9. The second ran with no database, applying the fresh baseline and seeding 795 quotes. Both reached
*Quotinator ready*.

### 10. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done (2026-12-21), with one excepted failure owned by #548

The smoke set, which includes `import-and-staged-actions/01`, plus `11-batch-id-validation`, which applies a
batch through this route, against a build of the branch
once #438 and #472 have landed. Both landed on 2026-12-20. Their smoke steps failed until then, and each is T2-blocked by this issue in turn:
the three wait for each other's fixes, not for each other's T2. Every step passes (ADR 029), or this issue stays
`In progress`.

**Run 2026-12-21, one shared run for #438, #462, #469 and #472**, whose branches carry identical code since
`e935bb27`. Every document ran against `quotinator:local` built from `954de28e`, and
`startup-and-degradation/07` also against `quotinator-source-server:local` built from the same commit. Each
command ran as written, one per message, except in 07 (below). By the developer's decision, `C:\repos\Quotinator` was replaced
everywhere by this worktree, `C:\repos\Quotinator\.claude\worktrees\issue-469-409f9d`.

**`import-and-staged-actions/03` is not part of this T2.** It is written as one PowerShell session and cannot
run as written, one command per message; it is on #473's list, which converts and runs it (developer decision,
2026-12-21). A run that re-declared its variables in each call was made that day; it is not a run as written.
The fix itself is proven by `import-and-staged-actions/01` step 8.

| Document | Result |
|---|---|
| `api-surface/01`, `02` | Pass |
| `database-lifecycle/03` | Pass |
| `import-and-staged-actions/01`, `14`, `19`, `32` | Pass; `01` step 8 read `404`, the action still `Pending` |
| `import-and-staged-actions/11` | Pass |
| `import-and-staged-actions/03` | Not run: cannot run as written; #473 converts and runs it |
| `notifications-and-changelog/01`, `07` | Pass |
| `startup-and-degradation/01` | Steps 1 and 2 pass. Step 3 fails, **excepted, owned by #548**: 4 `thrown: SocketException` lines where 2 are expected. Steps 4 onward unverified; not rerun |
| `startup-and-degradation/03`, `05`, `08`–`15` | Pass |
| `startup-and-degradation/06` | Pass, on a full rerun: the first attempt was cut off in step 6 when the host's Docker engine restarted, having read no failing step |
| `startup-and-degradation/07` (#462's) | Pass, on a rerun from step 1 against images rebuilt from `17ea02ef` (only docs changed since `954de28e`). The first run read no failing step but sent several commands in one message, so it did not count |

No other step failed. Each document passed here records this run's reading in its *Observed effect*; 03's
records the adapted run as an observation, not a pass.

### 11. Changelog

**Status:** ✅ Done (2026-12-21): one `unreleased.fixed` entry in each language, and #469 in `unreleased.issues`.
No `highlights` entry: the change is to what an API caller gets for a batch that does not exist, which the
highlights' plain user-facing English has no need to name.

`unreleased.fixed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep, with #469 in
`unreleased.issues`. An API caller sees the change, so whether it also earns a `highlights` entry is decided
when it is written, per `CLAUDE.md`'s changelog rules. Written at *Waiting for release*, after step 10.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | Applying a batch that does not exist answers `404` with the alias's message | Unit test | `ImportActionEndpointsTests.ApplyBatch_UnknownBatch_Returns404WithTheAliasMessage`, red before step 4 |
| 2 | ✅ | A malformed `batchId` answers `422` naming `batchId`, without calling the service | Unit test | `ImportActionEndpointsTests.ApplyBatch_MalformedBatchId_ReturnsAClearError`, red before step 5 |
| 3 | ✅ | An unknown batch changes nothing: no notification is dismissed, no batch row is written | Unit test | `SqliteImportActionServiceTests.ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation`, red before step 4 |
| 4 | ✅ | A batch that exists with no actions left keeps its current behaviour | Unit test | `SqliteImportActionServiceTests.ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour` passes before and after step 4 |
| 5 | ✅ | The generic coordinator tells an unknown or malformed batch apart from an applied one, and changes nothing for it | Unit test | `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_NoBatchRow_ReturnsBatchNotFoundWithoutInvokingCallback` and `TryApplyBatchAsync_MalformedBatchId_ReturnsBatchNotFound`, red before step 4 |
| 5a | ✅ | The coordinator marks a batch applied, and only when it applies | Unit test | `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_ExistingBatchWithNoActions_ReturnsAppliedAndMarksTheBatchApplied` and `TryApplyBatchAsync_EveryActionDecided_MarksTheBatchApplied`, red before step 4; `TryApplyBatchAsync_SomeActionsStillPending_LeavesTheBatchStaged` passes before and after, its mutation recorded in step 4 |
| 5b | ✅ | Marking the batch applied lives in the generic layer only | Live (review) | `git grep -n MarkImportBatchAppliedAsync -- src` returns nothing |
| 6 | ✅ | The documentation states both answers | Live | `git grep -n -E "actions/apply.*404" -- docs/api-endpoints.md` matches; `git grep -n -E "404|422" -- src/Quotinator.Api/Endpoints/ImportEndpoints.cs` reports a line inside `ApplyImportActionBatch`'s `WithDescription` naming the `404`, and one naming the `422` for a malformed `batchId` |
| 7 | ✅ | `import-and-staged-actions/01` passes, step 8 reading `404` with the action still `Pending` | Live | Step 7's record |
| 8 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors |
| 9 | ✅ | T1: the application starts | Live | Step 9, the developer's confirmation |
| 10 | ❌ | T2 passes: the smoke set plus `import-and-staged-actions/11`, every step green | Live | Step 10's record; `startup-and-degradation/01` step 3 failed as an excepted failure owned by #548. `import-and-staged-actions/03` is #473's. Set back 2026-12-29 (#473); see *Next action* |
