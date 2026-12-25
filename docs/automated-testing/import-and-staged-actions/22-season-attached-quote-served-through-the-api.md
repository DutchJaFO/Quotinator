# A season-attached quote is served correctly through a real container

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #375

## Preconditions

Beyond the profile: one container, `qt-import-22`, publishing `18622`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Its content is this document's own
[file](fixtures/season/season-content.json) in `{dataDir}/imports/`: one universe, one series of two seasons, an episode of
the second season, and a quote from that episode. Step 6 imports [a special](fixtures/season/standalone-special.json) that
belongs to no series.

**No unit test can prove this.** The endpoint tests replace the reader with a fake, and a fake never lets Dapper build a
row from a real `INTEGER` column. Writing this document found that defect: the first live `GET /masterdata/sources/{id}` for
an episode answered `500`, because the season's number was declared `int` where SQLite returns `long`, while every unit test
was green.

## Determinism

- **Every value asserted is this document's own**, and its files are the only content in the database.
- **Ids are read from a response, never written down**, except the quotes', which their files state.
- **Until step 6 there is one source**, so the first in the list is the episode.
- **The special is the control.** It is of the same type and has no season, so a response that attached a season to every
  source would be noticed.

## Explicitly not covered here

**That the bundled Avatar seasons are the right ones.** This document is about how a season is loaded and served, not about
what the bundled file says.

## Steps

### 1. Start with this document's own content

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-22-data --delete C:\repos\Quotinator\.claude\temp\qt-import-22-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\season\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-22-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\season\season-content.json C:\repos\Quotinator\.claude\temp\qt-import-22-data\imports\season-content.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-22 --port 18622 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-22-data --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is healthy, so the seed has finished.

**On failure:** every step below reads this container. Stop.

### 2. The seasons are served with their display names

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18622/api/v1/masterdata/seasons?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-22-out\seasons.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\seasons.json --equals totalCount=2 --where items:number=1 --length-equals items=1 --equals "items.0.title=Part One" --equals "items.0.subtitle=Low Tide" --equals "items.0.displayName=Part One: Low Tide" --equals "items.0.series.name=Xyzzyseason Show"
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\seasons.json --where items:number=2 --length-equals items=1 --equals "items.0.title=Part Two" --equals "items.0.subtitle=High Tide" --equals "items.0.displayName=Part Two: High Tide" --equals "items.0.series.name=Xyzzyseason Show"
```

**Expected:** every command exits `0`: both seasons, each with its title and subtitle joined, and its series by name.

### 3. The list of sources names the episode's season

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18622/api/v1/masterdata/sources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-22-out\sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\sources.json --equals totalCount=1 --equals "items.0.title=Xyzzyseason Second Episode" --equals items.0.type=tv --equals items.0.date=2026-02-14 --equals "items.0.series.name=Xyzzyseason Show" --equals "items.0.season.name=Part Two: High Tide" --not-empty items.0.season.id
```

**Expected:** both commands exit `0`: the season is named by its display name, not by its number, and it is the second one.

### 4. The source read by its id names the same season

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18622/api/v1/masterdata/sources/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-22-out\sources.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-22-out\source-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-22-out\source-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-22-out\source.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\source.json --equals "title=Xyzzyseason Second Episode" --equals "season.name=Part Two: High Tide" --equals-json season.id=C:\repos\Quotinator\.claude\temp\qt-import-22-out\sources.json#items.0.season.id --equals-json series.id=C:\repos\Quotinator\.claude\temp\qt-import-22-out\sources.json#items.0.series.id
```

**Expected:** every command exits `0`. The list reads the seasons of many sources in one query and this endpoint reads one, each
through a reader of its own, and both were broken by the defect above.

### 5. The quote resolves to the episode, not to the show

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18622/api/v1/quotes/search?q=Xyzzyseason+harbour&field=quote" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-22-out\search.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\search.json --length-equals items=1 --equals items.0.id=4b8e2c60-9d15-4a37-8f04-5c2a1d220001 --equals "items.0.source=Xyzzyseason Second Episode" --equals "items.0.character=Xyzzyseason Pilot" --equals "items.0.series.name=Xyzzyseason Show" --equals "items.0.universe.name=Xyzzyseason Universe"
```

**Expected:** both commands exit `0`. A quote carries no season of its own: it is reached through the quote's source, which steps
3 and 4 read.

### 6. A source without a season is given none

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18622/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\season\standalone-special.json --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18622/api/v1/masterdata/sources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-22-out\both-sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\both-sources.json --equals totalCount=2 --where "items:title=Xyzzyseason Standalone Special" --length-equals items=1 --equals items.0.type=tv --absent items.0.season --absent items.0.series
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-22-out\both-sources.json --where "items:season.name=Part Two: High Tide" --length-equals items=1 --equals "items.0.title=Xyzzyseason Second Episode"
```

**Expected:** every command exits `0`: two sources, and only the episode names a season.

### 7. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-22 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18622/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-22 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. Two seasons of *Xyzzyseason Show*, named *Part One: Low
Tide* and *Part Two: High Tide*. The episode named the second one, with the same season id and series id in the list and by its
own id. Search served the quote with its film, character, series and universe. After the special was added there were two
sources, and it named neither a season nor a series. No exception was logged until the malformed upload logged its
`JsonReaderException`.

## Canary

Build `5870db81`, the commit before [#375](https://github.com/DutchJaFO/Quotinator/issues/375)'s first code change, under a
distinct tag, and run steps 1 to 5 with that image in place of `quotinator:local`, going on after a failure.

Step 1 must pass: a file with a list that build does not know is still loaded. Step 2 must fail, because there is no endpoint
for seasons, and steps 3 and 4 because no source names one. Step 5 must pass: a quote's series and universe are older than its
season.

**Where the canary has been run, 2026-12-25.** On `5870db81` steps 1 and 5 passed. Step 2 failed on a `404` for the seasons,
step 3 on the season's name and id alone, and step 4 on having no season id to compare with. That build has no seasons at all,
so this shows that the document notices a missing season, not that it would notice the `500` described above.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-22 --bind C:\repos\Quotinator\.claude\temp\qt-import-22-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-22-data --delete C:\repos\Quotinator\.claude\temp\qt-import-22-out
```

**Expected:** the container and both directories are gone.
