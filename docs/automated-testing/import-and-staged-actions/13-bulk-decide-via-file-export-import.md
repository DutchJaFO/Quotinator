# Bulk-deciding a staged batch via file export and re-import, in both wire formats

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #163, #411

## Preconditions

`GET /import/actions/export` flattens every decidable field of a batch's `Pending`/`Decided`/`Blocked`/`Stale`
Modify actions into rows; `POST /import/actions/bulk-decide` reads an edited version of that export
back and applies each row's decision.

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. The content is
this test's own, from [`fixtures/bulk-decide/`](fixtures/bulk-decide/stored.json): a file of six quotes, and three
conflicting files of two quotes each, one per batch. Each conflicting import must return `202`, which confirms
that it left something to decide.

## Determinism

**An export sent back through bulk-decide must round-trip cleanly with zero errors. That exact scenario
caught a bug no unit test could.**

ASP.NET's app-wide camelCase JSON default (`ConfigureHttpJsonOptions` in `Program.cs`) means export's
output is genuinely camelCase, but the reader of the uploaded rows had no explicit `JsonSerializerOptions` and
silently fell back to `System.Text.Json`'s case-sensitive, PascalCase-only library default. Every row failed with
"missing required properties" despite the data being present.

**Every unit-level round trip used bare `JsonSerializer` calls on both sides, which silently agreed on
PascalCase and never exercised the app's real configuration.** Only a live HTTP round trip through the
actual pipeline surfaces this class of bug, which is why this test sends the export's own output back,
with only its decisions filled in, rather than hand-writing an input.

- **The export of a pending conflict carries no decisions.** Each round trip therefore sets `keep` on the
  `quoteText` rows first, the only field the conflicting files disagree on.
- **Which rows those are is checked, not assumed.** The export gives each quote its eight decidable fields in a
  fixed order, `quoteText` first, so with two quotes they are the first and the ninth row: `0` and `8` in the
  JSON, `1` and `9` in the CSV. Steps 2 and 5 confirm it on the JSON export, and step 4's CSV has the same rows in
  the same order. A field added to a quote moves the ninth row, and step 2's check then fails by name.
- **Each batch conflicts with different quotes.** A conflict already awaiting review is recognised as
  already reported and stages nothing new, so three batches of the same two quotes would leave the
  second and third empty.
- **The malformed-row batch has two actions**, so "one bad row never aborts the rest" is observable:
  one action's row is corrupted, the other's is decided, and each is read back.

## Steps

### 1. Create this test's own environment, and store the six quotes

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-13-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-13 --port 18613 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18613/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/bulk-decide/stored.json --duplicate-resolution newest-wins --expect 200 --status
```

**Expected:** every command exits `0`: the container is up and holds the six quotes.

**On failure:** every step below conflicts with these quotes. Stop.

### 2. Stage a batch, and export it as JSON

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18613/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/bulk-decide/conflicting-for-json.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-batch.json --length-equals pendingActionIds=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/export?batchId={id}&format=json" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-export-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-export-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-export.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-export.json --equals 0.field=quoteText --equals 8.field=quoteText --absent 0.decision --absent 8.decision
```

**Expected:** every command exits `0`: two actions are pending, and the export has their `quoteText` rows where
step 3 edits them, without a decision.

**On failure:** a `200` from the import means nothing conflicted, so there is nothing to decide. Stop.

### 3. Decide the export, send it back, and apply

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json-set --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-export.json --set 0.decision=keep --set 8.decision=keep --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-decided.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/bulk-decide?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-decide-url.txt --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-decided.json --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-result.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-result.json --equals actionsDecided=2 --length-equals errors=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\json-apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18613/api/v1/quotes/a4110001-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\quote-kept.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\quote-kept.json --equals "quote=The stored line 1."
```

**Expected:** every command exits `0`: both actions are decided without an error, the batch applies, and the first
quote keeps its stored text, which is what `keep` asked for.

**On failure:** errors with *"missing required properties"* are the camelCase defect this document
exists for. Errors naming `quoteText` as ambiguous mean the decisions were not read from the file.

### 4. Repeat the round trip as CSV

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18613/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/bulk-decide/conflicting-for-csv.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/export?batchId={id}&format=csv" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-export-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-export-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-export.csv
dotnet script scripts/testing/corrupt-csv-cell.csx -- --in C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-export.csv --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-half.csv --column Decision --value keep --row 1
dotnet script scripts/testing/corrupt-csv-cell.csx -- --in C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-half.csv --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-decided.csv --column Decision --value keep --row 9
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/bulk-decide?batchId={id}&format=csv" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-decide-url.txt --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-decided.csv --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-result.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\csv-result.json --equals actionsDecided=2 --length-equals errors=0
```

**Expected:** every command exits `0`: each edit reports the cell it filled, and both actions are decided without
an error. The batch is left decided and not applied; step 3 covers applying.

