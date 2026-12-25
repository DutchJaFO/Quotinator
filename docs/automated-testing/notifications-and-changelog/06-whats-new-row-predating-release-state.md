# A what's-new row written before the release state existed is backfilled, not re-announced

**Smoke:** no
**Environment:** Upgraded + Constrained
**Deterministic:** yes
**Traces to:** #312

## Preconditions

**Beyond the profile.** One container name, `qt-notif-06`, publishing `18506`, over one bind directory, on three images in
turn against the same database:

1. the published `ghcr.io/dutchjafo/quotinator:1.8.3`, which creates the released database;
2. `quotinator:pre-backfill`, built from `71935882`, the commit before the what's-new backfill was added, which upgrades it
   to a schema without that backfill;
3. the current build, which applies the backfill and everything after it.

All three run with `Quotinator__IncludeDefaultSources=false`, since nothing here is about quotes.

The Constrained defect is **a state, not a flag**: what's-new rows in the shape from before the backfill, in a database that
has not reached it.

`WhatsNewMetadataDto.ReleaseState` is a required property, so a row written by an earlier build could not be deserialized or
identified, and would be announced again. A migration backfills it from the convention that wrote those rows: a `version`
present meant a tagged release, absent meant the unreleased section.

**Only databases that ran an unreleased build hold such rows.** The pre-backfill build writes one itself. Step 3 adds
[three more](fixtures/whats-new-before-release-state.sql) whose outcomes differ, which no build can be driven to write.

## Determinism

- **The database reaches the backfill by being upgraded to a schema that stops short of it, never by rolling the schema
  counter back.** Migrations that add a column cannot run twice, so a rolled-back counter makes the replay fail and the
  application degrade, and the untouched rows then look like a broken backfill.
- **`71935882` is a fixed commit, built from its own tree.** Migrations are append-only, so it stays the commit before the
  backfill.
- **Step 3 proves the starting state**, by reading the rows from the pre-backfill build after a restart: that build leaves
  them without a release state.
- **Three injected rows, because each outcome needs its own evidence:**

  | Row | Stored before | Must read after | What it proves |
  |---|---|---|---|
  | *Injected: tagged release* | `{"version":"1.8.4"}` | `Released` | a `version` means a tagged release |
  | *Injected: unreleased* | `{"highlights":1}` | `Unreleased` | its absence means the unreleased section |
  | *Injected: states its own* | `{"version":"1.8.5","releaseState":"Unreleased"}` | unchanged | the backfill adds a missing key and never overwrites one |

  The third contradicts the convention on purpose. An overwrite would turn it into `Released`; without a `version` it would
  read the same either way.
- **The pre-backfill build's own row is identified by its content hash, `2EE673F9`.** It covers that commit's changelog, so
  it does not change. The current build's own what's-new row has another hash, covers another changelog, and is not
  asserted on.
- **The rows are inserted while the container is stopped.**

## Explicitly not covered here

**That the current build does not announce one of these rows a second time.** It would need a row whose content hash matches
the current changelog, and the only hash here belongs to an older one. What is proven is the condition for it: each row carries
the release state it needs to be read and recognised.

## Steps

### 1. Build the pre-backfill build

```
git worktree add --detach C:\repos\Quotinator\.claude\temp\wt-pre-backfill 71935882
docker build -f C:\repos\Quotinator\.claude\temp\wt-pre-backfill\docker\Dockerfile -t quotinator:pre-backfill C:\repos\Quotinator\.claude\temp\wt-pre-backfill
```

**Expected:** both commands exit `0`.

**On failure:** a worktree that already exists is left from an earlier run; remove it as *Cleanup* does and repeat.

