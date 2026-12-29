# Each applied migration says what it did, one notification per migration

**Smoke:** no
**Environment:** Upgraded
**Deterministic:** yes
**Traces to:** #371

## Preconditions

**Beyond the profile.** One container, `qt-notif-16` on `18516`, run on two images against the same bind
directory: `ghcr.io/dutchjafo/quotinator:1.8.3` first, which creates a released-shape database, then this
build, which migrates it. Both run with `Quotinator__IncludeDefaultSources=false`, and the content is this
test's own: one quote, from
[`review-quote.json`](../import-and-staged-actions/fixtures/review-quote.json) in the `imports/` folder.

**The previous published tag is the prior image, deliberately**, not the milestone base image. This is
the upgrade users are about to perform.

The companion case, a database created from scratch, cannot share a database with this one and has its
own document: [*A created database says so*](15-a-created-database-says-so.md).

## Determinism

**The expected count is derived from this same run, never written down.** The application logs
`applying {Count} pending {Phase} migration(s)` once per phase, and the number the notifications are
compared against is the sum of those `Count` values read from this container's own log. A figure
written into this document would go stale the moment any milestone adds a migration, and would then be
"fixed" by editing the digit rather than by anyone checking what happened. For the same reason **no
step names a migration number or a phase's starting version**: see the index's *Never assert a specific
migration number or schema version*.

**No step asserts a total notification count.** The upgrade also writes a what's-new notification and
carries 1.8.3's own announcement forward. Every assertion here counts occurrences of the one kind this
document is about.

**The count is read together with what the notifications say, because the count alone cannot fail usefully.** A
correct run and a run that resolved every description to the same fallback produce the same count; only the
number of *distinct* bodies separates them, and only a check that every description is there and none is empty
catches one that resolved to nothing. That check reads the payload's `description`: the body wraps it in a fixed
sentence, so a body is never empty whatever the description is.

**`databasecreated` must be absent, and that is correct rather than a miss.** The 1.8.3 container
created this database, and 1.8.3 has no such producer.

**Read the log before every stop**, per the index's *Read the log before the application stops*:
`reenter` replaces the container, so step 4 reads its `[Runtime - Exception]` count before it re-enters.
**The 1.8.3 run's exceptions are not counted**: that release writes no such line, so a count there could not
fail. Step 4 ends by uploading a malformed file, which makes the application throw, and finds that in the log:
the positive control, showing that this build logs what it throws.

**Pages are read through one browser session**, opened in step 3 once step 2's upgrade has been waited
on, and closed in step 4 after its first log read and before its restart. The 1.8.3 run in step 1 and the
run after step 4's restart read no page and have none.

## Steps

