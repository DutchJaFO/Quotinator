# #469: Applying a batch that does not exist answers 404 and changes nothing

**Status:** Planning
**GitHub issue:** #469
**Tiers required:** T1, T2
**Depends on:** none. T2 is blocked by #438, #472.

---

## Next action

**Execute: start step 2.** Every decision below was answered on 2026-12-19 and no question is open. The plan
is built against `5bd5bb58` (2026-12-19).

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
  exist* is checked by a lookup, so `ApplyBatchAsync` returns it as an outcome. The alias's
  `ImportBatchNotFoundException` (`SqliteQuoteImportService.cs:158`) is that same condition thrown; changing it
  is not this issue's (the alias already answers correctly), and #404 (v1.9.0) owns the class of refusals
  reported by throwing.
- **ADR 016**: the outcome type carries the `Result` suffix, and its enum lives in `Quotinator.Core/Enums/`.
- **ADR 026**: no notification's text changes. The fix only stops a dismissal that should not happen.
- **ADR 012**: the lookup by `batchId` goes through the existing `IImportBatchRepository.GetByIdAsync`, whose
  id comparison is already case-insensitive; doc 01 step 8 applies in both casings.

### The code, as it stands

- `ImportEndpoints.cs:343`: answers `200` whenever `ApplyBatchAsync` returns `null`.
- `SqliteImportActionService.ApplyBatchAsync` (`:436`): `null` from `TryApplyBatchAsync` runs the success path:
  marks the batch applied, dismisses the `Reseed` and the batch's `ImportReviewResolved` notifications, and
  purges when asked.
- `ImportActionResolutionCoordinator.TryApplyBatchAsync` returns `null` both when every action is decided and
  when the batch has no actions. The issue leaves to the fix whether that stays correct at that level. It does:
  the coordinator works on `Import_Action` rows and has no notion of `Import_Batch`, and
  `TryApplyBatchAsync_NoActionsForBatch_ReturnsNullWithoutInvokingCallback` stays as it is. The lookup goes in
  the service, which already owns `MarkImportBatchAppliedAsync`.
- **Every staged batch has an `Import_Batch` row:** both producers insert one, the seed
  (`QuotinatorDatabaseInitializer.cs:1012`) and an import (`SqliteQuoteImportService.cs:73`). So *exists* means
  *has a row*, and a batch emptied by `purgeOnSuccess` still exists. Review rows whose batch row is gone are
  #369's orphaned rows, which offer only discard; refusing to apply them agrees with that.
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

---

## Steps

### 1. Confirm decisions A and B

**Status:** ✅ Done: both answered on 2026-12-19; #544 filed.

### 2. Add the touched C# files to the IDE0008/IDE0090 scoped lists

**Status:** ⬜ Not started

`.editorconfig`, both lists, each file not already there: `ImportEndpoints.cs`,
`SqliteImportActionService.cs`, `IImportActionService.cs`, `NotificationActionExecutor.cs`,
`ImportReview.razor.cs`, `QuotinatorDatabaseInitializer.cs`, `SqliteQuoteImportService.cs`, the new result and
enum files, `ImportActionEndpointsTests.cs`, `SqliteImportActionServiceTests.cs`, and every test fake of
`IImportActionService` the signature change touches.

### 3. Write the failing tests

**Status:** ⬜ Not started

The issue's tests, each confirmed red against the current code:

- `ImportActionEndpointsTests.ApplyBatch_UnknownBatch_Returns404WithTheAliasMessage`: the fake reports the
  batch not found; `404`, `detail` the alias's message.
- `ImportActionEndpointsTests.ApplyBatch_MalformedBatchId_ReturnsAClearError`: `batchId=not-a-guid`; `422`,
  `detail` naming `batchId`, and the service is never called.
- `SqliteImportActionServiceTests.ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation`: a real
  database with an active `reseedrecommended` notification; applying an unknown id reports it not found and
  the notification stays undismissed, with no batch marked applied.
- `SqliteImportActionServiceTests.ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour`: a
  batch whose actions were purged applies as now: reported applied, recommendation dismissed. It passes
  against the current code, the control that the lookup did not break the purged case; it is red only against
  a fix that answers `404` for every empty batch, and that is checked in step 4 by running it on the fix.

`ApplyBatch_EveryActionDecided_Returns200` keeps its meaning with the fake reporting *applied*. Its fake today
returns `null`, which is why it cannot tell the two cases apart.

### 4. Return the outcome from `ApplyBatchAsync`

**Status:** ⬜ Not started

- New `ApplyBatchResult` (`Quotinator.Core/Models/`) with an `ApplyBatchOutcome` (`Quotinator.Core/Enums/`):
  `Applied`, `StillPending`, `BatchNotFound`, and the pending ids for `StillPending`. Replaces the nullable
  `ImportActionBatchStatusResponse?` on `IImportActionService.ApplyBatchAsync`; the response type stays what the
  endpoint's `422` body is built from.
- `SqliteImportActionService.ApplyBatchAsync` parses the id and looks the batch up through
  `IImportBatchRepository` before `ClearStaleAddTargetsAsync`. Not found: returns `BatchNotFound` and nothing
  else runs. Otherwise the current path, unchanged.
