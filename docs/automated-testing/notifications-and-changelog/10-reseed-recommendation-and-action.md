# A reset recommends a reseed, and a reseed resolves the recommendation

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #304

## Preconditions

Beyond the profile: one container, `qt-notif-10`, publishing `18510`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Its content is the reset document's own
[file](../database-lifecycle/fixtures/reset-content.json) and
[manifest](../database-lifecycle/fixtures/reset-imports-manifest.json) in `{dataDir}/imports/`, four quotes, which both the
first start and the reseed read.

Reset rebuilds the schema and deliberately does not reimport content (#156). Before #304 nothing told the operator the
database was now empty. This proves the recommendation appears, that a reseed puts the content back, and that the
recommendation then stops being active. Running it from the notification itself is
[`12`](12-running-action-state.md)'s subject.

The recommendation's text says it would load the bundled sources, which this configuration leaves out: a known limitation, in
the [Knowledgebase](../../knowledgebase/a-reseed-recommendation-does-not-say-what-it-would-load.md).

## Determinism

- **The seed has finished before the reset runs.** `create` returns once the container is healthy, which it is only after
  seeding, and step 1 asserts the four quotes: a reset of a database that never held any would pass for the wrong reason.
- **Only this recommendation is counted, never the total number of notifications.** Every count filters on
  `metadataKind = reseedrecommended`.
- **Active recommendations are counted apart from dismissed ones.** `GET /notifications` returns the full history, and
  resolving the condition dismisses the row rather than deleting it.
- **A reset removes every notification, the dismissed ones included.** So step 5 shows that the condition recommends again
  when it recurs; it says nothing about whether a dismissed row would suppress it, because none is left.

## Steps

### 1. Seed a fresh database and record what is in it

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-10-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-10-out --copy C:\repos\Quotinator\docs\automated-testing\database-lifecycle\fixtures\reset-content.json C:\repos\Quotinator\.claude\temp\qt-notif-10-data\imports\reset-content.json --copy C:\repos\Quotinator\docs\automated-testing\database-lifecycle\fixtures\reset-imports-manifest.json C:\repos\Quotinator\.claude\temp\qt-notif-10-data\imports\manifest.json
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-10 --port 18510 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-10-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-before.json --equals totalCount=4
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\before.json --greater-than totalCount=0 --where items:metadataKind=reseedrecommended --length-equals items=0
```

**Expected:** every command exits `0`: four quotes, notifications in the list, and no recommendation among them, because
nothing has emptied the database.

**On failure:** a recommendation here exists before this test caused one, so step 2 cannot attribute what it sees to the
reset. Stop.

### 2. Reset, and confirm it recommends rather than reseeds

```
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18510/api/v1/admin/database/reset?allowNoBackup=true" --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-reset.json --equals totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\reset.json --where items:metadataKind=reseedrecommended --length-equals items=1 --equals items.0.isDismissed=false --equals items.0.type=actionrequired --not-empty items.0.title --not-empty items.0.body
```

**Expected:** every command exits `0`: no quotes, and one active recommendation of type `actionrequired`.

**Both halves matter.** No quotes alone would also be read if Reset had reseeded and failed; a recommendation alone would not
prove Reset left the database empty. The recommendation is the point, because Reset must not reseed on the caller's behalf.

### 3. Run the reseed, and confirm the content is back and the recommendation settled

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18510/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-reseed.json --equals totalCount=4
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\reseed.json --where items:metadataKind=reseedrecommended --where items:isDismissed=false --length-equals items=0
```

**Expected:** every command exits `0`: the four quotes are back, and no recommendation is active.

This proves that the remedy the notification names resolves the condition, and that the dismissal is wired to the plain
endpoint and not only to the notification's own action.

### 4. Confirm the settled recommendation records that it was done, not declined

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\reseed.json --where items:metadataKind=reseedrecommended --length-equals items=1 --equals items.0.isDismissed=true --equals items.0.dismissReason=resolved
```

**Expected:** it exits `0`.

A notification stops being active for two different reasons: the user set it aside, or what it described was dealt with.
Before #304 both were stored as nothing but `isDismissed`, so the page told a user who had just run the reseed that they had
dismissed it. `resolved` is what the *Done* label is rendered from.

### 5. Reset again, and confirm the condition recommends afresh

```
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18510/api/v1/admin/database/reset?allowNoBackup=true" --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-second-reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\quotes-second-reset.json --equals totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18510/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-10-out\second-reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-10-out\second-reset.json --where items:metadataKind=reseedrecommended --length-equals items=1 --equals items.0.isDismissed=false
```

**Expected:** every command exits `0`: the database is empty again, and one recommendation is active. It describes a condition
that can recur, not an event that happened once.

### 6. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-10 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18510/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-10 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`:

| Moment | Quotes | Recommendations |
|---|---|---|
| After the first start | 4 | none |
| After the reset | 0 | 1 active, `actionrequired`, *The database holds no quotes* |
| After the reseed | 4 | the same one, dismissed as `resolved` |
| After the second reset | 0 | 1 active, with a new id |

No exception was logged until the malformed upload logged its `JsonReaderException`.

## Canary

Build `46577c38`, the commit before [#304](https://github.com/DutchJaFO/Quotinator/issues/304)'s first code change, under a
distinct tag, and run steps 1 to 5 with that image in place of `quotinator:local`, going on after a failure.

Step 1 must pass: it is the control. Step 2 must fail on its last command: that build empties the database and says nothing
about it. Steps 4 and 5 must fail with it. Step 3 passes without proving anything, since a recommendation that was never
raised is not active either: step 4 is what tells the two apart.

Remove the container, image and worktree afterwards.

**Where the canary has been run, 2026-12-25.** Steps 1 and 3 passed. Steps 2, 4 and 5 failed: each reset returned `200` and
emptied the database, and the list of notifications was empty after it.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-10 --bind C:\repos\Quotinator\.claude\temp\qt-notif-10-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-10-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-10-out
```

**Expected:** the container and both directories are gone.
