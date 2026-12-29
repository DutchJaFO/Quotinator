# `POST /import?batchId=` applies an already-staged batch without re-uploading

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #154

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so the only
quote in it is this test's own, from [`review-quote.json`](fixtures/review-quote.json). The batch is staged by
the preview call in Steps.

## Determinism

- **`newest-wins` is used deliberately**, so the previewed batch leaves nothing pending and `apply`
  can return `200` rather than the `422` an undecided action would produce. Using `review` here would
  test the atomicity contract instead of the alias.
- The `batchId` must come from this test's own preview response. A batch id found lying around in the
  database belongs to something else and makes the result meaningless.
- **What the apply wrote is the assertion, not the status code.** `batchId` mode is a genuine alias for
  `POST /import/actions/apply` only if the actions it names actually land. A route that parsed `batchId` and
  returned `200` without applying anything would leave the quote's text and the action's status exactly as
  step 3 found them, so both are read before and after.
- **`pageSize=0` is required on both readings**, so the comparison covers the whole batch however many
  actions it holds; a default-paged listing would compare two truncated samples of a larger one.
- **The batch must hold an action that is not yet applied.** Content already stored stages as an
  `Unchanged` no-op that reads `Applied` from the start (#373), so a batch made only of those reads
  `Applied` before the alias runs, and the comparison can no longer fail.
- **The number of batches is read before and after**, since the action listings are filtered by this batch
  and could not show a second one staged beside it.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-03-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-03 --port 18603 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18603/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\stored.json --equals summary.imported=1
```

**Expected:** every command exits `0`: the container is up, and its one quote is stored.

**On failure:** every step below calls this container. Stop.

### 2. Stage a batch by previewing the same quote with another text

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18603/api/v1/import/preview --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\preview.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\preview.json --not-empty batchId
```

**Expected:** both commands exit `0`: `200` with a `batchId`, to which the readings below are scoped.

**On failure:** with no `batchId` there is nothing to apply. Stop.

### 3. Record the staged state before applying

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18603/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-03-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-03-out\actions-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-03-out\actions-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\before.json --where items:entityType=Quote --length-equals items=1 --equals items.0.actionType=Modify --equals items.0.status=Decided
dotnet script scripts/testing/http.csx -- --url http://localhost:18603/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\quote-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\quote-before.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url "http://localhost:18603/api/v1/import/batches?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\batches-before.json
```

**Expected:** every command exits `0`: the quote's `Modify` is `Decided` and not yet applied, and the quote
still has its first text.

**On failure:** an action already `Applied`, or the previewed text already in place, means the preview wrote
the batch and nothing is left for the alias to apply. Stop.

### 4. Apply by `batchId`

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18603/api/v1/import?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-03-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-03-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-03-out\apply-url.txt --expect 200 --status
```

**Expected:** both commands exit `0`: `200`, with no file uploaded.

**On failure:** a `400` or `422` means the route wants a file although a `batchId` was given. Stop.

### 5. Read the same state again

```
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-03-out\actions-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\after.json --where items:status=Applied --length-equals-field items=totalCount --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-import-03-out\before.json#totalCount
dotnet script scripts/testing/http.csx -- --url http://localhost:18603/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\quote-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\quote-after.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url "http://localhost:18603/api/v1/import/batches?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-03-out\batches-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-03-out\batches-after.json --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-import-03-out\batches-before.json#totalCount
```

**Expected:** every command exits `0`: every action of the batch reads `Applied` and their number is
unchanged, the quote has the previewed text, and there are as many batches as before, so the alias applied
the staged batch rather than staging a new one.

**On failure:** an action still `Decided`, or the first text, means the route answered `200` and applied
nothing.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Stage | Reading |
|---|---|
| Preview of the changed quote under `newest-wins` | `200`, with a `batchId` |
| Before applying | the quote's `Modify` is `Decided`, one of 2 actions; the first text; 2 batches |
| `POST /import?batchId=` | `200` |
| After applying | both actions `Applied`; the previewed text; 2 batches |

## Canary

Build `44248bc2~1`, the commit before [#154](https://github.com/DutchJaFO/Quotinator/issues/154) added the
alias, under a distinct tag, and run steps 1 to 5 against it. Staging and listing already exist there, but
`POST /import` knows no `batchId`, so step 4 is refused, and in step 5 the quote still has its first text.

Some commands fail there for another reason, and say nothing about the alias: the batches cannot be listed
before #251, so both listings and the comparison of their counts fail, and the action listing has no
`totalCount`, so step 5's check on the actions fails too.

**Where the canary has been run, 2026-12-26.** Against `44248bc2~1`, steps 1 and 2 passed, step 4 answered `400`
and step 5 found the first text. The other failures were the ones named above.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-03
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-03-out
```

**Expected:** the container, its volume and the output directory are gone.
