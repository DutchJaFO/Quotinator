# A startup that cannot take a backup loads nothing, and offers only the options that can run

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #348

## Preconditions

**Beyond the profile.** One container of this test's own, `qt-backup-06`, publishing `18386`, on a bind
directory so the test can place a file in `backups/` from the host. The database has its genre rows
removed and the backup quota filled, so the next start has content to load and no room for the backup
that must come first.

**The content is this test's own**: `200` quotes, each of genre `drama`, written by
[`slow-import.csx`](../../../scripts/testing/slow-import.csx) to `imports/content.json`, with the bundled
files off (`Quotinator__IncludeDefaultSources=false`) at every start.

A startup loads content into a database that is missing some, and a backup is taken first because that
load writes what nothing else could restore. Until #348 a startup with no room for that backup loaded
nothing and said nothing: the application reported healthy, incomplete, with no explanation and no way
forward. This proves the refusal is reported as a notification, that it offers exactly the options that
can run, that each option works through the page, and that resolving the obstacle by hand brings back
the one option that keeps a restore point.

## Determinism

- **The obstacle is a full budget, made by one sparse file the size of the whole 1 GB default.** The
  backup a startup takes before loading content is measured against the absolute ceiling, not the 90%
  operating quota: filling to 95% leaves it room in the reserve, and the content loads (measured). At the
  ceiling it refuses with `BudgetExceeded`, and the notification's own check, which does use the
  operating quota, agrees. A sparse file allocates without writing a gigabyte.
- **The filler is made the oldest backup.** Its write time is set to 2020, before any backup a cycle
  leaves behind. That makes removing the oldest backup enough to clear the quota, so *Remove the oldest
  backup, then back up and reseed* is offered; left newest, removing the oldest would free only a few
  megabytes and the option would rightly be withheld.
