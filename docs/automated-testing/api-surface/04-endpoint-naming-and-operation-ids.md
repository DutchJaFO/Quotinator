# Endpoint names and summaries follow the standard, including the breaking operationId renames

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #279

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. The quote step 5
reads is this folder's own, from [`fixtures/baseline-quotes.json`](fixtures/baseline-quotes.json).

An `operationId` becomes part of the published OpenAPI spec, which a generated client can depend on, so
renaming one is a breaking change. This test confirms the renames landed and the old values are gone
everywhere, not just where they were edited.

## Determinism

- **Each operation is read by its own path in the parsed spec**, so a check that finds nothing fails by name
  instead of counting `0`. Every pattern here was once written `"operationId":"X"` against a pretty-printed spec
  that says `"operationId": "X"`, and the removal half passed for months on a pattern that could never have
  matched anything.
- **Every comparison of a name or summary is exact, casing included**: `by ID` differs from `by id`, and
  `List series` from `List Series`, only in case.
- **The old operationIds must be absent from the whole spec**, not merely from the two endpoints that were
  renamed. The text search that shows this is first shown finding the new names in the same file.
- **The endpoints are named here, so a new one is not covered by itself.** On the day of the measurement below, step
  4 covers every by-ID endpoint, and step 3 every endpoint whose summary starts with `List`. The audit log's own
  list has the summary `Get audit log`, and is not read here.

## Steps

### 1. Create this test's own environment, and save the published spec

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-04-out
dotnet script scripts/testing/test-env.csx -- create --name qt-api-04 --port 18104 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18104/openapi/v1.json --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --not-empty openapi --present paths./api/v1/quotes.get
```

**Expected:** every command exits `0`: the container is up, and the saved file is an OpenAPI document.

**On failure:** every step below reads this file. Stop.

### 2. Confirm the two renamed operations, and that their old names are gone

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals paths./api/v1/import/batches.get.operationId=GetAllImportBatches --equals paths./api/v1/import/file-resources.get.operationId=GetAllFileResources
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json GetAllImportBatches --expect-text C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json GetAllFileResources
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-no-text C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json GetImportBatches
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-no-text C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json GetFileResources
```

**Expected:** every command exits `0`: both operations have their new name, and neither old name occurs anywhere in
the spec.

**On failure:** an old name found while the operations have their new one means another place still uses it.

### 3. Read the summary of the list endpoints

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/quotes.get.summary=List quotes" --equals "paths./api/v1/conversations.get.summary=List conversations" --equals "paths./api/v1/notifications.get.summary=List notifications" --equals "paths./api/v1/admin/backups.get.summary=List backups"
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/import/batches.get.summary=List import batches" --equals "paths./api/v1/import/file-resources.get.summary=List captured import files" --equals "paths./api/v1/import/actions.get.summary=List staged import actions"
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/masterdata/sources.get.summary=List sources" --equals "paths./api/v1/masterdata/characters.get.summary=List characters" --equals "paths./api/v1/masterdata/people.get.summary=List people" --equals "paths./api/v1/masterdata/series.get.summary=List series" --equals "paths./api/v1/masterdata/universes.get.summary=List universes" --equals "paths./api/v1/masterdata/seasons.get.summary=List seasons" --equals "paths./api/v1/masterdata/stagedirections.get.summary=List stage directions" --equals "paths./api/v1/masterdata/soundcues.get.summary=List sound cues"
```

**Expected:** every command exits `0`: each of the 15 summaries reads `List x`, with a lowercase plural noun.

**On failure:** the command names the path and prints the summary it found.

### 4. Read the summary of every by-ID endpoint

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/quotes/{id}.get.summary=Quote by ID" --equals "paths./api/v1/conversations/{id}.get.summary=Conversation by ID" --equals "paths./api/v1/import/batches/{id}.get.summary=Import batch by ID" --equals "paths./api/v1/import/file-resources/{id}.get.summary=Captured import file by ID"
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/masterdata/sources/{id}.get.summary=Source by ID" --equals "paths./api/v1/masterdata/characters/{id}.get.summary=Character by ID" --equals "paths./api/v1/masterdata/people/{id}.get.summary=Person by ID" --equals "paths./api/v1/masterdata/series/{id}.get.summary=Series by ID" --equals "paths./api/v1/masterdata/universes/{id}.get.summary=Universe by ID" --equals "paths./api/v1/masterdata/seasons/{id}.get.summary=Season by ID" --equals "paths./api/v1/masterdata/stagedirections/{id}.get.summary=Stage direction by ID" --equals "paths./api/v1/masterdata/soundcues/{id}.get.summary=Sound cue by ID"
```

**Expected:** both commands exit `0`: every by-ID endpoint's summary reads `X by ID`, with a capitalised `ID`.

**On failure:** the command names the path and prints the summary it found.

### 5. Call an operation the spec names

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\spec.json --equals "paths./api/v1/quotes/{id}.get.operationId=GetQuoteById"
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18104/api/v1/import --file docs/automated-testing/api-surface/fixtures/baseline-quotes.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18104/api/v1/quotes/7c1e4a90-3f5b-4d27-9a18-6be02d7f1a01 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-api-04-out\quote.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-api-04-out\quote.json --equals id=7c1e4a90-3f5b-4d27-9a18-6be02d7f1a01
```

**Expected:** every command exits `0`: the path the spec gives for `GetQuoteById` answers with that quote.

**On failure:** the spec describes a path the application does not serve.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Reading | Value |
|---|---|
| Renamed operations | `GetAllImportBatches` and `GetAllFileResources`; neither old name anywhere in the spec |
| Summaries `List x` | all 15 as the step states them |
| Summaries `X by ID` | all 12 as the step states them |
| The path of `GetQuoteById` | `200`, with the quote asked for |

**The rendered page was confirmed once, during #339's full run:** `/scalar/v1` was loaded in a browser with every
operation group expanded, and showed the summaries exactly as the spec has them. Scalar does not transform the
text, so reading the spec tests the same claim.

**What this document no longer reads.** Until #473 it also counted the endpoint's own name in the container's log.
That name and the `operationId` are one constant in the code since #279, so they cannot differ.

## Canary

Build `2d3437b8~1`, the commit before [#279](https://github.com/DutchJaFO/Quotinator/issues/279)'s renames, under a
distinct tag, and run steps 1 to 5 against it. Step 2 must find both old names. Step 3 must find
`All quotes (paginated)`, `All people (paginated)` and `List Series`, and step 4 `Import batch by id` and
`Captured import file by id`. The seasons and the backups list were added after that build, so they are absent there.
Step 5 passes: it checks the spec against the application, not the names.

**Where the canary has been run, 2026-12-29.** On `2d3437b8~1`: every command of step 2 failed, and steps 3 and 4 read
exactly the old summaries named above.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-04
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-04-out
```

**Expected:** the container, its volume and the output directory are gone.
