# A file left awaiting review raises an alert, and resolving it retires the alert

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #303

## Preconditions

A staged batch already tracked conflicts precisely, but only `/import/actions` and the container log
said so. This proves the alert appears, names the batch it reports, survives to the startup modal, is
retired as `resolved` when the review is settled from either surface, does not accumulate across
reseeds, and that `/import-review` stays reachable while the database is degraded.

**Beyond the profile.** The container runs with `Quotinator__IncludeDefaultSources=false` and starts on an
empty database with this test's own files in `{dataDir}/imports/`, from
[`fixtures/review-alert/`](fixtures/review-alert/), read in the manifest's order under `review`:

| File | Holds |
|---|---|
| `original.json` | two quotes, loaded first, so the next two files have something to disagree with |
| `conflicting-1.json` | the first quote with another text |
| `conflicting-2.json` | the second quote with another text |

**`Environment: Fresh` is load-bearing here, not a default.** Against a database that already holds
quotes, this test's fixture does nothing at all: the files are discovered and a manifest is written for
them, and then seeding returns early on the non-empty Quotes table without reading them; see
[#368](https://github.com/DutchJaFO/Quotinator/issues/368). Do not relax the fresh-container
precondition until that is fixed; a run against a reused container proves nothing and passes its
zero-state checks for the wrong reason. The bind directory is removed first for the same reason: the
container keeps its database there.

## Determinism

**A conflict needs existing data that disagrees with what is arriving**, and a first seed inserts everything
as an Add. The fixture's three files supply both sides: the first loads, the other two disagree with it.

**Two conflicts, not one.** Step 8 settles one from the notification and another from the review page,
so the fixture stages two files, each against a different quote, one batch and one alert each.

**A batch is found by its place in the batch list**, which is newest first: the last file read is `items.0`.
Step 2 confirms that place against each alert's own file name before any later step uses it.

**The log is read before each stop**: before step 3's restart, and in step 9 before the browser is closed.
Stopping logs exceptions of its own; read afterwards, they would be counted as this test's. Step 9 then
uploads a malformed file, which makes the application throw, and finds that in the log: the positive control,
showing that this build logs what it throws.

**Count this alert, never the total number of notifications.** Every count filters on `metadataKind` of
`importreviewpending`.

**A click before the page is connected is swallowed.** These controls need the Blazor circuit, so the page
scripts click until the page reacts and report what it then shows, rather than waiting a fixed time.

**`Obsolete` is not reached here.** Since #372 a reseed no longer truncates a batch, so nothing marks an
alert obsolete; the status survives only for databases that already hold such rows. Its rendering is
checked against a constructed row in
[`../notifications-and-changelog/01-notification-system.md`](../notifications-and-changelog/01-notification-system.md).
What this document asserts is `resolved`, and that the alerts a reseed leaves are exactly the ones still
awaiting a decision.

## Steps

### 1. Seed a database whose content leaves actions awaiting review

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-review-20-data --delete C:\repos\Quotinator\.claude\temp\qt-review-20-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\manifest.json C:\repos\Quotinator\.claude\temp\qt-review-20-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\original.json C:\repos\Quotinator\.claude\temp\qt-review-20-data\imports\original.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\conflicting-1.json C:\repos\Quotinator\.claude\temp\qt-review-20-data\imports\conflicting-1.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\conflicting-2.json C:\repos\Quotinator\.claude\temp\qt-review-20-data\imports\conflicting-2.json
dotnet script scripts/testing/test-env.csx -- create --name qt-review-20 --port 18620 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-review-20-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/import/actions?status=Pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\pending-1.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\pending-1.json --equals totalCount=2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-1.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-1.json --where items:metadataKind=importreviewpending --where items:isDismissed=false --length-equals items=2
```

**Expected:** the app reports healthy, `2` actions are pending, and `2` review alerts are active.

**On failure:** if no action is pending, nothing was staged. Stop: every later step would pass against an
empty set and prove nothing.

### 2. Confirm each alert names its batch, file and workload

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/import/batches?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\batches.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-1.json --where items:metadataKind=importreviewpending --where items:metadata.fileName=conflicting-1.json --length-equals items=1 --equals items.0.type=actionrequired --not-empty items.0.appVersionId --equals items.0.metadata.origin=User --length-equals items.0.metadata.counts=1 --equals items.0.metadata.counts.0.status=Pending --equals items.0.metadata.counts.0.count=1 --equals-json items.0.metadata.batchId=C:\repos\Quotinator\.claude\temp\qt-review-20-out\batches.json#items.1.id
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-1.json --where items:metadataKind=importreviewpending --where items:metadata.fileName=conflicting-2.json --length-equals items=1 --equals items.0.type=actionrequired --not-empty items.0.appVersionId --equals items.0.metadata.origin=User --length-equals items.0.metadata.counts=1 --equals items.0.metadata.counts.0.status=Pending --equals items.0.metadata.counts.0.count=1 --equals-json items.0.metadata.batchId=C:\repos\Quotinator\.claude\temp\qt-review-20-out\batches.json#items.0.id
```

**Expected:** one alert per file, each of type `actionrequired` with an `appVersionId`, origin `User`, the
id of that file's own batch, and a single count, `Pending: 1`: a state with nothing in it is omitted rather
than stored as a zero.

`batchId` is not decoration: it is what the alert's own dismissal matches on, so an alert that does not
carry one can never be retired by resolving its review.

**On failure:** stop. Step 5 resolves a batch by the id read here.

### 3. Confirm it reaches the startup modal after a restart

The restart logs exceptions of its own, so the log is read first (the index's *Read the log before the
application stops*), and marked once the application is up again.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-review-20 --pattern "\[Runtime - Exception\]" --exactly 0
docker restart qt-review-20
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/ --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\home.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\home.html "need your decision"
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-review-20 --mark C:\repos\Quotinator\.claude\temp\qt-review-20-out\after-restart.mark
```

**Expected:** nothing in steps 1 and 2 threw, and the first page served after the restart carries the alert's
text. The modal is shown once per process run, so this needs the restart, the same sequencing
[`../notifications-and-changelog/11-clean-reseed-confirmation.md`](../notifications-and-changelog/11-clean-reseed-confirmation.md)
records for the confirmation half.

**On failure:** a non-zero count means something threw while the files were seeded or read: read the line it
names. A page without the text means the alert did not reach the modal. Stop.

### 4. Confirm the review page is reachable and lists the work

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/import-review --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review.html "<h1>Import review</h1>" --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review.html "conflicting-1\.json" --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review.html "conflicting-2\.json" --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review.html "Keep existing"
```

**Expected:** the page's own heading, both files, and the choice to keep the existing value. The page is
server-rendered, so its content is in the HTML and needs no browser.

**On failure:** a `404` means the page does not exist. The heading without the files means the page lists
nothing although step 1 read two pending actions. Stop.

### 5. Resolve one review, and confirm its alert records that it was done

The batch id is a query parameter, not a route segment: `/actions/discard?batchId=`, not
`/actions/{id}/discard`.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18620/api/v1/import/actions/discard?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-review-20-out\batches.json#items.1.id --out C:\repos\Quotinator\.claude\temp\qt-review-20-out\discard-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-review-20-out\discard-url.txt --expect 204 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-5.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-5.json --where items:metadataKind=importreviewpending --where items:metadata.fileName=conflicting-1.json --length-equals items=1 --equals items.0.isDismissed=true --equals items.0.dismissReason=resolved
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-5.json --where items:metadataKind=importreviewpending --where items:metadata.fileName=conflicting-2.json --length-equals items=1 --equals items.0.isDismissed=false
```

**Expected:** the discard answers `204`; `conflicting-1.json`'s alert is dismissed with reason `resolved`;
`conflicting-2.json`'s is untouched.

Discarding is a decision: the operator dealt with the batch by keeping none of it. `resolved` is what
separates that from a notification the user merely set aside.

**On failure:** an alert still active after a `204` means the discard did not retire it. Both alerts
dismissed means it retired more than its own batch. Stop.

### 6. Reseed twice, and confirm the alerts are exactly the ones awaiting a decision

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18620/api/v1/admin/database/reseed --expect 200 --status --timeout 300
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6-first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6-first.json --where items:metadataKind=importreviewpending --length-equals items=3
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18620/api/v1/admin/database/reseed --expect 200 --status --timeout 300
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6.json --where items:metadataKind=importreviewpending --length-equals items=3
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6.json --where items:metadataKind=importreviewpending --where items:isDismissed=true --length-equals items=1 --equals items.0.metadata.fileName=conflicting-1.json --equals items.0.dismissReason=resolved
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6.json --where items:metadataKind=importreviewpending --where items:isDismissed=false --where items:metadata.fileName=conflicting-1.json --length-equals items=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-6.json --where items:metadataKind=importreviewpending --where items:isDismissed=false --where items:metadata.fileName=conflicting-2.json --length-equals items=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/import/actions?status=Pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\pending-6.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\pending-6.json --equals totalCount=2
```

**Expected:** three alerts after the first reseed and still three after the second, two of them active, and `2`
pending actions:

- the file discarded in step 5 has one alert dismissed as `resolved` and one active, since the first reseed
  read the file again and staged its conflict afresh;
- the other file has one active alert, its conflict never decided.

The second reseed adds nothing: a conflict already awaiting a decision is recognised rather than staged
again (#376).

**On failure:** a fourth alert, or a third active one, is the accumulation this step guards against. Stop.

### 7. Confirm a resolved alert reads as done, not as dismissed

The status is rendered by an interactive circuit and the question is what a person reads, so a page script
switches the filter to **All** and reads the rows carrying the review alert's own sentence for the file. The
file name alone is not enough: the second reseed also leaves a confirmation naming the same file, which is
not the alert.

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-review-20-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-review-20-out\browser-session.json --url "http://localhost:18620/notifications#conflicting-1.json%20was%20reseeded,%20but" --script-file scripts/testing/page-scripts/notification-statuses-under-all.js --result-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\statuses.json --wait-ms 4000
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\statuses.json --equals allSelected=true --equals rows=2 --equals "statuses=Active, Done"
```

**Expected:** `conflicting-1.json` has two review alerts, one **Active** and one **Done**. A notification whose changes
were dealt with must not read as one the operator set aside.

**On failure:** `Dismissed` in place of `Done` is that defect. `allSelected=false` means the page never
connected, and says nothing about the status. Stop.

### 8. Confirm a decision reaches the data from both surfaces

Two controls can settle a review, and both must carry the decision all the way through. The stored text of
both quotes is read first, so the change is proven rather than assumed. Then one row's
**Decide → Take incoming** is used on `/notifications`, and the other's **Take incoming** on `/import-review`.

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a200001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-1-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-1-before.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\original.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a200002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-2-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-2-before.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\original.json#quotes.1.quote
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-review-20-out\browser-session.json --url "http://localhost:18620/notifications#conflicting-1.json%20was%20reseeded,%20but" --script-file scripts/testing/page-scripts/review-take-incoming.js --result-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\taken-from-notification.json --wait-ms 4000
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\taken-from-notification.json --equals found=true --equals behindDecide=true --equals offered=true --equals rowGone=true
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-review-20-out\browser-session.json --url http://localhost:18620/import-review#conflicting-2.json --script-file scripts/testing/page-scripts/review-take-incoming.js --result-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\taken-from-review-page.json --wait-ms 4000
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\taken-from-review-page.json --equals found=true --equals behindDecide=false --equals offered=true --equals rowGone=true
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/import/actions?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\actions-8.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\actions-8.json --where items:entityType=Quote --where items:actionType=Modify --where items:status=Applied --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\actions-8.json --where items:status=Decided --length-equals items=0
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a200001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-1-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-1-after.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\conflicting-1.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url http://localhost:18620/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a200002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-2-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\quote-2-after.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\review-alert\conflicting-2.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url "http://localhost:18620/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-8.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-8.json --where items:metadataKind=importreviewpending --where items:isDismissed=false --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-review-20-out\notifications-8.json --where items:metadataKind=importreviewpending --where items:dismissReason=resolved --length-equals items=3
```

**Expected:** both quotes read their original text before, and their file's incoming text after; each row
leaves its page; both decisions read `Applied`, **not `Decided`**; and all three alerts are dismissed as
`resolved`.

**On failure:** an action left at `Decided` with its alert still active is the defect this step was
written for (found 2026-09-01). Both controls decided without applying, so the operator's choice never
reached the data and the alert kept asking for a decision they had already made. Dismissal is wired to
`ApplyBatchAsync`/`DiscardBatchAsync`, never to deciding, so the stale alert is the visible symptom of
the unapplied batch: check the status before concluding the notification is at fault. Stop.

### 9. Confirm the pages still answer while the database is degraded

The first container's log is read here, with the browser still open; the browser closes in the cleanup. The
degraded application is a second container, on a data directory it cannot write.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-review-20 --since-mark C:\repos\Quotinator\.claude\temp\qt-review-20-out\after-restart.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18620/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-review-20 --pattern "thrown: JsonReaderException" --at-least 1
dotnet script scripts/testing/test-env.csx -- create --name qt-review-20d --port 19620 --image quotinator:local --read-only-data --wait-listening
dotnet script scripts/testing/http.csx -- --url http://localhost:19620/api/v1/health --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19620/notifications --accept text/html --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19620/import-review --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review-degraded.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-review-20-out\import-review-degraded.html "<h1>Import review</h1>"
dotnet script scripts/testing/http.csx -- --url http://localhost:19620/about --accept text/html --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19620/stats --accept text/html --expect 200 --status
```

**Expected:** nothing has thrown since the restart, both decisions included, until the malformed upload, which
did; the second application reports
`503` on its health endpoint, and all four pages answer `200`. `/import-review` is exempt from the health
gate for the same reason `/notifications` is: it is where an operator sees what is unresolved, which is
exactly what they need when the database is degraded.

**On failure:** a `CryptographicException` / `AntiforgeryValidationException` pair in the first container's
log means the browser held a cookie from a container outside the suite's shared key ring; see [*A cookie
from another key ring is replaced on the first
page*](../api-surface/06-a-cookie-from-another-key-ring-is-replaced.md). A `200` from the health endpoint
means nothing was degraded, so the page readings prove nothing. A `500` on `/notifications` or
`/import-review` while `/about` answers `200` is an interactive page without a key ring it can use: the
in-memory one that [#454](https://github.com/DutchJaFO/Quotinator/issues/454) added is not in use. Stop.

**The second container's exceptions are not counted.** Its log carries the read-only data directory's own.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: `2` pending actions and `2` active
alerts after the first seed; one alert `resolved` by the discard; after each of the two reseeds `3` alerts, one
`resolved` and `2` active, and still `2` pending actions; both choices `Applied`, both quotes carrying the
incoming text, and all `3` alerts `resolved`. The degraded application's `/api/v1/health` answered `503`, and
its `/notifications`, `/import-review`, `/about` and `/stats` each answered `200`. On a `4d2f0471` build,
2026-12-23, before #454, `/notifications` and `/import-review` answered `500`.

A file left awaiting review raises one alert per file, of type `actionrequired`, naming its batch, the
file it came from, and how much work is waiting. The operator does not have to go looking: the alert
reaches the startup modal on the next process run, and the review page lists the same work in
server-rendered HTML, so it is visible without a Blazor circuit.

Resolving the review records that it was carried out rather than waved away: the alert reads **Done**,
with a dismiss reason of `resolved`, and a notification that was merely dismissed reads differently. A
decision taken from either surface reaches the data as `Applied`, not `Decided`, so the stored text
matches what was chosen.

## Canary

Per `docs/testing-policy.md`'s *Red first applies to automated tests, not only unit tests*. Run against
`2f30f15d` (#303's last commit before its first `feat`) via `git worktree add` and
`docker build -t quotinator:canary303`, 2026-09-01, when the fixture staged one conflict rather than two:

| Step | Assertion | Pre-work result |
|---|---|---|
| 1 | `pending actions = 1` | passes: staging predates #303, correctly insensitive |
| 1 | `active alerts = 1` | **fails**: `0`, the alert is this issue's contribution |
| 4 | `/import-review` answers `200` | **fails**: `404`, the page does not exist |

The split within step 1 is the useful part: the fixture half proves the conflict was staged, which was
already true before this issue, while the alert half is what #303 added. A document that only checked
the pending actions would pass unchanged on a build with no notification at all.

Container, image, bind mount and worktree removed afterwards.

## Cleanup

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-review-20-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- destroy --name qt-review-20 --bind C:\repos\Quotinator\.claude\temp\qt-review-20-data
dotnet script scripts/testing/test-env.csx -- destroy --name qt-review-20d
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-review-20-data --delete C:\repos\Quotinator\.claude\temp\qt-review-20-out
```

**Expected:** the browser is closed, and both containers and both directories are gone. After a run that
stopped before step 7 the first command finds no browser and says so; after one that stopped before step 9
the third finds no container.
