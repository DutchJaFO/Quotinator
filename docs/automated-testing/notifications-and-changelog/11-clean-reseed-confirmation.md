# A reseed confirms each file that applied cleanly, once per result

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #302, #372, #373, #377

## Preconditions

Beyond the profile: one container, `qt-notif-11`, publishing `18511`, on a bind directory, started with
`Quotinator__IncludeDefaultSources=false`. Its content is this document's own
[two files, manifest and rule file](fixtures/reseed-confirmation/manifest.json) in `{dataDir}/imports/`:

| File | What it holds | What it must be reported as |
|---|---|---|
| `first-content.json` | Two quotes of one character in one film, and a person of its own: 5 items of 4 types | Added on a cold start, already stored on a reseed |
| `second-content.json` | The first of those quotes again, worded differently and without its character. Its rule keeps the stored wording | The quote as resolved to what is stored, on a cold start and on a reseed alike; its film as already stored |

A reseed already reported a breakdown per file, but only in the API response and the container log. This proves the
confirmation reaches the notification history, says what the file did per entity type, is not duplicated by the next reseed,
and is written afresh once dismissed.

Which files a reseed finds, bundled or the user's own, is
[`17`](17-each-seeding-variant-confirms-the-files-it-found.md)'s subject.

## Determinism

- **The seed has finished before anything is read.** `create` returns once the container is healthy, which it is only after
  seeding.
- **Only these confirmations are counted, never the total number of notifications.** Every count filters on
  `metadataKind = reseedfileapplied`. Step 3 compares the total with the previous reading of the same container, which says
  that nothing was added without saying how many there are.
- **Active confirmations are counted apart from dismissed ones.** `GET /notifications` returns the full history.
- **Every number asserted is a property of this document's own files.**
- **The log is read before each stop, and from the mark set after it.** Stopping the application logs exceptions of its own.

## Steps

