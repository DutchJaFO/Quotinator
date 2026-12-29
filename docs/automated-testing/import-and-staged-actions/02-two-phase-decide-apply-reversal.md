# A batch applied through the staged flow can be reversed

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #177

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so the only
quote in it is this test's own, from [`review-quote.json`](fixtures/review-quote.json).

A batch applied entirely through the staged review → decide → apply flow, that is, via
`POST /import/actions/apply` directly, **not** `POST /import`'s own single-shot path. The distinction is
the whole subject: only the staged path exhibited the defect.

## Determinism

- **Every pending action must be decided before `apply`.** With any left undecided, `apply` returns
  `422` by design and the reversal is never reached: a real failure would be indistinguishable from
  an incomplete setup. The batch holds exactly one, and step 3 confirms none is left.
- The batch must have been applied through `/import/actions/apply`, not `/import`. Applying via the
  single-shot path exercises a different code route and would not have shown the original bug.
- **The decision is `replace`, so the batch changes the quote's text.** A batch decided with `keep` writes
  nothing, and its reversal would then have nothing to restore. The text is read after the apply, after the
  preview and after the reversal, so each status code is matched by what it did.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-02-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-02 --port 18602 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18602/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\stored.json --equals summary.imported=1
```

**Expected:** every command exits `0`: the container is up, and its one quote is stored.

**On failure:** every step below calls this container. Stop.

### 2. Stage a batch under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18602/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json --not-empty batchId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18602/api/v1/import/actions?status=pending&batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending.json --length-equals items=1 --equals items.0.entityType=Quote --not-empty items.0.id
```

**Expected:** every command exits `0`: the import answers `202` with a `batchId`, and that batch holds one
pending action, for the quote.

**On failure:** with nothing pending, the steps below would decide and apply a batch that changes nothing.
Stop.

### 3. Decide it, then confirm none is left

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18602/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-02-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\decide-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/decide-replace.json --expect 204 --status
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\pending-after.json --length-equals items=0
```

**Expected:** every command exits `0`: the decision is accepted and nothing is pending any more.

**On failure:** with an action still pending, `apply` returns `422` by design and the reversal below is
never reached, so a genuine failure would be indistinguishable from an incomplete setup. Stop.

### 4. Apply through the staged path

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18602/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-02-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18602/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-applied.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json#quotes.0.quote
```

**Expected:** every command exits `0`: the apply answers `200` and the quote has the staged text.

**On failure:** with the first text still there, nothing was applied and there is nothing to reverse. Stop.

### 5. Preview the reversal

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18602/api/v1/import/actions/reverse?batchId={id}&preview=true" --value id=C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-02-out\preview-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\preview-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18602/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-previewed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-previewed.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json#quotes.0.quote
```

**Expected:** every command exits `0`: the preview answers `200`, never the `422` #177 reported, and the
quote still has the staged text.

**On failure:** a `422` is the defect; see *Observed effect*. The first text means the preview reversed the
batch. Stop.

### 6. Reverse the batch

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18602/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-02-out\staged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-02-out\reverse-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-02-out\reverse-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18602/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-reversed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-02-out\quote-reversed.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json#quotes.0.quote
```

**Expected:** every command exits `0`: the reversal answers `200`, never the `422` #177 reported, and the
quote has its first text back.

**On failure:** a `422` is the defect; see *Observed effect*. A `200` with the staged text still there means
the reversal was accepted and undid nothing.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed. The conflict staged
one pending action. The apply changed the quote's text, the preview answered `200` and left it, and the reversal
answered `200` and put the first text back.

The original defect: a batch applied entirely through the staged flow never had its own
`Import_Batch.Status` set to `Applied`, so `POST /import/actions/reverse` always rejected it with a bare
`422` even though the batch had genuinely applied.

**If this regresses**, `SqliteImportActionService.ApplyBatchAsync`'s `MarkImportBatchAppliedAsync` call,
gated on `TryApplyBatchAsync` returning `null`, is the one place that sets `Status`/`AppliedAt` for
every caller. Check it was not bypassed by a new caller of `ApplyBatchAsync` or `TryApplyBatchAsync`
added elsewhere.

## Canary

Build `199a2b79~1`, the commit before [#177](https://github.com/DutchJaFO/Quotinator/issues/177)'s fix,
under a distinct tag, and run steps 1 to 6 against it. Reversing already exists there, but a batch applied
through the staged path is never recorded as applied, so steps 5 and 6 are refused with `422`.

Steps 2 to 4 are expected to pass on both builds. They are what keeps the refusal about reversal rather than
about a batch that never applied.

**Where the canary has been run, 2026-12-26.** Against `199a2b79~1`, steps 1 to 4 passed. The preview and the
reversal both answered `422`, and the quote kept the staged text.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-02-out
```

**Expected:** the container, its volume and the output directory are gone.
