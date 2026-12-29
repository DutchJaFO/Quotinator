# A review row whose batch is gone offers only dismiss, and its alert says the action is no longer possible

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #369

## Preconditions

Beyond the profile: one container, `qt-orphan-27`, publishing `18627`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Its content is this document's own [files and
manifest](fixtures/orphaned-batch/manifest.json) in `{dataDir}/imports/`: one quote, and the same quote with another text, which is
held for review.

A review row outlives its batch when the batch's row goes and its actions stay. A database that ran a build before #372 holds such
rows for good, since a reseed there deleted every batch and kept the actions. No endpoint produces the state today, so step 2
deletes the batch's row from the file while the container is stopped.

## Determinism

- **The delete runs with foreign keys off, because that is how the real state arose.** Other tables refer to a batch, so a plain
  `DELETE` fails; the build before #372 switched the keys off and left the references dangling.
- **The database is changed only while the container is stopped.** SQLite's side files belong to the process that has the file
  open.
- **The restart does not load the files again**, since seeding returns early on a database that holds quotes
  ([#368](https://github.com/DutchJaFO/Quotinator/issues/368)), so the orphan is not replaced by a new batch.
- **Once the batch's row is gone, the page can only have the file's name from the alert.** The *File* cell is matched as a whole,
  so a cell showing the batch's id instead fails.
- **The log is read before the stop, and again before the browser closes**: both log exceptions of their own. The second read
  counts from the moment the container stood still, so it covers the restart.

## Steps

### 1. Start with a conflict held for review

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-orphan-27-data --delete C:\repos\Quotinator\.claude\temp\qt-orphan-27-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\orphaned-batch\manifest.json C:\repos\Quotinator\.claude\temp\qt-orphan-27-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\orphaned-batch\stored.json C:\repos\Quotinator\.claude\temp\qt-orphan-27-data\imports\stored.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\orphaned-batch\conflicting.json C:\repos\Quotinator\.claude\temp\qt-orphan-27-data\imports\conflicting.json
dotnet script scripts/testing/test-env.csx -- create --name qt-orphan-27 --port 18627 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-orphan-27-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18627/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json --equals totalCount=1 --equals items.0.entityType=Quote --equals items.0.actionType=Modify
dotnet script scripts/testing/http.csx -- --url "http://localhost:18627/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alerts-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alerts-before.json --where items:metadataKind=importreviewpending --length-equals items=1 --equals items.0.isDismissed=false --equals items.0.metadata.fileName=conflicting.json --equals-json items.0.metadata.batchId=C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json#items.0.batchId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18627/api/v1/import/batches/{batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json#items.0.batchId --out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\batch-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\batch-url.txt --expect 200 --status
```

**Expected:** every command exits `0`: one change awaits review, one alert names its file and batch, and the batch exists.

**On failure:** without a pending action every later step reads an empty page and proves nothing. Stop.

### 2. Remove the batch's row, leaving its actions and its alert

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-orphan-27 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop qt-orphan-27
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-orphan-27-data\quotinatordata.db --sql "PRAGMA foreign_keys = OFF; DELETE FROM Import_Batch WHERE LOWER(Id) IN (SELECT LOWER(BatchId) FROM Import_Action WHERE Status = 'Pending');"
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-orphan-27 --mark C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\stopped.mark
docker start qt-orphan-27
dotnet script scripts/testing/http.csx -- --url http://localhost:18627/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\batch-url.txt --expect 404 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18627/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\orphaned.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\orphaned.json --equals totalCount=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json#items.0.id
```

**Expected:** every command exits `0`. A `404` for the batch while its action still awaits a decision is the orphan.

**On failure:** a `200` for the batch means nothing was removed, and the rest would check a healthy batch. Stop.

### 3. The review page names the file, says the batch is gone, and offers only dismiss

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18627/import-review --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html "<td>Modify</td>"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html "<td>conflicting\.json</td>" --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html "Import batch no longer exists" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html "Keep existing|Take incoming" --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\review.html ">\s*Dismiss\s*</button>"
```

**Expected:** every command exits `0`. The first check is the control: the row is on the page.

### 4. The alert says its action is no longer possible

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18627/notifications --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\notifications.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\notifications.html "conflicting\.json was reseeded, but"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\notifications.html "Action no longer possible" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\notifications.html ">\s*Decide\s*</button>"
```

**Expected:** every command exits `0`. The first check is the control: the alert is on the page. Withdrawing the *Decide* button
without saying why would leave a row that reads like one that never had an action.

### 5. Dismissing the row discards the change and resolves the alert

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\browser-session.json --url http://localhost:18627/import-review#conflicting.json --script-file scripts/testing/page-scripts/review-dismiss.js --result-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\dismissed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\dismissed.json --equals found=true --equals offered=true --equals rowGone=true --equals "message=Nothing is waiting for review."
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18627/api/v1/import/actions?batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\pending.json#items.0.batchId --out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\actions-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\actions-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\actions.json --equals totalCount=2 --where items:entityType=Quote --length-equals items=1 --equals items.0.actionType=Modify --equals items.0.status=Discarded
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\actions.json --where items:entityType=Source --length-equals items=1 --equals items.0.actionType=Unchanged --equals items.0.status=Applied
dotnet script scripts/testing/http.csx -- --url "http://localhost:18627/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alerts-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alerts-after.json --where items:metadataKind=importreviewpending --length-equals items=1 --equals items.0.isDismissed=true --equals items.0.dismissReason=resolved
```

**Expected:** every command exits `0`: the page has nothing left to review, the change is discarded, and the alert is `resolved`
and not merely dismissed, since the operator dealt with the batch by keeping none of it.

The film's row is a no-op and stays `Applied`: nothing was written for it, so there is nothing to undo
([`04`](04-discard.md)).

### 6. The Status column still shows its states as words

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\browser-session.json --url "http://localhost:18627/notifications#conflicting.json%20was%20reseeded,%20but" --script-file scripts/testing/page-scripts/notification-statuses-under-all.js --result-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alert-status.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\alert-status.json --equals allSelected=true --equals rows=1 --equals statuses=Done
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\browser-session.json --url "http://localhost:18627/notifications#Database%20created" --script-file scripts/testing/page-scripts/notification-statuses-under-all.js --result-out C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\other-status.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\other-status.json --equals allSelected=true --equals rows=1 --equals statuses=Active
```

**Expected:** every command exits `0`: the alert reads *Done*, and a notification nobody touched reads *Active*. The build does not
reliably check the page's own reference to these states, so an empty badge would show only here.

### 7. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-orphan-27 --since-mark C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\stopped.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18627/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-orphan-27 --since-mark C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\stopped.mark --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero counts, here and in step 2.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. With its row deleted, the batch
answered `404` while its one action still awaited a decision. The review page named `conflicting.json`, said *Import batch no
longer exists* and offered only *Dismiss*; the alert read *Action no longer possible* and offered no *Decide*. After the dismiss
the page read *Nothing is waiting for review.*, the quote's action was `Discarded`, the film's still `Applied`, and the alert
`resolved`, shown as *Done*. The log held no exception line before the stop, or from the restart on, until the malformed upload.

## Canary

Build `806a0ab0`, the commit before [#369](https://github.com/DutchJaFO/Quotinator/issues/369)'s first code change, under a
distinct tag, and run steps 1 to 5 with that image in place of `quotinator:local`, going on after a failure.

| Step | What must happen |
|---|---|
| 1, 2 | passes: the orphan is a state of the database, not something #369 creates |
| 3 | the control passes and the last command fails, at the file's name: the cell shows the batch's id. In `review.html`, nothing says the batch is gone, *Keep existing* and *Take incoming* are offered, and *Dismiss* is not |
| 4 | the control passes and the last command fails: the alert reads *Active* and offers *Decide* |
| 5 | fails with `found` false: no row carries the file's name to dismiss. The change stays `Pending` and the alert open |

**Where the canary has been run, 2026-12-25.** On `806a0ab0` steps 1 to 5 read as the table says; its row 5 was written from this run. The *File* cell held the batch's
id, `review.html` offered *Keep existing* and *Take incoming* and no *Dismiss*, and the alert's row read *Active* with a *Decide*
button.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-orphan-27-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- destroy --name qt-orphan-27 --bind C:\repos\Quotinator\.claude\temp\qt-orphan-27-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-orphan-27-data --delete C:\repos\Quotinator\.claude\temp\qt-orphan-27-out
```

**Expected:** the browser is closed, and the container and both directories are gone. After a run that stopped before step 5 the
first command finds no browser and says so.
