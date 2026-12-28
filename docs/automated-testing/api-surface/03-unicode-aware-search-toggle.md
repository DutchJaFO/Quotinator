# The Unicode-aware search flag reaches the running app and changes query behaviour

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #222

## Preconditions

**Beyond the Fresh profile.** Both containers run with `Quotinator__IncludeDefaultSources=false`, the second also with
`Quotinator__UnicodeAwareSearch=true`. Their content is this test's own, from
[`fixtures/accented-title.json`](fixtures/accented-title.json): one quote from a film whose title holds an `é`.

This proves that the setting reaches the running application and changes what a search finds. The matching itself is
covered by unit tests. The Home Assistant add-on sets the same variable from its `unicode_aware_search` option; that
step is not covered here.

## Determinism

- **Two containers, one difference.** The setting is read when the application starts. Both containers import the same
  file and answer the same queries.
- **Two queries, which differ in the case of one letter.** `xyzzycafé` must match with the setting off too: it shows
  that the title is stored with its accent, and that an `é` in a query arrives as one. Only then does no match for
  `xyzzycafÉ` say something about case.
- **The accented letter is percent-encoded** (`%C3%A9` for `é`, `%C3%89` for `É`), so that it does not depend on the
  encoding of the shell. For the same reason the found title is compared with the fixture's, not with text in the
  command.

## Steps

### 1. Import the quote into a container with the setting off

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-03-out
dotnet script scripts/testing/test-env.csx -- create --name qt-api-03-off --port 18103 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18103/api/v1/import --file docs/automated-testing/api-surface/fixtures/accented-title.json --duplicate-resolution newest-wins --expect 200 --status
```

**Expected:** every command exits `0`.

**On failure:** without the quote, step 2 has nothing to find. Stop.

### 2. Search in both cases with the setting off

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18103/api/v1/quotes/search?q=xyzzycaf%C3%A9&field=source" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-03-out\off-same-case.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-03-out\off-same-case.json --equals status=Ok --equals totalMatching=1 --equals-json items.0.source=docs/automated-testing/api-surface/fixtures/accented-title.json#quotes.0.source
dotnet script scripts/testing/http.csx -- --url "http://localhost:18103/api/v1/quotes/search?q=xyzzycaf%C3%89&field=source" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-03-out\off-other-case.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-03-out\off-other-case.json --equals status=NoResults --equals totalMatching=0 --length-equals items=0
```

**Expected:** every command exits `0`: the title is found with `é`, and not with `É`.

**On failure:** no match for the first query means the title is not stored as the fixture has it, or the query did not
arrive as written. A match for the second means the setting is not off by default.

### 3. Import the same quote into a container with the setting on

```
dotnet script scripts/testing/test-env.csx -- create --name qt-api-03-on --port 19103 --image quotinator:local --env Quotinator__IncludeDefaultSources=false --env Quotinator__UnicodeAwareSearch=true
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:19103/api/v1/import --file docs/automated-testing/api-surface/fixtures/accented-title.json --duplicate-resolution newest-wins --expect 200 --status
```

**Expected:** both commands exit `0`.

**On failure:** without the quote, step 4 has nothing to find. Stop.

### 4. Search in both cases with the setting on

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:19103/api/v1/quotes/search?q=xyzzycaf%C3%A9&field=source" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-same-case.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-same-case.json --equals status=Ok --equals totalMatching=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:19103/api/v1/quotes/search?q=xyzzycaf%C3%89&field=source" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-other-case.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-other-case.json --equals status=Ok --equals totalMatching=1 --equals-json items.0.source=docs/automated-testing/api-surface/fixtures/accented-title.json#quotes.0.source
dotnet script scripts/testing/http.csx -- --url "http://localhost:19103/api/v1/quotes/search?q=xyzzycafe&field=source" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-no-accent.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-03-out\on-no-accent.json --equals status=NoResults --equals totalMatching=0
```

**Expected:** every command exits `0`: the title is found with `é` and with `É`, and not with a plain `e`.

**On failure:** no match for `É` means the setting did not reach the search. A match for `e` means the search ignores
accents, or finds anything.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Query | Setting off | Setting on |
|---|---|---|
| `xyzzycafé` | `Ok`, 1 match | `Ok`, 1 match |
| `xyzzycafÉ` | `NoResults`, 0 matches | `Ok`, 1 match |
| `xyzzycafe` | not asked | `NoResults`, 0 matches |

## Canary

**The control is inside the run.** Steps 2 and 4 send the same query for `É` against the same quote, and only the
setting differs. If it never reached the search, step 4 would read `NoResults`, as step 2 does.

A build from before [#222](https://github.com/DutchJaFO/Quotinator/issues/222) (`13796011~1`) shows no more than
that: nothing there reads the setting, so step 4 would fail in the same way.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-03-off
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-03-on
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-03-out
```

**Expected:** both containers and the output directory are gone.
