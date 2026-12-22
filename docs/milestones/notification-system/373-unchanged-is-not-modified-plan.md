# #373 — An import that re-states identical content reports it as modified

**Status:** In progress (step 9)
**GitHub issue:** #373
**Tiers required:** T1, T2
**Depends on:** [#372](https://github.com/DutchJaFO/Quotinator/issues/372), [#374](https://github.com/DutchJaFO/Quotinator/issues/374). T2 is blocked by #503.
**Blocks:** #372, #302

---

## Dependency notes

#372 for reproduction: a reseed that truncates first can never reach this path. #374 for the T2 runs, which reseed real content. This issue blocks #372's step 6, and #302 behind it.

---

## Next action

**Set back by #503 (2026-11-21): wait for the issues that block T2, then run T2 again.** Under ADR 029 a
failing step in an issue's T2 scope blocks the issue until the issue owning that step lands. This issue's
T2 scope includes the smoke set, in which `database-lifecycle/03` (#468), `import-and-staged-actions/01` (#469) and `14` (#400), `notifications-and-changelog/01` (#472), and `startup-and-degradation/03` (#438) and `06` (#503, after #505 and #506) failed that day.
#438, #469 and #472 reached *Waiting for release* on 2026-12-22 and no longer block; `Depends on:` names what still does.
The T2 record below was written before ADR 029 and stays as the record of that run, not as a pass. The
GitHub Definition of done was set back to match the same day.

---

## Description

`ImportActionPlanner` records a `Modify` action for a row whose resolved value is identical to what is
stored. It already computes the evidence — `effectiveChanged`, the fields that differ under
`FieldMergeResolver.ValuesEqual` — and ignores it when empty. A reseed of unchanged files therefore
reports every quote as updated: `Quote +0 ~732`.

**Two different nothings have to be distinguishable** (developer, 2026-09-02): nothing happened because
there was no content, versus nothing happened because the content already matched. That is what makes a
reseed's purpose legible — re-import to heal deleted or altered content, and see which rows were
already correct.

**A report states what arrived and what became of it** (developer, 2026-09-02): "5 quotes incoming
resulting in 2 new quotes and 3 that were already in the database." Outcome counts alone do not say
that; an incoming count per entity type does.

**Every incoming item is accounted for, of every type** (developer, 2026-09-02): "if cold start says
'7 characters, 13 quotes, etc added' then the reseed should say '7 characters unchanged, 13 quotes
unchanged etc.' … hiding such details would have us chase non-existent bugs."

That widens the defect. Quotes are misreported; **every other entity type is not reported at all.** The
planner's own summary states the design — it emits actions for "the Quote itself and any
*not-yet-existing* Source/Character/Person it references", and every *not-yet-existing*
StageDirection/SoundCue/Conversation. An entity that already exists produces no action, so it appears
nowhere. Measured 2026-09-02 on `quotinator-curated.json`:

| | Reported |
|---|---|
| Cold start | `Character +7, Conversation +4, Person +3, Quote +13, SoundCue +1, Source +7, StageDirection +2` |
| Reseed | `Quote +0 ~13` — and nothing else at all |

The seven Characters, three People and seven Sources were all incoming and all already correct. A
reader has no way to tell that from a reader whose file never mentioned them.

## Cross-check against authoritative sources, 2026-09-02

Per `docs/workflow/process.md`'s Planning step 3. Findings 1 and 4 were wrong in this plan's first
draft and were corrected by the developer — both are recorded as corrections rather than quietly fixed.

1. **ADR 008 applies.** `Unchanged` is added to `ImportActionKind`, an existing persisted enum, so the
   full checklist follows: `Import_Action.ActionType` carries `CHECK (ActionType IN ('Add', 'Modify'))`
   in the baseline and in three migration files, SQLite cannot widen a CHECK in place, so this is a
   table-rebuild migration; the baseline is updated to match in the same commit and both drift tests
   are extended.

   **The first draft argued the opposite** — that an unchanged row is not an action and should be
   counted without being persisted, avoiding the migration. Overruled (developer): "it should be
   traceable as such". A count that exists only in a response cannot be inspected afterwards, and
   tracing what an import did to a row is the point.

2. **No JSON schema covers the report.** `schemas/` describes source files, not API responses. Checked
   rather than assumed.

3. **The counts are enumerated by hand in three places**, all of which CLAUDE.md requires in the same
   commit as the behaviour: the seed log line (`QuotinatorDatabaseInitializer.cs`),
   `docs/api-endpoints.md` twice, and the endpoint `[Description]` attributes.

4. **`NotificationTable` gains no column.** The first draft proposed a third one; overruled (developer):
   "we have metadata for that kind of content". The payload already carries structured detail, and the
   notification's own body is where the summary belongs — *5 incoming, 2 new, 3 already stored*. The
   rendered table stays as it is.

5. **Persisting the kind means no signature change.** `ImportActionReportBuilder` switches on `Status`
   first and consults `ActionType` for `Decided`/`Applied`, so a persisted `Unchanged` needs one new
   arm and nothing else. Had it not been persisted, `PlanAsync` would have had to return a tally
   alongside its actions — a second reason the developer's correction simplifies the change.

6. **The builder silently drops actions that match no arm.** Two `_ => counts` fall-throughs discard a
   row rather than counting it. An `Incoming` count equal to the sum of every outcome bucket makes that
   observable, which is why row 6 asserts the identity rather than just the number.

---

## Steps

**The step order enforces red-first; it is not left to memory.** Step 1 writes every test — unit and
automated — and runs them before any behaviour changes.

**Red and green are per step.** Every step names the rows it owns, re-runs them at the start to observe
them fail, and ends with them passing.

**An exception is not a red.** #372 spent three steps with a row failing on `no such column: Text`
rather than on its assertion, which looks identical for a test asserting the opposite. Read the failure
message of every row, not just its red status.

**This issue's reds are easy to fake.** Most rows assert something is reported as *unchanged*, and a
build reporting nothing at all satisfies that equally well. Every such row carries a control naming
non-zero counts and real entity types.

### 1. Write every test first, and run them red

**Status:** ✅ Done — 13 unit tests red on their own assertions, 4 controls green by design, T2 canary red

**Red:** rows 1 (CHECK constraint), 3 (`ReportsUnchangedNotModified`), 7 (`LeavesNothingPending`),
8 (`ExistingReferencedEntities`), 9 (`ExistingCompositeEntities`), 11–13 (report builder), 14
(`FormatReport`), 15–16 (reseed reporting), 20 (endpoint descriptions), plus the T2 document.

**Green by design:** rows 2, 4, 5, 6, 10 and 17 — controls and guards asserting what must *not* change.
Row 17 in particular: an older payload renders correctly today, because the new DTO fields default to
zero. It guards a regression rather than proving a fix.

**Row 1's red is an exception, and that is correct here** — `CHECK constraint failed: ActionType IN
('Add', 'Modify')`. The test asserts an INSERT succeeds; the exception names the constraint being
widened. Unlike #372's `no such column: Text`, it is not masking a wrong test.

**Row 9's first red *was* the wrong kind and was corrected.** `Single()` on an empty sequence throws
`InvalidOperationException`, which looks identical for a test asserting the opposite. Rewritten to
count first, then read.

**T2 canary, against the post-#372, pre-#373 build.** Both halves of the defect in one output:
`quotinator-curated.json` reports `Quote incoming=0 new=0 modified=13 unchanged=0` and nothing else —
one entity type where its cold start reported seven, and thirteen unchanged quotes counted as modified.
Recorded in the document's own *Canary* section.

Exit condition: every unit test in the verification table exists and **fails on its own assertion**,
and `21-reseed-preserves-existing-data.md`'s unchanged assertions have been run and failed.

**A defect in #308's own test surfaced here, and closing it is part of this step** (developer,
2026-09-02). `NotificationTableTests.PayloadDetail_ForEveryKind_IsSelfDescribing` — #308's verification
row 21 — cannot fail. `PayloadDetail` dispatches on `notification.MetadataKind.Parsed`, and the
`WithTitle` helper never sets it, so `TryDeserialize(null, json)` returns null for every kind and the
table is always empty. The assertion is `Assert.AreEqual(rows > 0, headers > 0)`, which with both zero
is `false == false`. Proven by passing a real, valid `ReseedFileApplied` payload through the helper and
getting zero rows.

**The remedy is full coverage per kind, not a one-line fix to the helper** (developer, 2026-09-02):
"given that we know what metadata kinds we have and which classes are associated we should have
positive and negative tests for these … we need full test coverage for all known variants, because that
will show us red the moment we introduce a new variant that has not been covered."

So each `NotificationMetadataKind` gets both directions, and the set is derived from the enum rather
than listed, so a member added later fails until it is covered. `NotificationMetadataKinds.PayloadTypes`
already holds one entry per member and is itself guarded — the same shape applied one layer up, to what
each kind *renders* rather than to what it deserializes into.

### 2. Add the enum member and its migration

**Status:** ✅ Done — rows 1–2 green

**Start of step:** row 1 red on `CHECK constraint failed: ActionType IN ('Add', 'Modify')`.
**End of step:** both green; the whole `Quotinator.Data.Tests` suite passes apart from rows 11–13,
which are step 5's.

Migration 20, `ImportActionUnchangedMigrations.WidenActionTypeForUnchanged` — a full table rebuild of
`Import_Action`, since SQLite cannot widen an inline CHECK, matching what migrations 15, 17 and 18 did
for the same reason. The copy carries every column straight across and rewrites no value: only the
constraint admits one more member, so every row valid before is valid after. The baseline's own
`CREATE TABLE` was widened in the same commit, which is what rows 1 and 2 hold it to.

**The enum member itself landed in step 1**, not here — the tests naming it could not compile without
it, and a compile error is not a red test. Adding the member alone was safe because nothing wrote
`Unchanged` until step 3; the CHECK would have rejected it if anything had.

`ImportActionKind.Unchanged`, with the ADR 008 checklist in one commit: a table-rebuild migration
widening `CHECK (ActionType IN ('Add', 'Modify', 'Unchanged'))`, the baseline updated to match, and
both schema-drift tests extended — the structural one and the CHECK-constraint one, since
`PRAGMA table_info` does not capture what a constraint accepts.

**Status for an unchanged action is `Applied`.** The row is terminal: nothing to decide, nothing to
write. `Applied` is what routes it to the builder's `ActionType` arm, and it means "this import dealt
with this row", which is true. It is not `Pending` — nobody is waiting on anything.

### 3. Classify an unchanged quote

**Status:** ✅ Done — rows 3–7 green

**Start of step:** rows 3, 7 red on their assertions; 4, 5, 6 green as controls.
**End of step:** all five green, with 121 existing planner tests unaffected.

**This step's own instruction was wrong, and the code says so where it matters.** It read "where
`effectiveChanged` is empty" — but under `Skip`, `resolved` is deliberately set to the *existing*
values, so `effectiveChanged` is empty for every Skip regardless of whether the content matches. Gating
on it would report a genuine disagreement the operator chose to skip as though the file agreed with the
database.

The classification compares **incoming against stored**, over the union of both field sets, through the
same `FieldMergeResolver.ValuesEqual` the Review branch already uses. Whether the file agrees with the
database is not a question any policy changes the answer to.

An unchanged action's status is `Applied`: terminal, nothing to decide, nothing to write, nothing to
reverse.

### 4. Account for every other entity type, which today emits nothing

**Status:** ✅ Done — rows 8–10 green, all 123 planner tests passing

**Start of step:** rows 8 and 9 red on their assertions; row 10 green as its control.
**End of step:** all three green.

**Nine sites, and the code had already named the defect at every one of them.** Each carried the
comment *"Unchanged — silent reuse, same as a natural-key match"* — the behaviour was described
accurately and simply never reported. Source (two branches), Person, Character, Universe, Series,
StageDirection, SoundCue and Conversation, plus the three reference resolvers
(`ResolveSourceAsync`/`ResolveCharacterAsync`/`ResolvePersonAsync`), which emit on the database lookup
rather than per referencing quote — the existing index is what makes that "once per distinct entity",
exactly as it already did for `Add`.

`UnchangedAction` is shared rather than copied per site: nine hand-written copies is how `Series` and
`Universe` would quietly end up shaped differently from `Source`.

**The blast radius was 18 existing tests, not the 8 this section first estimated.** Every
`*_NoActionStaged` / `*_NothingChanged` test in the planner suite asserted "no action of any kind" for
an entity that arrived and matched — true only because such an entity produced nothing at all. Each is
now scoped to exclude `Unchanged`, which preserves exactly what it was written to prove: an `Unchanged`
action stages no change. The assertion reads as its own explanation
(`ActionType.Parsed != ImportActionKind.Unchanged`).

**Estimating it at 8 was the error, and the estimate came from grepping rather than running.** The
eight were the ones failing at the time I looked, which was before the composite planners were
converted.

Source, Character, Person, Series, Universe, StageDirection, SoundCue and Conversation each produce an
action only when they do **not** already exist. An incoming row that matches what is stored is
currently invisible, which is the half of this defect that hides work rather than misdescribing it.
Each emits an `Unchanged` action instead.

**The extra rows are the feature, not its cost** (developer, 2026-09-02). A reseed will write roughly
one action per incoming entity rather than only per new one — hundreds where there were none — and that
is what makes an import auditable after the fact rather than only observable while it runs.

It is also what makes a reseed **safe when the sources change**. Bundled content is refreshed from
upstream; after a refresh the operator needs to see exactly which items the new version added or
altered, distinguished from the ones it left alone. Without a row per incoming entity there is nothing
to distinguish them by, and the operator is left guessing which of their data a reseed touched — which
is the reason to run one at all. #249's auto-purge clears a batch's actions once it applies fully, so
the rows do not accumulate indefinitely.

**Existing behaviour must not shift.** These types are planned as "create if absent"; adding an
`Unchanged` action must not make an absent entity stop being created, nor change the insertion order
that apply-time relies on — a Conversation's lines reference StageDirections and SoundCues planned
before it.

**Eight existing tests assert the behaviour being replaced and change with it** — one more than the two
this section originally named, the rest found by running the suite after the resolvers changed:

`PlanAsync_ExistingSourceCharacterPerson_ReusesRealIds_NoAddActionsForThem`,
`ResolveCharacterAsync_ExistingGlobalCharacter_ReusesRealId`,
`ResolveCharacterAsync_SeriesScopedCrossSourceMatch_ReusesExistingCharacter`,
`ResolveCharacterAsync_ExistingGlobalCharacter_CaseInsensitiveNameMatch_ReusesRealId`,
`PlanAsync_SourceAliasMatches_ResolvesToExistingCanonicalSource_NoSpuriousSourceAdd`,
`PlanAsync_ModifyPathWithTypeMismatch_AliasAppliedBeforeSourceResolution_NoSpuriousSourceCreated`,
`ResolveSourceAsync_ExistingDatedSource_QuoteWithDifferentDate_NoActionStaged`, and
`PlanStageDirectionsAsync_IdMatchFound_NothingChanged_NoActionStaged`.

**Each is scoped, not loosened, and the distinction matters.** Most are named for what they actually
guard — *no spurious Source **Add***, *reuses the real id* — while asserting the far broader "no action
of any kind". That was only ever true because an existing entity produced nothing at all. Scoping each
assertion to the kind its own name claims restores what it was written to prove; it does not weaken it.



`ImportActionPlannerTests.PlanStageDirectionsAsync_IdMatchFound_NothingChanged_NoActionStaged` asserts
`0` StageDirection actions, with the message *"Nothing differs — silent reuse, no action staged"*. That
silent reuse is precisely the defect: the row arrived, matched, and left no trace. It becomes one
`Unchanged` action.


`ImportActionPlannerTests.PlanAsync_ExistingSourceCharacterPerson_ReusesRealIds_NoAddActionsForThem`
asserts `HasCount(1, actions)` — "Only the Quote is new". Under this step it becomes four: the Quote
plus an `Unchanged` for each of Source, Character and Person. Its other half — that the resolved
payload carries the *real* existing ids rather than freshly generated ones — is unaffected and stays.
Named here so the change is a planned consequence rather than a surprise during execution.

### 5. Report what arrived and what became of it

**Status:** ✅ Done — rows 11–14 green

**Start of step:** rows 11–14 red on their own assertions.
**End of step:** all four green.

`Incoming` is counted **before** the outcome switch, not derived after it. That placement is the whole
value: an action reaching neither `_ => counts` arm is still counted as having arrived, so the identity
row 12 asserts stops holding and the dropped row becomes visible. Counting it inside the switch would
have reproduced the same blind spot one line lower.

`EntityTypeActionCounts` gains `Incoming` and `Unchanged`. `Incoming` is every action for that entity
type, so it equals the sum of the outcome buckets — asserted as an identity, which is what exposes the
builder's two `_ => counts` fall-throughs. The seed log line gains both alongside the six it prints by
hand.

### 6. Say it in the notification's own words, and lay its detail out for the new shape

**Status:** ✅ Done — rows 15–19 green

**The message text and the detail layout are both in scope** (developer, 2026-09-02): an unchanged
result is a third thing to display, and neither the sentence nor the table was written with it in mind.

**The message is new text, so it is three files in lockstep.** `UI.en-GB.json`, `UI.nl.json` and
`UI.de.json` all gain the key in the same commit — `TranslationCompletenessTests` fails otherwise, and
a body assembled in English would render half-translated for a Dutch or German reader, which is
exactly what #319 exists to prevent.

**Settled 2026-09-02: the metadata changes, the table does not** (developer). "It is the metadata we
use that would have to be changed, not the notification table."

**No count is ever derived from another.** A proposal to render `Entity / Incoming / Added / Updated`
and leave unchanged as a subtraction was rejected outright, and the reason generalises: "5 incoming, 3
added does not mean 2 are unchanged. It only means 3 were added. The 'missing' 2 could have been errors
in the import that could not be resolved." Blocked, stale, discarded, pending and failed rows all live
in that gap. Every outcome is counted explicitly or it is not reported at all.

So `ReseedEntityCountDto` carries every outcome as an independent figure — `Incoming`, `Added`,
`Modified`, `Unchanged`, `Blocked`, `Pending`, `Discarded` and `Stale` — and
`NotificationTable.PayloadDetail` keeps its `Entity / Added / Updated` columns untouched.

**The last four are recorded even though this branch should never produce them** (developer,
2026-09-02: "any information that tells us what happened during an import/reseed is valuable and helps
us find issues that happen during those actions faster"). A confirmation is written from the clean-apply
path, so `Blocked`/`Pending`/`Discarded`/`Stale` are normally zero — and a non-zero one is exactly the
thing worth finding quickly. Stating them costs four integers; assuming them absent costs a
reader working out why the numbers do not add up.

**The row filter is `Incoming > 0`, not a test over the outcome buckets.** Filtering on outcomes would
drop precisely the rows this issue exists to surface: an unchanged-only breakdown, or one whose entire
content was blocked.

**One consequence has to be handled rather than inherited.** Step 5's filter now admits an
unchanged-only breakdown, which against the unchanged table renders `Quote | 0 | 0` — a row of zeros
that states nothing and reads as a bug. Those rows are omitted from the *rendered table* while
remaining in the *payload*, which is exactly the split this decision draws: the metadata is the
complete record for the API, the log and any audit; the table is a view of what changed; the body
states the totals, unchanged among them.

`ReseedEntityCountDto` gains the fields, and the confirmation's body reads as *N incoming, X new, Y
already stored* rather than *X added and Y updated*. **No new column** in the rendered table — the
payload is the structured detail, the body is the summary.

**A no-op reseed must still confirm each file.** Its breakdown is unchanged-only, so the
`Added > 0 || Modified > 0` filter has to admit it; otherwise the confirmation vanishes exactly when
this issue's whole point is to report it.

**Old notification rows lack the fields and must still render**, deserialising to `0`.

### 7. Update the documented shape

**Status:** ✅ Done — row 20 green

**Row 20's own selector was wrong twice, and each attempt over-matched.** "per-entity-type" also
catches the reset endpoint, which mentions the report without listing its buckets, and `/import`, which
uses the phrase for policy overrides. "blocked" also catches the reset endpoint's "reset blocked only
by that quota". The enumeration's own slash-joined tail — `pending/stale` — appears nowhere else, and a
future description listing the old set still matches it and still fails.

`docs/api-endpoints.md` (both occurrences) and the endpoint `[Description]` attributes, same commit.

### 8. Unblock #372's step 6

**Status:** ✅ Done — found already complete, never marked so. Commit `ad4f3fd3` (2026-09-03, this
issue's own main implementation) rewrote the affected tests as part of landing the behaviour change
itself, rather than as a separate follow-up pass — among them
`Reseed_AgainstCurrentContent_StopsAddingConfirmations` (was `Reseed_...DismissesAlertsForRemovedBatches`-
adjacent duplicate-confirmation checks), `Reseed_EntityTypeThatArrived_IsPresentEvenWhenNothingChanged`
(was `..._IsAbsentFromTheBreakdown`), and `Reseed_LeavesAlertsAlone_BecauseTheirBatchesSurvive` (was
`Reseed_DismissesAlertsForRemovedBatches`) — each stating what is now true, matching this step's own
instruction exactly. Confirmed passing 2026-09-04 as part of the full-solution run. This step's own
status line was simply never updated when the commit landed — the same class of drift this session has
corrected elsewhere.

The ten #302/#303 tests failing on #372's branch were all this behaviour. Each was rewritten to assert
what is now true, stating whether the old form was over-broad or the behaviour changed.

### 9. Run the T2 documents green

**Status:** ❌ Not passed under ADR 029 (set back by #503, 2026-11-21; see *Next action*). Recorded before the set-back: In progress. Both documents have been run live, twice, against a freshly rebuilt image, by
[#374](https://github.com/DutchJaFO/Quotinator/issues/374)'s own step 12, and their `**Fully green after:**`
lines (naming this issue) are removed from both documents in the same commit as this status change.
Every row in this step's own checklist (rows 21–26) is now ✅ except row 27 (T1) — the only row this
issue genuinely cannot close itself, per CLAUDE.md.

**A reseed of the bundled content leaves 22 pending reviews, and that was #374's.** Both documents
reseed real content, so neither could pass end to end until a rule could recognise its own outcome as
already applied. Measured with the fixture that mirrors the bundled manifest: cold start `0` pending,
one reseed `22`, a second `44`. #374 fixed this (its own steps 6–7), and separately found and fixed a
live regression in the confirmation dedup itself that this step's own T2 run surfaced — see #374's own
step 12 for the full account, not repeated here to avoid the two plan docs drifting apart.

**Found by writing the positive test the developer asked for** (2026-09-02): "we always test positive
and negative aspects … we therefore also need a seeding test that does have 0 pending reviews so we
have proof of the positive aspect." The negative fixture has no rule file and can never apply, so it
only ever proved the stuck case stays stuck. The positive one — `Seed_WithAResolvableFile_...`, which
does pass — is what exposed that the ordinary path breaks on the *second* run.

**Live re-run results, 2026-09-04:** `21-reseed-preserves-existing-data.md` steps 1–4 and 6 pass; step 5
cannot execute as written — no `DELETE /api/v1/quotes/{id}` endpoint exists in the current API (a
document defect, quotes are intentionally read-only, not a product regression). `11-clean-reseed-confirmation.md`
steps 1–3, 5, 6 and 8 pass; step 4/7 (no duplicate confirmation) initially failed — traced live to a
Review-policy Modify whose case-only content difference resolved silently forever, fixed by #374, then
re-verified green. One further, distinct, pre-existing gap was found and recorded, not fixed: a Modify
whose full resolution is a genuine no-op is still classified `Modify`, which still produces one
settling (non-repeating) confirmation duplicate per fresh install — filed as
[#377](https://github.com/DutchJaFO/Quotinator/issues/377).

### 10. The four natural-key match paths, which step 4 did not reach

**Status:** ✅ Steps 1–3 done, 2026-09-08 — all four sites restructured, 3949 tests green, 0 warnings.
Step 4 (T1 re-run) is the developer's own action and is all that remains.

**Found by T1** (developer, 2026-09-08: cold start, then reset → reseed → reseed). On the second and
third reseed, `quotinator-seasons.json` reported only `Source`, `Character` and `Quote`; its
`Universe`, `Series` and `Season` lines were absent entirely, and `quotinator-series-universe.json`
likewise dropped `Universe` and `Series`, reporting only `Source`. The entities were matched, not
missing — they simply produced no action, and `FileImportReport` omits an entity type with no actions.

**Step 4 fixed nine of thirteen sites.** Its own text quotes the comment the code carried at each one —
*"Unchanged — silent reuse, same as a natural-key match"* — and then fixed the id-matched branches
while leaving untouched the natural-key branches that comment was comparing them **to**. Four sites,
identical in shape, each resolving an id and `continue`-ing:

| Entity | Site | Natural key |
|---|---|---|
| Person | `PlanPeopleAsync`, `ImportActionPlanner.cs:1456` | Name |
| Universe | `PlanUniverseAsync`, `:1808` | Name |
| Series | `PlanSeriesAsync`, `:1998` | Name |
| Season | `PlanSeasonsAsync`, `:2131` | (SeriesId, Number) |

**This is worse than under-reporting: for three of the four it is silent data loss.** Each site calls
`ExecuteScalarAsync<Guid?>`, which by construction returns an id and nothing else — so no field is ever
compared on this path. `Sql.Season.SelectIdBySeriesAndNumber` selects `Id`; `Sql.Season.SelectExistingById`
selects `Number, Title, Subtitle, SeriesId, CompletenessStatus`. An id-less `seasons[]` entry whose
`title` or `subtitle` changed is therefore not merely unreported — the correction is **discarded**,
silently, on every reseed. The same holds for Series (`universeName`) and Person (`dateOfBirth`/
`dateOfDeath`). Universe alone is benign: its natural key *is* its only field, so nothing can differ.

This is the path `quotinator-seasons.json` always takes, because CLAUDE.md's import-file minimalism
rule correctly forbids it from hand-authoring the deterministic id that would route it elsewhere.

**The design decision, which is the developer's:** the natural-key path currently resolves an id and
stops. Three options —

1. **Emit `Unchanged`.** Smallest change, restores reporting. But it *asserts* nothing changed on a
   path that never compared anything, so it is a claim the code has not earned — and it would leave
   the Season/Series/Person field-drop untouched.
2. **Resolve the id first, then run the one existing comparison block.** Collapses two lookup paths
   into one and fixes reporting and the field-drop together; the duplicate path is the root cause. For
   Person this reverses a boundary #173 recorded deliberately (`"Name/DateOfBirth/DateOfDeath
   correction isn't available on it yet — #173's scope boundary, same as #162's"`), which is not the
   assistant's to reverse.
3. **A distinct classification meaning "matched, not compared."** Honest about what happened, but adds
   a fourth outcome to a set #373 has just finished settling, and still leaves the field-drop.

**Decided (developer, 2026-09-08): option 2, all four — "Person joins the other three; #173's boundary
was never validated."** So the natural-key path resolves an id and then runs the same comparison block
an explicit id already takes, at every site. #173's Person boundary is not carried forward: it was
recorded as a scope limit, never as a validated decision, and nothing rests on it.

**Steps, in order:**

1. Write the four red tests of row 28 — one per site — asserting a second import of identical content
   still names that entity type in the report with an `Unchanged` action. The existing
   `PlanUniverseAsync_ExistingByName_NoActionStaged` and its siblings do **not** cover this: they
   assert `count(non-Unchanged) == 0`, which emitting nothing already satisfies. Row 29's control
   comes with them.
2. Write the three red tests of row 30 — Season `title`/`subtitle`, Series `universeName`, Person
   `dateOfBirth` — each changed on a second import under the same natural key, asserted to reach the
   database. These are the data-loss half and cannot pass under options 1 or 3.
3. Restructure each of the four planners: resolve `matchedId` (explicit id, else natural key) *before*
   the `SelectExistingById` lookup, so one comparison block serves both; delete the trailing
   `matchesByKey → continue` block. The comparison block already populates the index, so the index
   write the deleted block performed is preserved rather than lost.
4. Re-run T1 (developer): reset → reseed → reseed, with every entity type named on every reseed.

**No `SeasonEntryDto` test coverage existed in `ImportActionPlannerTests.cs` at all** (confirmed by
grep, 2026-09-08 — the file had no `Season` reference of any kind). Step 1 therefore added Season's
first planner-level tests along with its `BuildSeasonEntry`/`SeedExistingSeasonAsync` helpers, matching
the existing `BuildUniverseEntry`/`SeedExistingUniverseAsync` pattern. That absence is itself why this
site was never noticed.

**Outcome, 2026-09-08.** Seven tests written red, one control green — the split confirmed before any
production change: all four `..._StagesUnchangedAction` and all three `..._StagesModifyAction` failed,
while `PlanSeasonsAsync_NoMatchAtAll_StagesAddNotUnchanged` passed, so the new assertions could not
have been satisfied by staging `Unchanged` unconditionally.

Each of the four sites now resolves `resolvedId` (explicit id, else natural key) *before* the
`SelectExistingById` lookup and falls into the one comparison block; the trailing
`matchesByKey → continue` is deleted at all four. The index write that block performed is preserved —
the comparison block already writes it, which is why deleting the block loses nothing.

**Two existing Person tests had to change, and neither was a regression.** Both encoded the boundary
this step retired, and each was rewritten to keep the thing it actually proved rather than having its
assertion flipped to pass:

- `..._NoIdMatch_FallsBackToNaturalKey_NoActionStaged` asserted two things at once — no re-keying, and
  nothing staged. The first still holds and is now asserted *directly* (the action targets the existing
  row's id, not the id the file declared), which the old "count == 0" form never actually checked. It
  is renamed `..._StagesAgainstTheExistingIdNotTheFilesOwn`.
- `..._NoIdMatch_DifferingCasing_FallsBackToNaturalKey_NoActionStaged` exists for #216's
  case-insensitivity, and its real claim is "no duplicate **Add**". Narrowed to exactly that, plus a
  row-count control proving the match was real rather than a second insert. Renamed
  `..._StagesNoDuplicateAdd`.

**What T1 should now show:** every entity type named on every reseed, including `Season`, `Series` and
`Universe` on the second and third — the lines that vanished in the 2026-09-08 run.

---

## Verification checklist

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | The migration and the baseline accept the same `ActionType` values | Unit test | `DatabaseInitializerOwnershipTests` CHECK-constraint drift test, extended with `Unchanged` and a rejected value, on both the baseline and the replay path — confirmed passing 2026-09-04 |
| 2 | ✅ | The migration and the baseline produce an identical `Import_Action` schema | Unit test | the structural drift test, extended — a table rebuild is where a column silently changes shape — confirmed passing 2026-09-04 |
| 3 | ✅ | Re-importing identical content classifies the action as unchanged | Unit test | `ImportActionPlannerTests.ReimportingIdenticalContent_ReportsUnchangedNotModified` |
| 4 | ✅ | Its counts are non-zero and name real entity types | Unit test | the control row 3 needs — reporting nothing at all satisfies row 3 without it |
| 5 | ✅ | Genuinely changed content is still `Modify` | Unit test | `ImportActionPlannerTests.ChangedContent_StillReportsModified` — without it, a planner classifying everything as unchanged passes rows 3 and 4 |
| 6 | ✅ | Content absent from the database is `Add`, never unchanged | Unit test | `ImportActionPlannerTests.AbsentContent_ReportsNewNotUnchanged` — the two nothings, told apart |
| 7 | ✅ | An unchanged action needs no decision | Unit test | `ImportActionPlannerTests.ReimportingIdenticalContent_LeavesNothingPending` — status is terminal, not `Pending` |
| 8 | ✅ | An already-existing Source, Character or Person is reported, not omitted | Unit test | `ImportActionPlannerTests.ExistingReferencedEntities_AreReportedUnchanged` |
| 9 | ✅ | The same holds for StageDirection, SoundCue and Conversation | Unit test | `ImportActionPlannerTests.ExistingCompositeEntities_AreReportedUnchanged` |
| 10 | ✅ | An absent entity of those types is still created | Unit test | `ImportActionPlannerTests.AbsentReferencedEntities_AreStillAdded` |
| 11 | ✅ | The report carries an unchanged count | Unit test | `ImportActionReportBuilderTests`, extended — confirmed passing 2026-09-04 |
| 12 | ✅ | `Incoming` equals the sum of every outcome bucket | Unit test | `ImportActionReportBuilderTests.Incoming_EqualsTheSumOfEveryOutcome` |
| 13 | ✅ | An action matching no outcome arm is caught, not dropped | Unit test | same test driven with an action the switch does not match; fails on row 12's identity |
| 14 | ✅ | The seed log prints both new counts | Unit test | assertion over the formatted line — confirmed passing 2026-09-04 |
| 15 | ✅ | A reseed of unchanged files confirms each file once, not twice | Unit test | **Renamed since this row was written:** `DatabaseInitializerTests.Reseed_AgainstCurrentContent_StopsAddingConfirmations` |
| 16 | ✅ | Every entity type the cold start reported is reported again by the reseed | Unit test | `DatabaseInitializerTests.Reseed_ReportsEveryEntityTypeTheColdStartDid` — cold start's seven types for `quotinator-curated.json` reappear as unchanged rather than collapsing to one. This is the row the developer's own reading names: a missing type reads as work that never happened |
| 17 | ✅ | A notification written before this issue still renders | Unit test | `NotificationTableTests` — a payload with no `unchanged`/`incoming` field reads as `0` rather than throwing |
| 18 | ✅ | The new message text exists in all three locales | Unit test | `TranslationCompletenessTests` (existing) — runs as part of the full solution suite, confirmed 0 failures 2026-09-04 |
| 19 | ✅ | The rendered detail accommodates an unchanged result | Unit test | `NotificationTableTests.PayloadDetail_ForEveryKind_IsSelfDescribing` (existing, #308) |
| 20 | ✅ | The documented breakdown matches what is returned | Unit test | assertion over the `[Description]` text — confirmed passing 2026-09-04 |
| 21 | ✅ | The ten #302/#303 tests broken on #372's branch are rewritten to assert what is now true | Test run | Step 8 — done in commit `ad4f3fd3`, confirmed passing 2026-09-04 as part of the full-solution run (see step 8's own text for the specific renamed tests) |
| 22 | ✅ | A live reseed against an up-to-date database reports unchanged | Automated (T2) | `21-reseed-preserves-existing-data.md`, live Docker 2026-09-04 (by #374's own step 12) — `Fully green after` line removed in the same commit |
| 23 | ✅ | #302's document passes end to end | Automated (T2) | `11-clean-reseed-confirmation.md`, same live run — the duplication this row exists to catch was found, traced, and fixed by #374; one further, distinct, pre-existing gap (a no-op Modify still classified `Modify`) was found and recorded, not fixed |
| 24 | ✅ | The T2 assertions go red before they go green | Canary run | Recorded in each document's own Canary section — `21-reseed-preserves-existing-data.md`'s step 3/6 (2026-09-02, pre-#372) and `11-clean-reseed-confirmation.md`'s step 2 (2026-09-01, pre-#302) |
| 25 | ✅ | Build is clean | Build | `dotnet build --configuration Release` → 0 warnings, 0 errors, confirmed 2026-09-04 |
| 26 | ✅ | No regression | Test run | `dotnet test --configuration Release -m:1` → all green, 0 failures, confirmed 2026-09-04 |
| 27 | ✅ | The behaviour is correct on the developer's own machine | Live (T1) | Re-run by the developer 2026-09-08 after step 10 landed. Every repeat reseed now names every entity type that arrived and reports it as already stored — `Universe[... unchanged=7]`, `Series[... unchanged=30]`, `Season[... unchanged=3]` where all three had vanished from the report in the failing run. The row's second clause (no duplicate confirmation) is not observable in this log and is verified separately by `11-clean-reseed-confirmation.md`'s steps 4/7, green 2026-09-04 — see step 9 |
| 28 | ✅ | An entity matched by natural key reports itself rather than vanishing | Unit test | `PlanUniverseAsync_ExistingByName_StagesUnchangedAction`, `PlanSeriesAsync_...`, `PlanSeasonsAsync_ExistingByNaturalKey_...`, `PlanPeopleAsync_ExistingByNameOnly_...` — all four confirmed red 2026-09-08 before the fix, green after |
| 29 | ✅ | That report cannot be satisfied by an entity that was never matched | Unit test | `PlanSeasonsAsync_NoMatchAtAll_StagesAddNotUnchanged` — the positive control row 28 requires. Green throughout, including while row 28's four were red, so it discriminates rather than tracking them |
| 30 | ✅ | A field change on an id-less entry is applied, not discarded | Unit test | `PlanSeasonsAsync_ExistingByNaturalKey_TitleDiffers_StagesModifyAction`, `PlanSeriesAsync_ExistingByName_UniverseNameDiffers_...`, `PlanPeopleAsync_ExistingByNameOnly_DateOfBirthDiffers_...` — all three red before, green after |
| 31 | ✅ | Build is clean and no regression, after step 10 | Build + test run | `dotnet build --configuration Release` → 0 Warning(s), 0 Error(s); `dotnet test --configuration Release -m:1` → 3949 passed, 0 failed, all 10 projects green, 2026-09-08 |
| 32 | ❌ | T2 passes: the smoke set and this issue's own documents, every step green (ADR 029) | Live | Added 2026-11-21 by #503's audit: the earlier T2 record was written while the smoke set held failing steps; see *Next action* |

**Rows 4, 5 and 6 exist because "reports unchanged" is satisfied by reporting nothing.** Row 5 is the
sharpest: a planner classifying *everything* as unchanged would pass rows 3, 4 and 7 perfectly.

**Row 14 is not a forward-compatibility nicety.** #302's confirmations are already written and
persisted on the developer's own database; a payload change that cannot read them is a regression in
reading history.