- **The pending load is the genre re-seed, and it is produced by removing the genre rows.** Since
  [#423](https://github.com/DutchJaFO/Quotinator/issues/423) a start only loads the configured files into
  a database it created itself, so an emptied quote table no longer gives a restart anything to load.
  Quotes present with genres absent is the one state in which a start that did not create the database
  still loads content, which is `ReSeedGenresIfEmptyAsync`. It is reached by editing the database: the
  application has no operation that produces it, and that is the point of #423 rather than a gap in it.
  Rows, not schema, are removed, so the integrity check (#305) has nothing to report.
- **The genres are the evidence of a load having run or been refused.** `GET /api/v1/quotes?genre=drama`
  finds a quote by its genre row, so its `totalCount` is `200` when the genres are loaded and `0` when they
  are not, while the unfiltered list reports `200` throughout.
- **`200` quotes, so that the reseed is long enough for the page to show it running.** A reseed of `100`
  took about a second, and the page script looks twice a second.
- **The edit is made while the container is stopped.** `docker stop -t 15` lets SQLite checkpoint and leave
  no `-wal`/`-shm` sidecar behind; writing to the file underneath a running container would be writing to a
  database mid-checkpoint. So each cycle stops, edits, then re-enters.
- **Each option is proven in its own cycle.** An option that succeeds loads content and resolves the
  notification, so each of the three is reached by repeating the refusing cycle: remove the genre rows,
  fill the budget, restart. Steps 2, 6 and 7 each run it, written out in full.
- **The notification is read by its kind, never by position or total.** How many notifications exist
  depends on producers this test is not about, and rows written in the same second have no defined order
  (#486). [`notification-of-kind.js`](../../../scripts/testing/page-scripts/notification-of-kind.js) reads it.
- **The page is driven through the DOM, and a click is retried until Confirm appears.**
  [`notification-option-run.js`](../../../scripts/testing/page-scripts/notification-option-run.js) does
  this, since controls need the Blazor circuit and a click issued before it connects is swallowed, then
  waits, at most 120 seconds, for the page's running spinner to appear and go (#367). The results asserted
  afterwards are read once the action has finished.
- **The backup count is exact, derived from what each step leaves.** The filler matches `*.db` too: one file
  after step 2, still one after step 5, which takes no backup, one after step 6, which removes the filler
  and takes one backup, and two after step 7, whose cycle adds a filler beside that backup, whose manual
  removal takes it away again, and whose option takes one more.
- **The log is read before each stop**, and once more at the end of step 7. That step then uploads a
  malformed file, which makes the application throw, and finds that in the log: the positive control,
  showing that this build logs what it throws.
- **Pages are read through one browser session per run of the container**, per the index's *A test that
  reads a page keeps one browser session*: steps 3 to 5, step 6, and step 7. Each stop forces a new one, so
  each session is closed after the log read that precedes the stop and before the stop itself; the last is
  closed at the end of step 7.

## Steps

### 1. Create a healthy database with this test's content

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06 --delete C:\repos\Quotinator\.claude\temp\qt-backup-06-out --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-06\backups --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-06-out
dotnet script scripts/testing/slow-import.csx -- --out C:\repos\Quotinator\.claude\temp\qt-backup-06\imports\content.json --quotes 200
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-06 --port 18386 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-06 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\quotes-seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\quotes-seeded.json --equals totalCount=200
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-seeded.json --equals totalCount=200
```

**Expected:** the environment reports healthy, and both `json` commands exit `0`: `200` quotes, all of them
found by their genre.

**This is the positive control for the whole document.** With room for a backup, a startup loads content;
everything below asserts what happens without that room.

### 2. Run the refusing cycle, and confirm the content load was refused without degrading

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-backup-06
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-backup-06\quotinatordata.db --sql "DELETE FROM Quotinator_QuoteGenre;"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db --sparse C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 1073741824 --set-write-time C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 2020-01-01
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-06 --port 18386 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-06 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18386/api/v1/health --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\quotes-refused.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\quotes-refused.json --equals totalCount=200
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-refused.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-refused.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "seeding refused: no backup could be taken \(BudgetExceeded\)" --at-least 1
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-06\backups "*.db" 1
```

**Expected:** every command exits `0`: nothing thrown before the stop, the restart healthy with `/health`
`200`, still `200` quotes, none of them found by genre, the refusal logged naming `BudgetExceeded`, and the
filler the only file in `backups/`. The refusal is read from the log until
[#553](https://github.com/DutchJaFO/Quotinator/issues/553).

**On failure:** quotes found by genre mean the content loaded without its backup: the refusal this whole
document is about did not happen. A health other than `200` means the refusal degraded the application,
which a content-load refusal must not do; the schema is intact. Fewer than `200` quotes means the wipe
removed more than the genre rows, and every assertion below reads a state this document never set up.

### 3. Confirm the refusal is a notification offering exactly the options that can run

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#backuprefused" --script-file scripts/testing/page-scripts/notification-of-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused.json --equals active=1 --equals type=actionrequired --equals dismissTriggerKey=reseed --equals availableActions=removeoldestbackupthenreseed,reseedwithoutbackup
```

**Expected:** the `json` command exits `0`: one active `actionrequired` notification, cleared by a reseed,
offering exactly `removeoldestbackupthenreseed,reseedwithoutbackup`.

**The absence matters as much as the presence.** `backupthenreseed` is not offered because no backup can
be taken; listing it would offer an option that then refuses, which is the defect #348 was reopened for.
The exact list asserts both halves.

**On failure:** `active=0` with step 2 passing is the pre-#348 behaviour: refused, and silent.

### 4. Confirm both surfaces render the options and the Knowledgebase link

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/#Content was not loaded" --out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\popup.png --height 1100 --script-file scripts/testing/page-scripts/notification-row-by-text.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\popup.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\popup.json --equals found=true --equals visible=true --greater-than innerHeight=0 --equals buttonCount=0 --contains links=docs/knowledgebase/no-backup-could-be-taken.md
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#Content was not loaded" --out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\page.png --height 1100 --script-file scripts/testing/page-scripts/notification-row-by-text.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\page.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\page.json --equals found=true --equals visible=true --greater-than innerHeight=0 --equals "buttons=Remove the oldest backup, then back up and reseed | Reseed without a backup | Dismiss" --contains links=docs/knowledgebase/no-backup-could-be-taken.md
```

**Expected:** both `json` commands exit `0`. Both surfaces find the row, scrolled into view and visible,
with a non-zero viewport, and link the Knowledgebase entry `no-backup-could-be-taken.md`. The popup is
read-only, so it carries no button; the page's buttons are exactly the two options and `Dismiss`, with no
`Back up, then reseed`.

**The two images are cropped to the row, for a person to review its layout.** The `json` commands pass or
fail the step; the other captures in this document take no screenshot, since what they read comes from
the API or from the action they run.

**On failure:** `visible: false` means something covers the row where it was scrolled to.

### 5. Reseed without a backup, through the page: asked first, then run and recorded

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#Content was not loaded|Reseed without a backup" --script-file scripts/testing/page-scripts/notification-option-run.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\without-backup.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\without-backup.json --equals confirmOffered=true --contains asked=BudgetExceeded --greater-than askedLinks=0 --equals sawRunning=true --equals finished=true --equals "outcome=The reseed ran without a backup (BudgetExceeded), so there is no restore point for it."
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-without-backup.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-without-backup.json --equals totalCount=200
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#backuprefused" --script-file scripts/testing/page-scripts/notification-of-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-after-without.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-after-without.json --equals active=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-06\backups "*.db" 1
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "reseed proceeding WITHOUT a backup \(BudgetExceeded\)" --at-least 1
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url http://localhost:18386/notifications --script-file scripts/testing/page-scripts/database-action-results.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-without.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-without.json --equals count=1 --equals type=warning --equals action=Reseed --equals outcome=Completed --equals restorePoint=Skipped --equals backupObstacle=BudgetExceeded --equals "title=The database was reseeded without a backup"
```

**Expected:** every command exits `0`. Before anything ran, the row asked, naming `BudgetExceeded`, with the
Knowledgebase link beside it; then the action ran and finished, and the page said at once that the reseed
ran without a backup, naming `BudgetExceeded`. All `200` genres are back, the refusal is no longer active,
no backup was added (the filler is still the only file), and the skip is logged. One result notification
records it: a `warning`, *The database was reseeded without a backup*, its payload naming the skipped
backup and `BudgetExceeded`. The skip is also read from the log until
[#553](https://github.com/DutchJaFO/Quotinator/issues/553).

**The audit trail is not read here.** It is the database's record of its own actions, not what the user
was told; the `BackupSkipped` row is held by `NotificationActionExecutorTests.Reseed_ReseedWithoutBackup_RecordsTheSkippedBackupInTheAuditTrail`.

**On failure:** a reseed that ran without asking, naming the obstacle, took the user's permission without
telling them what they were agreeing to.

### 6. Remove the oldest backup, then back up and reseed, through the page

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --close
docker stop -t 15 qt-backup-06
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-backup-06\quotinatordata.db --sql "DELETE FROM Quotinator_QuoteGenre;"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db --sparse C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 1073741824 --set-write-time C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 2020-01-01
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-06 --port 18386 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-06 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#backuprefused" --script-file scripts/testing/page-scripts/notification-of-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-again.json --equals active=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-refused-again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-refused-again.json --equals totalCount=0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#Content was not loaded|Remove the oldest backup, then back up and reseed" --script-file scripts/testing/page-scripts/notification-option-run.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\remove-oldest.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\remove-oldest.json --equals confirmOffered=true --equals sawRunning=true --equals finished=true --absent outcome
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-absent C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-06\backups "*.db" 1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-remove-oldest.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-remove-oldest.json --equals totalCount=200
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url http://localhost:18386/notifications --script-file scripts/testing/page-scripts/database-action-results.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-remove.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-remove.json --equals count=2 --equals type=success --equals action=Reseed --equals outcome=Completed --equals restorePoint=Succeeded --equals "title=The database was reseeded"
```

**Expected:** every command exits `0`. The cycle refuses again (one active refusal, no quote found by
genre); then the option runs and finishes, the filler is gone and one backup stands in its place, and all
`200` genres are back. A second result notification records it: a `success`, *The database was reseeded*,
its payload saying the backup succeeded. The page shows no outcome line: a reseed that kept its restore
point has nothing to warn about.

**On failure:** the filler gone with no quote found by genre means the backup was removed and nothing was loaded:
a restore point given up for nothing.

### 7. Resolve the obstacle by hand, and confirm backing up first is offered and works

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --close
docker stop -t 15 qt-backup-06
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-backup-06\quotinatordata.db --sql "DELETE FROM Quotinator_QuoteGenre;"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db --sparse C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 1073741824 --set-write-time C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db 2020-01-01
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-06 --port 18386 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-06 --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06\backups\filler.db
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#backuprefused" --script-file scripts/testing/page-scripts/notification-of-kind.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-resolved.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\refused-resolved.json --equals active=1 --equals availableActions=backupthenreseed
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url "http://localhost:18386/notifications#Content was not loaded|Back up, then reseed" --script-file scripts/testing/page-scripts/notification-option-run.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\back-up-first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\back-up-first.json --equals confirmOffered=true --equals sawRunning=true --equals finished=true --absent outcome
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-06\backups "*.db" 2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18386/api/v1/quotes?genre=drama&pageSize=1" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-back-up-first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\genres-back-up-first.json --equals totalCount=200
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --url http://localhost:18386/notifications --script-file scripts/testing/page-scripts/database-action-results.js --result-out C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-back-up-first.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-06-out\result-back-up-first.json --equals count=3 --equals type=success --equals action=Reseed --equals outcome=Completed --equals restorePoint=Succeeded --equals "title=The database was reseeded"
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18386/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-06 --pattern "thrown: JsonReaderException" --at-least 1
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-backup-06-out\browser-session.json --close
```

**Expected:** every command exits `0`. With the filler removed by hand, the one active refusal now offers
only `backupthenreseed`, the option that keeps a restore point; it runs and finishes, adds one backup beside
step 6's, and all `200` genres are back. A third result notification records it, a `success` whose backup
succeeded. Nothing was thrown until the malformed upload, which was, and the browser session is closed.

**This step is the remedy proven.** The Knowledgebase entry tells an operator with a full quota to remove
old backups; done by hand here, it brings back the option that keeps a restore point, and that option
loads the content.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup
passed, with the readings below. Both step 4 rows read `visible: true`.

The first start loads `200` quotes, all found by genre. With the genre rows removed and the budget full,
the next start loads nothing and stays healthy (`/health` `200`, `200` quotes, `0` by genre), and logs `seeding refused: no backup could be taken (BudgetExceeded)`. One active `actionrequired`
notification, *Content was not loaded: no backup could be taken*, cleared by a reseed, offers
`removeoldestbackupthenreseed,reseedwithoutbackup`, and the page renders exactly those two as buttons,
plus `Dismiss`, with the Knowledgebase link beside them; the read-only startup popup renders the row and
the link with no button.

*Reseed without a backup* first shows *No backup can be taken right now (BudgetExceeded), so this reseed
will leave no restore point…* with the link, then reseeds the genres, writes no backup, logs `reseed
proceeding WITHOUT a backup (BudgetExceeded)` and leaves one `warning` result notification. *Remove the
oldest backup, then back up and reseed* removes the filler, takes one backup and reseeds.
With the filler removed by hand, only *Back up, then reseed* is offered, and it writes one backup and
reseeds. No `[Runtime - Exception]` line before any stop, nor before the malformed upload in step 7.

**The first runs, in 2026-09, found two application defects.** Each is kept because a test still holds it.

The application logged the obstacle quoted, `("BudgetExceeded")`: Serilog quotes a string property
unless the template marks it literal, and the unit tests read it through a logger that does not, so they
passed. All five lines naming an obstacle now use `{Obstacle:l}`, held by
`BackupObstacleLogRenderingTests`, which renders through Serilog.

And a reseed resolved its notification while it was still running. Seeding applies one batch per file,
and each successful batch dismissed every `Reseed`-trigger notification, so the notification read as
resolved after the first file, with `13` of `795` quotes loaded and the reseed still going. A
notification is updated after the action that settles it has run, never during it: a seed run no longer
dismisses anything, and its owner does once the run has returned (the notification's own action, the
admin reseed endpoint, and a startup that loaded content). Held by
`DatabaseInitializerTests.ReseedAsync_LeavesTheRefusalForItsCallerToResolve` and
`InitialiseAsync_ContentLoadedAfterAnEarlierRefusal_ResolvesTheRefusal`, whose fixture had been building
the import path with a notification writer that did nothing, which is why no unit test had seen it.

## Canary

Build `4cfe1006`, the commit before step 8 of #348's plan, as `quotinator:canary-348`, use it in step 1's
`create` and step 2's `reenter`, and run steps 1 to 4, going on past a step that fails. Steps 5 to 7 click
controls that build does not have. Close the browser session with the last command of step 7.

| Step | Assertion | Canary |
|---|---|---|
| 1 | the content is loaded | passes: `200` quotes, `200` by genre |
| 2 | the content load is refused, and the application stays healthy | passes: `200` quotes, `0` by genre, `/health` `200` |
| 2 | the refusal is logged | **fails**: that build words the line `seeding refused — no backup could be taken`, since reworded |
| 3 | one `backuprefused` notification | **fails**: `active = 0` |
| 3 | it offers exactly the options that can run | **fails**: nothing to offer them |
| 4 | both surfaces render the row and the Knowledgebase link | **fails**: `found = false` on both |

**Where the canary has been run, 2026-12-25.** Against `4cfe1006`, with the readings above.

Step 3 is the substantive red: that build refused the load and told nobody, the defect this document
exists to catch. Step 2's log line fails there on wording alone.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-06 --bind C:\repos\Quotinator\.claude\temp\qt-backup-06
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-06 --delete C:\repos\Quotinator\.claude\temp\qt-backup-06-out
```

**Expected:** the container and both directories are gone. After a run that stopped before the end of step 7,
close its browser session first, with the last command of that step.
