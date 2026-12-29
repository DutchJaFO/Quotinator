# A notification renders its title and body as separate things, and keeps its line breaks

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #308, #422, #454

## Preconditions

**Beyond the profile.** Two containers of this test's own:

- `qt-layout-13`, publishing `18513`, with `Quotinator__IncludeDefaultSources=false`, starting on an empty
  database with two source files in `{dataDir}/imports/`, read in the order of this test's own
  [manifest](fixtures/notification-layout/manifest.json) under `review`;
- `qt-layout-13d`, publishing `19513`, with `--read-only-data`, for the degraded case only.

| File | Holds |
|---|---|
| [`reset-content.json`](../database-lifecycle/fixtures/reset-content.json) | rows of all ten entity types, so its confirmation has a breakdown long enough to overflow a short viewport |
| [`conflicting-layout.json`](fixtures/notification-layout/conflicting-layout.json) | one of those quotes with another text, so one review alert is raised |

#312 gave notifications a real `Title` and `Body`; until #308 both were rendered as one undifferentiated
cell, and Razor HTML-encodes the body so an embedded `\n` collapses to whitespace. This proves the title
is its own element, the body keeps its line breaks, and both hold on the `/notifications` page and in
the startup modal.

## Determinism

**Assert the computed style, never the class name.** A class can be present on an element the stylesheet
never reaches: that is exactly how #303's nav entry shipped with the class applied and no icon
rendered, caught only by a screenshot. `getComputedStyle(cell).whiteSpace` answers whether the rule
arrived; a line-box count answers whether it did anything.

**Every row this document reads is made here, not hoped for.**

- *An untitled row with a two-line body*: no producer emits an untitled row any more (#319 backfilled titles
  onto the shipped announcement), but the column is nullable and a database written before #312 holds such
  rows. Step 1 clears the announcement's title and gives it a body of two lines, so there is a body with a
  line break whatever the changelog holds. The line-break script measures the first such body, which can also
  be the what's-new row's. That a producer writes line breaks of its own is [`14`](14-every-kind-renders-what-its-layout-promises.md)'s step 6.
- *A breakdown and a review to resolve* come from the two files above.

**Every reading is a committed page script run by `capture-page.csx`**, which loads the page in a new tab,
runs the script and saves what it returns. A row is found by the text in the URL fragment, never by its
position: rows written in the same second are listed in no fixed order.

**A click before the page is connected is swallowed.** The scripts click until the page reacts and report
what it then shows, rather than waiting a fixed time.

**The page is read before the restart, the modal after it.** The modal renders until it is dismissed, once
per process run, and nothing here dismisses it.

**The log is read before each stop**, and the browser session closed after that read; see the index's *Read
the log before the application stops*. Every zero count is given its positive control in step 9: the
malformed upload's `JsonReaderException`, logged by the same channel.

## Steps

### 1. Produce the notifications this document reads

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-layout-13-data --delete C:\repos\Quotinator\.claude\temp\qt-layout-13-out --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\notification-layout\manifest.json C:\repos\Quotinator\.claude\temp\qt-layout-13-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\database-lifecycle\fixtures\reset-content.json C:\repos\Quotinator\.claude\temp\qt-layout-13-data\imports\reset-content.json --copy C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\notification-layout\conflicting-layout.json C:\repos\Quotinator\.claude\temp\qt-layout-13-data\imports\conflicting-layout.json
dotnet script scripts/testing/test-env.csx -- create --name qt-layout-13 --port 18513 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-layout-13-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18513/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\notifications-1.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\notifications-1.json --where items:metadataKind=reseedfileapplied --length-equals items=1 --equals items.0.metadata.fileName=reset-content.json --length-equals items.0.metadata.counts=10
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\notifications-1.json --where items:metadataKind=importreviewpending --length-equals items=1 --equals items.0.metadata.fileName=conflicting-layout.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-layout-13
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-layout-13-data\quotinatordata.db --sql "UPDATE System_Notification SET Title = NULL, Body = 'First line of this test.' || char(10) || 'Second line of this test.' WHERE MetadataKind = 'Announcement';"
docker start qt-layout-13
dotnet script scripts/testing/http.csx -- --url http://localhost:18513/api/v1/health --wait-for 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --mark C:\repos\Quotinator\.claude\temp\qt-layout-13-out\after-start.mark
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --open
```

**Expected:** the app reports healthy; one confirmation, for `reset-content.json`, counting ten entity types;
one review alert, for `conflicting-layout.json`; no exception logged; `OK — 1 row(s) affected.`; and `200`
after the start.

**On failure:** without the confirmation step 5 has no breakdown to open, and without the alert steps 6 and 7
have nothing to act on. Stop either way.

### 2. Confirm the title is its own element, not a prefix inside the body

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url http://localhost:18513/notifications --script-file scripts/testing/page-scripts/notification-titles-and-bodies.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\page-titles.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\page-titles.json --equals inPopup=false --greater-than rows=1 --equals severalTitles=0 --equals titlesInsideBody=0
```

