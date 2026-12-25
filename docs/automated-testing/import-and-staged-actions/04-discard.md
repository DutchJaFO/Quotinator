# Discarding a staged batch discards what awaits a decision, keeps its no-ops, and applies nothing

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #154, #389

## Preconditions

Beyond the profile: one container, `qt-import-04`, publishing `18604`, started with `Quotinator__IncludeDefaultSources=false`, so
the one quote this document imports is the only content. Step 2 previews a second version of
[that quote](fixtures/review-quote.json) with [another text](fixtures/review-quote-conflict.json).

## Determinism

- **The batch holds both kinds of action, and step 2 stops if it does not.** The changed quote awaits a decision, which gives the
  discard something to mark. Its film is stored already, so it is staged as an `Unchanged` no-op, which is what separates this
  build from one that stamps every row `Discarded` and from one that refuses the whole batch as already applied (#389).
- **`review` is required.** Under another policy the changed text is resolved on the spot and nothing awaits a decision.
- **Each action is followed by its own `id` from before to after**, and every listing is scoped to the batch, so one row cannot
  pass for another, and a discard that deleted the rows cannot pass as one that marked them.

## Steps

### 1. Start, and store the quote

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-04-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-04 --port 18604 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18604/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-quote.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18604/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-before.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-quote.json#quotes.0.quote
```

**Expected:** every command exits `0`: the quote is stored.

**On failure:** stop. Without a stored quote the preview has nothing to disagree with.

### 2. Preview the changed text under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18604/api/v1/import/preview --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-quote-conflict.json --duplicate-resolution review --expect 202 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\preview.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18604/api/v1/import/actions?batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-04-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18604/api/v1/import/actions?batchId={batchId}&entityType=Quote&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-04-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-url.txt
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18604/api/v1/import/actions?batchId={batchId}&entityType=Source&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-04-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-before.json --equals totalCount=2
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-before.json --equals totalCount=1 --equals items.0.actionType=Modify --equals items.0.status=Pending --equals items.0.entityId=a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-before.json --equals totalCount=1 --equals items.0.actionType=Unchanged --equals items.0.status=Applied
```

**Expected:** every command exits `0`: the batch holds two actions, the quote's awaiting a decision and the film's a no-op.

**On failure:** without the one the discard has nothing to mark, and without the other a correct discard cannot be told from one
that stamps every row. Either is a staging problem, not a discard result. Stop.

### 3. Discard the batch

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18604/api/v1/import/actions/discard?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-04-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-04-out\discard-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\discard-url.txt --expect 204 --status
```

**Expected:** `204`.

**On failure:** `422` is what #389 corrected: the no-op made the batch read as already applied.

### 4. Only the action awaiting a decision was discarded

```
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\actions-after.json --equals totalCount=2
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-after.json --equals totalCount=1 --equals items.0.status=Discarded --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-action-before.json#items.0.id
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-after.json --equals totalCount=1 --equals items.0.status=Applied --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-import-04-out\source-action-before.json#items.0.id
```

**Expected:** every command exits `0`: the same two rows, the quote's now `Discarded` and the film's still `Applied`.

A no-op is left as recorded because nothing was ever written for it, so a discard has nothing of it to undo. Stamping it
`Discarded` would record the rejection of a change that never existed.

### 5. The stored text was not touched

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18604/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-after.json --equals-json quote=C:\repos\Quotinator\.claude\temp\qt-import-04-out\quote-before.json#quote
dotnet script scripts/testing/http.csx -- --url "http://localhost:18604/api/v1/quotes?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-04-out\quotes.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-04-out\quotes.json --equals totalCount=1
```

**Expected:** every command exits `0`: the one quote is still there with its first text.

### 6. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-04 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18604/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-04 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. The preview answered `202` and staged
two actions: the quote's, `Modify` and `Pending`, and the film's, `Unchanged` and `Applied`. The discard answered `204`. The same
two actions were still there, the quote's now `Discarded` and the film's still `Applied`, and the one stored quote kept its first
text. The log held no exception line until the malformed upload, which left one.

## Canary

Build `ca3aefae`, the commit before [#389](https://github.com/DutchJaFO/Quotinator/issues/389)'s first code change, under a
distinct tag, and run steps 1 to 5 with that image in place of `quotinator:local`, going on after a failure.

Step 3 must fail with `422`, because the no-op made the batch read as already applied, and step 4 must fail with the quote's
action still `Pending`. Steps 1, 2 and 5 must pass: staging is not what #389 changed, and a refused discard writes nothing.

**Where the canary has been run, 2026-12-25.** On `ca3aefae` steps 1, 2 and 5 passed. Step 3 answered `422`, and in step 4 the
quote's action was still `Pending` and the film's still `Applied`. The run prints the status alone, so the reason given above for
the `422` comes from the code and not from this run.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-04
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-04-out
```

**Expected:** the container and the directory are gone.
