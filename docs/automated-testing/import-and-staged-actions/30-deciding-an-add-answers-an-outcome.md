# Deciding an import Add answers an outcome, never a server error

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #410

## Preconditions

Beyond the profile: one container, `qt-import-30`, publishing `18630`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false` and `Quotinator__AutoPurgeUserImportActions=false`. By default a user batch's applied
actions are deleted, which would leave no applied Add to decide. Its content is this document's own
[files, manifest and rule file](fixtures/held-adds/manifest.json) in `{dataDir}/imports/`: one stored quote, then six more, four
of which are each held for a reason of their own.

## Determinism

- **Each held quote has a counterpart in these files that was added because the reason does not apply to it:**

| Held | Its reason | Counterpart that was added |
|---|---|---|
| `a4100003…`, `Pending` | the series it names is known under another year | `a4100002…`, the first year |
| `a4100004…`, `Pending` | a rule says to keep a stored text, and nothing is stored | the others, which no rule names |
| `a4100005…`, `Blocked` | its text and film are those of a stored quote | `a4100001…`, the stored one |
| `a4100007…`, `Blocked` | its text and film are those of a quote earlier in its own file | `a4100006…`, the earlier one |

- **The rule records the incoming text it was written for.** Without that it is out of date, is not applied, and the quote is
  added like any other.
- **The container is not stopped before the log is read.** Stopping logs exceptions of its own.

## Explicitly not covered here

- **A stale Add.** Reaching one needs a stored source renamed away from the title its id was derived from.
  `DecideAsync_StaleQuoteAdd_ReturnsHeldForReviewWithoutThrowing` covers it.

## Steps

### 1. Start with this document's own content

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-30-data --delete C:\repos\Quotinator\.claude\temp\qt-import-30-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\held-adds\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-30-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\held-adds\base.json C:\repos\Quotinator\.claude\temp\qt-import-30-data\imports\base.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\held-adds\variants.json C:\repos\Quotinator\.claude\temp\qt-import-30-data\imports\variants.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\held-adds\variants-rules.json C:\repos\Quotinator\.claude\temp\qt-import-30-data\imports\variants-rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-30 --port 18630 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-30-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
```

**Expected:** the application reports healthy.

### 2. Each Add is applied or held as the files say

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18630/api/v1/import/actions?entityType=Quote&status=applied&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied.json --equals totalCount=3 --where items:actionType=Add --length-equals items=3 --contains items=a4100001-0000-4000-8000-00000000000a --contains items=a4100002-0000-4000-8000-00000000000b --contains items=a4100006-0000-4000-8000-00000000000f
dotnet script scripts/testing/http.csx -- --url "http://localhost:18630/api/v1/import/actions?entityType=Quote&status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending.json --equals totalCount=2 --where items:actionType=Add --length-equals items=2 --contains items=a4100003-0000-4000-8000-00000000000c --contains items=a4100004-0000-4000-8000-00000000000d
dotnet script scripts/testing/http.csx -- --url "http://localhost:18630/api/v1/import/actions?entityType=Quote&status=blocked&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked.json --equals totalCount=2 --where items:actionType=Add --length-equals items=2 --contains items=a4100005-0000-4000-8000-00000000000e --contains items=a4100007-0000-4000-8000-00000000001a
```

**Expected:** every command exits `0`: three Adds applied, two pending and two blocked, each quote where the table above puts it.

**On failure:** a quote in another list was not held for the reason this document gives it, and deciding it would test something
else. Stop.

### 3. Deciding an applied Add says that it was already applied

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18630/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied-answer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\applied-answer.json --contains "detail=already been applied"
```

**Expected:** every command exits `0`.

### 4. Deciding a held Add says that it is held

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18630/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-0-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18630/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending.json#items.1.id --out C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-1-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18630/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-0-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18630/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked.json#items.1.id --out C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-1-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-0-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-0-answer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-0-answer.json --contains "detail=held for review"
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-1-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-1-answer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\pending-1-answer.json --contains "detail=held for review"
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-0-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-0-answer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-0-answer.json --contains "detail=held for review"
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-1-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-nothing.json --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-1-answer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-30-out\blocked-1-answer.json --contains "detail=held for review"
```

**Expected:** every command exits `0`: all four answer `422` and say that the action is held for review.

**On failure:** a `500` is the defect this document exists for.

### 5. None of it threw

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-30 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18630/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-30 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. Three Adds were applied, two were
`Pending` and two `Blocked`, each where the table puts it. Deciding the applied one answered `422`: *This import action has already
been applied or discarded and can no longer be decided.* Deciding each of the four held ones answered `422` with one text: *This
import action is held for review and cannot be decided here: correct the imported file, or add a rule that resolves it.* The
response does not say which reason holds an Add. The log held no exception line until the malformed upload, which left one.

## Canary

Build `85a35412`, the commit before [#410](https://github.com/DutchJaFO/Quotinator/issues/410)'s first code change, under a
distinct tag, and run steps 1 to 5 with that image in place of `quotinator:local`, going on after a failure.

Steps 1 and 2 must pass: the same Adds were held there. Steps 3 and 4 must fail with `500` in place of `422`, and step 5's first
command with a count above zero.

**Where the canary has been run, 2026-12-25.** On `85a35412` steps 1 and 2 passed, with the same quotes applied and held. All five
decisions, of the applied Add and of the four held ones, answered `500`. The log held 71 exception lines, which the run did not
trace to single requests.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-30 --bind C:\repos\Quotinator\.claude\temp\qt-import-30-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-30-data --delete C:\repos\Quotinator\.claude\temp\qt-import-30-out
```

**Expected:** the container and both directories are gone.
