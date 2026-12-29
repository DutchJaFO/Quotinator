# An already-reported conflict does not stage a duplicate on every reseed

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #376

**Pairs with [`26`](26-a-new-conflict-is-still-staged.md)**, which asserts the other half: a conflict a reseed sees for the first
time must still be staged.

## Preconditions

Beyond the profile: one container, `qt-import-25`, publishing `18625`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false` and `Quotinator__AutoPurgeUserImportActions=false`. Its content is this document's own
[two files and manifest](fixtures/repeated-conflict/manifest.json) in `{dataDir}/imports/`: a quote from a film without a date,
and a declaration of that film with one.

A `Pending`, `Blocked` or `Stale` action is never applied and never resolves on its own, so its entity keeps its stored values.
Before #376 only quotes were checked for one. Every other type reached the same conclusion on every reseed, and staged a new
duplicate on top of the action still awaiting review.

## Determinism

- **The disagreement is between two files, in this order.** The quote creates the film without a date, and the declaration then
  disagrees with it. The other way round nothing would disagree. A single file restating itself never does.
- **The film is the only source in the database**, so every `Source` action is about it.
- **The purge of settled actions is off**, so the actions step 3 counts by kind are still there.
- **The claim is about three seedings, not one count.** One reading of `1` proves nothing: the defect is growth.

## Steps

### 1. Start with this document's own content: one conflict awaits review

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-25-data --delete C:\repos\Quotinator\.claude\temp\qt-import-25-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\repeated-conflict\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-25-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\repeated-conflict\quotes.json C:\repos\Quotinator\.claude\temp\qt-import-25-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\repeated-conflict\sources.json C:\repos\Quotinator\.claude\temp\qt-import-25-data\imports\sources.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-25 --port 18625 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-25-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18625/api/v1/masterdata/sources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-25-out\sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\sources.json --equals totalCount=1 --equals "items.0.title=Xyzzyrepeat Film" --absent items.0.date
dotnet script scripts/testing/http.csx -- --url "http://localhost:18625/api/v1/import/actions?entityType=Source&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-25-out\first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\first.json --where items:status=Pending --length-equals items=1 --equals items.0.actionType=Modify --equals-json items.0.entityId=C:\repos\Quotinator\.claude\temp\qt-import-25-out\sources.json#items.0.id
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\first.json --where items:actionType=AlreadyReported --length-equals items=0
```

**Expected:** every command exits `0`: the film is stored without a date, and one action about it awaits review. Nothing has been
reported before.

**On failure:** no film, or no pending action, means the disagreement never arose and the steps below assert nothing. Stop.

### 2. Reseed twice: the count does not grow

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18625/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18625/api/v1/import/actions?entityType=Source&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-25-out\second.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\second.json --where items:status=Pending --length-equals items=1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18625/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18625/api/v1/import/actions?entityType=Source&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json --where items:status=Pending --length-equals items=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json --where items:status=Blocked --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json --where items:status=Stale --length-equals items=0
```

**Expected:** every command exits `0`: one action awaits review after the first reseed and after the second, and none waits in
another state.

**On failure:** two and then three is the defect: a new duplicate per reseed.

### 3. Each reseed reported the conflict rather than skipping it

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\second.json --where items:actionType=AlreadyReported --length-equals items=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json --where items:actionType=AlreadyReported --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-25-out\third.json --where items:actionType=Modify --length-equals items=1
```

**Expected:** every command exits `0`: one `AlreadyReported` per reseed beside the one `Modify`.

This is the control for step 2. A count that never grows is also what a reseed that staged nothing would show, and the file's
total of what came in is counted from these actions, so an unreported row would read as content the file no longer mentions.

### 4. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-25 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18625/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-25 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. After the start and after each of the two reseeds: 1, 1
and 1 pending action, the same row each time; 0, 1 and 2 of kind `AlreadyReported`; and one `Modify`. None was blocked or stale.
No exception was logged until the malformed upload logged its `JsonReaderException`.

## Canary

Build `100a5cc2`, the commit before [#376](https://github.com/DutchJaFO/Quotinator/issues/376)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`, going on after a failure.

Step 1 must pass. Step 2 must fail with two pending actions and then three, and step 3 with no `AlreadyReported` at all and
three `Modify`: that kind did not exist.

**Where the canary has been run, 2026-12-25.** On `100a5cc2` step 1 passed. In step 2 two and then three actions were pending,
and none was blocked or stale. In step 3 no `AlreadyReported` was found and `Modify` was there three times.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-25 --bind C:\repos\Quotinator\.claude\temp\qt-import-25-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-25-data --delete C:\repos\Quotinator\.claude\temp\qt-import-25-out
```

**Expected:** the container and both directories are gone.
