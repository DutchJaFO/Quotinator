# StageDirection and SoundCue can be Modified, and a Complete row blocks overwrites

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #171, #172

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so its only
stage directions and sound cues are this test's own, from the files in
[`fixtures/stage-direction-and-sound-cue/`](fixtures/stage-direction-and-sound-cue/stored.json).

Both entities were Add-only before these issues. This proves a `Complete` row blocks a silent
overwrite, that a row can be Modified by a decision, and that a Modify can be reversed.

**Each file carries one quote**: `POST /import` rejects a file with none, even when the quote
is irrelevant to what is being tested.

## Determinism

**Two separate pairs of rows are required**, and this is the part that is easy to get wrong.
`CompletenessGuard.ShouldBlock` is evaluated against the value a policy would actually *write*, not
the raw incoming value. So once a row is `Complete`, every policy except `skip` blocks a genuine
field change, `newest-wins` included. The reversal half therefore cannot use the rows of the first half: it
needs a pair that was never marked `Complete`.

- **Each of the five imports has its own file.** `stored.json`, `changed.json` and `changed-again.json` carry
  the first pair with three texts; `second-pair.json` and `second-pair-changed.json` carry the second.
- **The text is read after every import, after the apply and after the reversal**, so a change that was accepted
  and not written is seen. The second pair's changed text is read before it is reversed: a correction that never landed and a
  reversal that did nothing would otherwise leave the same original text.
