# A Source discovered from a quote carries that quote's date

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #191, #245

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so its only
Sources are this test's own, from two files: [`first.json`](fixtures/source-dates/first.json) and
[`later.json`](fixtures/source-dates/later.json).

A Source discovered implicitly from a quote, with no `sources[]` entry naming it, previously never carried
a date, even when the resolving quote had one (#191). A Source declared in `sources[]` without a date never got
one from a later quote either (#245).

## Determinism

- **Three films, one for each way a date can arrive.** *Discovered* has no `sources[]` entry, and its quote
  states a date. *Declared* has an entry without a date, and only a quote in a later file states one.
  *Undated* has a quote that states none.
- ***Undated* is the control.** A build that gave every Source some date would pass on the first two alone. A
  Source without a date is correct when nothing states one.
- ***Declared* is read before and after the file that states its date**, so it is seen without one first.
- **The bundled files are not used.** How many of their Sources carry a date changes with the data, so it could
  only be judged as "a large majority". `InitialiseAsync_AllSourceFiles_SeedsSourceDatesFromQuotes` seeds them and
  checks one title's date.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-10-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-10 --port 18610 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Import a dated quote, an undated one, and an entry without a date

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18610/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/source-dates/first.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-10-out\first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\first.json --equals summary.imported=2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18610/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-first.json
```

**Expected:** every command exits `0`: both quotes are stored and the Sources are listed.

**On failure:** without these Sources there is nothing to read below. Stop.

### 3. Read the date of each of the three

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-first.json --where "items:title=Xyzzydate Discovered" --length-equals items=1 --equals items.0.date=1980
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-first.json --where "items:title=Xyzzydate Declared" --length-equals items=1 --absent items.0.date
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-first.json --where "items:title=Xyzzydate Undated" --length-equals items=1 --absent items.0.date
dotnet script scripts/testing/http.csx -- --url http://localhost:18610/api/v1/quotes/b1910001-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-10-out\quote-discovered.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\quote-discovered.json --equals "source=Xyzzydate Discovered" --equals date=1980
```

**Expected:** every command exits `0`: *Discovered* is dated `1980`, as its Source and on its quote; *Declared*
and *Undated* have no date yet.

**On failure:** *Discovered* without a date is the defect. A date on either of the others was stated by nobody.

### 4. Import a later file that states the declared film's date

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18610/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/source-dates/later.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-10-out\later.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\later.json --equals summary.imported=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18610/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-later.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-later.json --where "items:title=Xyzzydate Declared" --length-equals items=1 --equals items.0.date=1993
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-later.json --where "items:title=Xyzzydate Discovered" --length-equals items=1 --equals items.0.date=1980
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-10-out\sources-later.json --where "items:title=Xyzzydate Undated" --length-equals items=1 --absent items.0.date
```

**Expected:** every command exits `0`: *Declared* now has the date `1993`, on the one Source it already had, and
the other two are as they were.

**On failure:** no date means a declared Source is never completed by a later quote. Two Sources of that title
mean the quote opened a second one beside it.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Source | After the first file | After the later file |
|---|---|---|
| *Discovered* | `1980` | `1980` |
| *Declared* | no date | `1993`, on the same Source |
| *Undated* | no date | no date |

On the bundled files, the same day, `434` of `473` Sources carried a date. The rest are titles whose quotes
state none, which is missing upstream data rather than a defect in this path.

## Canary

Build `00ffc94a~1`, the commit before [#191](https://github.com/DutchJaFO/Quotinator/issues/191), under a
distinct tag, and run steps 1 to 4 against it. A Source discovered from a quote carried no date before #191, so
step 3 finds *Discovered* without one, as its Source and on its quote. Step 4 finds *Declared* without one as well,
since [#245](https://github.com/DutchJaFO/Quotinator/issues/245) came later still.

Steps 3 and 4 each cover a different path. A build with only #191 passes step 3 and leaves *Declared* without its
date for good.

**Where the canary has been run, 2026-12-26.** On `00ffc94a~1`: steps 1 and 2 passed, step 3 found *Discovered* and its
quote without a date, and step 4 found *Discovered* and *Declared* without one. A build between #191 and #245 has
not been run.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-10
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-10-out
```

**Expected:** the container, its volume and the output directory are gone.
