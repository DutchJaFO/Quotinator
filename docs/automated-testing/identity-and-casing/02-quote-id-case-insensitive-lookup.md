# A quote resolves by id in either casing, and always renders its id canonically

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #210

## Preconditions

Beyond the profile: one container, `qt-id-02`, publishing `18202`, started with `Quotinator__IncludeDefaultSources=false`, so
the database holds only this document's own [quote](fixtures/uppercase-quote.json), whose file writes its id in uppercase.

An entity id is lowercase wherever this application presents one, and an id is matched whatever its casing:
[ADR 012](../../architecture-decisions/012-canonicalize-entity-ids-at-capture.md). Before #210,
`GET /quotes/{id}` matched only the casing the row was stored in.

## Determinism

- **The file's id is uppercase on purpose** (`F0000210-…`): with a lowercase one, both lookups would ask for what the file says.
- **The quote has no genre**, so the build before #210 can store it: there, a genre row names its quote in lowercase, the quote
  itself keeps the file's casing, and the import fails on the missing match.
- **Both casings are requested**, and each response's id is compared exactly, casing included.
- **An id that differs in its last digit is requested too**, so a lookup that returns the only quote whatever it is asked for
  fails.

## Explicitly not covered here

- **How the id is stored.** Every read lowers the id it returns, so no endpoint shows the stored casing.
  `ImportActionPlannerTests.PlanAsync_UppercaseExplicitQuoteId_ResolvedIdIsCanonicalLowercase` holds it.
- **Every other comparison of an id.** `Quotinator.Data.Diagnostics.SqlIdCaseGuard` scans every SQL query for an unwrapped id
  comparison, at unit-test tier: `SqlConstant_PassesIdCaseGuard` and `AssembledQuery_PassesIdCaseGuard` in both
  `Quotinator.Core.Tests` and `Quotinator.Data.Tests`, with `RepositorySqlFactory_PassesIdCaseGuard` and
  `AllJoinStrategies_BuildSql_PassesIdCaseGuard` in the latter.
- **The other endpoints that take an id.** The guard proves the SQL is wrapped, not that each endpoint passes the id to it.
  [`05-generic-repository-select-list-wrapping.md`](05-generic-repository-select-list-wrapping.md) exercises Source; the rest is
  [#341](https://github.com/DutchJaFO/Quotinator/issues/341).

## Steps

### 1. Import a quote whose file writes its id in uppercase

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-02-out
dotnet script scripts/testing/test-env.csx -- create --name qt-id-02 --port 18202 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18202/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/uppercase-quote.json --duplicate-resolution newest-wins --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-id-02-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-02-out\import.json --equals summary.imported=1
```

**Expected:** every command exits `0`: the quote is stored.

**On failure:** no lookup below can tell a case-sensitive read from a quote that was never stored. Stop.

### 2. Fetch the quote by the lowercase form of its id

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18202/api/v1/quotes/f0000210-0000-4000-8000-000000000210 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-id-02-out\lower.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-02-out\lower.json --equals id=f0000210-0000-4000-8000-000000000210 --equals "source=Xyzzycasing Film"
```

**Expected:** every command exits `0`: this document's quote, its id in lowercase although the file wrote it in uppercase.

**On failure:** a `404` means the lookup matches only the casing the file wrote; an uppercase `id` means the response presents
an id as it was written.

### 3. Fetch the same quote by the casing the file uses

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18202/api/v1/quotes/F0000210-0000-4000-8000-000000000210 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-id-02-out\upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-02-out\upper.json --equals id=f0000210-0000-4000-8000-000000000210 --equals "source=Xyzzycasing Film"
```

**Expected:** every command exits `0`: the same quote, its id again in lowercase, not as it was asked for.

**On failure:** a `404` means the lookup matches only one casing; an uppercase `id` means the response echoes the id it was given.

### 4. An id that belongs to nothing finds nothing

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18202/api/v1/quotes/f0000210-0000-4000-8000-000000000211 --expect 404 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18202/api/v1/quotes/F0000210-0000-4000-8000-000000000211 --expect 404 --status
```

**Expected:** every command exits `0`: `404` in both casings.

**On failure:** a `200` means the lookup returns a quote whatever id it is given, so steps 2 and 3 showed nothing.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup passed. The import stored one
quote and one source. Both casings answered `200` with the id `f0000210-0000-4000-8000-000000000210`, and the id that belongs to
nothing answered `404` in both.

## Canary

Build `457ac624`, the commit before [#210](https://github.com/DutchJaFO/Quotinator/issues/210)'s first code change, as
`quotinator:canary-210`, and run every step against it, going on past step 2.

Step 2 must answer `404`: the file writes the id in uppercase and step 2 asks for the lowercase form, which that build treats as a
different id. Steps 1 and 3 are the control: the import passes, and asking in the file's own casing finds the quote, so step 2's
`404` is about the casing. Step 3's `id` check fails too, since that build returns the id as it was written.

**Where the canary has been run, 2026-12-25.** Against `457ac624`: step 1 passed, step 2 answered `404`, step 3 answered `200` with
the id in uppercase, and step 4 passed.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-id-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-02-out
```

**Expected:** the container and the output directory are gone.
