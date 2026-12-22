# #420: Generating conflict rules answers an unhandled 500 when a rule file holds two rules for one entity

**Status:** In progress (step 16)
**GitHub issue:** #420
**Tiers required:** T1, T2
**Depends on:** none. T2 is blocked by #503. #347's steps are excepted for this milestone by #503's decision I.

---

## Next action

**Set back by #503 (2026-11-21): wait for the issues that block T2, then run T2 again.** Under ADR 029 a
failing step in an issue's T2 scope blocks the issue until the issue owning that step lands. This issue's
T2 scope includes the smoke set, in which `database-lifecycle/03` (#468), `import-and-staged-actions/01` (#469) and `14` (#400), `notifications-and-changelog/01` (#472), and `startup-and-degradation/03` (#438) and `06` (#503, after #505 and #506) failed that day, and `import-and-staged-actions/16` (#347), which it ran; under the stop rule its step 4, which row 17 cites, is never reached.
#438, #469 and #472 reached *Waiting for release* on 2026-12-22 and no longer block; `Depends on:` names what still does.
The T2 record below was written before ADR 029 and stays as the record of that run, not as a pass. The
GitHub Definition of done was set back to match the same day.

**Written at *Waiting for release*, before the set-back:**

**All 16 steps are done and all 20 verification rows are ✅.** T1 passed on both the upgraded and the
fresh path, T2's scope passed with three steps blocked on other issues and recorded as such, and the
changelog entries are in `unreleased`. What remains is the release itself: this issue closes once the
version carrying it ships, per `issue-closure.md`'s two-gate rule.

**Build and the full-solution `-m:1` run are clean on the developer's own machine**, 2026-10-06:
`0 Warning(s)  0 Error(s)` from both, and **4517 tests across all 11 projects passed, with none failed
and none skipped** (`Quotinator.Core.Tests` 1737, `Quotinator.Api.Tests` 1474, `Quotinator.Data.Tests`
1193, the remaining eight 113 between them). Every unit test named in the Verification table was
confirmed by its own `Passed <name>` line in that run, not inferred from the absence of a failure.

**The eight failures recorded earlier were environmental and do not reproduce here.** They came from a
cloud run, not this repository's own machine: Windows path-separator expectations, and three tests whose
precondition is a file or directory that cannot be removed, which cannot be established as root. All
eight pass on Windows. Nothing about them was ever a finding about this issue's code, and the cloud
environment cannot verify this suite.

Nothing else is outstanding: shape A is decided (developer, 2026-10-04, recorded in ADR 023), the
cross-check against the authoritative sources is done, and every finding it produced is settled in
*Scope changes* below rather than left open.

**One of those findings corrects the issue body**, and is the reason steps 2 and 8 read as they do: the
issue's point 2 specifies `JsonElement?` for the per-field recorded value on the grounds that it keeps
"recorded as null" distinguishable from "not recorded at all". Measured against .NET 10, it does not —
`JsonElement?` collapses both to `HasValue == false`. The type is a non-nullable `JsonElement`, which
distinguishes all three states. See *Scope changes* for the measurement and the second defect it
exposed on the write path. **The issue body's point 2 is corrected in the closing comment**, not
silently diverged from.

---

## What this fixes

`POST /api/v1/import/rules/conflict/generate` answers an unhandled `500` for the NikhilNamal17 source,
because `ConflictRuleGenerator.Merge` keys a dictionary on entity id over a file that names one entity
twice. The duplicate entry is the symptom. The cause is that `incomingRecord` is recorded per entry but
read per governed field, so two rules authored in separate sittings against a mutating incoming side
cannot share one snapshot, and a curator reaches for a second entry. This issue moves the recorded
incoming value to the field that it governs, which is the only change that makes one entry per entity
expressible for Mr. Robot at all.

Three places currently disagree about whether one entity may carry two entries, and none of them is
tested: the schema and `ConflictResolutionRule`'s XML doc say one entry per entity, `ConflictRuleLookup`
tolerates any number keyed on entity id plus field, and `Merge` rejects it by throwing.

---

## Steps

### 1. Write ADR 023

**Status:** ✅ Done, 2026-10-04 — [023-one-conflict-rule-entry-per-entity.md](../../architecture-decisions/023-one-conflict-rule-entry-per-entity.md),
indexed in `docs/architecture-decisions/README.md` and registered in `Quotinator.slnx`. Its rule 3 carries
the three-state requirement and rule 4 the `WhenWritingDefault` attribute, so the type and the write-path
defect both have a decision behind them rather than only a plan step.

One entry per entity stays the contract, and the recorded incoming value moves from the entry to the
field it governs. Records the rejected alternative (several entries per entity become the supported
shape) and why: it is the smaller change, but it accommodates the symptom while leaving a per-entity
snapshot that is read per field, and it makes "which entry does a newly generated field join" an
arbitrary choice.

The ADR also records the **three-state requirement** on the recorded value — a value, an explicit
`null`, and no recorded value at all are three different things, and the third must keep degrading to
`Stale` — because that requirement is what fixes the C# type, and a later reader changing the type
without it would reintroduce the defect *Scope changes* measured. 023 is the next free number
(022 is the highest in `docs/architecture-decisions/`).

Add it to the index in `docs/architecture-decisions/README.md` in the same commit, per
`docs/workflow/issues.md`. Context and effective result only, no history of this session.

This and the plan doc land in their own commit, separate from code, per `process.md`.

### 2. Extend the schema and the model with the per-field recorded value

**Status:** ✅ Done, 2026-10-04 — `recordedIncomingValue` on `fields[]` (required, no `type` constraint)
and `ConflictResolutionFieldRule.RecordedIncomingValue` as a non-nullable `JsonElement` carrying
`[JsonIgnore(WhenWritingDefault)]`. Build clean: 0 warnings, 0 errors. `RuleFiles_ConformToSchema` is red
exactly as designed — every `fields[]` item across the four files reports
*Required properties ["recordedIncomingValue"] are not present*, and nothing else. Confirmed by reverting
the schema alone and re-running: green before, red after, so the validator's additional
`resolution`/`customValue` lines are its own subschema-evaluation verbosity on an
already-invalid document, not a second violation. Turns green in step 9.

`schemas/conflict-resolution-rules.schema.json`: each `fields[]` item gains a required recorded incoming
value, and `incomingRecord`'s description is reworded to documentation only, the standing
`existingRecord` already has. The new property needs **no `type` constraint** — a recorded value is
legitimately a string, `null`, or an array (`genres`) — and it has to be declared explicitly, since
`fields[]`'s item schema sets `additionalProperties: false` and would otherwise reject it.
`ConflictResolutionRule`'s and `ConflictRuleLookup`'s XML docs lose the claim that `incomingRecord` is
read by the matching logic (`ConflictResolutionRule.cs:44`, and `ConflictRuleLookup`'s own `<remarks>`).

`ConflictResolutionFieldRule` gains the matching property as a **non-nullable `JsonElement`, not
`JsonElement?`** — corrected from the issue body's point 2, which has the right requirement and the
wrong type for it. Measured on .NET 10 (*Scope changes* carries the probe and its output):

| In the file | `JsonElement?` | `JsonElement` |
|---|---|---|
| property absent | `HasValue == false` | `ValueKind == Undefined` |
| `"…": null` | `HasValue == false` — **indistinguishable** | `ValueKind == Null` |
| `"…": "2017"` | `HasValue == true`, `String` | `ValueKind == String` |

`JsonElement?` fails the one requirement it was chosen for. The non-nullable form distinguishes all
three, and matches `ExistingRecord`/`IncomingRecord`, which are already non-nullable `JsonElement`.

It carries `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]`, which is not cosmetic and
is step 8's subject: without it the write path throws.

Required by the schema, `Undefined`-able in C#: a bundled or generated file always carries it, and a
hand-written file that omits it still degrades to `Stale`, which is the behaviour
`TryResolve_GovernedFieldMissingFromIncomingRecord_ReportsStale` already asserts.

`SourceDataIntegrityTests.RuleFiles_ConformToSchema` goes red here, by design, and turns green in step 9.

### 3. Write the new tests and confirm them red

**Status:** ✅ Done, 2026-10-04 — **11 red, each on its own assertion or its own exception**, with the
rest of every touched suite still green. Build clean, 0 warnings.

**Independently re-verified 2026-10-06**, by running these eleven against a worktree at `634ce30a`,
the commit that added them before any fix: all eleven fail there, on the causes named below. The
worktree was removed afterwards. This is what the Definition of done's *red before the fix* box rests
on, rather than on the recollection of the session that wrote them.

| Test | Red because |
|---|---|
| `TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale` | `AreEqual(Stale, outcome)` |
| `TryResolve_TwoFieldsWithDifferentRecordedIncomingValues_EachJudgedAgainstItsOwn` | `AreNotEqual(Stale, dateOutcome)` |
| `TryResolve_FieldRecordingExplicitNull_IsJudgedAgainstNull` | `AreEqual(AlreadyApplied, outcome)` |
| `Generate_RecordsEachFieldsOwnIncomingValue` | `InvalidOperationException` — `.GetString()` on an `Undefined` element |
| `Generate_RecordedIncomingValueForGenres_IsAnArray` | `ValueKind` is `Undefined`, not `Array` |
| `Merge_NewFieldCarriesItsOwnRecordedIncomingValue` | `InvalidOperationException`, same cause |
| `Merge_ExistingFileNamesOneEntityTwice_ReportsTheDuplicateInsteadOfThrowing` | `ArgumentException: An item with the same key has already been added` |
| `Merge_ExistingFileNamesOneEntityTwiceDifferingOnlyByCase_IsStillADuplicate` | the same `ArgumentException` |
| `RuleFiles_NameEachEntityAtMostOnce` | nikhilnamal17 names one id twice |
| `RuleFiles_ConformToSchema` | from step 2 |
| `GenerateConflictRuleFile_ExistingFileNamesOneEntityTwice_Returns422` | 500, from the same `ArgumentException` reaching the endpoint |
| `ConflictRuleDocuments_StateTheOneEntryPerEntityContract` | `docs/api-endpoints.md` is silent (step 12) |

**The two duplicate tests and the endpoint test reproduce the issue's reported "Actual behaviour"
exactly** — `ArgumentException: An item with the same key has already been added. Key: …` — so the
defect is now pinned by a unit test and by an endpoint test, not only by a live run.

**Two tests are controls/guards, not reds, and are recorded as such rather than counted above:**

- `Merge_ExistingFileNamesEachEntityOnce_IsMerged` — green by design, proving the duplicate check does
  not fire on a file that merely has several entities.
- `GenerateConflictRuleFile_ExistingFieldHasNoRecordedValue_RoundTripsWithoutInventingNull` — **green
  already**, because step 2 shipped `[JsonIgnore(WhenWritingDefault)]` together with the property, so
  the write-path defect never existed in a committed state. It was proven failable rather than assumed
  so: removing the attribute turns it red on its *status code* assertion, i.e. the endpoint answering a
  500 from `InvalidOperationException` — the predicted write-path defect, demonstrated live through the
  real endpoint, then the attribute restored. Step 8 is therefore already satisfied by step 2 and
  carries no separate code change.

**Scope note — the `Merge` signature moved here from step 6.** The duplicate tests cannot compile
without an outcome type to assert on, so `ConflictRuleMergeResult`
(`src/Quotinator.Core/Database/ConflictRuleMergeResult.cs`, `Result` per ADR 016) and `Merge`'s new
return type land here, with the body unchanged — this project's established "red against the
signatures" pattern, so each test fails on behaviour rather than on compilation. Its four existing
`Merge` tests and the endpoint's one call site were updated to the new shape; the endpoint's
`mergeResult.File!` carries a comment naming step 7 as what replaces it.

**Three tests beyond the Verification table were added** where writing the listed ones showed the
assertion was incomplete: the `genres` array shape, the case-variant duplicate (`Merge`'s dictionary was
already `OrdinalIgnoreCase`, so a case-variant pair threw exactly as an exact one did), and the
each-entity-once control.

Every test named in the Verification table that does not yet exist, confirmed red against the code as it
stands after step 2, before any behaviour changes. Step 2 supplies the property the tests need to
compile; nothing reads it yet, so each new test fails on the behaviour rather than on compilation.

`TryResolve_GovernedFieldMissingFromIncomingRecord_ReportsStale` is rewritten as
`TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale`: the same statement, asserted through the
absent per-field value rather than an empty `incomingRecord`.

### 4. Migrate the existing rule fixtures

**Status:** ✅ Done, 2026-10-04, together with step 5 as planned. Every fixture migrated; the counts the
plan estimated held. `ConflictRuleLookupTests` 26/26 green, `ImportActionPlannerTests` 196/196 green.

**Done with a throwaway `.csx` in the scratchpad, not by hand and not with Python or `sed`** (ADR 010 —
see *Scope changes* for the compliance slip this issue corrected). It injects a recorded value only
where a field rule has none *and* the enclosing fixture's `IncomingRecord` is a plain JSON literal
carrying that field; anything else it leaves alone and reports, so a fixture needing reasoning surfaces
instead of being rewritten. 19 injected in `ConflictRuleLookupTests` (3 already had one), 32 in
`ImportActionPlannerTests`, with **no notes for the first file at all** — the transformation really was
pure transcription there.

**Two things the script got wrong, both caught by reading its diff rather than by a green run:**

1. **It first emitted `Record("""" + raw + """")`, a raw string literal, which silently ate the JSON.**
   `""""1975""""` is a *4-quote-delimited* raw string whose content is `1975`, so a recorded `"1975"`
   became the number `1975` — which still compared equal by `GetRawText`, so the tests passed while the
   data was wrong — and `"Star Wars"` became `Star Wars`, which is not valid JSON at all. Fixed to emit
   an escaped regular string (`Record("\"1975\"")`) and re-run from a backup.
2. **It transcribed a value into `TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale`**, whose
   whole subject is having none — its red fixture deliberately carries the field in `IncomingRecord`, so
   the script dutifully copied it and defeated the test. Reverted by hand, with a comment at the fixture
   saying why the absence is deliberate.

**One plan claim was wrong and is corrected here:** step 4 as written listed
`TryResolve_GovernedFieldMissingFromExistingRecord_IsNotStale` as a deliberate negative that keeps no
recorded value. It needs one. That test asserts an absent *existing* record does not cause staleness, so
its incoming side has to be fresh — with no recorded value it resolves `Stale` and the test fails. Only
`TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale` keeps none.

**The interpolated fixtures were hand-migrated**, as the script's own note predicted: five
`$$"""{"seriesId":"{{incomingSeriesId}}"}"""` fixtures plus one `hobbitSeriesId` variant are not plain
literals, so they take `Recorded($"\"{incomingSeriesId}\"")`. `ImportActionPlannerTests` gained a
`Recorded(string)` helper for this, documented as what `BuildQuoteTextKeepRule`'s own long-standing note
was already describing.

**The JSON-as-C#-string fixtures were hand-migrated too** — 12 in `DatabaseInitializerTests` (5 of them
two repeated single-line shapes, 6 multi-line, 1 interpolated) and 1 in
`SqliteImportActionServiceTests` — since they are rule *file* content, where the value is added as
`"recordedIncomingValue"` rather than as a C# property.

**Mechanical, and the largest single body of work in this issue — called out as its own step so a red
test here is not mistaken for a regression.** Once step 5 judges staleness per field, every existing
fixture that builds a `ConflictResolutionRule` without a per-field recorded value has *no* recorded
value for its governed fields, so every such rule resolves `Stale` and every test asserting
`Apply`/`AlreadyApplied` or an auto-resolved field fails. `ImportActionPlannerTests` says so itself, at
its own `BuildQuoteTextKeepRule` (`:405`): a shape that treats these rules as stale "would ... never
reach the auto-resolve behaviour these tests exist to prove."

Measured surface, to be migrated with step 5 rather than after it:

| File | Fixtures |
|---|---|
| `tests/Quotinator.Core.Tests/Database/ImportActionPlannerTests.cs` | 38 |
| `tests/Quotinator.Data.Tests/Import/ConflictRuleLookupTests.cs` | 21 |
| `tests/Quotinator.Core.Tests/Database/ConflictRuleGeneratorTests.cs` | 1 |
| `tests/Quotinator.Core.Tests/Services/SqliteImportActionServiceTests.cs` | 1 |
| `tests/Quotinator.Core.Tests/Database/DatabaseInitializerTests.cs` | 12 JSON `incomingRecord` occurrences |
| `tests/Quotinator.Api.Tests/Endpoints/ImportRuleEndpointsTests.cs` | 3 JSON `incomingRecord` occurrences |

Each field's recorded value is taken from that fixture's own `incomingRecord` for the same field, which
is exactly the transformation step 9 applies to the bundled files — the same rule, so a fixture that
has to be *reasoned about* rather than transcribed is a signal the fixture was asserting something the
old shape allowed and the new one does not, and is reported, not quietly adjusted.

`ConflictRuleLookupTests`' deliberate negative is the exception and keeps no recorded value:
`TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale` from step 3. (This paragraph also named
`TryResolve_GovernedFieldMissingFromExistingRecord_IsNotStale` until the migration showed it needs one —
see the status above.)

### 5. Judge each field against its own recorded value

**Status:** ✅ Done, 2026-10-04 — `RuleEntry` carries `field.RecordedIncomingValue`, and
`TryExtractFieldValue` became `TryDecodeRecordedValue`: the property walk is gone (there is no object to
walk into any more) and only the kind-to-`object?` decode survives. It returns `false` for
`JsonValueKind.Undefined` alone — `JsonValueKind.Null` is a recorded `null` and returns `true`, which is
the distinction ADR 023 rule 3 exists for, stated in the method's own summary so a later reader cannot
collapse it back.

Immediately after the change, 13 `ConflictRuleLookupTests` fixtures went red and the 3 new tests went
green — the exact swap the plan predicted, and the reason steps 4 and 5 had to land together.

`ConflictRuleLookup`'s `RuleEntry` carries the field rule's own recorded value instead of the entry's
`IncomingRecord`. `TryExtractFieldValue` currently does two things — walk into the record object for the
named property, then decode that property's `JsonValueKind` into an `object?`. **Only the decode
survives**: the per-field recorded value *is* the value, so there is no property to walk to, and the
"field absent from the record" return becomes `ValueKind == Undefined`. A field with no recorded value
still resolves `Stale`, which is the one behaviour of the old shape worth keeping.

`FieldMergeResolver.ValuesEqual` is unchanged, and still what the comparison goes through — including
its case-insensitive string handling, which `TryResolve_RecordedValueDiffersOnlyByCase_NotStale` covers
and which step 4's migration must not alter the meaning of.

### 6. Record the value on generation, and report a duplicate instead of throwing

**Status:** ✅ Done, 2026-10-04 — all 17 `ConflictRuleGeneratorTests` green. `Generate` records
`SerializeToElement(incomingRecord[row.Field])` per field; `Merge` groups by entity id
case-insensitively and returns `DuplicateEntity` before `ToDictionary` is reached, so the throw site is
gone rather than guarded.

`ConflictRuleGenerator.Generate` records each field's own incoming value, which it already holds as
`row.IncomingValue`, decoded through the existing `DecodeFieldValue` and serialized with
`JsonSerializer.SerializeToElement`. That never yields `Undefined` — measured: a `null` value through
`SerializeToElement` is `ValueKind.Null`, a list is `Array` — so a generated file always carries a real
recorded value, which is what lets the schema require it.

`Merge` no longer has a snapshot to preserve or choose for a newly added field, and returns a duplicate
entity id as an outcome rather than letting `ToDictionary` throw at `ConflictRuleGenerator.cs:82`, per
ADR 022: the condition is checkable before the dictionary is built.

### 7. Answer the duplicate as a stated 422

**Status:** ✅ Done, 2026-10-04 — `ApiMessages.RuleFileNamesEntityTwice`, substituted through
`IApiLocalizer.Format` (never `string.Format`), translated in all three locales, and asserted by
`GenerateConflictRuleFile_ExistingFileNamesOneEntityTwice_Returns422` plus
`TranslationCompletenessTests`. The endpoint already declared a `422`, so this was the message and the
mapping; its `[Description]` gained the outcome.

The `generate` endpoint maps `Merge`'s outcome to a `422` naming the file and the repeated id, and
declares it with `.Produces<ProblemDetails>` (the endpoint already declares a `422`, so this is the
message and the mapping, not a new declaration). A new `ApiMessages` key with `{0}`/`{1}` placeholders,
substituted through `IApiLocalizer.Format`, never `string.Format`, and translated in `UI.en-GB.json`,
`UI.de.json` and `UI.nl.json` in this same commit.

### 8. Round-trip a field with no recorded value without throwing

**Status:** ✅ Done — satisfied by step 2, which shipped `[JsonIgnore(WhenWritingDefault)]` together with
the property, so no separate code change was needed. Its test was green on arrival rather than red, and
was proven failable instead of assumed sound: removing the attribute turns it red on the status-code
assertion (the endpoint answering a 500 from `InvalidOperationException`), then restored. See step 3.

**A second unhandled `500` on this same endpoint, of the same class as the one this issue exists to
remove, and reachable only once step 2 lands** — found by cross-checking the write path, not reported in
the issue. `ImportRuleEndpoints.cs:108` serializes `Merge`'s output straight back to the override file:

```csharp
string json = System.Text.Json.JsonSerializer.Serialize(merged, RuleFileWriteOptions);
```

A hand-authored override file that omits a field's recorded value — which step 2 explicitly permits, and
which degrades to `Stale` by design — deserializes that field to `default(JsonElement)`
(`ValueKind.Undefined`). If `Merge` then folds a new field into that same entity, the entry is written
back out, and **serializing an `Undefined` `JsonElement` throws `InvalidOperationException` from
`JsonElement.CheckValidInstance()`** — unhandled, a `500`, from `POST /generate`.

The remedy is the `[JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]` from step 2, and it
round-trips every state faithfully. Measured:

| In | `ValueKind` | Written back as |
|---|---|---|
| `{"field":"date"}` | `Undefined` | `{"field":"date"}` — omitted, no throw |
| `{…,"recordedIncomingValue":null}` | `Null` | `…,"recordedIncomingValue":null` |
| `{…,"recordedIncomingValue":"2017"}` | `String` | `…,"recordedIncomingValue":"2017"` |

This step is the attribute's own red-first test, at the endpoint level where the throw actually lands —
not a unit test of the attribute, which would pass against a model the endpoint never serializes.

**Why `JsonElement?` is not the way out of this.** It does not throw here; it writes `"…": null` for a
field that recorded nothing, silently converting "not recorded" into "recorded as `null`" and flipping
that field's next outcome away from `Stale`. A silent change to a rule's meaning on a write the user did
not ask for is worse than the throw, and it is the same collapse step 2 rejects the type for.

### 9. Migrate the four bundled rule files and collapse the duplicate

**Status:** ✅ Done, 2026-10-04 — 65 fields given their own recorded value, no field left without one,
and **the full `Quotinator.Core.Tests` suite is green: 1737/1737**, which includes
`RuleFiles_ConformToSchema`, the uniqueness guard, and the four real-corpus tests that read these files.

Done with a second throwaway `.csx`: values come from parsing the JSON properly, the injection is
textual, so all three hand-maintained layouts survive (records on one line in vilaboim, multi-line in
the other two) instead of being reflowed by a serializer round-trip — the diff is 65 changed lines, each
only a `fields[]` line. It re-parses its own output before leaving it on disk, and reports rather than
guesses where a field is absent from its own `incomingRecord`; it reported nothing.

Mr. Robot's two entries collapsed by hand into one carrying both fields: `date` records `"2017"`,
`character` records `null`. **The surviving entry keeps the pre-rule records** (`character: null`) rather
than the later entry's, because that is what `NikhilNamal17_popular-movie-quotes.json` actually holds and
so is the truthful documentation of both sides at authoring time. nikhilnamal17 is now 22 rules over 22
distinct ids, down from 23 over 22.

### 10. Guard the contract where the schema cannot see it

**Status:** ✅ Done — `RuleFiles_NameEachEntityAtMostOnce` was written red in step 3 and turned green by
step 9. It groups case-insensitively, matching `Merge`'s own comparison, and its failure message names
each offender and says how to fix it.

Every `fields[]` entry in the four files gains its recorded value, taken from that entry's own
`incomingRecord` for the same field. Mr. Robot's two entries collapse into one in which `date` records
`"2017"` and `character` records `null` — both verified against
`data/sources/NikhilNamal17_popular-movie-quotes.json`, which holds `date: "2017"` and `character: null`
for that quote. Note the recorded value is not the resolution: `date`'s rule still resolves `Custom`
`"2015"` while recording the `"2017"` it saw. Both rules keep applying, which step 9's own verification
row proves on a real reseed rather than by inspection.

Counts to migrate, measured: nikhilnamal17 23 rules / 22 ids (the one duplicate), vilaboim 36 / 36,
series-universe 1 / 1, curated 0.

JSON Schema cannot express uniqueness by a property, so `RuleFiles_ConformToSchema` passes a file with a
repeated entity id and always will. `SourceDataIntegrityTests.RuleFiles_NameEachEntityAtMostOnce` is the
guard, in the class that already reads those files.

### 11. Let the test script edit a recorded value, and correct document 16's wording

**Status:** ✅ Done, 2026-10-04 — `conflict-rule.csx` gained `--recorded-incoming <json>`, which takes
raw JSON so a string, an explicit `null` and a list are all expressible, plus the literal word `absent`
to remove the property. Those last two are deliberately distinct: `absent` resolves `Stale`, a recorded
`null` is a real value that can still match. Bad input is refused with a message saying how to quote it,
rather than silently recording the characters `null`.

Exercised against a real copy of the bundled file in all four modes before being committed — string,
explicit null, absent, and bad input refused — and the pre-existing `--resolution` mode re-checked
unaffected.

Document 16's Preconditions now describe the per-field value and say plainly that both entry-level
snapshots are documentation only; its Determinism section names the new flag instead of a capability the
script did not have.

`scripts/testing/conflict-rule.csx` gains a recorded-value edit. *A rule whose recorded snapshot no
longer matches reality stages Stale, not Decided* names that script as the way to reach its own "before"
state, and under the new shape staleness is reached by changing a field's recorded value. The document's
Preconditions sentence ("A `ConflictResolutionRule` records an `existingRecord`/`incomingRecord`
snapshot") is corrected in the same pass. See *Scope changes* for the pre-existing gap this closes.

### 12. Update the two affected documents and the endpoint reference

**Status:** ✅ Done, 2026-10-04 — `ConflictRuleDocuments_StateTheOneEntryPerEntityContract` green.
Document 18 lost its "Fully green after #420" block, and its counts went from 13 to 22, with a note
saying it shipped 23 rules over 22 ids until the collapse — the figure a reader would otherwise find
inexplicable.

`docs/api-endpoints.md` gained the `422` on the generate row **and a prose paragraph stating the
contract**: the table row alone did not satisfy the guard, and a one-line table cell was the wrong place
for it anyway. The paragraph states the at-most-once rule, the per-field recorded value, why it is
per-field, that an unrecorded field resolves `Stale`, and links ADR 023.

*Rule-file override endpoints* drops its "**Fully green after:** #420" header block, and its rule counts
are corrected: step 2 says "13 at the time of writing" and "Counts as shipped today: nikhilnamal17 13,
vilaboim 36, series-universe 1, curated 0", against 23 shipped today and 22 after step 9.

`docs/api-endpoints.md` and the endpoint's own `[Description]` attributes gain the `422`, both in this
commit, per `CLAUDE.md`'s *Keeping API documentation in sync*.

### 13. Changelog

**Status:** ✅ Done, 2026-10-04 — two `fixed` entries in `unreleased`, `420` added to
`unreleased.issues`, matching translated entries in `nl` and `de` in the same commit, and `CHANGELOG.md`
regenerated (only — not the add-on copies, per the Pre-Push Checklist). `Quotinator.Changelog.Tests`
42/42 green.

No `highlights` entry: both entries describe an endpoint and a rule-file format that only an operator
maintaining their own rule files touches, which is `fixed` territory rather than user-facing impact. The
wording deliberately names no class, endpoint path or property — "one quote twice", "what that field
looked like when the rule was written" — per the plain-English rule for changelog text.

Entries in `changelog.en.json`'s `unreleased` section with `420` in `unreleased.issues`, and matching
translated entries in `changelog.nl.json` and `changelog.de.json` in the same commit. Regenerate
`CHANGELOG.md` only, per the Pre-Push Checklist's step 3.

### 14. Review the knowledgebase

**Status:** ✅ Done, 2026-10-04: reviewed, and the entry is to be deleted, when this issue closes

**Restored until close, 2026-12-22.** `d0a1e285` deleted the entry, its row in `docs/knowledgebase/README.md`
and its line in `Quotinator.slnx` while this issue was still open. The retention rule deletes it when the issue
closes, so `23949979` restored all three (developer decision). Deleting them is a closing step, in
`checklist.md`'s *Released* section. The review below stands.

`docs/knowledgebase.md`'s retention test is *did this entry ship*, not *is the condition fixed*. It did
not: its Affected versions read `1.9.0-alpha onwards`, the newest released version is 1.8.3, and its
Entry code was `—`, so no published code needs protecting from reuse. Written 2026-09-22 and resolved
here, inside one development cycle, which the retention table sends to **Deleted** — the commits are its
history, and keeping it retired would leave an operator reading about something no released version can
produce.

**No replacement entry, and that is a decision rather than an omission.** The two conditions a user can
still reach are both stated behaviour, not diagnostics: the `422` names the file, the repeated id and
the remedy in its own message, and a field with no recorded value resolving `Stale` is documented in
`api-endpoints.md` and visible in the import review. Neither is the kind of unexplained symptom someone
searches the knowledgebase for. When #386 lands ADR 021's runtime validation, such a file will instead
be rejected whole — that *is* worth an entry, and it belongs to #386, which the plan's *Scope changes*
already assigns.

`docs/knowledgebase/generating-conflict-rules-answers-500.md` is reviewed here, at the end, and its
disposition decided then, weighing all three `docs/knowledgebase.md` allows. What the review weighs: the
`500` itself exists only in development builds and never shipped (which the retention table's "written
and resolved inside one development cycle → deleted" row points at), but a user's own hand-authored rule
file still reaches the `422` from step 7, and a field with no recorded value still resolves `Stale`, so
both are conditions a user may need documented. The existing Remedy is already correct advice for the
first.

### 15. T1

**Status:** ✅ Done, 2026-10-06 — run on both paths, each reaching the ready banner. On an upgraded
database, applying 24 Data and 4 App migrations (v3 → v27, v5 → v9); on no database at all, creating
the schema directly at baseline (data v27, app v9). Nothing beyond startup is T1's question.

Two things those runs establish beyond that, both recorded here rather than claimed as T1's own:

**The fresh path seeds every bundled file with `pending=0 stale=0`**, the migrated rule files and the
collapsed entry included. That is the same result *A fresh seed resolves every bundled file with
nothing left pending* produces in Docker, now also on the developer's own machine.

**The upgraded path reproduced [#412](https://github.com/DutchJaFO/Quotinator/issues/412) exactly**, 15
Pending and 3 Stale Quote actions, matching the counts in its own body, and none after a reset. Useful
as a negative result: this issue's change to where the recorded value is stored did not alter it.

### 16. T2

**Status:** ❌ Not passed under ADR 029 (set back by #503, 2026-11-21; see *Next action*). Recorded before the set-back: ✅ Done, 2026-10-06 — the smoke set plus the three rule-file documents, every step passing
except three blocked elsewhere and recorded as such.

*Rule-file override endpoints, and the alias-candidate suggestion endpoint* is the headline: its step 4,
the call this issue exists for, returns `200` with `rulesAdded=1`, and the merge preserves all 22
bundled rules while adding exactly one.

**Two findings came out of the run, neither this issue's own.** The wait-page document cannot pass as
written and was filed as #438, with the product itself correct. And *A rule whose recorded snapshot no
longer matches reality stages Stale, not Decided* could only ever assert an absence, so it could not
show staleness firing at all; it was given a positive case that owns its input, per
`testing-policy.md`'s *A feature is covered when both outcomes, both extremes, and a canary exist*.

**One assertion is recorded as unverified rather than passed.** *Startup notification system*'s closing
`thrown=0` is incremental across a `docker stop`, and each shell invocation here is its own session, so
the baseline could not be carried and the whole-run count was read instead. The two exceptions seen are
`SocketException` at the moment of shutdown, the framework-internal class ADR 022 names, and every
assertion in that document's eight steps passed.

---

## Scope changes

**The per-field value's C# type is a non-nullable `JsonElement`, correcting the issue body's point 2.**
The issue specifies `JsonElement?` and gives the reason: `null` is a legitimate recorded value, a
recorded value can be a list, and "recorded as null" has to stay distinguishable from "not recorded at
all". The requirement is right and the type does not meet it. `System.Text.Json` resolves a nullable
value type through `NullableConverter<T>`, which never calls the inner converter for a `null` token, so
an explicit `null` and an absent property both arrive as `HasValue == false`. Measured on this
container's .NET 10 (`10.0.112`), not recalled:

```
--- absent: {}
    JsonElement?  -> HasValue=false (indistinguishable from absent)
    JsonElement   -> ValueKind=Undefined
--- explicit null: {"recorded":null}
    JsonElement?  -> HasValue=false (indistinguishable from absent)
    JsonElement   -> ValueKind=Null
```

The non-nullable form gives three distinct states and matches `ExistingRecord`/`IncomingRecord`'s own
type. This is a correction to a stated decision, so it goes in the closing comment and into ADR 023's
own record of the three-state requirement, rather than being absorbed silently.

**The write path's `Undefined` throw is step 8, and is new work this issue must carry.** It is not an
expansion: it exists only because step 2 introduces the property, it lands on the same endpoint and in
the same unhandled-`500`-from-`generate` shape #420 is defined by, and shipping step 2 without step 8
would trade the reported `500` for an unreported one. ADR 022 governs it the same way it governs
`Merge`'s own throw.

**Surfaced, not fixed: `ConflictRuleLookup` may be a fifth caller of the class #409 closed.** Found
incidentally — an ambiguous-`cref` warning in this issue's own XML doc revealed that
`FieldMergeResolver.ValuesEqual` has two overloads, and `ConflictRuleLookup` uses the two-argument,
always-case-insensitive one for all three of its comparisons (staleness, `AlreadyApplied` vs `Apply`,
and `Retirable`). `CLAUDE.md` states that a quote's `quoteText` and `character` are compared
case-sensitively (#374), that **every** comparison of a quote's fields goes through `QuoteFieldMerge`,
and that `FieldMergeResolver` is never to be called directly on quote fields — #409 found four callers
that did. So a rule governing `quoteText` whose incoming side changes by casing alone appears to be
judged "not stale" and reapplied, which is exactly the reading #374 says a person must make.

**Pre-existing and untouched by this issue** — the old per-entry code used the same overload — and
fixing it would change staleness behaviour for quote text, which is a decision, not a cleanup. Not in
#420's scope and deliberately not fixed here; raised for the developer to decide whether it is a real
defect and whether it belongs to #409's family. Recorded rather than filed, since filing an issue needs
its own draft and approval.

**ADR 010 was breached during this issue's own execution, and the breach is recorded rather than
quietly dropped.** ADR 010 forbids Python, Node, and Unix text-processing one-liners (`sed`, `awk`)
"including ad hoc during a development session" — the rule governs what gets *written*, not which shell
runs an existing tool. While executing steps 2 to 4 this session used `python3 -c` several times (rule
counting, JSON and XML validation, two file rewrites) and `sed -i` once. None of it was committed, and
nothing it produced is load-bearing — every finding it supported was re-established through a committed
test or a `.csx` — but the rule says ad hoc too, so it was a breach, not a grey area. From step 4 on,
inspection and migration go through `dotnet-script` `.csx` in the scratchpad (throwaway, so not under
`scripts/` per ADR 010's own "worth keeping" test) and file edits go through the editor. Recorded here
because a session that breaks a stated rule and says nothing is indistinguishable from one that does not
know the rule.

**Rule-file schema validation at load stays with #384.** ADR 021 requires every file input to be
validated against its schema, rejected whole on non-conformance, bundled content included at runtime.
`LoadConflictRulesAsync` does none of that today: it deserialises, catches `JsonException`, logs
*"not valid JSON"*, and continues without rules. #384 is open, in milestone v1.9.0, and no runtime
schema validation exists anywhere in `src/` — #384's own body states the same inventory. So the
recorded value is required by the schema and enforced only by `RuleFiles_ConformToSchema` at build time
against this repository's own four files, while a user's override file that omits it resolves `Stale`
instead of being rejected. That is correct behaviour today and #384 supersedes it.

**The comment goes on #386, not #384.** #384 is a parent with four sub-issues; the migration question —
once schema validation lands, an override file written before this issue becomes non-conforming and
would be rejected whole — belongs to the sub-issue that binds the schemas to their readers (#386),
which is where the behaviour it affects is actually implemented.

**The `conflict-rule.csx` recorded-value edit comes into this issue** (step 11) rather than being
deferred. It is not an expansion: moving where the recorded value lives is what makes the edit necessary
for the suite to keep working. It also closes a pre-existing gap that is not this issue's to report
otherwise, and did not originate here: *A rule whose recorded snapshot no longer matches reality stages
Stale, not Decided* already tells a reader to use that script to change a rule's recorded snapshot, and
the script's own usage banner offers only `--remove` and `--field … --resolution …`, so the document's
stated "before" state is unreachable with the tool it names, today, before any of this.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | A rule file naming one entity twice is reported as an outcome, not thrown | Unit test | `ConflictRuleGeneratorTests.Merge_ExistingFileNamesOneEntityTwice_ReportsTheDuplicateInsteadOfThrowing` |
| 2 | ✅ | `generate` answers a stated `422` for such a file, naming the file and the repeated id | Unit test | `ImportRuleEndpointsTests.GenerateConflictRuleFile_ExistingFileNamesOneEntityTwice_Returns422` |
| 3 | ✅ | Two fields of one entity whose recorded incoming values differ are each judged against their own | Unit test | `ConflictRuleLookupTests.TryResolve_TwoFieldsWithDifferentRecordedIncomingValues_EachJudgedAgainstItsOwn` |
| 4 | ✅ | A field with no recorded incoming value still resolves `Stale` | Unit test | `ConflictRuleLookupTests.TryResolve_FieldWithNoRecordedIncomingValue_ReportsStale` |
| 5 | ✅ | A field recording an explicit `null` is judged against `null`, not treated as unrecorded | Unit test | `ConflictRuleLookupTests.TryResolve_FieldRecordingExplicitNull_IsJudgedAgainstNull` — the three-state requirement, and the one assertion `JsonElement?` cannot satisfy |
| 6 | ✅ | Generation records each field's own incoming value | Unit test | `ConflictRuleGeneratorTests.Generate_RecordsEachFieldsOwnIncomingValue` |
| 7 | ✅ | A field newly added by a merge carries its own recorded incoming value | Unit test | `ConflictRuleGeneratorTests.Merge_NewFieldCarriesItsOwnRecordedIncomingValue` |
| 8 | ✅ | `generate` against a file omitting a recorded value writes it back without throwing, and does not invent a `null` | Unit test | `ImportRuleEndpointsTests.GenerateConflictRuleFile_ExistingFieldHasNoRecordedValue_RoundTripsWithoutInventingNull`. **Never red in history**, unlike the other eleven: step 2's `[JsonIgnore(WhenWritingDefault)]` landed one commit before the test, so it passed on arrival. Proven wired to the behaviour by mutation instead (2026-10-06), per `testing-policy.md`'s canary: removing that attribute fails it on its own `AreEqual(OK, response.StatusCode)`, and restoring it returns it to green |
| 9 | ✅ | Every migrated fixture still auto-resolves; no rule becomes `Stale` through the migration alone | Unit test | The full `ImportActionPlannerTests`, `ConflictRuleLookupTests`, `SqliteImportActionServiceTests` and `DatabaseInitializerTests` suites, green after step 4 |
| 10 | ✅ | The four bundled rule files conform to the extended schema | Unit test | `SourceDataIntegrityTests.RuleFiles_ConformToSchema` |
| 11 | ✅ | No bundled rule file names an entity more than once | Unit test | `SourceDataIntegrityTests.RuleFiles_NameEachEntityAtMostOnce` |
| 12 | ✅ | The new `422` message exists and is non-empty in all three locales | Unit test | `TranslationCompletenessTests` |
| 13 | ✅ | `docs/api-endpoints.md` states the `422` and the one-entry-per-entity contract | Unit test | `RepositoryStructureTests.ConflictRuleDocuments_StateTheOneEntryPerEntityContract`, following `RepositoryStructureTests.SourceRefreshDocuments_SayTheRefreshIsOffByDefault`'s precedent |
| 14 | ✅ | Build and full test run are clean | Live | `dotnet build --configuration Release` then `dotnet test --configuration Release --verbosity normal -m:1`, 2026-10-06 on the developer's own machine: both `0 Warning(s)  0 Error(s)`, 4517 passed, 0 failed, 0 skipped |
| 15 | ✅ | The collapsed Mr. Robot entry applies both of its fields against a real seeded database | Live | *A fresh seed resolves every bundled file with nothing left pending*, 2026-10-06: `pending=0`, `stale=0`, `blocked=0`, and the quote reads `date 2015` with `character Fernando Vera` under its single collapsed entry |
| 16 | ✅ | The rule file is still read live and its rules still take effect | Live | *Rule-file live read proof*, 2026-10-06: all 3 steps. Removing the rule returns the conflict as `Pending` with `ambiguousFields` of `date`; restoring it as `Replace` records `"date":"2005"` |
| 17 | ❌ | Staleness still stages `Stale` after the recorded value moves onto the field | Live | *A rule whose recorded snapshot no longer matches reality stages Stale, not Decided*, 2026-10-06: its new step 4 drives the condition through a registered override and reports `stale=1`, a `Modify` on the curated quote. Step 3's `stale=0` alone could not establish this. **Set back 2026-11-21 (#503):** not passed under ADR 029; see *Next action*. |
| 18 | ✅ | `generate` runs green end to end, and the merge still drops no existing rule | Live | *Rule-file override endpoints, and the alias-candidate suggestion endpoint*, 2026-10-06: all 7 steps. Step 4 returns `200` with `rulesAdded=1` where it previously answered an unhandled `500`; 22 bundled ids in, 23 out, `dropped=0` |
| 19 | ✅ | The application still starts | Live | T1, Visual Studio, developer's own action, 2026-10-06, on both paths: an upgraded database applying 24 Data and 4 App migrations (v3 → v27, v5 → v9), and no database at all creating the schema at baseline. Both reached the ready banner |
| 20 | ❌ | T2 scope passes | Live | The smoke set plus the three rule-file documents, 2026-10-06. Every step passes except three blocked on other issues and recorded as such: the wait page's step 1 (#438), the bundled-converter step (#400), and the staleness evaluation line (#347). **Set back 2026-11-21 (#503):** not passed under ADR 029; see *Next action*. |
