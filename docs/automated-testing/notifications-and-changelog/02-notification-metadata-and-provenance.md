# Notification metadata, provenance, and the released-database migration path

**Smoke:** no
**Environment:** Upgraded
**Deterministic:** yes
**Traces to:** #312

## Preconditions

**Beyond the profile.** The Upgraded prior image is the **published `ghcr.io/dutchjafo/quotinator:1.8.3` tag**: the
migration path must be exercised against a database the last published release created, never an accumulated dev
database, which is this test's ADR 009 check as much as its own. One container name, `qt-notif-02`, publishing `18502`,
over one bind directory: first the released image, then the current build. Both run with
`Quotinator__IncludeDefaultSources=false`, since nothing here is about quotes.

**The build under test reports a different version than the database it upgrades.** Development carries the milestone's
target version with an `-alpha` suffix from milestone start (see `docs/workflow/checklist.md`'s *Version during
development*). With both equal, *records who wrote a row* and *echoes whatever is running* read the same, so step 1
checks the difference before anything rests on it.

[`05-legacy-notification-provenance.md`](05-legacy-notification-provenance.md) reads the same version history to prove
that only a database that really ran 1.8.3 gets a 1.8.3 row. This document proves who the announcement and the migration
notifications are attributed to.

## Determinism

- **The announcement is waited for, not assumed.** 1.8.3 writes it during its own startup, and it is the only
  notification that release writes on a healthy start, so its first row is the announcement. Step 1 then asserts the
  text.
- **No migration count or schema version is asserted.** They move every milestone. What is verified is that replay from
  a released database completes and leaves the schema a fresh install has.
- **The content hash is not transcribed.** It is recomputed whenever the announcement's wording changes.
- **The running version is read from `Directory.Build.props`, never written here.**
- **A total is compared only with itself.** Step 5 requires that the number of notifications does not change across a
  restart, which catches any producer duplicating itself, including one added later. No particular number is expected.
