# A Character's Source links are per-Source, and survive the many-to-many mechanism change

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #179

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so its only
Characters and Sources are this test's own, from the files in
[`fixtures/character-sources/`](fixtures/character-sources/two-films.json).

Character no longer has a `SourceId` column; a Character's Source links live in
`Quotinator_CharacterSource` instead. **Matching remains per-Source in meaning**: only the mechanism
changed. Since #174 a Character is shared between Sources of one Series; the two films here belong to none.

Both halves must run: a brand-new Character on an existing Source gets exactly one link, and the
same Character *name* under a *different* Source still creates a separate row.

## Determinism

- **Both films exist before the Character does**, one of them with another Character. Step 2 counts two Sources
  and step 4 counts two again, so steps 3 and 4 are seen to link to Sources that were already there.
- **Each Character is selected by its name and its film together**, so two rows of one name are told apart, and
  the number of links on each is read from that row.
- **The second half is the one that can silently pass wrongly.** If the two films shared one Character, it would
  have two links and there would be one row of that name; only asserting two rows with one link each catches it.
- **The absence in step 2 is read with the filter that finds the Character later**, and the same reading finds the
  other Character.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-09-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-09 --port 18609 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Import the two films, and read what is there

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18609/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-sources/two-films.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18609/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-09-out\sources-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\sources-before.json --equals totalCount=2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18609/api/v1/masterdata/characters?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-before.json --where "items:name=Lookout (Smoke Test)" --length-equals items=1 --length-equals items.0.sources=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-before.json --where "items:name=Striker (Smoke Test)" --length-equals items=0
```

**Expected:** every command exits `0`: there are two Sources, the other Character is there with one link, and
the Character under test does not exist.

**On failure:** without these films, or with the Character already there, the steps below prove nothing. Stop.

### 3. Import a new Character on the first film

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18609/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-sources/first-film.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18609/api/v1/masterdata/characters?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-first.json --equals totalCount=2 --where "items:name=Striker (Smoke Test)" --length-equals items=1 --length-equals items.0.sources=1 --equals "items.0.sources.0.name=Xyzzycharacter Harbour"
```

**Expected:** every command exits `0`: one Character was added, with one link, to the first film.

**On failure:** no link means the Character was stored without its Source. Stop.

### 4. Import the same Character name on the second film

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18609/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/character-sources/second-film.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18609/api/v1/masterdata/characters?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-second.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-second.json --equals totalCount=3 --where "items:name=Striker (Smoke Test)" --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-second.json --where "items:name=Striker (Smoke Test)" --where "items:sources.0.name=Xyzzycharacter Harbour" --length-equals items=1 --length-equals items.0.sources=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\characters-second.json --where "items:name=Striker (Smoke Test)" --where "items:sources.0.name=Xyzzycharacter Lighthouse" --length-equals items=1 --length-equals items.0.sources=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18609/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-09-out\sources-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-09-out\sources-after.json --equals totalCount=2
```

**Expected:** every command exits `0`: there are two Characters of that name, each with one link, one to each
film, and still two Sources.

**On failure:** one Character with two links means the name was matched across Sources.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Stage | Characters | Of the name under test | Their links |
|---|---|---|---|
| Two films imported | 1 | 0 | none |
| After the first film's quote | 2 | 1 | 1, to the first film |
| After the second film's quote | 3 | 2 | 1 each, one to each film |

There were two Sources before and after.

## Canary

No older build can stand in for the failure this document looks for. Before
[#179](https://github.com/DutchJaFO/Quotinator/issues/179) the same two imports also gave two separate
Characters, through a `SourceId` column, and there was no endpoint to read them from. No build is known that
matches one name across unrelated Sources.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-09
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-09-out
```

**Expected:** the container, its volume and the output directory are gone.
