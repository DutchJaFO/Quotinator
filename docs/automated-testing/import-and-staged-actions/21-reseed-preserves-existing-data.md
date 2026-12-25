# A reseed imports the designated files and deletes nothing

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #372, #373

## Preconditions

Beyond the profile: one container, `qt-import-21`, publishing `18621`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Its content is this document's own
[designated file and manifest](fixtures/reseed-preserves/manifest.json) in `{dataDir}/imports/`: three quotes of one character in
one film, and a person, so 6 items of 4 types.

Reseed's one job is importing the designated files. This proves it adds what is missing, leaves alone what is already correct,
and, the part no unit test can settle, that data the operator added themselves survives it.

## Determinism

- **Counts cannot tell the two behaviours apart.** Ids are derived from content, so deleting everything and importing it again
  restores the same rows, ids and links. A test comparing any of them passes against the deletion it exists to catch.
- **Only content the designated files do not describe tells them apart.** Step 2 imports
  [one such quote](fixtures/reseed-preserves/local-quote.json). A reseed that deletes first loses it and cannot bring it back.
- **Every number asserted is a property of this document's own files.**
- **The missing row is constructed**, because no endpoint deletes a quote: a soft delete written to the database of the stopped
  container.
- **The log is read before the stop, and from the mark set after it.** Stopping the application logs exceptions of its own.

## Steps

### 1. Start with the designated file

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-21-data --delete C:\repos\Quotinator\.claude\temp\qt-import-21-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\reseed-preserves\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-21-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\reseed-preserves\designated.json C:\repos\Quotinator\.claude\temp\qt-import-21-data\imports\designated.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-21 --port 18621 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-21-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/quotes?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\seeded.json --equals totalCount=3
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/import/batches?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\batches-seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\batches-seeded.json --equals totalCount=1
```

**Expected:** every command exits `0`: the file's three quotes, and the one batch that loaded them.

**On failure:** no quotes means the file was not read or was skipped as a whole, which one entry without a required field is
enough for. Stop.

### 2. Import a quote that no designated file describes

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18621/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\reseed-preserves\local-quote.json --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\import.json --equals summary.imported=1 --not-empty batchId
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/quotes?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\imported.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\imported.json --equals totalCount=4
```

**Expected:** every command exits `0`: the quote is added to the three.

**On failure:** this row is the whole test. Without it every step below passes while proving nothing. Stop.

### 3. Reseed: the local quote survives, and every type is reported as already stored

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18621/api/v1/admin/database/reseed --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\reseed.json
dotnet script scripts/testing/http.csx -- --url http://localhost:18621/api/v1/quotes/9f3c1d2e-4a5b-4c6d-8e7f-0a1b2c3d4e5f --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\local.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\local.json --equals "quote=Locally authored, present in no designated file."
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/quotes?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\reseeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\reseeded.json --equals totalCount=4
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\reseed.json --length-equals reports=1 --equals reports.0.fileName=designated.json --equals reports.0.entityTypes.Quote.incoming=3 --equals reports.0.entityTypes.Quote.unchanged=3 --equals reports.0.entityTypes.Source.incoming=1 --equals reports.0.entityTypes.Source.unchanged=1 --equals reports.0.entityTypes.Character.incoming=1 --equals reports.0.entityTypes.Character.unchanged=1 --equals reports.0.entityTypes.Person.incoming=1 --equals reports.0.entityTypes.Person.unchanged=1 --sum-equals reports.0.entityTypes.*.new=0 --sum-equals reports.0.entityTypes.*.modified=0
```

**Expected:** every command exits `0`: the local quote is still there, the total did not change, and the report names all four
types the file holds, each with what came in counted as already stored.

**On failure:** a `404` for the local quote is the defect of #372: the reseed deletes before it imports. The total alone would
hide it if the file held that quote too. A report naming only `Quote`, or counting a stored quote as modified, is #373's: it
claims a write that never happened, and leaves the other types out.

### 4. Nothing waits for a decision

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\pending.json --equals totalCount=0
```

**Expected:** both commands exit `0`: nothing disagreed, so nothing needs a person.

