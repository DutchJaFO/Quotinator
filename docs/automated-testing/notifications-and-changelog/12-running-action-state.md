# A running notification action says so, and cannot be started twice

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #367

## Preconditions

Beyond the profile: one container, `qt-notif-12`, publishing `18512`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Two files in `{dataDir}/imports/`, read in the order of this document's own
[manifest](fixtures/running-action/manifest.json):

- `reset-content.json`, [the reset document's own file](../database-lifecycle/fixtures/reset-content.json): four quotes, loaded
  at once.
- `slow-content.json`, written by `scripts/testing/slow-import.csx`: as many quotes as the step needs its reseed to last. The
  list of files is fixed when the application starts, their content is read at every reseed, so the container starts with a
  slow file of one quote and each step writes the size it needs.

A reseed run from `/notifications` can take many seconds, during which the row used to keep reading `Active` with a live
action button. The natural reading was that the click had done nothing, and a second confirmed click ran a second full reseed.

## Determinism

- **The state is deliberately not stored, so every assertion is about one process.** It is an in-memory registry, not a column;
  see #367's [plan](../../milestones/notification-system/367-executing-notification-state-plan.md) for why. Step 4 is the test
  of that choice: what a restart clears is what a stored column would have left behind.
- **Only the page claims that registry.** `POST /admin/database/reseed` runs the same reseed and marks nothing, so steps 2 and
  4 start it from the page.
- **The click is repeated until the page answers it.** A click issued before the page's connection to the server is up is
  swallowed. The page script presses the option until its **Confirm** appears.
- **The page is read in the command that starts the run.** A separate command could come after the run.
- **How often a reseed ran is counted in import batches**: a reset leaves none, and every reseed adds one per file.
- **The log is read before each stop, except step 4's.** That one interrupts a run on purpose, so what it logs is not counted;
  the last step reads from the mark set after it.

## Steps

### 1. Produce an action worth running

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-12-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-12-out --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\running-action\manifest.json C:\repos\Quotinator\.claude\temp\qt-notif-12-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\database-lifecycle\fixtures\reset-content.json C:\repos\Quotinator\.claude\temp\qt-notif-12-data\imports\reset-content.json
dotnet script scripts/testing/slow-import.csx -- --out C:\repos\Quotinator\.claude\temp\qt-notif-12-data\imports\slow-content.json --quotes 1
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-12 --port 18512 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-12-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/slow-import.csx -- --out C:\repos\Quotinator\.claude\temp\qt-notif-12-data\imports\slow-content.json --quotes 100
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18512/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\reset.json --where items:metadataKind=reseedrecommended --length-equals items=1 --equals items.0.isDismissed=false --equals items.0.dismissTriggerKey=reseed
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/import/batches?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-reset.json --equals totalCount=0
```

**Expected:** every command exits `0`: one active recommendation to reseed, and no import batch.

### 2. The row reports the run while it is running

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --url "http://localhost:18512/notifications#The%20database%20holds%20no%20quotes|Back%20up,%20then%20reseed|settle" --script-file scripts/testing/page-scripts/notification-option-running.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\running.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\running.json --equals confirmOffered=true --greater-than buttonsBefore=0 --contains badge=Running --length-equals buttons=0 --equals animationName=spinner-border --equals iterations=infinite --equals playState=running --equals spinnerHidden=true --equals spinnersAfter=0
```

**Expected:** every command exits `0`: the badge reads **Running…** with a spinning icon, the row offers no button at all, and
no icon spins once the run has settled.

**Dismiss must be gone too, not merely without effect.** Left live, a click on it waits behind the running action and is applied
after the action recorded `resolved`, overwriting it with `dismissed`: the row then claims that the user declined something that
ran. Step 3 reads the reason, not just the button's absence here.

**The animation is asserted, because a picture cannot tell a spinning icon from a still one.** It is hidden from a screen
reader because the badge's text already says it.

**On failure:** a row still reading `Active` with its buttons is the original defect. Check that the handler lets the page
render before it awaits the action: `StateHasChanged` alone only queues a render. Every unit test still passes in that state,
which is why this step exists.

### 3. The run happened exactly once, and settled

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/import/batches?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-run.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-run.json --equals totalCount=2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\run.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\run.json --where items:metadataKind=reseedrecommended --length-equals items=1 --equals items.0.isDismissed=true --equals items.0.dismissReason=resolved
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\quotes-run.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\quotes-run.json --equals totalCount=104
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --url "http://localhost:18512/notifications#The%20database%20holds%20no%20quotes" --script-file scripts/testing/page-scripts/notification-statuses-under-all.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\status.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\status.json --equals allSelected=true --equals rows=1 --contains statuses=Done
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-12 --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** every command exits `0`: one batch per file, so one reseed; the recommendation resolved, not dismissed; the 4 and
100 quotes of the two files; and the row under **All** reading **Done**.

**The batches show that one confirmed click ran one reseed.** Nothing here tries to start a second: what prevents it is that the
row offers no button to click, which step 2 asserts.

**The recommendation settles only once the reseed has returned.** Until #348 the reseed's own content load closed it one second
into the run, so the quotes are read as soon as the page says the run is over.

### 4. A restart during a run strands nothing

```
dotnet script scripts/testing/slow-import.csx -- --out C:\repos\Quotinator\.claude\temp\qt-notif-12-data\imports\slow-content.json --quotes 1000
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18512/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --url "http://localhost:18512/notifications#The%20database%20holds%20no%20quotes|Back%20up,%20then%20reseed" --script-file scripts/testing/page-scripts/notification-option-running.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\interrupted.json
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --close
docker stop -t 15 qt-notif-12
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-12 --mark C:\repos\Quotinator\.claude\temp\qt-notif-12-out\stop.mark
docker start qt-notif-12
dotnet script scripts/testing/http.csx -- --url http://localhost:18512/api/v1/health --wait-for 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\interrupted.json --contains badge=Running --length-equals buttons=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\quotes-interrupted.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\quotes-interrupted.json --greater-than totalCount=3
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\interrupted-notifications.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\interrupted-notifications.json --where items:metadataKind=reseedrecommended --where items:isDismissed=false --length-equals items=1
dotnet script scripts/testing/http.csx -- --url http://localhost:18512/notifications --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\notifications.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-12-out\notifications.html "The database holds no quotes" --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-12-out\notifications.html "Back up, then reseed" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-notif-12-out\notifications.html "Running"
```

**Expected:** every command exits `0`. The row was running when the application was stopped, and the first file's four quotes are
there, so the run had started. The recommendation is still active, and a finished run would have resolved it, as in step 3: the
run was interrupted. After the restart the row is back with its action on offer, and nothing says **Running**.

**On failure:** a resolved recommendation means the run finished before the stop, and the step proves nothing: write a larger
file. A row still
reading **Running…** means the state outlived the process that owned the run, and the notification can never be run again.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-12 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-12-out\stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18512/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-12 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-12-out\stop.mark --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for both zero counts.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. The row offered 3 buttons before the run. During it the
badge read *Running…*, the row offered none, and the icon was animated by `spinner-border`, `infinite` and `running`. No icon
spun afterwards. The run left 2 batches, of 4 and 100 quotes, 104 quotes in all, and the recommendation `resolved` and *Done*.

The interrupted run left the first file's 4 quotes. After the restart the recommendation was active, with its action on offer. No
exception was logged before the stop or after it, until the malformed upload logged its `JsonReaderException`.

The run took 112 s, beside other tests. A run has to last long enough to be read and to be interrupted: the page read of step 2
took 12.5 s of that, and step 4's stop, which waits its 15 s for the long run, 19 s.

## Canary

Build `b67292cb`, #367's plan commit, before any of its implementation, under a distinct tag, and run steps 1 and 2 with that
image in place of `quotinator:local`. That build's table shows no titles and labels the option **Run**, so step 2's address ends in
`#The%20database%20was%20reset|Run|settle` there: with the original ending the step fails on not finding the row and says nothing
about the run.

Step 1 must pass: it only sets up. Step 2 must fail on `badge`, on `buttons` and on what it reads of the icon during the run,
with `confirmOffered` reading `true`: that build's row says nothing about the run and keeps its buttons.

Then show that there was a run to report. This must pass, since step 1 found no batch:

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18512/api/v1/import/batches?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-canary.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-12-out\batches-canary.json --greater-than totalCount=0
```

**Where the canary has been run, 2026-12-25.** On `b67292cb` step 1 passed and step 2 failed: the badge read *Active* and the row
still offered **Run** and **Dismiss**, without an icon. Two batches were there afterwards, of a reseed that had taken 9 s.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-12-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-12 --bind C:\repos\Quotinator\.claude\temp\qt-notif-12-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-12-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-12-out
```

**Expected:** the browser session, the container and both directories are gone. After a run that got past step 4, the first
command reports that no session is open and exits `1`.