**Expected:** more than one row, none with more than one title element, and none whose body contains its own
title. A title concatenated into the body string would satisfy a screenshot and fail here, which is the point.

### 3. Confirm an untitled row renders its body and no empty title element

The same reading answers this.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\page-titles.json --equals untitled=1 --equals emptyTitles=0 --equals emptyBodies=0
```

**Expected:** exactly one row has no title element (step 1's), no title element is empty, and no body is. The
last is the positive control: without it, a cell rendering nothing at all would satisfy "no title element"
perfectly.

### 4. Confirm a two-line body renders as two lines

**Counting line boxes needs a `Range`, and the count alone proves nothing.** `getClientRects()` on the
cell returns one border-box rect however many lines it holds (measured), and a raw line count conflates
wrapping with explicit breaks. The assertion is the A/B: the same cell measured under its own rule and under
`normal`.

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url http://localhost:18513/notifications --script-file scripts/testing/page-scripts/notification-line-breaks.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\page-line-breaks.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\page-line-breaks.json --equals whiteSpace=pre-line --equals breaksHonoured=true
```

**Expected:** the rule is `pre-line`, and the body renders more line boxes under it than under `normal`. The
figures move with window width; the inequality does not.

**On failure:** `normal` means the stylesheet never reached the element; check that the component's
`.razor.css` is being emitted into the published static web assets, not just that the class is in the markup.

### 5. Confirm payload detail opens as a dialog on the page, as a table, and fits

Read twice: in a viewport `420` high, where the breakdown overflows, and in one `1274` high. At a normal
height nothing overflows and the fit assertions pass without testing anything; a short one cannot show a
dialog taller than a maximum it declares, because any declared cap is larger than the dialog.

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/notifications#reset-content.json%20was%20reseeded" --out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-short.png --height 420 --script-file scripts/testing/page-scripts/notification-detail-fit.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-short.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-short.json --equals inPopup=false --equals expanders=0 --equals openButtons=2 --equals listsAnywhere=0 --equals detailRows=10 --equals "headings=Entity / Incoming / Added / Updated / Skipped / Unchanged / Resolved / Reported" --equals viewportHeight=420 --equals withinViewport=true --equals bodyScrolls=true --equals headerVisible=true --equals footerVisible=true --equals usesOldBespokeMarkup=false
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/notifications#reset-content.json%20was%20reseeded" --out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-tall.png --height 1274 --script-file scripts/testing/page-scripts/notification-detail-fit.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-tall.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\dialog-tall.json --equals viewportHeight=1274 --equals withinViewport=true --equals contradicts=false
```

**Expected:** no expander on the page, a detail button on the confirmation and on the alert, no list anywhere;
the ten-row breakdown under its eight headings; at `420` the dialog within the viewport, its body scrolling and
its header and footer reachable; and at `1274` a dialog no taller than any maximum it declares.

**Assert fit to the viewport, not a fixed figure.** The dialog's height is Bootstrap's:
`.modal-dialog-centered` sets `min-height: calc(100% - 3.5rem)` and `.modal-dialog-scrollable` fixes
the height to match, so the dialog is `viewport − 56px`, and its body scrolls within it when the breakdown
is longer than that.

**A component may not state a limit it does not keep**, which is what #422 removed: before it, `ModalDialog`
declared `max-height: 95vh` that a larger `min-height` always overrode, and `1274` high read a dialog of
`1218` against a declared `1210.3px`. It declares no maximum now, so `contradicts=false` holds unless one comes
back.

**A table, not a list** (developer, 2026-09-02): every entry has the same shape, so columns line the
numbers up where a bulleted sentence per row does not. `listsAnywhere` guards the regression.

**`usesOldBespokeMarkup` is what stops the duplication coming back.** A modal built by copying the
markup instead of using `ModalDialog` would satisfy every other assertion here while being exactly the
defect this step exists for.

**On failure:** a script that throws means no detail button on the row, or no dialog behind it: the payload is
stored but not rendered. A non-zero `expanders` means the surfaces are the wrong way round: the page opens a
dialog and the popup expands in place (developer, 2026-09-02).

### 6. Confirm the action buttons say what they do, and ask before acting

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/notifications#conflicting-layout.json%20was%20reseeded,%20but" --script-file scripts/testing/page-scripts/notification-decide-choices.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\choices.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\choices.json --equals anyReadsRun=false --equals "before=Details, Decide, Dismiss" --equals "after=Details, Keep existing, Take incoming, Cancel, Dismiss"
dotnet script scripts/testing/http.csx -- --url "http://localhost:18513/api/v1/import/actions?status=Pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\pending-6.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\pending-6.json --equals totalCount=1
```

