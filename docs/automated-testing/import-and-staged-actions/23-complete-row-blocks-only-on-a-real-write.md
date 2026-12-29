# A `Complete` row is not blocked when the resolution writes nothing

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #382

**Pairs with [`24`](24-complete-row-still-blocks-a-real-write.md)**, which asserts the other half: a `Complete` row whose rule
resolves to a *different* value must still block.

## Preconditions

Beyond the profile: one container, `qt-import-23`, publishing `18623`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false` and `Quotinator__AutoPurgeUserImportActions=false`. Its content is this document's own
[file, manifest and rule file](fixtures/complete-row-unchanged/manifest.json) in `{dataDir}/imports/`: one film with a date, and
one quote from it that states no date.

`CompletenessGuard.ShouldBlock` holds an import against a row a person has marked `Complete`. Until #382 it was handed the
fields as they were *before* the import's own resolution ran, so such a row was staged `Blocked` over a field the resolution was
about to settle back to its stored value. The block had to be cleared by hand, for a change that would never have been made.

**The content comes from the imports folder, because `POST /import` does not reach this.** That path passes no conflict rules to
the planner, so the resolution under test never runs there.

## Determinism

- **The purge of settled actions is off.** By default a batch without *pending* actions loses its action rows, and the actions
  read here are `Applied` or `Blocked`, never `Pending`.
- **The quote omits the date its film declares.** That is the whole mechanism: the stored quote has the film's date, the
  incoming one states none, and the resolution settles it back without any rule.
- **The row is made `Complete` with `keep`.** That leaves the stored text as the file has it, so the reseed in step 3 disagrees
  on nothing but the date.
- **The rule file is empty until step 4, and must exist.** Only a manifest entry that names one makes the seed resolve anything.
- **Whether the row became `Complete` cannot be read back**: `GET /quotes/{id}` does not say. Step 4 proves it.

## Steps

### 1. Start with this document's own content

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-23-data --delete C:\repos\Quotinator\.claude\temp\qt-import-23-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-23-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\quotes.json C:\repos\Quotinator\.claude\temp\qt-import-23-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\rules.json C:\repos\Quotinator\.claude\temp\qt-import-23-data\imports\rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-23 --port 18623 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-23-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18623/api/v1/quotes/a1111382-0000-4000-8000-000000000001 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\seeded.json --equals "quote=Original fixture text." --equals date=1999 --equals "source=Xyzzycomplete Unchanged Film"
```

**Expected:** every command exits `0`: the quote is stored, with the date of its film.

**On failure:** no quote means the imports folder was not read, and every step below asserts about nothing. Stop.

### 2. Mark the row `Complete` without changing it

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18623/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\variant.json --duplicate-resolution review --expect 202 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18623/api/v1/import/actions?status=pending&entityType=Quote&batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-23-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-23-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-23-out\pending-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\pending.json --length-equals items=1 --equals items.0.entityId=a1111382-0000-4000-8000-000000000001 --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=quoteText
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18623/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-23-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-23-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-23-out\decide-url.txt --json-file C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\decide-keep-and-complete.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18623/api/v1/import/actions/apply?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-import-23-out\import.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-23-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-23-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18623/api/v1/quotes/a1111382-0000-4000-8000-000000000001 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\kept.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\kept.json --equals "quote=Original fixture text." --equals date=1999
```

**Expected:** every command exits `0`: only the text needs a decision, and `keep` leaves it as it was.

### 3. Reseed: the resolution writes nothing, so nothing is blocked

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18623/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-before.json --where items:actionType=ResolvedToExisting --length-equals items=0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18623/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18623/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-after.json --where items:status=Blocked --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-after.json --where items:actionType=ResolvedToExisting --length-equals items=1 --equals items.0.status=Applied --equals items.0.entityId=a1111382-0000-4000-8000-000000000001
dotnet script scripts/testing/http.csx -- --url http://localhost:18623/api/v1/quotes/a1111382-0000-4000-8000-000000000001 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\reseeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\reseeded.json --equals "quote=Original fixture text." --equals date=1999
```

**Expected:** every command exits `0`: nothing is blocked, one action says the row was resolved to what is stored, and the quote
is unchanged.

**On failure:** a blocked action is the defect: the guard reads the fields as they were before the resolution. No blocked action
and no `ResolvedToExisting` either means the row was not evaluated at all, which is why both are asserted.

### 4. The row is `Complete`: a change that writes is held

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\changed-quotes.json C:\repos\Quotinator\.claude\temp\qt-import-23-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\complete-row-unchanged\replace-rules.json C:\repos\Quotinator\.claude\temp\qt-import-23-data\imports\rules.json
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18623/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18623/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-held.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-23-out\actions-held.json --where items:status=Blocked --length-equals items=1 --equals items.0.actionType=Modify --equals items.0.entityId=a1111382-0000-4000-8000-000000000001
```

**Expected:** every command exits `0`. This is the control for step 3: had step 2 not marked the row, nothing would be blocked
there either, and here the rule would have written the new text.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-23 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18623/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-23 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. The reseed of step 3 left no blocked action and one
`ResolvedToExisting`, already `Applied`; the quote kept its text and its date, 1999. With the rule that writes a new text, step
4 left one blocked `Modify` for the same quote. No exception was logged until the malformed upload logged its
`JsonReaderException`.

## Canary

Build `1cb25a4d`, the commit before [#382](https://github.com/DutchJaFO/Quotinator/issues/382)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`, going on after a failure.

Steps 1 and 2 must pass. Step 3 must fail with one blocked action and no `ResolvedToExisting`: that build held a `Complete` row
whatever the resolution did.

**Where the canary has been run, 2026-12-25.** On `1cb25a4d` steps 1 and 2 passed. In step 3 one action was blocked, a `Modify`
whose only difference was the date the file does not state, and no `ResolvedToExisting` was found. The quote kept its text and
date on that build too.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-23 --bind C:\repos\Quotinator\.claude\temp\qt-import-23-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-23-data --delete C:\repos\Quotinator\.claude\temp\qt-import-23-out
```

**Expected:** the container and both directories are gone.
