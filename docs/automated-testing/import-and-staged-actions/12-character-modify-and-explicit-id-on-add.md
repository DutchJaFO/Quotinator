# Character Modify through the widened schema, explicit ids on Add, and case-insensitive Source matching

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #175

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so its only
film and characters are this test's own, from the files in
[`fixtures/character-identity/`](fixtures/character-identity/film.json).

Before this issue, `characters[]` supported only Correction (`id` present, matched by id) or
brand-new-via-natural-key: there was no way to correct an existing Character's `Name` through the
staging/decide pipeline the way Source, Person
([`08-person-modify-and-lowercase-id-reversal.md`](08-person-modify-and-lowercase-id-reversal.md)),
StageDirection and SoundCue
([`07-stagedirection-soundcue-modify.md`](07-stagedirection-soundcue-modify.md)) already could.

The widened schema adds `sourceTitle`/`sourceType`, required unconditionally and mirroring `source`'s
own shape, so a no-id entry resolves through ADR 013's Type-anchored, Series-scoped matching algorithm
rather than a bare Name lookup.

**Each file carries one quote**: `POST /import` rejects a file with none.

## Determinism

**The explicit-id-on-Add half exists because a unit-test-only pass could not have caught the bug.** An
explicit `characters[]` id matching nothing was being silently discarded in favour of a freshly-computed
`EntityIdentity`-derived id, unlike `PlanSourcesAsync`'s established `canonicalId ?? EntityIdentity.SourceId(...)`
precedent. **The unit suite's own two tests for this were written against the bug and passed**, because
they never independently verified which id actually landed in the database.

- **The explicit id of step 7 is uppercase in the file and looked up in lowercase.** Both casings are
  load-bearing; matching them removes the test's point.
- **The file of step 8 writes the film's title in capitals twice**, in the quote's `source` and in the
  character's `sourceTitle`. Changing either to the stored casing tests nothing.
- The Modify half asserts `ambiguousFields` contains **only** `name`: `sourceId` appearing would mean
  an unchanged `SourceId` is spuriously tripping `FieldMergeResolver`.
- **Step 6 offers a third name, not the one step 5 applied.** A name equal to the stored one stages nothing,
  which would read as a failure of the guard.
