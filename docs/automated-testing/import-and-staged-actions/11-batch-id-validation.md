# A missing `batchId` is rejected with the right message

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #19

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so the only
quote in it is this test's own, from [`review-quote.json`](fixtures/review-quote.json).

## Determinism

- The happy path follows the refusals, so a fix that returns `422` unconditionally cannot pass.
- **The batch for the happy path is staged by this document**: it stores one quote, then previews
  [the same quote with another text](fixtures/review-quote-conflict.json) under `newest-wins`, which stages a
  decided change. Step 4 reads the quote back, so the apply is seen to have written it.
- **The `detail` is asserted to name `batchId`.** The numeric-parameters message names the numeric
  parameters and not `batchId`, so a `detail` naming `batchId` can only be the right message.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-11-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-11 --port 18611 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\stored.json --equals summary.imported=1
```

**Expected:** every command exits `0`: the container is up, and its one quote is stored.

**On failure:** every step below calls this container. Stop.

### 2. Call all three staged-action endpoints with no `batchId`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import/actions/apply --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply.json --contains detail=batchId
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import/actions/discard --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\discard.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\discard.json --contains detail=batchId
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import/actions/reverse --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\reverse.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\reverse.json --contains detail=batchId
```

**Expected:** every command exits `0`: all three bodyless calls return `422` with a `detail` naming the
missing `batchId`, never the generic "Numeric parameters..." message.

**On failure:** the numeric-parameters message means the binder rejected the call before the handler
ran, which is how a required, non-nullable `batchId` behaves; read the endpoint's declaration of
`batchId`. Any status other than `422` means the endpoint no longer rejects a missing `batchId` at all.
Stop: do not run step 3.

### 3. Stage a batch for the happy path, this document's own

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import/preview --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json --not-empty batchId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18611/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --url http://localhost:18611/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\quote-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\quote-before.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json#quotes.0.quote
```

**Expected:** every command exits `0`: the preview answers `200` with a non-empty `batchId`, the apply URL
carries it, and the quote still has its first text.

**On failure:** with no `batchId` there is nothing for step 4 to apply. A quote that already has the second
text means the preview wrote it. Stop.

### 4. Apply that batch with a real `batchId`

```
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18611/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\quote-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\quote-after.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json#quotes.0.quote
```

**Expected:** every command exits `0`: the apply answers `200` and the quote now has the previewed text, so
the endpoint does not simply answer `422` to everything.

**On failure:** a `422` here means the endpoint rejects a `batchId` it was given. A `200` with the first text
means it accepted the batch and wrote nothing. Stop.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step and the cleanup passed.
Each of the three bodyless calls answered `422` with the `detail` *You must provide a batchId.* The preview
answered `200` with a `batchId` and left the quote's text as it was; applying it answered `200` and changed
the text.

**Found live via manual Visual Studio testing (T1), not by this suite.**

All three endpoints declared `batchId` as a required, non-nullable minimal-API parameter, so an omitted
`batchId` threw `BadHttpRequestException` at the binding layer before the handler ever ran. The global
safety net (`BadRequestExceptionHandler`) caught it and returned `422`, but with a message hard-coded
to numeric parameters, actively wrong for a missing `batchId`.

Fixed by declaring `batchId` as `string?` and validating it explicitly at the point of origin,
mirroring the numeric query parameter binding convention.

## Canary

Build the commit before [#19](https://github.com/DutchJaFO/Quotinator/issues/19)'s first code change,
under a distinct tag, and run step 2 against it. That build returns `422` with the numeric-parameters
message, so step 2 fails on the `detail`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-11
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-11-out
```

**Expected:** the container, its volume and the output directory are gone.