- **The quote stages nothing to decide**: it is the same in every file of a pair, and content already stored
  stages as an `Unchanged` no-op (#373). Step 3 confirms that only the two actions under test are pending.
- **The staged actions are selected with the listing's `entityType` filter**, not by their position.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-07-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-07 --port 18607 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Import the first pair

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18607/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/stored.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-stored.json --equals "text=A shot rings out." --equals completenessStatus=NeedsReview
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000003 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-stored.json --equals "text=Distant thunder." --equals completenessStatus=NeedsReview
```

**Expected:** every command exits `0`: both rows are stored with their first text, and neither is `Complete`.

**On failure:** without these rows there is nothing for the imports below to Modify, and every later
step would be staging fresh adds instead. Stop.

### 3. Import the same pair with changed texts, under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18607/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/changed.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\changed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions?status=pending&batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending.json --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions?status=pending&batchId={id}&entityType=StageDirection&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-stage-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-stage-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-stage.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-stage.json --length-equals items=1 --equals items.0.actionType=Modify --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=text
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions?status=pending&batchId={id}&entityType=SoundCue&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-sound-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-sound-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-sound.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-sound.json --length-equals items=1 --equals items.0.actionType=Modify --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=text
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-pending.json --equals "text=A shot rings out."
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000003 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-pending.json --equals "text=Distant thunder."
```

**Expected:** every command exits `0`: the import answers `202`, and exactly two actions are pending, one
`Modify` for each row, each asking about its `text`. Both rows still have their first text.

**On failure:** nothing pending means the changed text was ignored, so there is nothing to decide below. A
changed text on either row means the import wrote it without a decision. Stop.

### 4. Decide both actions, then apply the batch

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-stage.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\decide-stage-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\decide-stage-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/decide-stage-direction.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\pending-sound.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\decide-sound-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\decide-sound-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/decide-sound-cue.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-applied.json --equals "text=A shot rings out, twice." --equals completenessStatus=Complete
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000003 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-applied.json --equals "text=Distant thunder, rolling." --equals completenessStatus=Complete
```

**Expected:** every command exits `0`: both decisions are accepted, the batch applies, and both rows have the
changed text and are `Complete`.

**On failure:** a `422` from the apply means an action is still undecided. The first text means the decision was
accepted and not written. Stop: step 5 needs rows that are `Complete`.

### 5. Import a third text for the same pair, still under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18607/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/changed-again.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\again.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\again-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\again-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\again-actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\again-actions.json --where items:entityType=StageDirection --length-equals items=1 --equals items.0.status=Blocked
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\again-actions.json --where items:entityType=SoundCue --length-equals items=1 --equals items.0.status=Blocked
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-blocked.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage-blocked.json --equals "text=A shot rings out, twice."
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000003 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-blocked.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound-blocked.json --equals "text=Distant thunder, rolling."
```

**Expected:** every command exits `0`: both actions are **`Blocked`, not `Pending`**, and both rows keep the text
of step 4. A `Complete` row can no longer be silently overwritten.

**On failure:** `Pending` means the `Complete` mark is not looked at; the third text means it was ignored.

### 6. Import the second pair, for the reversal half

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18607/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/second-pair.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-stored.json --equals "text=Original text before correction." --equals completenessStatus=NeedsReview
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-stored.json --equals "text=Original sound before correction." --equals completenessStatus=NeedsReview
```

**Expected:** every command exits `0`: a fresh pair, still `NeedsReview` and never `Complete`, which is what
makes the reversal half possible at all.

**On failure:** without this pair there is nothing to correct and reverse. Stop.

### 7. Correct the second pair in one import under `newest-wins`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18607/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/stage-direction-and-sound-cue/second-pair-changed.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\corrected.json
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-corrected.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-corrected.json --equals "text=Corrected text after correction."
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-corrected.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-corrected.json --equals "text=Corrected sound after correction."
```

**Expected:** every command exits `0`: the import applies at once, with `200`, and both rows have the corrected
text.

**On failure:** with the original text still there, step 8 would find it whether or not the reversal works. Stop.

### 8. Reverse that import, preview first, and confirm the original texts are back

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions/reverse?batchId={id}&preview=true" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\corrected.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\preview-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\preview-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-preview.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-preview.json --equals "text=Corrected text after correction."
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18607/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-07-out\corrected.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-07-out\reverse-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-07-out\reverse-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/stagedirections/f0000002-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-reversed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\stage2-reversed.json --equals "text=Original text before correction."
dotnet script scripts/testing/http.csx -- --url http://localhost:18607/api/v1/masterdata/soundcues/f0000003-0000-4000-8000-000000000009 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-reversed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-07-out\sound2-reversed.json --equals "text=Original sound before correction."
```

**Expected:** every command exits `0`: the preview answers `200` and leaves the stage direction as it was; the reversal answers `200`,
and both rows are still there with their original text. Reversing a `Modify` restores the value; only reversing the row's own `Add` would remove it.

**On failure:** the original text after the preview means the preview reversed for real. The corrected text after
the reversal means it was accepted and restored nothing. A `404` means it removed
the row.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Import | Staged | Stage direction | Sound cue |
|---|---|---|---|
| First texts, `newest-wins` | not read | *A shot rings out.* | *Distant thunder.* |
| Second texts, `review` | both `Modify`, `Pending` | unchanged | unchanged |
| The same, decided and applied | | *A shot rings out, twice.*, `Complete` | *Distant thunder, rolling.*, `Complete` |
| Third texts, `review` | both `Blocked` | unchanged | unchanged |
| Second pair corrected, `newest-wins` | not read | *Corrected text after correction.* | *Corrected sound after correction.* |
| The same, reversed | | *Original text before correction.* | *Original sound before correction.* |

## Canary

Build `ff9b9223~1`, the commit before [#171](https://github.com/DutchJaFO/Quotinator/issues/171) and
[#172](https://github.com/DutchJaFO/Quotinator/issues/172), under a distinct tag, and run steps 1 to 5 against it.
A StageDirection or SoundCue whose `text` changed could not be Modified there, so step 3 finds no pending action
for either, and step 5 no blocked one.

**What fails there for another reason.** That build has no `/masterdata` endpoints, so every read of a row answers
`404`, from step 2 on. It also stores no date for a quote, so the unchanged quote is staged as a `Modify` of its
own: the imports of steps 3 and 5 still answer `202`, and step 4's apply answers `422`, since that action is still
undecided. Step 5 fails there because nothing was staged at all, so it says nothing about the `Complete` guard.

**Where the canary has been run, 2026-12-26.** On `ff9b9223~1`: the only action either `review` import staged was the
quote's, none was for a StageDirection or SoundCue, and every read of a row answered `404`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-07
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-07-out
```

**Expected:** the container, its volume and the output directory are gone.