### 5. Remove one designated quote, and confirm the reseed repairs only that

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-21 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-import-21
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-21 --mark C:\repos\Quotinator\.claude\temp\qt-import-21-out\stop.mark
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-import-21-data\quotinatordata.db --sql "UPDATE Quotinator_Quote SET IsDeleted = 1 WHERE Id = '6e4d9a20-5b7f-4c13-8a62-2d1e0b210002'"
docker start qt-import-21
dotnet script scripts/testing/http.csx -- --url http://localhost:18621/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18621/api/v1/quotes/6e4d9a20-5b7f-4c13-8a62-2d1e0b210002 --expect 404 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18621/api/v1/admin/database/reseed --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\repair.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\repair.json --equals reports.0.entityTypes.Quote.incoming=3 --equals reports.0.entityTypes.Quote.unchanged=2
dotnet script scripts/testing/http.csx -- --url http://localhost:18621/api/v1/quotes/6e4d9a20-5b7f-4c13-8a62-2d1e0b210002 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\repaired.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\repaired.json --equals "quote=Second test line owned by the reseed document."
dotnet script scripts/testing/http.csx -- --url http://localhost:18621/api/v1/quotes/9f3c1d2e-4a5b-4c6d-8e7f-0a1b2c3d4e5f --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18621/api/v1/quotes?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-21-out\repaired-all.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-21-out\repaired-all.json --equals totalCount=4
```

**Expected:** every command exits `0`: nothing was thrown before the stop, the quote is gone before the reseed and back after
it, the other two of the file were left as they were, and the local quote is still there.

### 6. The batches of earlier imports survive

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18621/api/v1/import/batches/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-21-out\batches-seeded.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-21-out\seed-batch-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-21-out\seed-batch-url.txt --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18621/api/v1/import/batches/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-21-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-21-out\import-batch-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-21-out\import-batch-url.txt --expect 200 --status
```

**Expected:** every command exits `0`: the first seed's batch and the local import's are both still served after two reseeds. A
review alert names the batch it is about, so a reseed that removed batches would leave alerts pointing at nothing.

### 7. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-21 --since-mark C:\repos\Quotinator\.claude\temp\qt-import-21-out\stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18621/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-21 --since-mark C:\repos\Quotinator\.claude\temp\qt-import-21-out\stop.mark --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for both zero counts.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. 3 quotes from the file, 4 with the local one, and 4 after
each reseed. The first reseed reported the file's 3 quotes, 1 source, 1 character and 1 person, all unchanged, and left nothing
pending. With one quote removed, the second reported 2 quotes unchanged and 1 new. The first seed's batch and the local
import's were both still served. No exception was logged before the stop or after it, until the malformed upload logged its
`JsonReaderException`.

## Canary

Two builds, one per issue, each under a distinct tag in place of `quotinator:local`, going on after a failure:

- `3e9bb19c`, the commit before [#372](https://github.com/DutchJaFO/Quotinator/issues/372)'s first code change: steps 1 to 6.
  Steps 1 and 2 must pass. Step 3 must fail on the local quote, which is gone, on the total, and on the report, which counts
  everything as new. Step 5 fails for the same reasons, and step 6 must fail on both batches.
- `e2693ef7`, the commit before [#373](https://github.com/DutchJaFO/Quotinator/issues/373)'s first code change: steps 1 to 3.
  In step 3 the local quote must survive, and only the last command must fail: that report counts the quotes as modified and
  has nothing to say about the other types.

Neither build's report has `incoming` or `unchanged`, so those assertions fail on both whatever the reseed did. What tells the
defects apart is the local quote, the total and the batches on the first, and `modified` on the second.

**Where the canary has been run, 2026-12-25.** On `3e9bb19c` steps 1, 2 and 4 passed. After the reseed the local quote answered
404 and 3 quotes were left; the report counted 6 rows as new; both batches answered 404. On `e2693ef7` steps 1 and 2 passed and
in step 3 only the last command failed, with 3 quotes reported as modified and no other type named.

Remove the containers, images and worktrees afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-21 --bind C:\repos\Quotinator\.claude\temp\qt-import-21-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-21-data --delete C:\repos\Quotinator\.claude\temp\qt-import-21-out
```

**Expected:** the container and both directories are gone.
