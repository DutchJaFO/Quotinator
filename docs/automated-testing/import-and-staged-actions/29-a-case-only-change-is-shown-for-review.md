# A case-only change is shown for review, and needs a decision

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #409

## Preconditions

Beyond the profile: one container, `qt-import-29`, publishing `18629`, started with `Quotinator__IncludeDefaultSources=false`, so
the database holds only this document's own [two quotes](fixtures/case-only-change/stored.json). A
[second file](fixtures/case-only-change/case-only.json) restates the first with its text in upper case and nothing else changed,
and the second with another text.

Casing in a text people read is meaning, and only a person can say whether a change of it is a correction or a downgrade
([ADR 024](../../architecture-decisions/024-case-insensitivity-serves-identity-not-content-equality.md)).

## Determinism

- **The second quote is the control.** Its text differs in more than casing, so every build reports it; only the first quote's
  result tells builds apart.
- **Every comparison of a text is exact**, casing included.
- **Every read is scoped to the second file's batch.**

## Steps

### 1. Store the quotes, then import the second file under `review`

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-29-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-29 --port 18629 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18629/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\case-only-change\stored.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18629/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\case-only-change\case-only.json --duplicate-resolution review --expect 202 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\import.json
```

**Expected:** every command exits `0`: the first file is stored, and the second is held for review.

**On failure:** a `200` for the second file means nothing was held for review. Stop.

### 2. Both changes are listed with the text as the field to decide

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18629/api/v1/import/actions?entityType=Quote&batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-29-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions.json --equals totalCount=2 --where items:entityId=a4090002-0000-4000-8000-00000000000b --length-equals items=1 --equals items.0.status=Pending --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=quoteText
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions.json --where items:entityId=a4090001-0000-4000-8000-00000000000a --length-equals items=1 --equals items.0.status=Pending --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=quoteText
```

**Expected:** every command exits `0`, the control's first and the case-only quote's second.

**On failure:** the control passing and the case-only quote without a field is the defect this document exists for: a change held
for review with nothing to decide.

### 3. Deciding either without a decision is refused

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18629/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-0-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18629/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-29-out\actions.json#items.1.id --out C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-1-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-0-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\refusal-0.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\refusal-0.json --contains detail=quoteText
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-1-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\refusal-1.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\refusal-1.json --contains detail=quoteText
```

**Expected:** every command exits `0`: both are refused, naming the field.

**On failure:** a `204` for one of the two means the stored text was kept without anyone choosing it.

### 4. Taking the incoming text stores its casing

```
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-0-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-replace.json --expect 204 --status
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\decide-1-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-replace.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18629/api/v1/import/actions/apply?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-29-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-29-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --url http://localhost:18629/api/v1/quotes/a4090001-0000-4000-8000-00000000000a --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\before.json --equals "quote=A stored line of the casing document."
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-29-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18629/api/v1/quotes/a4090001-0000-4000-8000-00000000000a --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-29-out\after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-29-out\after.json --equals "quote=A STORED LINE OF THE CASING DOCUMENT."
```

**Expected:** every command exits `0`: the case-only quote's stored text changes only when the batch is applied, to the
incoming casing.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-29 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18629/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-29 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. Both quotes were held as `Pending` with
`quoteText` as their one field, and both empty decisions answered `422` naming it. After both were decided with *replace* the
stored text still read *A stored line of the casing document.*; after the apply it read *A STORED LINE OF THE CASING DOCUMENT.*
The log held no exception line until the malformed upload, which left one.

## Canary

Build `b08c69c6`, the commit before [#409](https://github.com/DutchJaFO/Quotinator/issues/409)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`, going on after a failure.

Step 1 must pass. In step 2 the control's command must pass and the case-only quote's must fail, with no field to decide. Step 3
must fail for one of the two: that build decided the case-only quote without being told how, and answered `204`.

**Where the canary has been run, 2026-12-25.** On `b08c69c6` step 1 passed. In step 2 the control passed and the case-only quote
was `Pending` with no field to decide. In step 3 the empty decision for that quote answered `204`, so the check of its refusal
failed too, and the control's answered `422`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-29
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-29-out
```

**Expected:** the container and the directory are gone.
