# A file-authored explicit id is canonicalized at capture, and its joins survive

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #209

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Its content is this
test's own:

| File | Holds |
|---|---|
| [`fixtures/explicit-ids.json`](fixtures/explicit-ids.json) | two films and two people with ids of their own, one of each lowercase and one uppercase in the file, and a quote from each film, both with a lowercase id |
| [`fixtures/conversation-cue-casing.json`](fixtures/conversation-cue-casing.json) | a stage direction, a sound cue, and a conversation that names each of them in the other casing; and a quote, because the import refuses a file without one |

## Determinism

- **Every id carries hex letters**, so its two casings differ.
- **Each film and person is looked up in the casing the file does not use.** The defect #209 fixed was a `404` for a record
  whose id was lowercase in the file, so one casing alone would miss it on one build or the other.
- **The conversation is what shows that ids are canonicalized when they are stored.** Every comparison and every
  answer ignores or lowers the casing today, so a lookup would also pass with an id stored as the file wrote
  it. The foreign key behind a conversation line compares exactly: a line finds its record only when both ids were
  brought to one casing on the way in.
- A record of each kind that no file states is not looked up here; that is
  [`05-generic-repository-select-list-wrapping.md`](05-generic-repository-select-list-wrapping.md).

## Steps

### 1. Create this test's own environment, and import records with ids in both casings

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-01-out
dotnet script scripts/testing/test-env.csx -- create --name qt-id-01 --port 18201 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18201/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/explicit-ids.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\import.json --length-equals errors=0 --length-equals pendingActionIds=0
```

**Expected:** every command exits `0`: the container is up, and the import is complete, with nothing staged and no
error.

**On failure:** every step below reads this content. Stop.

### 2. Look each film up in the other casing

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/masterdata/sources/F6ABCDE2-0000-4000-8000-00000000ABC1 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\source-lower.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\source-lower.json --equals id=f6abcde2-0000-4000-8000-00000000abc1 --equals "title=Xyzzyexplicit Lowercase Film"
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/masterdata/sources/f6abcde2-0000-4000-8000-00000000abc2 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\source-upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\source-upper.json --equals id=f6abcde2-0000-4000-8000-00000000abc2 --equals "title=Xyzzyexplicit Uppercase Film"
```

**Expected:** every command exits `0`: both films are found, under the ids the file gave them, in lowercase.

**On failure:** a `404` means the id was stored in a casing the lookup does not find, or was not kept at all.

### 3. Look each person up in the other casing

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/masterdata/people/F6ABCDE3-0000-4000-8000-00000000ABC1 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\person-lower.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\person-lower.json --equals id=f6abcde3-0000-4000-8000-00000000abc1 --equals "name=Xyzzyexplicit Lowercase Writer"
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/masterdata/people/f6abcde3-0000-4000-8000-00000000abc2 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\person-upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\person-upper.json --equals id=f6abcde3-0000-4000-8000-00000000abc2 --equals "name=Xyzzyexplicit Uppercase Writer"
```

**Expected:** every command exits `0`: both people are found, under the ids the file gave them, in lowercase.

**On failure:** as in step 2.

### 4. Fetch each quote and confirm its film still resolves

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/quotes/f6abcde1-0000-4000-8000-00000000abc1 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\quote-lower.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\quote-lower.json --equals "source=Xyzzyexplicit Lowercase Film"
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/quotes/f6abcde1-0000-4000-8000-00000000abc2 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\quote-upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\quote-upper.json --equals "source=Xyzzyexplicit Uppercase Film"
```

**Expected:** every command exits `0`: each quote names its own film, whichever casing the film's id had in the file.

**On failure:** the link between a quote and its film was lost when the film's id changed casing.

### 5. Import a conversation that names its records in the other casing

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18201/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/conversation-cue-casing.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\import-conversation.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\import-conversation.json --length-equals errors=0 --length-equals pendingActionIds=0
dotnet script scripts/testing/http.csx -- --url http://localhost:18201/api/v1/conversations/f6abcde6-0000-4000-8000-00000000abc6 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-01-out\conversation.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-01-out\conversation.json --length-equals lines=2 --equals lines.0.type=stage_direction --equals-json lines.0.text=docs/automated-testing/identity-and-casing/fixtures/conversation-cue-casing.json#stageDirections.0.text --equals lines.1.type=sound_cue --equals-json lines.1.text=docs/automated-testing/identity-and-casing/fixtures/conversation-cue-casing.json#soundCues.0.text
```

**Expected:** every command exits `0`: the import is accepted, and the conversation shows the text of the stage
direction and of the sound cue its two lines name.

**On failure:** a failed import is what a line whose reference and record were stored in different casings causes: the
foreign key finds nothing. For a `500` the cause is in the container's log only, and for a refusal in
`import-conversation.json`; read both before *Cleanup* removes them.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Record | Casing in the file | Looked up in | Answer |
|---|---|---|---|
| A film and a person | lowercase | uppercase | `200`, under the lowercase id |
| A film and a person | uppercase | lowercase | `200`, under the lowercase id |
| A quote from each film | lowercase | lowercase | `200`, naming its own film |
| A conversation naming a stage direction and a sound cue in the other casing | uppercase | lowercase | imported without errors; both lines show their text |

**The original failure this replaced:** a file-authored explicit id reached storage in whatever raw
casing the file used, never canonicalized. A `Guid`-typed lookup, which forced uppercase at the time, then
silently failed to find a non-canonically-stored row, even though the same row resolved fine via a
join.

## Canary

Build `c4f65435~1`, the commit before [#209](https://github.com/DutchJaFO/Quotinator/issues/209)'s first code
change, under a distinct tag, and run steps 1 to 5 against it. Ids were stored there as the file wrote them, and a
lookup sent uppercase. So steps 2 and 3 must answer `404` for the film and the person whose ids are lowercase in the
file, and find the other two, under uppercase ids. Step 5's import must fail on the foreign key, with a `500`. Step 4
passes: a join found the film in either casing.

**Where the canary has been run, 2026-12-29.** On `c4f65435~1`: steps 2, 3 and 5 failed and step 4 passed, as
described above. Step 5's import, repeated on that build with its log read, gave
`SQLite Error 19: 'FOREIGN KEY constraint failed'`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-id-01
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-01-out
```

**Expected:** the container, its volume and the output directory are gone.