**Expected:** no button reads `Run`; the review alert's reads `Decide`, and clicking it offers `Keep existing`,
`Take incoming` and `Cancel`; and one action is still pending: the click asked, and ran nothing.

**Those labels are not new strings.** A reseed recommendation offers each option by its own name (*Back up,
then reseed* where a backup can be taken, since #348), a reset recommendation *Reset the database*
(`AdminEndpoints`' own `.WithSummary(...)` text), and a review alert *Decide*, the review page's
`ImportReviewDecideColumn` heading. If a label diverges from the operation's existing name, the reader has to
work out whether it is the same operation.

**`before` is what keeps this from holding vacuously.** On a container whose notifications have no action, no
button reads `Run` either, which is how this step once passed on the pre-work build.

### 7. Confirm a resolved notification says how it was resolved

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/notifications#conflicting-layout.json%20was%20reseeded,%20but" --script-file scripts/testing/page-scripts/review-take-incoming.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\taken.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\taken.json --equals found=true --equals offered=true --equals rowGone=true
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/notifications#conflicting-layout.json%20was%20reseeded,%20but" --out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\resolved.png --script-file scripts/testing/page-scripts/notification-statuses-under-all.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\resolved.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\resolved.json --equals allSelected=true --equals rows=1 --equals statuses=Done --equals "resolutions=Took the values from the file"
dotnet script scripts/testing/http.csx -- --url "http://localhost:18513/api/v1/import/actions?status=Pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\pending-7.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\pending-7.json --equals totalCount=0
```

**Expected:** the choice settles the alert, which then reads `Done` with `Took the values from the file`, and
nothing is pending. The row's body still asks for the decision, since it is frozen at write time, and the
resolution line is what corrects it.

### 8. Confirm the same holds in the startup modal, where detail expands in place

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --since-mark C:\repos\Quotinator\.claude\temp\qt-layout-13-out\after-start.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --close
docker restart qt-layout-13
dotnet script scripts/testing/http.csx -- --url http://localhost:18513/api/v1/health --wait-for 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --mark C:\repos\Quotinator\.claude\temp\qt-layout-13-out\after-restart.mark
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url http://localhost:18513/ --script-file scripts/testing/page-scripts/notification-titles-and-bodies.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-titles.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-titles.json --equals inPopup=true --greater-than rows=1 --equals untitled=1 --equals severalTitles=0 --equals emptyTitles=0 --equals titlesInsideBody=0 --equals emptyBodies=0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url http://localhost:18513/ --script-file scripts/testing/page-scripts/notification-line-breaks.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-line-breaks.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-line-breaks.json --equals whiteSpace=pre-line --equals breaksHonoured=true
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --url "http://localhost:18513/#reset-content.json%20was%20reseeded" --out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-detail.png --height 420 --script-file scripts/testing/page-scripts/notification-detail-fit.js --result-out C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-detail.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-layout-13-out\popup-detail.json --equals inPopup=true --greater-than expanders=0 --equals openButtons=0 --equals allCollapsedAtFirst=true --equals detailRows=10 --equals "headings=Entity / Incoming / Added / Updated / Skipped / Unchanged / Resolved / Reported" --equals viewportHeight=420 --equals withinViewport=true --equals bodyScrolls=true --equals footerVisible=true --equals contradicts=false
```

**Expected:** nothing thrown since the first start; in the popup the same title, body and line-break readings
as steps 2 to 4; and its detail behind expanders, collapsed at first, with no dialog button, under the same
eight headings. With every row expanded at `420` high the popup stays within the viewport, its body scrolls and
its footer is reachable.

**The two surfaces must genuinely differ.** If both report the same control, the `DetailAsDialog`
parameter is not reaching one of them. The modal is size-constrained in a way the page is not, so a
layout that reads correctly on one can wrap or clip on the other, which is why steps 2 to 4 are
repeated here rather than assumed.

### 9. Confirm rendering survives a degraded startup

The first container's log is read first, with its positive control, and its browser closed. The degraded
application is a second container, on a data directory it cannot write.

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --since-mark C:\repos\Quotinator\.claude\temp\qt-layout-13-out\after-restart.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18513/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-layout-13 --since-mark C:\repos\Quotinator\.claude\temp\qt-layout-13-out\after-restart.mark --pattern "thrown: JsonReaderException" --at-least 1
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-layout-13-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- create --name qt-layout-13d --port 19513 --image quotinator:local --read-only-data --wait-listening
dotnet script scripts/testing/http.csx -- --url http://localhost:19513/api/v1/health --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19513/notifications --accept text/html --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19513/about --accept text/html --expect 200 --status
```

**Expected:** nothing thrown since the restart, and the malformed upload answers `422` with its exception
logged; the second application's health answers `503`, and `/notifications` and `/about` both `200`. The data
directory cannot hold a key ring, so the application keeps its keys in memory and the pages still render
(#454).

**On failure:** health answering `200` means the second container is not degraded and the page readings prove
nothing. A `500` from `/notifications` while `/about` answers `200` means the pages have no key ring to use.

**The second container's exceptions are not counted.** Its log carries the read-only data directory's own.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Check | On `/notifications` | In the startup modal |
|---|---|---|
| Rows, and rows with no title | 5, 1 | 4, 1 |
| Rows with several titles, an empty title, a title inside the body, or an empty body | 0 | 0 |
| The body's computed `white-space` | `pre-line`, its line breaks honoured | the same |
| Detail | a dialog, 2 buttons to open one, no expander | 1 expander, collapsed at first, no button |
| The breakdown | 10 rows under its eight headings | the same |

The dialog is 364 px high in a 420 px viewport, its body scrolling with header and footer visible, and 1218 px
in a 1274 px one, no taller than any maximum it declares.

The review alert offers `Details, Decide, Dismiss`, and after **Decide** `Details, Keep existing, Take incoming,
Cancel, Dismiss`, with one action still pending. After **Take incoming** the row reads `Done` with *Took the values
from the file*, and nothing is pending.

No exception was logged by the first application before its malformed upload, whose `JsonReaderException` was
then logged once. In the degraded one `/health` answered `503`, and `/notifications` and `/about` `200`.

## Canary

Per `docs/testing-policy.md`'s *Red first applies to automated tests, not only unit tests*. Both runs below
read this document's earlier PowerShell form. Unlike
#302's, #303's and #367's canaries (each of which needed a `git worktree` and a second image build
after the fact), this one was **free**: the document was written at step 1 of the issue, when `HEAD`
was still the pre-work build. Run 2026-09-01 against `quotinator:local` at commit `52071f24`:

| Step | Assertion | Pre-work result |
|---|---|---|
| 2 | a `.notification-body` cell exists | **fails**: `0` |
| 2 | a `.notification-title` element exists | **fails**: `0` |
| 4 | computed `white-space` is `pre-line` | **fails**: `normal` |
| 4 | a multi-line body occupies ≥ 2 line boxes | **fails**: `1` |

**Step 1 also failed, and that was the document's fault rather than the build's**: it expected
untitled rows that no producer emits any more. Finding that before implementing is the whole argument
for writing the document first.

### The reopening's findings, against `7bc5bacc`

Built under `quotinator:canary308b`, 2026-09-02. Step numbers are the current ones; the steps were
reordered on 2026-09-22 so the page is read before the modal's restart.

| Step | Assertion | Pre-work result |
|---|---|---|
| 5 | a detail-open button exists on the page | **fails**: `0` |
| 8 | the modal offers a collapsible detail element | **fails**: `0` |
| 6 | no action button reads `Run` | **fails**: reads exactly `Run` |
| 7 | a resolved row shows how it resolved | **fails**: `0` resolution lines |

**Step 5's fit assertions have a different provenance.** They were added *because* the developer's own
T1 pass found the dialog overflowing, on the startup popup and again on the detail popup: a red
observation on a real build rather than a constructed one, not counted in the table above.
`usesOldBespokeMarkup` has no red run at all: it is a regression guard, and is recorded here as one.

**Step 6 needed a second attempt to be meaningful.** Run straight after a reseed it *passed* on the
pre-work build, because no notification offered an action at all. See step 6's own note.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-layout-13 --bind C:\repos\Quotinator\.claude\temp\qt-layout-13-data
dotnet script scripts/testing/test-env.csx -- destroy --name qt-layout-13d
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-layout-13-data --delete C:\repos\Quotinator\.claude\temp\qt-layout-13-out
```

**Expected:** both containers and both directories are gone. After a run that stopped before step 9 the browser
is still open: close it first, with step 8's `--close` command.
