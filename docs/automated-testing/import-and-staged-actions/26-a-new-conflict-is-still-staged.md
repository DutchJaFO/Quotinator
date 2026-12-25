# A conflict seen for the first time is still staged on a later reseed

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #376

**Pairs with [`25`](25-an-already-reported-conflict-does-not-accumulate.md)**, which asserts the other half: an already-reported
conflict must not be staged again. A fix that stopped staging altogether would pass `25` and hide every new conflict.

## Preconditions

Beyond the profile: one container, `qt-import-26`, publishing `18626`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false` and `Quotinator__AutoPurgeUserImportActions=false`. Its content is this document's own
[files and manifest](fixtures/new-conflict/manifest.json) in `{dataDir}/imports/`: one quote from each of two films without a
date, and a declaration of the first film with one. Step 2 replaces that declaration with one of both films.

Since #376 the planner looks, before it stages an action for review, whether the entity already has one. The risk in that is
over-reach: a conflict it sees for the first time must still reach the review queue.

## Determinism

- **Two films, not one.** The first film's conflict is already reported when the second's appears. Without it, "a new conflict is
  staged" could not be told from "nothing is ever suppressed".
- **Each film is looked for by its own title**, so an old build that duplicates the first film's action does not change the
  answer about the second.
- **The two films are the only sources in the database.**

## Steps

### 1. Start with this document's own content: only the first film conflicts

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-26-data --delete C:\repos\Quotinator\.claude\temp\qt-import-26-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\new-conflict\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-26-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\new-conflict\quotes.json C:\repos\Quotinator\.claude\temp\qt-import-26-data\imports\quotes.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\new-conflict\sources.json C:\repos\Quotinator\.claude\temp\qt-import-26-data\imports\sources.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-26 --port 18626 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-26-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18626/api/v1/masterdata/sources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-26-out\sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-26-out\sources.json --equals totalCount=2 --absent items.0.date --absent items.1.date
dotnet script scripts/testing/http.csx -- --url "http://localhost:18626/api/v1/import/actions?entityType=Source&status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-26-out\first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-26-out\first.json --equals totalCount=1 --equals "items.0.incomingFields.title=Xyzzynew First Film" --equals items.0.incomingFields.date=1991
```

**Expected:** every command exits `0`: both films are stored without a date, and the first, the only one declared with one,
awaits review.

**On failure:** without that one conflict the step below cannot tell a new one from a repeated one. Stop.

### 2. Declare the second film too, and reseed

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\new-conflict\both-sources.json C:\repos\Quotinator\.claude\temp\qt-import-26-data\imports\sources.json
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18626/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18626/api/v1/import/actions?entityType=Source&status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-import-26-out\second.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-26-out\second.json --where "items:incomingFields.title=Xyzzynew Second Film" --length-equals items=1 --equals items.0.actionType=Modify --equals items.0.incomingFields.date=1992
```

**Expected:** every command exits `0`: the second film's conflict is new, and it awaits review.

**On failure:** none for the second film means the check over-reaches and hides a conflict nobody has seen, which `25` would not
notice.

### 3. The first film's conflict was not staged again

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-26-out\second.json --equals totalCount=2 --where "items:incomingFields.title=Xyzzynew First Film" --length-equals items=1
```

**Expected:** it exits `0`: the same reseed suppressed the one conflict and staged the other.

### 4. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-26 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18626/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-26 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. One pending action after the start, for the first film
with the date 1991. After the second film was declared and reseeded there were two: that same row, and a `Modify` for the second
film with the date 1992. No exception was logged until the malformed upload logged its `JsonReaderException`.

## Canary

Build `100a5cc2`, the commit before [#376](https://github.com/DutchJaFO/Quotinator/issues/376)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`, going on after a failure.

**Steps 1 and 2 must pass**: that build staged every conflict, a new one included. Step 3 must fail with three pending actions,
two of them the first film's. So step 2 is a guard against over-reach that holds on both builds, and step 3 is what shows
that suppression was at work beside it.

**Where the canary has been run, 2026-12-25.** On `100a5cc2` steps 1 and 2 passed and step 3 failed with three pending actions:
the first film's twice, once from the start and once from the reseed, and the second film's once.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-26 --bind C:\repos\Quotinator\.claude\temp\qt-import-26-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-26-data --delete C:\repos\Quotinator\.claude\temp\qt-import-26-out
```

**Expected:** the container and both directories are gone.