### 1. Create a released-shape database on the previous published tag

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-16 --delete C:\repos\Quotinator\.claude\temp\qt-notif-16-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-16 --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json C:\repos\Quotinator\.claude\temp\qt-notif-16-data\imports\quote.json
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-16 --port 18516 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-16-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18516/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-16\quotes.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\quotes.json --equals totalCount=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18516/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-16\released.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\released.json --where items:metadataKind=migrationapplied --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\released.json --where items:metadataKind=databasecreated --length-equals items=0
```

**Expected:** every command exits `0`. The readiness poll inside `create` establishes that 1.8.3 started
healthy; the one quote is there, so this is a database with content to migrate rather than an empty one;
and neither `migrationapplied` nor `databasecreated` appears, because neither producer exists in that
release.

**On failure:** if 1.8.3 cannot be pulled, stop and report it rather than substituting another tag.
The index's *Users skip versions* records that an unpullable tag is the trigger to revisit the approach,
not a reason to quietly change what the test upgrades from.

### 2. Upgrade to this build, and compare the notifications against the log

The expectation is derived from this container's own log rather than written down: `--sum-out` adds up the
counts the log's `applying {Count} pending {Phase} migration(s)` lines report, and saves the total for the
`json` commands after it. No endpoint reports the migrations a startup applied until
[#525](https://github.com/DutchJaFO/Quotinator/issues/525), so this is read from the log.

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-16 --port 18516 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-16-data --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "applying (\d+) pending" --sum-out C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json --greater-than sum=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18516/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=migrationapplied --length-equals-json items=C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json#sum --distinct-length-equals-json items:body=C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json#sum
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=migrationapplied --where items:metadata.description --length-equals-json items=C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json#sum
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=migrationapplied --where items:metadata.description= --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=migrationapplied --where items:metadata.phase=App --present items.0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=migrationapplied --where items:metadata.phase=Data --present items.0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\upgraded.json --where items:metadataKind=databasecreated --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** every command exits `0`. The log's sum is greater than zero; the `migrationapplied` notifications
number exactly that sum, one per migration, and their bodies take that same number of distinct values, so no
two say the same thing; every one carries a description and none is empty, so every one names what its
migration did rather than only its version; both `App` and `Data` appear among the phases, because this upgrade
spans both lists; `databasecreated` does not appear; and nothing was thrown since the upgrade.

**On failure:** a matching count with fewer distinct bodies than it means descriptions are resolving to
the wrong migration or to a shared fallback, which the count alone cannot distinguish from a correct run.
A count of `0` against a non-zero sum means the producer did not run at all. A sum of `0` means the log
line's wording changed, and every comparison after it would be against nothing.

### 3. Confirm the rows render on both surfaces, and carry no detail table

Every row is counted by
[`notification-rows-by-kind.js`](../../../scripts/testing/page-scripts/notification-rows-by-kind.js), which
pairs each rendered row with its kind through the API, on the page or in the startup popup. Those two reads
take no screenshot: a list ordered newest first, with other kinds written by the same startup, does not
put a `migrationapplied` row at any known position.

The layout is captured by
[`notification-row.js`](../../../scripts/testing/page-scripts/notification-row.js), which finds the first
row whose title holds `Migration applied`, scrolls it into view, in the window or in the popup's own
scrolling body, and crops the screenshot to that row. Where the row sits depends on the window size and on
whatever else this run wrote, so the script also reports `visible`: whether the point at the row's centre
belongs to the row, which is what makes the crop's aim checkable. One row per surface shows the layout; the
counts cover the rest.

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --url http://localhost:18516/notifications --width 1280 --height 1400 --script-file scripts/testing/page-scripts/notification-rows-by-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-16\page-by-kind.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\page-by-kind.json --greater-than innerHeight=0 --equals-json byKind.migrationapplied.rows=C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json#sum --equals byKind.migrationapplied.emptyTitle=0 --equals byKind.migrationapplied.opensDetail=0 --equals byKind.migrationapplied.expandsInPlace=0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --url "http://localhost:18516/notifications#Migration applied" --out C:\repos\Quotinator\.claude\temp\qt-notif-16\migrationapplied-page-row.png --width 1280 --height 1400 --script-file scripts/testing/page-scripts/notification-row.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-16\page-row.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\page-row.json --contains "title=Migration applied" --equals visible=true --equals opensDetail=false --equals expandsInPlace=false --equals buttons=Dismiss
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --url http://localhost:18516/ --width 1000 --height 1400 --script-file scripts/testing/page-scripts/notification-rows-by-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-16\popup-by-kind.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\popup-by-kind.json --greater-than innerHeight=0 --greater-than byKind.migrationapplied.rows=0 --equals byKind.migrationapplied.opensDetail=0 --equals byKind.migrationapplied.expandsInPlace=0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --url "http://localhost:18516/#Migration applied" --out C:\repos\Quotinator\.claude\temp\qt-notif-16\migrationapplied-popup-row.png --width 1000 --height 1400 --script-file scripts/testing/page-scripts/notification-row.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-16\popup-row.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\popup-row.json --contains "title=Migration applied" --equals visible=true --equals opensDetail=false --equals expandsInPlace=false --equals buttons=
```

