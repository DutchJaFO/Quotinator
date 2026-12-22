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
- **The `detail` is asserted to name `batchId`.** The numeric-parameters message names the numeric
  parameters and not `batchId`, so a `detail` naming `batchId` can only be the right message.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-11-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-11 --port 18611
```

**Expected:** every command exits `0`: the health poll returns, so the container is up.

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
dotnet script scripts/testing/stage-import-conflict.csx -- --imports C:\repos\Quotinator\.claude\temp\qt-import-11-out\fixture
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18611/api/v1/import/preview --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\fixture\conflicting.json --duplicate-resolution skip --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json --not-empty batchId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18611/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-11-out\preview.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply-url.txt
```

**Expected:** every command exits `0`: the preview answers `200` with a non-empty `batchId`, and the apply
URL carries it.

**On failure:** with no `batchId` there is nothing for step 4 to apply. Stop.

### 4. Apply that batch with a real `batchId`

```
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-11-out\apply-url.txt --expect 200 --status
```

**Expected:** `200`, proving the fix did not simply make the endpoint return `422` unconditionally.

**On failure:** a `422` here means the endpoint rejects a `batchId` it was given. Stop.

## Observed effect

**Measured 2026-12-21** against `quotinator:local` built from `954de28e`, on .NET 11 (`aspnet:11.0`),
every command run as written, with `C:\repos\Quotinator` replaced by the worktree the build came from,
`C:\repos\Quotinator\.claude\worktrees\issue-469-409f9d`: 13 commands in the steps and 2 in the cleanup,
all exiting `0`. Each of the three bodyless calls answered `422` with the `detail` *You must provide a
batchId.* The preview answered `200` with a `batchId`, and applying it answered `200`.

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

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-11
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-11-out
```

**Expected:** every command exits `0`.