### 1. Seed a fresh database, and confirm the cold start confirms each file

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-11-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-11-out --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\reseed-confirmation\manifest.json C:\repos\Quotinator\.claude\temp\qt-notif-11-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\reseed-confirmation\first-content.json C:\repos\Quotinator\.claude\temp\qt-notif-11-data\imports\first-content.json --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\reseed-confirmation\second-content.json C:\repos\Quotinator\.claude\temp\qt-notif-11-data\imports\second-content.json --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\reseed-confirmation\second-content-rules.json C:\repos\Quotinator\.claude\temp\qt-notif-11-data\imports\second-content-rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-11 --port 18511 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-11-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18511/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\cold.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\cold.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\cold.json --where items:metadataKind=reseedfileapplied --where items:metadata.fileName=first-content.json --length-equals items=1 --equals items.0.metadata.origin=User --contains items.0.body=first-content.json --sum-equals items.0.metadata.counts.*.incoming=5 --sum-equals items.0.metadata.counts.*.added=5
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\cold.json --where items:metadataKind=reseedfileapplied --where items:metadata.fileName=second-content.json --length-equals items=1 --equals items.0.metadata.origin=User --contains items.0.body=second-content.json --sum-equals items.0.metadata.counts.*.incoming=2 --sum-equals items.0.metadata.counts.*.unchanged=1 --sum-equals items.0.metadata.counts.*.resolvedToExisting=1
```

**Expected:** every command exits `0`: one active confirmation per file. The first file's reports its 5 items as added, the
second's 1 item as already stored and 1 as resolved to what is stored.

**On failure:** no confirmation here, while step 2 finds them, means a cold start seeds in silence: the state found on
2026-09-02, when the startup popup's own summary was thought to cover it. That summary names no file and no origin.

### 2. Reseed, and confirm what each file did

```
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18511/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18511/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18511/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --where items:metadata.fileName=first-content.json --length-equals items=1 --equals items.0.type=success --not-empty items.0.appVersionId --not-empty items.0.title --sum-equals items.0.metadata.counts.*.incoming=5 --sum-equals items.0.metadata.counts.*.unchanged=5 --sum-equals items.0.metadata.counts.*.added=0 --sum-equals items.0.metadata.counts.*.modified=0 --sum-equals items.0.metadata.counts.*.resolvedToExisting=0 --sum-equals items.0.metadata.counts.*.skipped=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --where items:metadata.fileName=second-content.json --length-equals items=1 --equals items.0.type=success --not-empty items.0.appVersionId --not-empty items.0.title --sum-equals items.0.metadata.counts.*.incoming=2 --sum-equals items.0.metadata.counts.*.unchanged=1 --sum-equals items.0.metadata.counts.*.resolvedToExisting=1 --sum-equals items.0.metadata.counts.*.added=0 --sum-equals items.0.metadata.counts.*.modified=0 --sum-equals items.0.metadata.counts.*.skipped=0
dotnet script scripts/testing/http.csx -- --url http://localhost:18511/api/v1/quotes/5d2b8f10-4c7e-4a91-8e36-1f0a11300201 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\quote.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\quote.json --equals "quote=First test line owned by the confirmation document." --equals "character=Xyzzyconfirm Captain"
```

**Expected:** every command exits `0`. Each file has one new confirmation, of type `success`, attributed to the version that
wrote it. In each, the parts add up to what came in: 5 = 5 already stored, and 2 = 1 already stored + 1 resolved to what is
stored. The quote reads as the first file worded it.

**The cold start's confirmations are dismissed first**, so what is counted can only come from the reseed.

**A confirmation must not claim a write that did not happen** (#377). The second file differs from what is stored and changes
nothing, which the quote itself shows, so `modified` must be `0` and `resolvedToExisting` must not. Before #377 such a row was
counted as modified.

**On failure:** an empty `appVersionId` means the initializer wrote the row without establishing the version first.

### 3. The breakdown covers more than quotes

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --where items:metadata.fileName=first-content.json --length-equals items.0.metadata.counts=4 --equals items.0.metadata.counts.0.entityType=Character --equals items.0.metadata.counts.0.incoming=1 --equals items.0.metadata.counts.1.entityType=Person --equals items.0.metadata.counts.1.incoming=1 --equals items.0.metadata.counts.2.entityType=Quote --equals items.0.metadata.counts.2.incoming=2 --equals items.0.metadata.counts.3.entityType=Source --equals items.0.metadata.counts.3.incoming=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --where items:metadata.fileName=second-content.json --length-equals items.0.metadata.counts=2 --equals items.0.metadata.counts.0.entityType=Quote --equals items.0.metadata.counts.0.resolvedToExisting=1 --equals items.0.metadata.counts.1.entityType=Source --equals items.0.metadata.counts.1.unchanged=1
```

**Expected:** both commands exit `0`: every type a file carried is listed with how many came in, although none of them was
added or modified, and a type the file did not carry is left out rather than listed as zeros.

### 4. Reseed again, and confirm it does not duplicate

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18511/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18511/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-reseed.json --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-notif-11-out\reseed.json#totalCount --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=2
```

**Expected:** every command exits `0`: the same two active confirmations, and no row more than before. They never expire, so a
count that grew on every reseed would be a list nothing clears.

### 5. Dismiss, reseed, and confirm it confirms afresh

```
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18511/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18511/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18511/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json --greater-than-json totalCount=C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-reseed.json#totalCount --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --where items:metadata.fileName=first-content.json --length-equals items=1
```

**Expected:** every command exits `0`: the script leaves none active, and the reseed writes one per file again.

This is the positive control step 4 needs. Without it, "does not duplicate" cannot be told from "only ever writes once", and a
confirmation the operator had dealt with would suppress every later one.

### 6. The reseed's own dismissal left them alone

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=2 --absent items.0.dismissTriggerKey --absent items.0.expiresAt --absent items.1.dismissTriggerKey --absent items.1.expiresAt
```