- **The quote stages nothing to decide**: it is the same in every file up to step 7, and content already stored
  stages as an `Unchanged` no-op (#373). Step 4 confirms that only the Character is pending.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-12-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-12 --port 18612 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/film.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18612/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\sources-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\sources-before.json --equals totalCount=1 --equals "items.0.title=Xyzzyidentity Harbour"
```

**Expected:** every command exits `0`: the container is up and holds one film.

**On failure:** every step below resolves its characters against this film. Stop.

### 2. Add two Characters to it, one without an id and one with

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/added.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18612/api/v1/masterdata/characters?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\characters-added.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\characters-added.json --equals totalCount=2 --where "items:name=Character Without An Id" --length-equals items=1 --length-equals items.0.sources=1 --equals "items.0.sources.0.name=Xyzzyidentity Harbour"
dotnet script scripts/testing/http.csx -- --url http://localhost:18612/api/v1/masterdata/characters/f5111175-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-added.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-added.json --equals "name=Character Before Renaming" --equals completenessStatus=NeedsReview
```

**Expected:** every command exits `0`: both Characters are stored, the one without an id is linked to the film,
and the other has the file's own id and is not `Complete`.

**On failure:** without the second Character there is nothing for steps 3 to 6 to rename. Stop.

### 3. Rename the second Character by its id, under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/renamed.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\renamed.json
```

**Expected:** the command exits `0`: the import is staged, not applied.

**On failure:** a `200` means the new name staged nothing to decide. Stop.

### 4. List this batch's pending actions

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18612/api/v1/import/actions?status=pending&batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-12-out\renamed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-12-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-12-out\pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\pending.json --length-equals items=1 --equals items.0.entityType=Character --equals items.0.actionType=Modify --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=name
```

**Expected:** every command exits `0`: exactly one action is pending, a `Modify` of the Character asking about
its `name` and nothing else.

**On failure:** a second ambiguous field, `sourceId`, means an unchanged Source is reported as a difference.

### 5. Decide the name, apply the batch, and read the Character back

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18612/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-12-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-12-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-12-out\decide-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/decide-name.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18612/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-12-out\renamed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-12-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-12-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18612/api/v1/masterdata/characters/f5111175-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-applied.json --equals "name=Character After Renaming" --equals completenessStatus=Complete
```

**Expected:** every command exits `0`: the decision is accepted, the batch applies, and the Character has its new
name and is `Complete`.

**On failure:** a `422` from the apply means an action is still undecided. The old name means the decision was
accepted and not written. Stop: step 6 needs a row that is `Complete`.

### 6. Offer the now `Complete` Character a third name

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/renamed-again.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18612/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-12-out\again.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-12-out\again-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-12-out\again-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\again-actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\again-actions.json --where items:entityType=Character --length-equals items=1 --equals items.0.status=Blocked
dotnet script scripts/testing/http.csx -- --url http://localhost:18612/api/v1/masterdata/characters/f5111175-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-blocked.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-blocked.json --equals "name=Character After Renaming"
```

**Expected:** every command exits `0`: the action is **`Blocked`, not `Pending`**, and the Character keeps the
name from step 5. That is the same guarantee Source, Person, StageDirection and SoundCue already have.

**On failure:** `Pending` means the `Complete` mark is not looked at; the third name means it was ignored.

### 7. Add a Character whose id the file writes in uppercase

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/uppercase-id.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18612/api/v1/masterdata/characters/f5111175-0000-4000-8000-000000000175 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-uppercase.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\character-uppercase.json --equals id=f5111175-0000-4000-8000-000000000175 --equals "name=Character With An Uppercase Id"
```

**Expected:** every command exits `0`: the Character is found under the lowercase form of the file's own id, and
its id reads in lowercase.

**On failure:** **a `404` is the defect this step exists to catch**: the file's id was discarded for a computed one,
while the import reported success.

### 8. Name the film in capitals

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18612/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-identity/title-in-capitals.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18612/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\sources-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\sources-after.json --equals totalCount=1 --equals "items.0.title=Xyzzyidentity Harbour"
dotnet script scripts/testing/http.csx -- --url "http://localhost:18612/api/v1/masterdata/characters?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-12-out\characters-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-12-out\characters-after.json --where "items:name=Character Of The Title In Capitals" --length-equals items=1 --length-equals items.0.sources=1 --equals "items.0.sources.0.name=Xyzzyidentity Harbour"
```

**Expected:** every command exits `0`: there is still one film, under its stored title, and the new Character is
linked to it.

**On failure:** two films mean the title was compared case-sensitively and stored a second time.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Import | Staged for the Character | Read back |
|---|---|---|
| No id, and a fixed id, `newest-wins` | not read | both stored; the fixed id kept, `NeedsReview` |
| New name by id, `review`, decided and applied | `Modify`, `Pending`, on `name` only | the new name, `Complete` |
| Third name, `review` | `Blocked` | the second name |
| Uppercase id | not read | `200` under the lowercase id |
| The film's title in capitals | not read | one film; the Character linked to it |

## Canary

Build `89e019b3~1`, the commit before [#175](https://github.com/DutchJaFO/Quotinator/issues/175)'s first code
change, under a distinct tag, and run steps 1 to 8 against it. That build creates a Character only from a quote, so
nothing a file states about one by itself is stored. Step 2 already fails, with neither Character there, and
steps 4 to 8 fail with it: no Character is staged, and every lookup answers `404`. Step 3 still answers `202`,
because that build stages the unchanged quote.

**What this does not show.** The build has no Character to correct, so it cannot show an id that is discarded
(step 7), a `Complete` Character that is changed (step 6), or a second film (step 8). Each of those steps has a
reading of its own that would fail.

**Run the canary in a container of its own, never a second time in the same one.** Step 5 leaves the
Character `Complete` permanently, so a repeat run reaches step 6 with the block already in place and
cannot tell that from the behaviour it is asserting.

**Where the canary has been run, 2026-12-29.** On `89e019b3~1`: step 2 found no Character, and steps 4 to 8 failed
with it, as described above.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-12
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-12-out
```

**Expected:** the container, its volume and the output directory are gone.
