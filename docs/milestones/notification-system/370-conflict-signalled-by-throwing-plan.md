# #370 — An expected import conflict is signalled by throwing, once per conflicted row per render

**Status:** In progress (step 8)
**GitHub issue:** #370
**Tiers required:** T1, T2
**Depends on:** #397. T2 is blocked by #503.

---

## Next action

**Set back by #503 (2026-11-21): wait for the issues that block T2, then run T2 again.** Under ADR 029 a
failing step in an issue's T2 scope blocks the issue until the issue owning that step lands. This issue's
T2 scope includes the smoke set, in which `database-lifecycle/03` (#468), `import-and-staged-actions/01` (#469) and `14` (#400), `notifications-and-changelog/01` (#472), and `startup-and-degradation/03` (#438) and `06` (#503, after #505 and #506) failed that day.
#438, #469 and #472 reached *Waiting for release* on 2026-12-22 and no longer block; `Depends on:` names what still does.
The T2 record below was written before ADR 029 and stays as the record of that run, not as a pass. The
GitHub Definition of done was set back to match the same day.

**Written at *Waiting for release*, before the set-back:**

Wait for the release; then the *Released* checklist and the closing comment.

---

## Description

`FieldMergeResolver.ResolveWithDecisions` reports an expected outcome — fields disagree and nobody has
decided — by throwing `UnresolvedFieldConflictException`. Seven call sites catch it as normal flow: six
in `ImportActionPlanner` where a conflict rule covers only some ambiguous fields, and
`SqliteImportActionService.ComputeAmbiguousFields`, which calls the resolver only to read
`ex.FieldNames`. `ComputeAmbiguousFields` runs for every pending row in `GET /import/actions`, so
`/import-review` — which reads that listing and renders twice — throws twice per conflicted row. A
batch export does not call it (step 3).

The decide path throws the same exception for incomplete decisions, alongside three more for conditions
already checked: `ImportActionNotFoundException`, `ImportActionStateException` and
`ImportActionNotDecidableException`. The `DecideImportAction` endpoint and `BulkDecideAsync` catch all
four. `/import-review` decides through `BulkDecideAsync`.

ADR 022 governs the result: a condition the code has already checked is returned as an outcome (rule 1),
and a violated invariant the code built itself still throws (rule 3).

## Impact

1. **It stops the debugger on every occurrence.** With break-on-thrown-exceptions on, a T1 session is
   interrupted by an exception meaning "working as designed" — one measured seeding of a single file
   spanned 54 seconds (19:59:03 → 19:59:57) for that reason.
2. **Every one of these throws is an `Error` line in the container log** since #397, indicating no
   fault — measured on 2026-09-18 as three `UnresolvedFieldConflictException` lines in one run of
   `import-and-staged-actions/01`.

## Decisions

| Source | Governs | Where |
|---|---|---|
| ADR 022 | Checked conditions become outcomes; the planner's self-built invariant stays a throw | Steps 4–6 |
| ADR 016 | The decide outcome is a `Result` type; its cases are an enum in `Quotinator.Data/Enums/` | Step 2 |
| `docs/testing-policy.md` | Global state written once, in `[AssemblyInitialize]` — which is where the thrown-exception recorder subscribes | Step 1 |

## Relation to other issues

- **#409** changes the same two calls — `ComputeAmbiguousFields`' Quote branch and `DecideAsync`'s Quote
  resolution — to pass the case-sensitive field set. Neither blocks the other; it is ordered after this
  issue.
- **#404** (undo's throws) and **#405** (the rest of `BulkDecideAsync`'s catch filter) build on the
  outcome shape this issue introduces. Undo keeps its throws here.

---

## Steps

### 1. A way for a test to see an exception the code caught itself

**Status:** ✅ Done — red against the no-op signatures (the three recording tests failed on their
assertions), green after; `Install()` wired into `Quotinator.Data.Tests` and `Quotinator.Core.Tests`;
build 0 warnings, 0 errors. `Scope_NothingThrown_RecordsNothing` and `Scope_ExceptionThrownOutside_IsNotRecorded`
are controls — they pass against a recorder that records nothing, which is what makes the other three's
red meaningful — so they start green rather than red.

Every "throws nothing" test below asserts on an exception that production code throws and catches
internally, so no assertion on the call can see it — the test would be green before the fix. A
recorder makes it visible:

- `Quotinator.Data.Testing.Diagnostics.ThrownExceptionRecorder`: `Install()` subscribes one handler to
  `AppDomain.FirstChanceException`; `Begin()` opens a scope backed by an `AsyncLocal`, and the scope's
  `Thrown` lists every exception thrown on that logical flow while it is open.
- `Install()` is called from `[AssemblyInitialize]` in `Quotinator.Data.Tests` and
  `Quotinator.Core.Tests` — the one place the testing policy allows global state to be written.
- It records; it never logs, rethrows or swallows, so it changes nothing about the code under test.

Red first like everything else: signatures, then `ThrownExceptionRecorderTests` run red, then the
implementation.

### 2. Add the signatures only

**Status:** ✅ Done — every shape below in place, behaviour unchanged: build 0 warnings, 0 errors, and
`Quotinator.Data.Tests` (1,375), `Quotinator.Core.Tests` (1,685) and `Quotinator.Api.Tests` (950) all
pass. `ResolveEarlyRule` takes the blended existing map already built, so a test can hand it an
inconsistent one — the construction itself stays in `PlanAsync`. Adding `ImportActionPlanner.cs` and
`SqliteImportActionService.cs` to the IDE0090 list surfaced their target-typed `new` warnings, cleared by
`dotnet format` in one pass.

Per `docs/testing-policy.md`'s *Red first means signatures first* — shapes only, no behaviour:

- `FieldMergeResult` gains `IReadOnlyList<string> UnresolvedFields`, always populated. The resolver
  still throws until step 4.
- `ImportActionDecideOutcome` in `Quotinator.Data/Enums/`: `Decided`, `NotFound`, `AlreadyResolved`,
  `NotDecidable`, `UnresolvedFields`.
- `ImportActionDecideResult` in `Quotinator.Data.Import` (ADR 016's `Result`): the outcome, the
  unresolved field names, the action's entity type and its current status, and `Describe()` — the text
  a bulk-decide row error carries for a non-`Decided` outcome.
- `IImportActionCoordinator.DecideAsync` and `IImportActionService.DecideAsync` return
  `Task<ImportActionDecideResult>`; their bodies are unchanged apart from returning `Decided`.
- `ImportActionPlanner.ResolveEarlyRule` — the early-rule resolution moved into an `internal static`
  method taking its inputs, body unchanged, so step 6's invariant can be proven directly.

### 3. Write every test and confirm each is red

**Status:** ✅ Done — 25 unit tests red against step 2's signatures, each for its own reason: the
recorder saw `UnresolvedFieldConflictException` thrown, the outcome was wrong, or the endpoint answered
`204`. Five start green as controls: `ResolveWithDecisions_NothingAmbiguous_ReportsNoUnresolvedFields`,
`ResolveEarlyRule_EveryFieldResolved_ReturnsMergedFields`, `DecideAsync_AllFieldsDecided_ReturnsDecided`
(step 2 already returns `Decided`), `ImportActionDecideResultTests.Describe_Decided_IsEmpty`, and
`ExportBatchAsync_PendingModifyConflicts_ReportsAmbiguousFieldsWithoutThrowing`.

**The export never threw.** `ExportBatchAsync` builds its rows from the stored fields and never calls the
resolver, so the issue's claim that a batch export throws is wrong — its test is a control, and the
canary below confirms it (the export added no line).

**The natural-key Source site needed a different second field.** That branch only ever matches a row
whose date is equal or empty, so a date can never be ambiguous there; the test makes `seriesId` and
`seasonId` differ instead, with the rule covering only `seriesId`.

**One test beyond the issue's table:** `ImportActionDecideResultTests.Describe_EachOutcome_MatchesTheMessageItReplaces`,
the check that every row-error text is the one the exception carried (requirement 4).

**Canary:** `import-and-staged-actions/28` against an image built from `ef561186` — `before=0`,
`after=8`: three `UnresolvedFieldConflictException` from the listing, three from the review page's
render, and the refused decide's twice under one id. Every other expectation held. The run also found
the document reading the export's JSON array as one element in PowerShell 5.1; corrected and re-run.
Container, image and worktree removed.

Every row of the verification checklist, written against step 2's signatures and run red. The tests
that assert today's throws are rewritten, not kept alongside — they encode the behaviour this issue
removes:

- `FieldMergeResolverTests` — the three `…_Throws…` tests.
- `ImportActionResolutionCoordinatorTests` — `DecideAsync_UnknownId_…` and `DecideAsync_AlreadyAppliedAction_…`.
- `SqliteImportActionServiceTests` — `DecideAsync_NonQuoteAction_…`, `DecideAsync_UnknownId_…`,
  `DecideAsync_AmbiguousFieldLeftUndecided_…`.
- `ImportActionNotDecidableExceptionTests` becomes `ImportActionDecideResultTests`, keeping its assertion
  that the not-decidable text names no specific entity type.
- `ImportActionEndpointsTests.DecideAction_*` — `FakeImportActionService` returns results instead of
  throwing, and each test keeps asserting exactly what it asserts today.

The automated document is run against a canary built from the commit before this issue's first code
commit, which already contains #397: it must log one thrown `UnresolvedFieldConflictException` per
conflicted row per read. Container, image and worktree are removed afterwards.

### 4. Report unresolved fields instead of throwing

**Status:** ✅ Done — landed with steps 5 and 6 in one change: once the resolver stops throwing, the
decide path would otherwise read incomplete merged fields, and deleting the exception type forces every
use of it to change at once.

`ResolveWithDecisions` returns the unresolved names in `UnresolvedFields`, and
`UnresolvedFieldConflictException` is deleted. The six planner fall-through sites test
`UnresolvedFields.Count == 0` where they caught the exception, and `ComputeAmbiguousFields` returns
`UnresolvedFields` directly.

The Universe site (`PlanUniverseAsync`) cannot reach the throw: a Universe has one field, so a rule that
decides anything decides everything. It reads the result like the others, and has no red test of its
own.

### 5. Return an outcome from the decide path

**Status:** ✅ Done — the unresolved check still runs before the coordinator's state check, so a request
that is both incomplete and against an applied action answers as it did. `DecideAsync_AlreadyAppliedAction_…`
at service level had been built on an Add action, which has no existing value to decide against; it now
decides and applies a Modify first, and was re-run red against step 3's code (`ImportActionStateException`)
before passing. The interface's decidable-types summary, which still read "Quote, and Source Modify", now
names all nine.

**Found, not fixed here:** deciding a Quote *Add* action dereferences a missing existing value and throws
`ArgumentNullException` — pre-existing, and reachable because #378 can hold an Add for review. A bug of
its own, filed as [#410](https://github.com/DutchJaFO/Quotinator/issues/410).

The coordinator returns `NotFound`/`AlreadyResolved` where it threw. `SqliteImportActionService.DecideAsync`
returns the coordinator's non-`Decided` result unchanged, `NotDecidable` where it threw, and
`UnresolvedFields` after each of its nine resolver calls when any field is left.

`DecideImportAction` maps each outcome to the status and localised message its catch block produces
today. `BulkDecideAsync` reports each non-`Decided` result as a row error carrying `Describe()`; its
catch filter keeps only what #405 converts. `ImportActionNotDecidableException` is deleted.
`ImportActionNotFoundException` and `ImportActionStateException` stay, since undo still throws them
until #404.

### 6. Keep the planner's one invariant throw

**Status:** ✅ Done

`ResolveEarlyRule` supplies both sides of every undecided field itself, so no field can be left
unresolved there. An unresolved field would be a bug in that construction, which no caller can respond
to — ADR 022 rule 3 — so it throws `InvalidOperationException`, the one throw this issue keeps.

### 7. Build and run the full suite

**Status:** ✅ Done — 4,134 tests passed across 11 projects, 0 warnings, 0 errors. The first run failed
one guard: `28`'s header named its setting instead of a profile, corrected to `Fresh` (the setting is in
its Preconditions, as other documents do).

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`,
both 0 warnings, 0 errors.

### 8. T2 pass

**Status:** ❌ Not passed under ADR 029 (set back by #503, 2026-11-21; see *Next action*). Recorded before the set-back: ✅ Done — 2026-09-18, against an image built from `b3fa0fce`.

| Document | Result |
|---|---|
| `import-and-staged-actions/28-review-throws-nothing` | Pass — `before=0`, `after=0`; three rows reporting `quoteText`, three export rows, review page `200`, empty decide refused `422` naming `quoteText` |
| `import-and-staged-actions/01` | Pass — `202`, decide/undo/apply, one `Applied` group of 2; **0 exceptions**, where the #397 run logged three `UnresolvedFieldConflictException` |
| `import-and-staged-actions/20` | Steps 1–5, 7 and 9 pass; 6 and half of 8 cannot be reached — see below |
| `import-and-staged-actions/25` | Behaviour passes (`AlreadyReported=2`, `Modify=1`); its step 4–5 counts print empty — see below |
| `import-and-staged-actions/26` | Pass — `1 → 2` |
| `import-and-staged-actions/27` | Pass, every step, driven in a browser |
| `api-surface/01`, `/02` | Pass, 0 exceptions |
| `import-and-staged-actions/19`, `/14` (1–4, 6) | Pass, 0 exceptions before `/14`'s own stop |
| `database-lifecycle/03` | Pass |
| `notifications-and-changelog/01`, `/07` | Pass; `/01` driven in a browser |
| `startup-and-degradation/03` | Pass, 0 exceptions |

**Step 9 of `/20` is this issue's own path through the UI**: the review page's **Take incoming** goes
through `BulkDecideAsync`. The batch reached `Applied`, the stored text became the incoming text, the
alert read `resolved`, and nothing was thrown.

**Every exception line is accounted for, and none is `UnresolvedFieldConflictException`:** two
`SocketException` per stop or restart (the listening ports); the WebSocket `OperationCanceledException`
and a stale-cookie `CryptographicException`/`AntiforgeryValidationException` in the browser-driven
documents; and in `/20` step 7 the read-only mount's `IOException`, `SqliteException` and
`CryptographicException` — the known `/data/keys` defect that step documents as pre-existing.

**Found in documents this issue does not own:**

- `/20` step 6 expects three alerts with one `obsolete`. Since #372 a reseed no longer truncates a
  batch and since #376 an already-reported conflict is not re-staged, so no alert can become obsolete;
  step 8's "No longer applicable" half is unreachable for the same reason. Step 7 also destroys
  `qt-review-20` before steps 8 and 9 drive it; run here as 1–6, 8, 9, then 7.
- `/25` steps 4 and 5 print empty counts: `.Count` on a single unrolled object in PowerShell 5.1, the
  pitfall `/20` itself warns about. Both documents are filed as
  [#411](https://github.com/DutchJaFO/Quotinator/issues/411).
- Deciding a Quote **Add** action answers `500` with `ArgumentNullException`, reproduced twice on this
  image; a Modify on the same container answers `422`. Pre-existing — filed as
  [#410](https://github.com/DutchJaFO/Quotinator/issues/410).

Against a fresh build of the branch: the designated smoke set, this issue's
`import-and-staged-actions/28-review-throws-nothing.md`, and the documents that list or decide staged
actions — `import-and-staged-actions/01`, `/20`, `/25`, `/26` and `/27`. Each container's log is read for
`[Runtime - Exception]` lines before it is removed, and every line is triaged.

### 9. T1 pass

**Status:** ✅ Done — 2026-09-19, the developer's Visual Studio run: the application started and reached
ready, upgrading a Data v3 / App v5 database to Data v22 / App v9.

**Found during the T1 runs, filed elsewhere:**

- A reseed on that upgraded database held 15 Quote actions for review that the rule files already
  decide; a reset database holds none. Identical on images built before and after this issue's code, so
  not introduced here — filed as [#412](https://github.com/DutchJaFO/Quotinator/issues/412).
- The first start's NikhilNamal17 download ran out its 60 s connect timeout; the second start fetched it
  in 437 ms. Recorded in the Knowledgebase entry for cancelled transport connections; cause not yet
  established.
- The #279 announcement shows as Expired after the upgrade — a 1.8.3 row keeps the 30-day expiry that
  version applied — and its body is one unbroken paragraph. Filed as
  [#413](https://github.com/DutchJaFO/Quotinator/issues/413).
- One `ObjectDisposedException` on a `NetworkStream`, at a moment the application's only outgoing client
  made no request. Not identified; the logged first-chance stack holds only the throwing frame.

---

## Process gap check

**Rules that existed and were not followed** — behavioural, no document change:

- `sed`, `grep`, `head` and `tail` run in a shell while following up T1 — ADR 010.
- T1 was given a review check on top of the startup it exists for — `docs/release-verification.md`,
  "T1 confirms the thing still starts".
- The source-download timeout was probed per address family, a line #325's revert had already closed:
  the application never resolves addresses itself.

**Genuine gaps:** none found.

---

## Verification checklist

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | A test can see an exception the code threw and caught itself | Unit test | `ThrownExceptionRecorderTests.Scope_ExceptionThrownAndCaughtInside_IsRecorded`, `…Scope_NothingThrown_RecordsNothing`, `…Scope_ExceptionThrownOutside_IsNotRecorded`, `…Scope_ExceptionThrownAfterAnAwait_IsRecorded`, `…Scopes_OnConcurrentFlows_RecordOnlyTheirOwn` |
| 2 | ✅ | The resolver reports unresolved fields instead of throwing | Unit test | `FieldMergeResolverTests.ResolveWithDecisions_AmbiguousFieldNoDecision_ReportsFieldName`, `…_AmbiguousFieldsNoDecision_ReportsEveryAmbiguousFieldName`, `…_FieldInCaseSensitiveSet_DiffersOnlyByCase_ReportsFieldName`, `…_NothingAmbiguous_ReportsNoUnresolvedFields`, `…_AmbiguousFieldNoDecision_ThrowsNothing` |
| 3 | ✅ | `UnresolvedFieldConflictException` and `ImportActionNotDecidableException` no longer exist | Live | `git grep -n -e UnresolvedFieldConflictException -e ImportActionNotDecidableException -- src tests` prints nothing and exits 1 |
| 4 | ✅ | The planner's fall-through sites stage Pending and throw nothing | Unit test | `ImportActionPlannerTests.PlanAsync_ReviewPolicy_RuleCoversOnlySomeChangedFields_StagesPendingWithoutThrowing`, `…PlanSourcesAsync_RuleCoversOnlySomeChangedFields_StagesPendingWithoutThrowing`, `…PlanSourcesAsync_ByNaturalKey_RuleCoversOnlySomeChangedFields_StagesPendingWithoutThrowing`, `…PlanSeriesAsync_RuleCoversOnlySomeChangedFields_StagesPendingWithoutThrowing`, `…PlanSeasonsAsync_RuleCoversOnlySomeChangedFields_StagesPendingWithoutThrowing` |
| 5 | ✅ | Listing and exporting report ambiguous fields and throw nothing | Unit test | `SqliteImportActionServiceTests.GetPagedAsync_PendingModifyConflicts_ReportsAmbiguousFieldsWithoutThrowing`, `…ExportBatchAsync_PendingModifyConflicts_ReportsAmbiguousFieldsWithoutThrowing` |
| 6 | ✅ | The coordinator's decide returns not-found and already-resolved, throwing nothing | Unit test | `ImportActionResolutionCoordinatorTests.DecideAsync_UnknownId_ReturnsNotFoundWithoutThrowing`, `…DecideAsync_AlreadyAppliedAction_ReturnsAlreadyResolvedWithoutThrowing` |
| 7 | ✅ | The service's decide returns every outcome, throwing nothing | Unit test | `SqliteImportActionServiceTests.DecideAsync_UnknownId_ReturnsNotFoundWithoutThrowing`, `…DecideAsync_AlreadyAppliedAction_ReturnsAlreadyResolvedWithoutThrowing`, `…DecideAsync_NonQuoteAction_ReturnsNotDecidableWithoutThrowing`, `…DecideAsync_AmbiguousFieldLeftUndecided_ReturnsUnresolvedFieldNamesWithoutThrowing`, `…DecideAsync_AllFieldsDecided_ReturnsDecided` |
| 8 | ✅ | The endpoint's responses and the bulk-decide row errors are unchanged | Unit test | `ImportActionEndpointsTests.DecideAction_UnknownId_Returns404`, `…DecideAction_AmbiguousFieldUnresolved_Returns422WithFieldNames`, `…DecideAction_AlreadyResolved_Returns422`, `…DecideAction_NotDecidable_Returns422`, `SqliteImportActionServiceTests.BulkDecideAsync_AmbiguousFieldLeftUndecided_ReportedAsRowErrorWithoutThrowing`, `ImportActionDecideResultTests.Describe_NotDecidable_DoesNotNameASpecificEntityType` |
| 9 | ✅ | The planner's early-rule invariant throws when violated, and only then | Unit test | `ImportActionPlannerTests.ResolveEarlyRule_FieldLeftUnresolved_ThrowsInvalidOperationException`, `…ResolveEarlyRule_EveryFieldResolved_ReturnsMergedFields` |
| 10 | ✅ | Listing, exporting, rendering the review page and an undecided decide throw nothing in a running container, while every conflicted row still reports its ambiguous fields | Live (T2) | `automated-testing/import-and-staged-actions/28-review-throws-nothing.md` passes on this branch's build, and fails on the canary from step 3 with one thrown line per conflicted row per read |
| 11 | ✅ | No regression | Live | `dotnet test --configuration Release --verbosity normal -m:1` — all pass, 0 warnings, 0 errors |
| 12 | ❌ | T2 passes: the smoke set and this issue's own documents, every step green (ADR 029) | Live | Added 2026-11-21 by #503's audit: the earlier T2 record was written while the smoke set held failing steps; see *Next action* |

### The automated document

`import-and-staged-actions/28-review-throws-nothing.md` owns its input and never stops its container:

1. A container with `Quotinator__IncludeDefaultSources=false`, so nothing is seeded that the test did
   not write.
2. Import a base file of three quotes, then a file re-stating the same three ids with different text
   under `review` — three Pending conflicts.
3. Count `[Runtime - Exception]` lines: zero.
4. List the batch's pending actions — every row reports `quoteText` as ambiguous (the positive control:
   the code path ran). Export the batch. `GET /import-review`, whose server render reads the same
   listing. `POST …/decide` with `{}` for one row — `422` naming `quoteText`.
5. Count again: still zero.
