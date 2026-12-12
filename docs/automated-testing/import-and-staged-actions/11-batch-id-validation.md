# A missing `batchId` is rejected with the right message

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #19

## Preconditions

Nothing beyond the Fresh profile.

## Determinism

- The happy path is re-run afterwards, so a fix that returns `422` unconditionally cannot pass.
- **The batch for the happy path is staged by this document**, via a preview of the suite's conflict
  fixture, the same way [`03-batch-id-mode-alias.md`](03-batch-id-mode-alias.md) obtains one, so the
  apply has a decided action to write. Borrowing a batch from another test would make this unrunnable
  alone. Until #411 it previewed the curated file, which since #373 stages only already-applied no-ops.

## Steps

### 1. Create this test's own environment

```powershell
dotnet script scripts/testing/test-env.csx -- create --name qt-import-11 --port 18611
$base = "http://localhost:18611/api/v1"
```

**Expected:** the health poll returns, so the container is up.

### 2. Call all three staged-action endpoints with no `batchId`

```powershell
foreach ($action in 'apply', 'discard', 'reverse') {
  $problem = dotnet script scripts/testing/http.csx -- --method POST `
    --url "$base/import/actions/$action" --expect 422 | ConvertFrom-Json
  "$action -> $($problem.status): $($problem.detail)"
}
```

**Expected:** all three bodyless calls return `422` with a `detail` naming the missing `batchId`,
**never** the generic "Numeric parameters..." message.

**On failure:** the numeric-parameters message means the binder rejected the call before the handler
ran, which is how a required, non-nullable `batchId` behaves; read the endpoint's declaration of
`batchId`. Any status other than `422` means the endpoint no longer rejects a missing `batchId` at all.

### 3. Stage a batch for the happy path, this document's own

```powershell
$fixture = Join-Path $env:TEMP "qt-import-11-fixture"
dotnet script scripts/testing/stage-import-conflict.csx -- --imports $fixture | Out-Null
$batchId = (dotnet script scripts/testing/http.csx -- --method POST --url "$base/import/preview" `
              --file (Join-Path $fixture "conflicting.json") --duplicate-resolution skip `
            | ConvertFrom-Json).batchId
$batchId
```

**Expected:** a non-empty `batchId`, which the next step applies.

### 4. Apply that batch with a real `batchId`

```powershell
dotnet script scripts/testing/http.csx -- --method POST `
  --url "$base/import/actions/apply?batchId=$batchId" --expect 200 --status
```

**Expected:** `200`, proving the fix did not simply make the endpoint return `422` unconditionally.

## Observed effect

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

Steps 3 and 4 are the happy path, and this document stages its own batch for them rather than reusing
one another document left behind.

Remove the container, image and worktree afterwards.

## Cleanup

```powershell
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-11
Remove-Item -LiteralPath $fixture -Recurse -Force
```
