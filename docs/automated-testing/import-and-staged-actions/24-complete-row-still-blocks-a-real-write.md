# A `Complete` row still blocks when a rule resolves to a different value

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #382, #181

**Pairs with [`23`](23-complete-row-blocks-only-on-a-real-write.md)**, which asserts the other half: a `Complete` row whose
resolution writes nothing must *not* block.

## Preconditions

Beyond the profile: one container, `qt-import-24`, publishing `18624`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false` and `Quotinator__AutoPurgeUserImportActions=false`. Its content is this document's own
[file, manifest and rule file](fixtures/complete-row-overwrite/manifest.json) in `{dataDir}/imports/`: one film and one quote,
both dated.

#382 narrowed `CompletenessGuard.ShouldBlock` so that a `Complete` row is held only when something would be written to it. This
document stops that narrowing from going too far. #181 decided that a rule never writes to a `Complete` row unannounced; #382
changed when the guard runs, and that guarantee is what must survive.

**The content comes from the imports folder, because `POST /import` does not reach this.** That path passes no conflict rules to
the planner, so a rule never fires there.

## Determinism

- **The purge of settled actions is off.** By default a batch without *pending* actions loses its action rows, and the action
  read here is `Blocked`, never `Pending`.
- **The rule file starts empty, and the rule arrives in step 3.** A rule present when the quote is first added has no stored
  side to resolve against, and holds the addition itself for review.
- **The rule names both sides exactly.** Otherwise it is out of date and the action is staged `Stale`, which is
  [`33`](33-an-out-of-date-conflict-rule-stages-stale.md)'s subject.
- **The text is the only field that differs.** The row is made `Complete` with `keep`, so the stored text is still the file's,
  and the quote states its own date, unlike in [`23`](23-complete-row-blocks-only-on-a-real-write.md). The block is therefore
  earned by the rule's resolution alone.

## Steps

### 1. Start with this document's own content

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-24-data --delete C:\repos\Quotinator\.claude\temp\qt-import-24-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-24-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\quotes.json C:\repos\Quotinator\.claude\temp\qt-import-24-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\rules.json C:\repos\Quotinator\.claude\temp\qt-import-24-data\imports\rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-24 --port 18624 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-24-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18624/api/v1/quotes/a2222382-0000-4000-8000-000000000002 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\seeded.json --equals "quote=Original fixture text." --equals date=1999 --equals "source=Xyzzycomplete Overwrite Film"
```

**Expected:** every command exits `0`: the quote is stored.

**On failure:** no quote means the imports folder was not read, and every step below asserts about nothing. Stop.

### 2. Mark the row `Complete` without changing it

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18624/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\variant.json --duplicate-resolution review --expect 202 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18624/api/v1/import/actions?status=pending&entityType=Quote&batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-24-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-24-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-24-out\pending-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\pending.json --length-equals items=1 --equals items.0.entityId=a2222382-0000-4000-8000-000000000002 --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=quoteText
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18624/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-24-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-24-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-24-out\decide-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-keep-and-complete.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18624/api/v1/import/actions/apply?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-24-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-24-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-24-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18624/api/v1/quotes/a2222382-0000-4000-8000-000000000002 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\kept.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\kept.json --equals "quote=Original fixture text."
```

**Expected:** every command exits `0`: only the text needs a decision, and `keep` leaves it as it was. Whether the row is now
`Complete` cannot be read back, since `GET /quotes/{id}` does not say; step 3 fails if it is not.

### 3. Change the file, add a `Replace` rule, and reseed

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\changed-quotes.json C:\repos\Quotinator\.claude\temp\qt-import-24-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-overwrite\replace-rules.json C:\repos\Quotinator\.claude\temp\qt-import-24-data\imports\rules.json
dotnet script scripts/testing/http.csx -- --url "http://localhost:18624/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\actions-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\actions-before.json --greater-than totalCount=0 --where items:status=Blocked --length-equals items=0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18624/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18624/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\actions-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\actions-after.json --where items:status=Blocked --length-equals items=1 --equals items.0.actionType=Modify --equals items.0.entityId=a2222382-0000-4000-8000-000000000002 --length-equals items.0.ambiguousFields=0 --equals "items.0.existingFields.quoteText=Original fixture text." --equals "items.0.incomingFields.quoteText=Third fixture text."
dotnet script scripts/testing/http.csx -- --url http://localhost:18624/api/v1/quotes/a2222382-0000-4000-8000-000000000002 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-24-out\held.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-24-out\held.json --equals "quote=Original fixture text."
```

**Expected:** every command exits `0`: nothing was blocked before the reseed, one `Modify` is after it, and the new text was not
written. The texts differ and yet no field is ambiguous, unlike in step 2: the rule resolved it.

**On failure:** the new text in the quote means a `Complete` row accepted an overwrite, a more serious defect than the one #382
fixed. A `Stale` action means the rule does not match both sides.

### 4. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-24 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18624/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-24 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. No blocked action before the reseed and one `Modify`
after it, for the declared quote, from `Original fixture text.` to `Third fixture text.` with no field ambiguous. The quote kept
its text. No exception was logged until the malformed upload logged its `JsonReaderException`.

## Canary

Build `1cb25a4d`, the commit before [#382](https://github.com/DutchJaFO/Quotinator/issues/382)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`.

**All three must pass.** That build blocked every resolution, this one included, so this document is not what tells it apart:
[`23`](23-complete-row-blocks-only-on-a-real-write.md) is. This one catches a guard that no longer blocks at all, which no build
has had: step 3 would then find no blocked action and the new text stored.

**Where the canary has been run, 2026-12-25.** On `1cb25a4d` steps 1 to 3 passed, with the readings of *Observed effect*.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-24 --bind C:\repos\Quotinator\.claude\temp\qt-import-24-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-24-data --delete C:\repos\Quotinator\.claude\temp\qt-import-24-out
```

**Expected:** the container and both directories are gone.
