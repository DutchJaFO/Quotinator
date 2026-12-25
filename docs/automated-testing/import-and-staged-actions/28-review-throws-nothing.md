# Reviewing conflicted import actions throws nothing

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #370

## Preconditions

Beyond the profile: one container, `qt-import-28`, publishing `18628`, started with `Quotinator__IncludeDefaultSources=false`, so
the database holds only this document's own [three quotes](fixtures/quiet-review/stored.json). A
[second file](fixtures/quiet-review/conflicting.json) restates all three with other texts.

## Determinism

- **Three quotes, three conflicts**, all of them in the text alone.
- **Every read is scoped to the conflicting batch**, except the review page, which lists all pending work: here the same three
  rows.
- **The log is this document's subject.** Step 3 proves the reads met the conflicts before step 4 counts what they logged, and
  step 4 ends with an upload that does throw, so its zero is not that of a container that logs nothing.
- **The container is not stopped before the log is read.** Stopping logs exceptions of its own.

## Steps

### 1. Store the quotes, then import the conflicting file under `review`

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-28-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-28 --port 18628 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18628/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\quiet-review\stored.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18628/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\quiet-review\conflicting.json --duplicate-resolution review --expect 202 --body-out C:\repos\Quotinator\.claude\temp\qt-import-28-out\import.json
```

**Expected:** every command exits `0`: the first file is stored, and the second is held for review.

**On failure:** a `200` for the second file means nothing was staged, and every step below would read an empty batch. Stop.

### 2. Nothing has been thrown yet

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-28 --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** `0`: starting, and importing two well-formed files, throws nothing. Whatever step 4 finds came from step 3.

### 3. List, export and render the conflicts, and decide one without a decision

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18628/api/v1/import/actions?status=pending&entityType=Quote&batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-28-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-28-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-28-out\pending-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-28-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-28-out\pending.json --equals totalCount=3 --where items:ambiguousFields.0=quoteText --length-equals items=3 --length-equals items.0.ambiguousFields=1 --length-equals items.1.ambiguousFields=1 --length-equals items.2.ambiguousFields=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18628/api/v1/import/actions/export?batchId={batchId}&format=json" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-28-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-28-out\export-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-28-out\export-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-28-out\export.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-import-28-out\export.json "(.field.:\s*.quoteText.[\s\S]*){3}" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-import-28-out\export.json "(.field.:\s*.quoteText.[\s\S]*){4}"
dotnet script scripts/testing/http.csx -- --url http://localhost:18628/import-review --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-28-out\review.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-import-28-out\review.html "(<code>quoteText</code>[\s\S]*){3}" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-import-28-out\review.html "(<code>quoteText</code>[\s\S]*){4}"
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18628/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-28-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-28-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-28-out\decide-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-28-out\refusal.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-28-out\refusal.json --contains detail=quoteText
```

**Expected:** every command exits `0`: the listing shows three conflicts, each in `quoteText` alone; the export and the page each hold
that field for the same three rows; and the decision that decides nothing is refused, naming the field.

**On failure:** a surface that does not show the three conflicts did not meet them, and step 4's count would prove nothing. Stop.

### 4. None of it threw

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-28 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18628/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-28 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

**On failure:** each line names the exception's type and id. `UnresolvedFieldConflictException` is the defect this document exists
for.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. The second file was held with three
pending quotes. The listing, the export and the page each showed three `quoteText` rows, and the empty decision answered `422`
with *The following fields are ambiguous and need an explicit decision: quoteText.* The log held no exception line before or after
that, and one `JsonReaderException` after the malformed upload.

## Canary

Build `ef561186`, the commit before [#370](https://github.com/DutchJaFO/Quotinator/issues/370)'s first code change, under a
distinct tag, and run steps 1 to 4 with that image in place of `quotinator:local`, going on after a failure.

Steps 1 to 3 must pass: the conflicts were shown and the decision refused there too. Step 4's first command must fail with a
count above zero, naming `UnresolvedFieldConflictException`: an expected conflict was signalled by throwing.

**Where the canary has been run, 2026-12-25.** On `ef561186` steps 1 to 3 passed. Step 4's first command counted 8 lines, all
`UnresolvedFieldConflictException`: three for the listing, three for one of the other two reads, and two for the refused decision,
which logged one exception twice. The log does not say which of the export and the page threw nothing.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-28
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-28-out
```

**Expected:** the container and the directory are gone.