**Expected:** it exits `0`. `POST /admin/database/reseed` dismisses every notification a reseed settles once it returns. A
confirmation carrying that trigger would be wiped out by the very reseed that wrote it, which only a live call shows. That the
response names the trigger where there is one is asserted in [`12`](12-running-action-state.md), step 1.

### 7. They reach the startup popup after a restart

The popup on the home page is the other surface an active notification appears on. It is shown once per process run, so this
needs a restart, and it is part of the page as served, so this needs no browser.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-notif-11
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --mark C:\repos\Quotinator\.claude\temp\qt-notif-11-out\first-stop.mark
docker start qt-notif-11
dotnet script scripts/testing/http.csx -- --url http://localhost:18511/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18511/ --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-both.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-both.html "first-content\.json was reseeded with nothing left to review" --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-both.html "second-content\.json was reseeded with nothing left to review" --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-both.html "(?s)reseeded with nothing left to review.*reseeded with nothing left to review"
```

**Expected:** every command exits `0`: nothing was thrown before the stop, and the first page served after it confirms both
files.

**On failure:** read `/notifications` first. If the confirmations are there but not in the popup, the fault is in the popup's
own query, not in what wrote them.

### 8. A dismissed one no longer does

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json --equals items.0.metadataKind=reseedfileapplied --equals items.0.isDismissed=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18511/api/v1/notifications/{id}/dismiss" --value id=C:\repos\Quotinator\.claude\temp\qt-notif-11-out\third-reseed.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\dismiss-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-notif-11-out\dismiss-url.txt --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-11-out\first-stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-notif-11
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --mark C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-stop.mark
docker start qt-notif-11
dotnet script scripts/testing/http.csx -- --url http://localhost:18511/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18511/ --accept text/html --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-one.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-one.html "reseeded with nothing left to review" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-notif-11-out\home-one.html "(?s)reseeded with nothing left to review.*reseeded with nothing left to review"
```

**Expected:** every command exits `0`: the sentence is in the page, and the pattern for having it twice, which matched in step 7,
no longer matches.

**The one left active is the control.** With both dismissed there would be no popup, and a page that shows nothing cannot be
told from a page that failed to show it. Which of the two is dismissed does not matter, so the document does not say: the first
command only establishes that it is an active confirmation.

### 9. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18511/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-11 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-11-out\second-stop.mark --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the three zero counts.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`, all titled *Source file reseeded cleanly*:

| Confirmation | Incoming | Added | Already stored | Resolved to existing |
|---|---|---|---|---|
| First file, cold start | 5 | 5 | 0 | 0 |
| First file, reseed | 5 | 0 | 5 | 0 |
| Second file, cold start and reseed alike | 2 | 0 | 1 | 1 |

The first file's 5 are 1 character, 1 person, 2 quotes and 1 source. The number of notifications was the same after the first
reseed and the second, and higher by the two confirmations after the dismissal and the third. After a restart the popup named both files, and
after one was dismissed, only the other. No exception was logged before either stop or after it, until the malformed upload
logged its `JsonReaderException`.

## Canary

Build `aed54b2d`, the last commit before [#302](https://github.com/DutchJaFO/Quotinator/issues/302)'s first code change, under
a distinct tag, and run steps 1 and 2 with that image in place of `quotinator:local`, going on after a failure.

Both must fail: nothing on that build writes a confirmation, so neither the cold start nor the reseed leaves one. Step 2's last
command fails as well, for a reason of its own: on that build the stored quote has lost the character the second file leaves
out.

**Where the canary has been run, 2026-12-25.** Both steps failed on `aed54b2d` with no confirmation at all, after the cold start
and after the reseed, which answered `200`. The quote kept its wording and had no character.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-11 --bind C:\repos\Quotinator\.claude\temp\qt-notif-11-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-11-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-11-out
```

**Expected:** the container and both directories are gone.
