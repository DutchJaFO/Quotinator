# String-typed id fields render canonically over a real HTTP round trip

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #210

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Its content is this
folder's own: [`fixtures/uppercase-quote.json`](fixtures/uppercase-quote.json), whose quote has an uppercase id,
and [`fixtures/uppercase-quote-conflict.json`](fixtures/uppercase-quote-conflict.json), the same quote with another
text.

`batchId`, `entityId`, `existingBatchId` and `recordId` are `string`-typed, not `Guid`-typed, so unlike
`id` fields they get no automatic lowercase rendering from `System.Text.Json`'s `Guid` serialization
default. A `LOWER(...) AS ColumnName` wrap was added to `Sql.SystemImportActions.SelectColumns` and
`Sql.SystemAudit.SelectPaged` so they render canonically whatever casing is stored.

The second import uses the `review` policy deliberately, so it produces a pending action to read.

## Determinism

- **Read this before treating a pass as meaningful.** Ids are stored in lowercase whatever a file or the application
  supplies, so **this run mainly confirms no regression**: it does not exercise the read-time wrap by itself. An
  *already-uppercase stored* value rendered as lowercase is proven at the SQLite integration tier by
  `ExistingBatchId_RoundTripsCorrectly`, which writes a mixed-case value directly and reads it back through this
  exact query path. No call of the application can store one.
- **A field that is absent fails.** `--lower-case` needs text with at least one letter, so an empty list or a missing
  field does not read as a pass.

## Steps

### 1. Create this test's own environment, and store the quote

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-04-out
dotnet script scripts/testing/test-env.csx -- create --name qt-id-04 --port 18204 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18204/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/uppercase-quote.json --duplicate-resolution newest-wins --expect 200 --status
```

**Expected:** every command exits `0`: the container is up and holds the quote.

**On failure:** every step below reads this container. Stop.

### 2. Stage a conflict under the `review` policy

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18204/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/uppercase-quote-conflict.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-04-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-04-out\import.json --length-equals pendingActionIds=1 --lower-case batchId --lower-case pendingActionIds.*
```

**Expected:** both commands exit `0`: one action is pending, and its id and the import's own `batchId` are lowercase.

**On failure:** no pending action means step 3 has nothing to read. Stop.

### 3. Read the pending action

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18204/api/v1/import/actions?status=pending" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-04-out\actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-04-out\actions.json --length-equals items=1 --lower-case items.0.batchId --lower-case items.0.entityId --lower-case items.0.existingBatchId --equals items.0.entityId=f0000210-0000-4000-8000-000000000210
```

**Expected:** both commands exit `0`: the action's `batchId`, `entityId` and `existingBatchId` are all there and all
lowercase, and `entityId` is the quote's id, which both files write in uppercase.

### 4. Read the audit entries

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18204/api/v1/admin/audit?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-04-out\audit.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-04-out\audit.json --greater-than totalCount=0 --lower-case items.*.recordId
```

**Expected:** both commands exit `0`: there are audit entries, and the `recordId` of every one is lowercase. They name
the two import batches, whose ids the application made itself; only step 3 reads an id a file wrote in uppercase.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Response | Ids read, all lowercase |
|---|---|
| The import | `batchId`, and one id in `pendingActionIds` |
| The pending action | `batchId`, `existingBatchId`, and `entityId`, the id the file writes in uppercase |
| The audit log | `recordId` of all 3 entries |

## Canary

Build `efe1ffe7~1`, the commit before [#210](https://github.com/DutchJaFO/Quotinator/issues/210)'s first code
change, under a distinct tag, and run steps 1 to 4 against it. Ids were stored there in uppercase, or as the file
wrote them, and wrapping each selected id column in `LOWER()` at read time is what #210 added. So steps 3 and 4 must
each name every id they read as holding an uppercase letter. Step 2 passes there: the import's own answer gives the
same batch id in lowercase that step 3 reads in uppercase.

**Where the canary has been run, 2026-12-29.** On `efe1ffe7~1`: step 3 read all three ids in uppercase, and step 4 all
three `recordId` values; steps 1 and 2 passed.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-id-04
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-04-out
```

**Expected:** the container, its volume and the output directory are gone.