### 2. Upgrade a released database with it

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-06-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-06-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-06-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-06-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-06 --port 18506 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-06-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-06 --port 18506 --image quotinator:pre-backfill --bind C:\repos\Quotinator\.claude\temp\qt-notif-06-data --env Quotinator__IncludeDefaultSources=false
```

**Expected:** every command exits `0`: both builds report healthy.

### 3. Insert the three rows, and read them from the same build

```
docker stop -t 15 qt-notif-06
dotnet script scripts/testing/execute-sql.csx -- --db C:\repos\Quotinator\.claude\temp\qt-notif-06-data\quotinatordata.db --sql-file C:\repos\Quotinator\docs\automated-testing\notifications-and-changelog\fixtures\whats-new-before-release-state.sql
docker start qt-notif-06
dotnet script scripts/testing/http.csx -- --url http://localhost:18506/api/v1/health --wait-for 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18506/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-06-out\before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\before.json --where "items:title=Injected: tagged release" --length-equals items=1 --equals items.0.metadata.version=1.8.4 --absent items.0.metadata.releaseState
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\before.json --where "items:title=Injected: unreleased" --length-equals items=1 --equals items.0.metadata.highlights=1 --absent items.0.metadata.version --absent items.0.metadata.releaseState
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\before.json --where "items:title=Injected: states its own" --length-equals items=1 --equals items.0.metadata.version=1.8.5 --equals items.0.metadata.releaseState=Unreleased
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\before.json --where items:metadata.contentHash=2EE673F9 --length-equals items=1 --equals items.0.metadataKind=whatsnew --absent items.0.metadata.releaseState
```

**Expected:** every command exits `0`. `execute-sql.csx` reports `3 row(s) affected`. The build without the backfill returns
each row as it was stored, and its own what's-new row has no release state either.

**On failure:** a row that already has a release state means this build is not the one from before the backfill, and step 4
would prove nothing. Stop.

### 4. Upgrade to the current build and read them again

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-06 --port 18506 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-06-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18506/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-06-out\after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\after.json --where "items:title=Injected: tagged release" --length-equals items=1 --equals items.0.metadata.version=1.8.4 --equals items.0.metadata.releaseState=Released
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\after.json --where "items:title=Injected: unreleased" --length-equals items=1 --equals items.0.metadata.highlights=1 --equals items.0.metadata.releaseState=Unreleased
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\after.json --where "items:title=Injected: states its own" --length-equals items=1 --equals items.0.metadata.version=1.8.5 --equals items.0.metadata.releaseState=Unreleased
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-06-out\after.json --where items:metadata.contentHash=2EE673F9 --length-equals items=1 --equals items.0.metadata.releaseState=Unreleased
```

**Expected:** every command exits `0`. The current build reports healthy, each injected row reads as the table in
*Determinism* says, and the pre-backfill build's own row, whose `version` is `null`, counts as unreleased. Each row is still
there once.

**On failure:** `reenter` not reaching healthy is a failed upgrade, not a backfill defect: the application then restores the
database from before it, and the rows read as in step 3.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-06 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18506/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-06 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count. Only the current
build is counted: the two older ones predate that log line, so a zero there would say nothing.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`, with `quotinator:pre-backfill` built from
`71935882`. The `releaseState` of each row:

| Row | Pre-backfill build | Current build |
|---|---|---|
| *Injected: tagged release* | absent | `Released` |
| *Injected: unreleased* | absent | `Unreleased` |
| *Injected: states its own* | `Unreleased` | `Unreleased` |
| The pre-backfill build's own, hash `2EE673F9` | absent | `Unreleased` |

No exception was logged by the current build before the malformed upload, and 1 `JsonReaderException` after it.

## Canary

**The pre-backfill build is the pre-fix build, and it is part of every run.** Step 3 reads the same rows from it that step 4
reads from the current one, and asserts that `releaseState` is absent on the three that lack it: the same field that step 4
requires on them.

A build older than `71935882` is no canary here: it would be started on a database newer than itself, and fail for that.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-06 --bind C:\repos\Quotinator\.claude\temp\qt-notif-06-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-06-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-06-out
docker rmi quotinator:pre-backfill
git worktree remove --force C:\repos\Quotinator\.claude\temp\wt-pre-backfill
```

**Expected:** the container, both directories, the image and the worktree are gone.