- Callers: the endpoint maps the three outcomes (step 5); `SqliteQuoteImportService` and the seed map
  `StillPending` and `Applied` as now, and never see `BatchNotFound`, having just looked the batch up or written
  it; `NotificationActionExecutor` and `ImportReview.razor.cs` keep ignoring the outcome, since neither reports
  an apply's result today and on `BatchNotFound` nothing is dismissed.

### 5. The endpoint's answers, and the documentation

**Status:** ⬜ Not started

- `ImportEndpoints.cs`, `/actions/apply`: missing `batchId` `422` as now; malformed `422` with
  `localizer.Format(ApiMessages.InvalidEntityFilterId, "batchId")`, before the service is called; `BatchNotFound`
  `404` with `ApiMessages.ImportBatchNotFound`; `StillPending` `422` as now; `Applied` `200`.
- `WithDescription` and `docs/api-endpoints.md` line 48 state the `404` and the malformed `422`, in the same
  commit (`CLAUDE.md` → *Keeping API documentation in sync*). `.Produces<ProblemDetails>(404)` is added if the
  endpoint declares its responses.
- `import-and-staged-actions/01` step 8 already asserts `--expect 404`. Its *On failure* stops naming #469 and
  the Knowledgebase entry, and says what a `200` would mean: a regression of the unknown-batch check.

### 6. Delete the Knowledgebase entry

**Status:** ⬜ Not started

`docs/knowledgebase/applying-a-batch-that-does-not-exist-answers-200.md`, its row in
`docs/knowledgebase/README.md` and its line in `Quotinator.slnx`. Deleted rather than retired: no release
carried the condition (`docs/knowledgebase.md` → *Retention*), as #422 and #423 did with theirs.

### 7. Run `import-and-staged-actions/01`

**Status:** ⬜ Not started

Against `quotinator:local` built from this branch, each command as written: every step and the cleanup pass,
step 8's unknown batch answering `404` with the action still `Pending`. The malformed case is not added to the
document: the endpoint test proves it, and the document's subject is the review workflow.

### 8. Full build and test run

**Status:** ⬜ Not started

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors; then the Linux run, `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

### 9. T1

**Status:** ⬜ Not started

The developer starts the application in Visual Studio and confirms it starts without error.

### 10. T2

**Status:** ⬜ Not started

The smoke set, which includes `import-and-staged-actions/01`, plus `03-batch-id-mode-alias` and
`11-batch-id-validation`, which apply batches through this route or its alias, against a build of the branch
once #438 and #472 have landed. Their smoke steps fail until then, and each is T2-blocked by this issue in turn:
the three wait for each other's fixes, not for each other's T2. Every step passes (ADR 029), or this issue stays
`In progress`.

### 11. Changelog

**Status:** ⬜ Not started

`unreleased.fixed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep, with #469 in
`unreleased.issues`. An API caller sees the change, so whether it also earns a `highlights` entry is decided
when it is written, per `CLAUDE.md`'s changelog rules. Written at *Waiting for release*, after step 10.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ❌ | Applying a batch that does not exist answers `404` with the alias's message | Unit test | `ImportActionEndpointsTests.ApplyBatch_UnknownBatch_Returns404WithTheAliasMessage`, red before step 4 |
| 2 | ❌ | A malformed `batchId` answers `422` naming `batchId`, without calling the service | Unit test | `ImportActionEndpointsTests.ApplyBatch_MalformedBatchId_ReturnsAClearError`, red before step 5 |
| 3 | ❌ | An unknown batch changes nothing: the reseed recommendation stays, no batch is marked applied | Unit test | `SqliteImportActionServiceTests.ApplyBatchAsync_UnknownBatch_DoesNotDismissReseedRecommendation`, red before step 4 |
| 4 | ❌ | A batch that exists with no actions left keeps its current behaviour | Unit test | `SqliteImportActionServiceTests.ApplyBatchAsync_ExistingBatchWithNoActions_KeepsItsCurrentBehaviour` passes before and after step 4 |
| 5 | ❌ | The coordinator's contract is unchanged | Unit test | `ImportActionResolutionCoordinatorTests.TryApplyBatchAsync_NoActionsForBatch_ReturnsNullWithoutInvokingCallback` passes unchanged |
| 6 | ❌ | The documentation states both answers | Live | `Select-String -Path docs/api-endpoints.md -Pattern 'actions/apply.*404'` matches; `Select-String -Path src/Quotinator.Api/Endpoints/ImportEndpoints.cs -Pattern 'batchId.*does not exist|404'` matches inside `ApplyImportActionBatch`'s description |
| 7 | ❌ | `import-and-staged-actions/01` passes, step 8 reading `404` with the action still `Pending` | Live | Step 7's record |
| 8 | ❌ | The Knowledgebase entry is gone, and nothing links it | Live | `Select-String -Path docs/*.md, docs/*/*.md, docs/*/*/*.md, Quotinator.slnx -Pattern 'applying-a-batch-that-does-not-exist-answers-200'` returns nothing; `RepositoryStructureTests` pass |
| 9 | ❌ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors |
| 10 | ❌ | T1: the application starts | Live | Step 9, the developer's confirmation |
| 11 | ❌ | T2 passes: the smoke set plus `import-and-staged-actions/03` and `11`, every step green | Live | Step 10's record |