**On failure:** errors naming `quoteText` as ambiguous mean the edited rows are not the `quoteText` rows, or the
decisions were not read.

### 5. Send back a copy with one malformed row

**This needs a batch of its own.** In both batches above every action is decided already, so "the other action is
still decided" would be true before the call.

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18613/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/bulk-decide/conflicting-for-malformed-row.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/export?batchId={id}&format=json" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows.json --equals 0.field=quoteText --equals 8.field=quoteText
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/export?batchId={id}&format=csv" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-export-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-export-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-export.csv
dotnet script scripts/testing/corrupt-csv-cell.csx -- --in C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-export.csv --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-half.csv --column Decision --value not-a-choice --row 1
dotnet script scripts/testing/corrupt-csv-cell.csx -- --in C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-half.csv --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided.csv --column Decision --value keep --row 9
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/bulk-decide?batchId={id}&format=csv" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decide-url.txt --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided.csv --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-result.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-result.json --equals actionsDecided=1 --length-equals errors=2 --contains errors.0.message=not-a-choice --contains errors.1.message=quoteText
```

**Expected:** every command exits `0`: the call answers **`200`, never `422` for the whole request**, with one
action decided and two errors. Both concern the corrupted row's action: its decision is not a recognised value,
and its `quoteText` is therefore still ambiguous.

**On failure:** no action decided means the bad row aborted the rest of the file.

### 6. Read both actions of that batch back

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions?batchId={id}&status=pending&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-pending.json --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows.json#0.actionId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions?batchId={id}&status=decided&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided.json --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows.json#8.actionId
```

**Expected:** every command exits `0`: the action of the corrupted row is still `Pending`, and the action of the
other row is `Decided`. "One bad row never aborts the rest of the file", the contract `POST /import` has too.

**On failure:** both pending means the good row was not carried out although it was counted.

### 7. Send requests that must be refused

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18613/api/v1/import/actions/bulk-decide?batchId={id}&format=xml" --value id=C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-13-out\unknown-format-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\unknown-format-url.txt --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-rows.json --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\unknown-format.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\unknown-format.json --contains detail=csv
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decide-url.txt --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\bad-decided.csv --no-key --expect 401 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18613/api/v1/import/actions/bulk-decide --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-13-out\no-batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-13-out\no-batch.json --equals status=422 --contains detail=batchId
```

**Expected:** every command exits `0`:

- an unknown `format` answers `422`, with a `detail` about the format;
- a request without an admin key answers `401`;
- a request with neither a `batchId` nor a body answers `422` with a `detail` naming the `batchId`, never a bare
  `400` with none.

**On failure:** a bare `400` on the last call means the framework's binder answered before the handler; see
*Observed effect*.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Batch | Pending | Decided by the file | Errors |
|---|---|---|---|
| JSON | 2 | 2 | 0; applied, and the stored text kept |
| CSV | 2 | 2 | 0 |
| CSV with one malformed row | 2 | 1 | 2: `Row 1: 'not-a-choice' is not a recognised Decision value.` and `The following fields are ambiguous and need an explicit decision: quoteText` |

After the last one, the action of row 1 was `Pending` and that of row 9 `Decided`. The refused requests answered
`422` with `'format' must be either 'csv' or 'json'.`, `401`, and `422` with `You must provide a batchId.`

Two live-only bugs were found during #163's own T2 pass. The camelCase deserialization failure described in
*Determinism* was the first.

The second: a request with neither `batchId` nor a multipart body returned a bare, uninformative `400`
with no `detail`. The endpoint bound `IFormFile? file` directly as a minimal-API parameter, which
requires a form content-type to even attempt binding, so a request with no `Content-Type` or body
fails at the framework's own routing/binding layer rather than as a thrown exception, bypassing
`BadRequestExceptionHandler` entirely.

**That is the same bug class `POST /import` had fixed earlier**, see
[`06-bodyless-request-validation.md`](06-bodyless-request-validation.md), and never retrofitted onto
this newer endpoint. Fixed by switching to `HttpRequest request` and checking `batchId`, then
`request.HasFormContentType`, before attempting to read the form.

## Canary

Build `82d8d65e~1`, the commit before [#163](https://github.com/DutchJaFO/Quotinator/issues/163)'s first code
change, under a distinct tag, and run steps 1 to 7 against it. Exporting a staged batch, deciding it
in a file and sending it back is what #163 added, so every export answers `404`. The bulk-decide calls of steps 3 to
5 then have no file to send. Step 7's calls that need none answer `404` where `422` is expected. Step 1 passes.

**What this does not show.** That build has none of these endpoints, so it cannot show the two faults this document
describes. Steps 5 and 7 hold the readings that would.

**Where the canary has been run, 2026-12-29.** On `82d8d65e~1`: all four exports answered `404`, steps 2 to 7 failed,
and step 1 passed.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-13
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-13-out
```

**Expected:** the container, its volume and the output directory are gone.