**Expected:** every `json` command exits `0`. On the page, the rows of this kind number step 2's sum, none
with an empty title, and none opens a detail dialog or expands one in place, because this kind declares no
detail table. On the popup, rows of this kind are present, with the same two zeros. Both report a viewport
with a height, or the reading was taken against a pane with none and says nothing (see the index's *Does
the browser actually have a viewport?*). The cropped row is a `migrationapplied` row on each surface, in
view where the crop was taken, with no detail control; on the page it offers `Dismiss` alone, and in the popup no button.

**The two row screenshots are for a person to review the layout #371 promises**: a title, and a body
naming what the migration did. `migrationapplied-page-row.png` and `migrationapplied-popup-row.png` each
show one row; the `json` commands are what pass or fail this step.

**On failure:** fewer rows than step 2's sum means the page is not showing every row the API
returns, which is a paging or rendering defect rather than a producer one. An `opensDetail` above `0`
contradicts `NotificationTableTests.EveryMetadataKind_WithItsOwnPayload_RendersWhatItDeclares`, and one
of the two is wrong. `visible: false` means something else covers the row where the crop was taken,
so the image shows that instead and says nothing about the layout.

### 4. Restart again, and confirm no migration is announced twice

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-16\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-16 --port 18516 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-16-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18516/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-16\again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-16\again.json --where items:metadataKind=migrationapplied --length-equals-json items=C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json#sum
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18516/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`: nothing thrown before the stop, the browser session is closed before
the restart, and the `migrationapplied` count is step 2's sum, unchanged. Nothing was thrown since the
restart until the malformed upload, which was.

**On failure:** a higher count is a dedupe failure. A lower one means notification rows are being
removed by a restart, which nothing in this path should do.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

1.8.3 started healthy with the one quote. Upgrading to this build, the log's two `applying … pending` lines
summed to `31`; the `migrationapplied` notifications numbered `31`, with `31` distinct bodies and `31`
descriptions, none empty, across both the `App` and `Data` phases. Both surfaces rendered all `31` with
no detail dialog and no in-place detail, each against a `1400` viewport. The cropped row was `Migration applied
(Data v4)` on both surfaces, `visible`, offering `Dismiss` alone on the page and no button in the popup. A
second restart left the count at `31`. `databasecreated` never appeared, as 1.8.3 created that database.
Nothing was thrown before the malformed upload, whose `JsonReaderException` was logged once.

The counts are observed output, not assertions: the expectation is the log's own sum, and it moves
whenever a migration is added.

**Against the pre-issue build the same upgrade read `migrations this run says it applied: 28` and
`migrationapplied notifications: 0`.** The derived expectation being non-zero there is what makes this
document's own comparison meaningful: a broken log pattern would have produced `0` against `0` and
passed while measuring nothing. The count has grown since, from 28 to 31, with the migrations added, and the
expectation tracked it without the document being edited.

## Canary

Build the commit before [#371](https://github.com/DutchJaFO/Quotinator/issues/371)'s first code
change, under a distinct tag, and run steps 2 to 4 against it. Before #371 neither the migration
record nor `System_SchemaVersion` could say anything beyond the fact that a numbered migration had
applied, so step 2 finds no notification naming what any migration did.

**Step 2 compares the notifications against the log rather than against a number this document
states.** Migration counts move whenever any milestone adds one and are consolidated before a release,
so the assertion is that every migration the log reports applying has a notification saying what it
did, derived in the same run.

Steps 2 and 4 are the pair: announced once per migration, and not again on a restart with nothing left
to apply. Step 3's absence of a detail table is stated alongside what the row does render.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-16 --bind C:\repos\Quotinator\.claude\temp\qt-notif-16-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-16-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-16
```

**Expected:** the container and both directories are gone. The 1.8.3 image stays: other documents use it.
