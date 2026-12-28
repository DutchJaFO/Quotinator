# The endpoints backed by the generic repository return their records with lowercase ids

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #210

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Its content is this
test's own, from [`fixtures/every-entity-type.json`](fixtures/every-entity-type.json): one record of every entity type
below. The episode, its season, its series, its universe and its character are linked to each other.

`RepositorySql.cs`'s generic queries build an explicit column list via a caller-supplied `IEntityColumnMetadata`
rather than `SELECT *`, wrapping every id column the way hand-written `Sql.cs` queries do. This test reads the two
of them the masterdata and conversation endpoints use: `SelectPage`, behind every list, and `SelectById`, behind a
record fetched by its id.

## Determinism

- **Every list holds exactly one record, and its name is checked with its id.** An empty page answers `200` too, and
  says nothing about its ids.
- **An id is checked where the record is, and where another record refers to it.** The references come from queries
  of their own, not from the generic repository.
- **Every id the file states holds a letter.** The ids of the universe, the series, the season and the character are
  derived from their names, so they are the same in every run of one build; `--lower-case` fails on an id without a
  letter instead of passing.
- **A Source is fetched in both casings, and once by an id that exists nowhere.** Without the last one, an endpoint
  that ignores the id would pass.

## Steps

### 1. Create this test's own environment, and import one record of every type

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-05-out
dotnet script scripts/testing/test-env.csx -- create --name qt-id-05 --port 18205 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18205/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/every-entity-type.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\import.json --length-equals errors=0 --length-equals pendingActionIds=0
```

**Expected:** every command exits `0`: the container is up, and the import is complete, with nothing staged and no
error.

**On failure:** every step below reads this content. Stop.

### 2. Read each list

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/sources --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\sources.json --length-equals items=1 --equals "items.0.title=Xyzzyentity Episode" --equals items.0.id=a5abcd02-0000-4000-8000-000000000002 --lower-case items.0.series.id --lower-case items.0.season.id
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/characters --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\characters.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\characters.json --length-equals items=1 --equals "items.0.name=Xyzzyentity Captain" --lower-case items.0.id --equals items.0.sources.0.id=a5abcd02-0000-4000-8000-000000000002
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/people --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\people.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\people.json --length-equals items=1 --equals "items.0.name=Xyzzyentity Writer" --equals items.0.id=a5abcd03-0000-4000-8000-000000000003
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/series --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\series.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\series.json --length-equals items=1 --equals "items.0.name=Xyzzyentity Series" --lower-case items.0.id --lower-case items.0.universe.id
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/universes --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\universes.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\universes.json --length-equals items=1 --equals "items.0.name=Xyzzyentity Universe" --lower-case items.0.id
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/seasons --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\seasons.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\seasons.json --length-equals items=1 --equals "items.0.title=Book One" --lower-case items.0.id --lower-case items.0.series.id
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/stagedirections --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\stagedirections.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\stagedirections.json --length-equals items=1 --equals items.0.id=a5abcd04-0000-4000-8000-000000000004 --equals-json items.0.text=docs/automated-testing/identity-and-casing/fixtures/every-entity-type.json#stageDirections.0.text
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/soundcues --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\soundcues.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\soundcues.json --length-equals items=1 --equals items.0.id=a5abcd05-0000-4000-8000-000000000005 --equals-json items.0.text=docs/automated-testing/identity-and-casing/fixtures/every-entity-type.json#soundCues.0.text
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/conversations --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\conversations.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\conversations.json --length-equals items=1 --equals "items.0.description=Xyzzyentity exchange" --equals items.0.id=a5abcd06-0000-4000-8000-000000000006
```

**Expected:** every command exits `0`: each of the nine lists holds its one record, under its lowercase id, and the
records linked to it are named by a lowercase id too.

**On failure:** a list without its record says nothing about ids: look at the import first. A value that differs only
in casing is the defect this test exists to catch.

### 3. Fetch one Source by its id in both casings, and by an id that exists nowhere

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/sources/a5abcd02-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\by-lower.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\by-lower.json --equals id=a5abcd02-0000-4000-8000-000000000002 --equals "title=Xyzzyentity Episode"
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/sources/A5ABCD02-0000-4000-8000-000000000002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-05-out\by-upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-05-out\by-upper.json --equals id=a5abcd02-0000-4000-8000-000000000002 --equals "title=Xyzzyentity Episode"
dotnet script scripts/testing/http.csx -- --url http://localhost:18205/api/v1/masterdata/sources/a5abcd02-0000-4000-8000-00000000ffff --expect 404 --status
```

**Expected:** every command exits `0`: both casings find the same Source, under its lowercase id, and an id that exists
nowhere answers `404`.

**On failure:** a `404` for one casing only means the lookup depends on casing.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Reading | Value |
|---|---|
| Records per list | 1 in each of the nine |
| Ids of those records | lowercase in all nine |
| Ids of the records they refer to | lowercase: a Source's series and season, a Character's Source, a series' universe, a season's series |
| The Source by its lowercase and its uppercase id | `200` for both, under the lowercase id |
| An id that exists nowhere | `404` |

## Canary

Build `efe1ffe7~1`, the commit before [#210](https://github.com/DutchJaFO/Quotinator/issues/210)'s first code
change, under a distinct tag, and run steps 1 to 3 against it. That build rendered the id of every masterdata record
and conversation in uppercase. So every list of step 2 must hold its record under an uppercase id, and step 3 must
find the Source in both casings, also under an uppercase id. Seasons came later, so that list answers `404` and the
Source names no season.

**Where the canary has been run, 2026-12-29.** On `efe1ffe7~1`: eight lists held their record under an uppercase id,
the seasons answered `404`, and step 3 read an uppercase id for both casings.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-id-05
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-05-out
```

**Expected:** the container, its volume and the output directory are gone.