- **The database is read only while the container is stopped.** Steps 4 and 5 read it because no endpoint returns the
  version that wrote a notification, or the version history, until
  [#549](https://github.com/DutchJaFO/Quotinator/issues/549).
- **The log is read before every stop**, and after a stop only from a mark taken once the container has stopped.

## Steps

### 1. Create the released database and wait for its announcement

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-02-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-02-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-02-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-02-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-02 --port 18502 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-02-data --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url "http://localhost:18502/api/v1/notifications?pageSize=0" --field items.0.type --in warning --out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released.json --contains items.0.message=GetAllImportBatches --not-empty items.0.id --absent items.0.title --absent items.0.metadata
dotnet script scripts/testing/http.csx -- --url http://localhost:18502/api/v1/version --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released-version.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released-version.json --equals version=1.8.3
```

**Expected:** every command exits `0`: the release is `1.8.3`, and it has written the announcement as text alone, with no
title and no metadata.

**On failure:** the upgrade would start from something other than a released database holding that announcement, and
every step below would read an unrelated state. Stop.

### 2. Start the current build against that database

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-02 --port 18502 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-02-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18502/api/v1/version --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\version.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\version.json --equals-xml version=Directory.Build.props#Version --not-equals-json version=C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released-version.json#version
dotnet script scripts/testing/http.csx -- --url http://localhost:18502/api/v1/admin/database/integrity --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\integrity.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\integrity.json --equals databases.0.isIntact=true --length-equals databases.0.differences=0 --equals databases.1.isIntact=true --length-equals databases.1.differences=0
```

**Expected:** every command exits `0`: the current build reports healthy on the released database, its version differs
from 1.8.3, and both databases are intact and match the schema a fresh install has.

**On failure:** a version equal to 1.8.3 means the provenance checks below cannot tell the two builds apart. Stop.

### 3. Read the announcement's payload

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18502/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\upgraded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\upgraded.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released.json#items.0.id --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals items.0.metadata.announcement=GetAllImportBatches --equals items.0.metadata.releaseState=Released --equals items.0.metadata.version=1.8.3 --not-empty items.0.metadata.contentHash --absent items.0.metadata.Kind --absent items.0.metadata.kind
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-notif-02-out\upgraded.json "contentHash\\\x22:\\\x22" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-notif-02-out\upgraded.json "\\\x22:null"
```

**Expected:** both checks exit `0`. The row 1.8.3 wrote is still the only announcement, with the same id, and now carries a
title and a payload stating its key, the release it is *about* (1.8.3 shipped the renames) and a content hash.

**The payload has no `Kind` property.** Payloads once stored `{"announcement":"…","Kind":0}`, because `[JsonIgnore]` on an
abstract base property is not inherited by the derived override. `metadataKind` already records the kind, and a second
copy can drift out of step with it.

**No payload holds a property set to `null`**, so a reader never has to decide what an explicit `null` meant. A payload is
returned as a JSON string, so its quotes arrive as `\"`; `\\\x22` matches that pair. The first pattern, a `contentHash`
written the same way, is the control: it shows the second could have matched.

### 4. Read who wrote each notification, and the version history

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-notif-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --mark C:\repos\Quotinator\.claude\temp\qt-notif-02-out\first-stop.mark
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-02-data\quotinatordata.db --sql "SELECT DISTINCT v.Application, v.Version FROM System_Notification n LEFT JOIN System_AppVersion v ON LOWER(v.Id) = LOWER(n.AppVersionId) WHERE n.MetadataKind = 'Announcement'" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\announcement-writer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\announcement-writer.json --equals 0.Application=Quotinator.Api --equals 0.Version=1.8.3 --absent 1
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-02-data\quotinatordata.db --sql "SELECT DISTINCT v.Application, v.Version FROM System_Notification n LEFT JOIN System_AppVersion v ON LOWER(v.Id) = LOWER(n.AppVersionId) WHERE n.MetadataKind = 'MigrationApplied'" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\migration-writer.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\migration-writer.json --equals 0.Application=Quotinator.Api --equals-xml 0.Version=Directory.Build.props#Version --absent 1
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-02-data\quotinatordata.db --sql "SELECT Application, Version, SequenceNumber FROM System_AppVersion ORDER BY SequenceNumber" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\history.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\history.json --equals 0.Application=Quotinator.Api --equals 0.Version=1.8.3 --equals 0.SequenceNumber=1 --equals 1.Application=Quotinator.Api --equals-xml 1.Version=Directory.Build.props#Version --equals 1.SequenceNumber=2 --absent 2
```

**Expected:** every command exits `0`. The announcement is attributed to 1.8.3, the release that shipped it, and every
notification about a migration to the running build, which applied them. The history holds two rows: the released version
first, the running build **appended**, never replacing it.

**The two attributions differ, and that is the assertion.** Provenance records who wrote each row, not whoever is running
now. The `LEFT JOIN` keeps a notification without an attribution in the result, where it is a second row and fails the check.

`SequenceNumber` is the explicit recording order. `DateCreated` has a resolution of one second, and SQLite's implicit
`rowid` can be reused, so neither answers which version ran last.

These reads stay until #549 returns both values.

### 5. Restart, and confirm nothing is written twice

```
docker start qt-notif-02
dotnet script scripts/testing/http.csx -- --url http://localhost:18502/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18502/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\restarted.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\restarted.json --greater-than totalCount=0 --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-notif-02-out\upgraded.json#totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-02-out\first-stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-notif-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --mark C:\repos\Quotinator\.claude\temp\qt-notif-02-out\second-stop.mark
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-02-data\quotinatordata.db --sql "SELECT COUNT(*) AS Versions FROM System_AppVersion" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\history-restarted.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\history-restarted.json --equals 0.Versions=2
```

**Expected:** every command exits `0`. Every producer runs again on this start, and none writes a second notification.
Recording the same application and version again appends nothing, or every restart would grow the table. A migration
applied twice would show here too, since each one writes a notification.

The last read stays until #549 returns the history.

### 6. Confirm the old text-matching path is dead

```
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-notif-02-data\quotinatordata.db --sql-file C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\legacy-text-only-announcement.sql
docker start qt-notif-02
dotnet script scripts/testing/http.csx -- --url http://localhost:18502/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18502/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-02-out\legacy-text.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\legacy-text.json --where "items:title=Legacy text-matched row" --length-equals items=1 --contains items.0.body=GetAllImportBatches --absent items.0.metadata
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-02-out\legacy-text.json --where items:metadataKind=announcement --length-equals items=1 --not-equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-02-out\released.json#items.0.id
```

**Expected:** every command exits `0`. The legacy row is there, and the announcement has been written again beside it under
a new id, because a match on body text no longer suppresses anything.

[The fixture](fixtures/legacy-text-only-announcement.sql) deletes the real announcement and inserts a row whose body names
`GetAllImportBatches` and whose metadata is empty: what the suppression before #312 would have matched on. No endpoint can
produce that state. **The real row has to go in the same edit**, or structural dedupe suppresses a second copy whether or
not text matching is alive, and the step could not fail. Its translations go first, because they reference it.

**On failure:** no announcement means text matching is still live somewhere, the regression this step exists to catch.

### 7. Nothing unexpected was thrown since the last start

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-02-out\second-stop.mark --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18502/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-02 --since-mark C:\repos\Quotinator\.claude\temp\qt-notif-02-out\second-stop.mark --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control: the channel that read zero, here and
before both stops, does record an exception.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`.

| Reading | Value |
|---|---|
| Announcement as 1.8.3 wrote it | text only: no title, no metadata |
| The same row after the upgrade | same id; `announcement` `GetAllImportBatches`, `releaseState` `Released`, `version` `1.8.3`, `contentHash` present, no `Kind` |
| Databases | both intact, no difference |
| Written by | the announcement `Quotinator.Api 1.8.3`; every migration notification `Quotinator.Api 1.9.0-alpha` |
| Version history | `1.8.3` at 1, `1.9.0-alpha` at 2; still 2 rows after a restart |
| Notifications across the restart | the same number |
| Beside the text-only row | 1 announcement, under a new id |
| Exceptions logged | 0 in each of the three starts, then 1 `JsonReaderException` from the malformed upload |

> Editing the announcement's wording in the translation files deliberately re-announces it to everyone, unless a migration
> restates the stored row, because the producer's content hash then stops matching the stored one. A wording tweak is a
> user-visible change, not a cosmetic one.

## Canary

Build `e94e9c82`, the commit before [#312](https://github.com/DutchJaFO/Quotinator/issues/312)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`. Step 2 fails on the version, which that
commit had not raised yet, and on the integrity endpoint, which it does not have. Step 3 must fail: typed metadata is what
#312 introduced, so no row has a `metadataKind`.

Step 1 is the control on both builds: a genuine 1.8.3 database, so the readings are about the upgrade.

Remove the container, image and worktree afterwards.

**Where the canary has been run, 2026-12-25.** Failed as described: step 2 read version `1.8.3` and got `404` for the
integrity check, and step 3 found 0 announcements by kind and no `contentHash` in the response.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-02 --bind C:\repos\Quotinator\.claude\temp\qt-notif-02-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-02-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-02-out
```

**Expected:** the container and both directories are gone.
