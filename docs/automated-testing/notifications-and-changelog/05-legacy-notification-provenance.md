# The legacy notification gains provenance, and only a real v1.8.3 database gets a 1.8.3 row

**Smoke:** no
**Environment:** Upgraded
**Deterministic:** yes
**Traces to:** #312

## Preconditions

**Beyond the profile.** The Upgraded prior image is the **published `ghcr.io/dutchjafo/quotinator:1.8.3` tag**. Two
containers, each over its own bind directory: `qt-notif-05-upgraded`, publishing `18505`, runs the released image and then
the current build; `qt-notif-05-fresh`, publishing `19505`, runs the current build on an empty directory. All run with
`Quotinator__IncludeDefaultSources=false`, since nothing here is about quotes.

The migration that restored the legacy notification's identity left its provenance empty. A later one fills that in and
creates the `System_AppVersion` row it points at, **conditionally**: only where a database holds what 1.8.3 wrote.

**The current build must report a version other than `1.8.3`, or this proves nothing**: the row the migration inserts and the
row the application records for itself would be the same row. Development carries the milestone's target version with an
`-alpha` suffix from milestone start (see `docs/workflow/checklist.md`'s *Version during development*), and step 2 checks it.

[`02-notification-metadata-and-provenance.md`](02-notification-metadata-and-provenance.md) reads the same rows after the same
upgrade, to prove which build each notification is attributed to. This one proves the `1.8.3` row is inserted conditionally,
which only its second half can show.

## Determinism

- **The announcement is waited for, not assumed.** 1.8.3 writes it during its own startup, and it is the only notification
  that release writes on a healthy start, so its first row is the announcement. Step 1 asserts the text.
- **The running version is read from the build and compared with `Directory.Build.props`, never written here.**
- **Each half uses its own database**, so the row counts are exact.
- **The database is read only while the container is stopped.** Steps 3 and 5 read it because no endpoint returns the version
  history until [#549](https://github.com/DutchJaFO/Quotinator/issues/549).
- **The log is read before each stop.**

## Steps

### 1. Create the released database and wait for its announcement

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-05-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-05-upgraded --port 18505 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url "http://localhost:18505/api/v1/notifications?pageSize=0" --field items.0.type --in warning --out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\released.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\released.json --contains items.0.message=GetAllImportBatches
dotnet script scripts/testing/http.csx -- --url http://localhost:18505/api/v1/version --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\released-version.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\released-version.json --equals version=1.8.3
```

**Expected:** every command exits `0`: the release is `1.8.3`, and the announcement the migration looks for exists.

**On failure:** upgrading a database without it proves nothing about provenance. Stop.

### 2. Upgrade to the current build

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-05-upgraded --port 18505 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18505/api/v1/version --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\version.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\version.json --equals-xml version=Directory.Build.props#Version --not-equals-json version=C:\repos\Quotinator\.claude\temp\qt-notif-05-out\released-version.json#version
```

**Expected:** every command exits `0`: the current build reports healthy, and its version is not 1.8.3.

### 3. Read the version history of the upgraded database

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-05-upgraded --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-notif-05-upgraded
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded\quotinatordata.db --sql "SELECT Application, Version, SequenceNumber FROM System_AppVersion ORDER BY SequenceNumber" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\upgraded-history.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\upgraded-history.json --equals 0.Application=Quotinator.Api --equals 0.Version=1.8.3 --equals 0.SequenceNumber=1 --equals 1.Application=Quotinator.Api --equals-json 1.Version=C:\repos\Quotinator\.claude\temp\qt-notif-05-out\version.json#version --equals 1.SequenceNumber=2 --absent 2
```

**Expected:** every command exits `0`: exactly two rows, `1.8.3` first and the running build second.

**The 1.8.3 row must sort first.** It predates every row this table can hold, and if it sorted last then *the version that ran
last* would answer 1.8.3, and #81's catch-up would replay releases already announced.

This read stays until #549 returns the history.

### 4. Start the same build on an empty database

```
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-05-fresh --port 19505 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:19505/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\fresh.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\fresh.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.metadata.version=1.8.3
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-05-fresh --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:19505/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-05-fresh --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. This database holds the same announcement, about the same release 1.8.3, but the
current build wrote it. The malformed upload is the positive control for both zero counts.

### 5. Read the version history of the fresh database

```
docker stop -t 15 qt-notif-05-fresh
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh\quotinatordata.db --sql "SELECT Application, Version, SequenceNumber FROM System_AppVersion ORDER BY SequenceNumber" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-05-out\fresh-history.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-05-out\fresh-history.json --equals 0.Application=Quotinator.Api --equals-json 0.Version=C:\repos\Quotinator\.claude\temp\qt-notif-05-out\version.json#version --absent 1
```

**Expected:** every command exits `0`: one row, the running build's own, and **no 1.8.3 row**.

An empty database takes the one-step baseline and never replays migrations, so the conditional insert never runs.

**On failure:** a 1.8.3 row here means the version is stamped on databases that never ran it: the defect this half exists to
catch, and invisible from the upgrade alone, which produces that row legitimately.

This read stays until #549 returns the history.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. The version history of each database, in order:

| Database | Rows |
|---|---|
| Upgraded from 1.8.3 | `Quotinator.Api 1.8.3 1`, then `Quotinator.Api 1.9.0-alpha 2` |
| Fresh | `Quotinator.Api 1.9.0-alpha 1` |

The fresh database held 1 announcement, about release `1.8.3`. No exception was logged in either container before the
malformed upload, and 1 `JsonReaderException` after it.

## Canary

**Steps 4 and 5 are the control, and half the claim.** Steps 1 to 3 would pass on a build that stamped the version on every
database.

For the pre-fix form, build `e94e9c82`, the commit before [#312](https://github.com/DutchJaFO/Quotinator/issues/312)'s first
code change, under a distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`. Step 2 fails on the
version, which that commit had not raised yet. Step 3 fails: the table has no `Application` column to read.

Remove the container, image and worktree afterwards.

**Where the canary has been run, 2026-12-25.** Both steps failed as described: step 2 read version `1.8.3`, and step 3's query
failed with `no such column: Application`.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-05-upgraded --bind C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-05-fresh --bind C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-upgraded --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-fresh --delete C:\repos\Quotinator\.claude\temp\qt-notif-05-out
```

**Expected:** both containers and the three directories are gone.
