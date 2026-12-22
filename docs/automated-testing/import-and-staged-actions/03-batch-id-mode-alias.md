# `POST /import?batchId=` applies an already-staged batch without re-uploading

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #154

## Preconditions

Nothing beyond the Fresh profile: the batch is staged by the preview call in Steps.

## Determinism

- **`skip` policy is used deliberately**, so the staged batch leaves nothing pending and `apply`
  can return `200` rather than the `422` an undecided action would produce. Using `review` here would
  test the atomicity contract instead of the alias.
- The `batchId` must come from this test's own preview response. A batch id found lying around in the
  database belongs to something else and makes the result meaningless.
- **The action statuses are read before and after, and that is the whole assertion.** `skip` means no
  domain row changes, so the status code alone cannot distinguish a working alias from a handler that
  parses `batchId` and returns `200` without applying anything, which is precisely the regression this
  test names. `ImportActionStatus.Applied` means "this action's write landed on the consumer's own
  tables", so the transition to it is the observable that a dead code path cannot fake.
- **That transition is the assertion, not the status code.** `batchId` mode is a genuine alias for
  `POST /import/actions/apply` only if the actions it names actually moved; a route that returned `200`
  and did nothing leaves them exactly as the first reading found them.
- **`pageSize=0` is required on both readings**, so the comparison covers the whole batch however many
  actions it holds; a default-paged listing would compare two truncated samples of a larger one.
- **The batch must hold an action that is not yet applied.** Content already stored stages as an
  `Unchanged` no-op that reads `Applied` from the start (#373), so a batch made only of those (the
  curated file re-imported, which this document used until #411) reads `Applied` before the alias
  runs, and the comparison can no longer fail. The suite's conflict fixture stages its quote as a
  `Modify` the `skip` policy decides but does not apply.

## Steps

### 1. Create this test's own environment

```powershell
dotnet script scripts/testing/test-env.csx -- create --name qt-import-03 --port 18603
$base = "http://localhost:18603/api/v1"
```

**Expected:** the app reports healthy, so the bundled seed has finished.

**On failure:** every step below reads this container. Stop rather than running them against an app that
never became healthy.

### 2. Stage a batch by previewing the conflict fixture under `skip`

```powershell
$fixture = Join-Path $env:TEMP "qt-import-03-fixture"
dotnet script scripts/testing/stage-import-conflict.csx -- --imports $fixture | Out-Null
$batchId = (dotnet script scripts/testing/http.csx -- --method POST --url "$base/import/preview" `
              --file (Join-Path $fixture "conflicting.json") --duplicate-resolution skip `
            | ConvertFrom-Json).batchId
$batchId
```

**Expected:** the response carries a `batchId`: the readings below are scoped to it.

### 3. Record the staged state before applying

```powershell
$before = (Invoke-RestMethod "$base/import/actions?batchId=$batchId&pageSize=0").items
$before | ForEach-Object { "$($_.entityType) $($_.actionType) $($_.status)" }
"total=$(@($before).Count) notApplied=$(@($before | Where-Object { $_.status -ne 'Applied' }).Count)"
```

**Expected:** `Quote Modify Decided` and `Source Unchanged Applied`, so `notApplied=1`: the quote's
decision is staged and not yet written.

**On failure:** `notApplied=0` means nothing is left for the alias to apply, and step 5 would pass
whether or not it works. Stop.

### 4. Apply by `batchId`

```powershell
dotnet script scripts/testing/http.csx -- --method POST --url "$base/import?batchId=$batchId" --expect 200 --status
```

**Expected:** `200`.

### 5. Read the same listing again

```powershell
$after = (Invoke-RestMethod "$base/import/actions?batchId=$batchId&pageSize=0").items
$after | Group-Object status | Select-Object Count, Name
"total=$(@($after).Count) sameTotal=$(@($after).Count -eq @($before).Count)"
"notApplied=$(@($after | Where-Object { $_.status -ne 'Applied' }).Count)"
```

**Expected:** `notApplied=0`, every one of them reads `Applied`, and `sameTotal=True`: the number of
actions is unchanged between the two readings, so the alias applied the batch rather than staging a new
one.

## Observed effect

**Not a run as written, and not a pass.** This document is written as one PowerShell session, and a run that
sends one command per message cannot carry its variables from block to block. It is on #473's list, which
converts it and runs it; that run will be its first record as written. The reading below is kept as an
observation only.

**Observed 2026-12-21, adapted,** against `quotinator:local` built from `954de28e`, on .NET 11 (`aspnet:11.0`),
each block run in its own PowerShell call. The calls share no shell state, so each re-declared the `$base`,
`$fixture` and `$batchId` it used with the literal values the earlier blocks had printed, and step 5's
`sameTotal` compared against step 3's count of 2 as a literal.

| Stage | Reading |
|---|---|
| Preview of the conflict fixture under `skip` | `200`, with a `batchId` |
| Before applying | `Source Unchanged Applied` and `Quote Modify Decided`: `total=2 notApplied=1` |
| `POST /import?batchId=` | `200` |
| After applying | 2 `Applied`: `total=2 sameTotal=True`, `notApplied=0` |

## Canary

Build the commit before [#154](https://github.com/DutchJaFO/Quotinator/issues/154)'s first code
change, under a distinct tag, and run steps 2 to 5 against it. Applying an already-staged batch by
`batchId`, with no file re-uploaded, is the alias #154 added, so step 4 is not recognised there.

**This document stages under `skip`, which leaves nothing pending, and that once made it unable to
fail.** A correct apply and a handler that did nothing both end with an empty pending list, so the
emptiness proves nothing on its own. Steps 3 and 5 are the repair: the staged state is recorded before
the apply and read again afterwards, and the assertion is the change between them.

So a run that skips step 3 cannot be completed by running step 5 harder. Without the before-reading
there is no claim left to make.

Remove the container, image and worktree afterwards.

## Cleanup

```powershell
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-03
Remove-Item -LiteralPath $fixture -Recurse -Force
```
