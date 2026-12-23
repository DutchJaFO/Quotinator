# A migration refused for want of a backup degrades instead of crashing

**Smoke:** yes
**Environment:** Upgraded + Constrained
**Deterministic:** yes
**Traces to:** #327, #348

## Preconditions

**Beyond the profile.** One container of this test's own, `qt-startup-12`, publishing `18412`, on a bind
directory. The prior image is the published `ghcr.io/dutchjafo/quotinator:1.8.3`, so the current build
has migrations to apply. Before the current build starts, the backup folder is filled to the budget, so
the backup every migration takes first cannot be taken and the migration is refused.

**The state this establishes.** The initializer refuses the migration, the database
stays at the schema the prior release wrote, and the application degrades with a reason naming the
obstacle and its remedies.

## Determinism

- **The prior version is a published tag**, so pending migrations are guaranteed without editing a version
  row. Editing one does not work as a substitute: forgetting a migration's version row leaves its schema
  change in place, and letting it run again fails on its own DDL (measured in-process by #327, recorded on
  `StartupBackupRefusalTests.Startup_NoMigrationPendingWithAZeroQuota_ReportsHealthy`).
- **The obstacle is one sparse file the size of the whole 1 GB default**, for the reason
  [`backup/06`](../backup/06-a-startup-that-cannot-take-a-backup-loads-nothing.md) records: the backup
  taken before a migration is measured against the absolute ceiling, not the 90% operating quota.
- **Wait for `unhealthy`, not for a `503`.** The startup wait page answers `503` with `status=starting`,
  so step 2 polls the `status` field, the technique
  [`01`](01-seeding-backup-degraded-startup-and-reset-recovery.md) established.
- **`reenter` stops the previous container cleanly**, both times, so neither restart races its own
  connections.
- **No migration number is asserted.** Only that the remedied start applied at least one migration and
  serves content.

## Explicitly not covered here

- **What the reason says, what the recovery routes offer, and how the pages render.** This document
  proves the application says it is degraded instead of crashing, which is #327's contract; all three
  are recorded under *Observed effect*.
- **That the refused migration leaves the recorded schema version unchanged, and that the degraded page
  links the Knowledgebase entry.** That is
  [`backup/07`](../backup/07-a-migration-that-cannot-take-a-backup-leaves-the-database-unmigrated.md),
  which provokes this same state to assert the backup contract.
- **Resuming the refused migration from inside the application** (#490 step 17), with the backup once there
  is room or without one once the operator confirms, through `POST /api/v1/admin/database/migrate` or the
  degraded page's repair control. That is also
  [`backup/07`](../backup/07-a-migration-that-cannot-take-a-backup-leaves-the-database-unmigrated.md). Step 4
  here keeps the restart route.

## Steps

### 1. Let the prior release create its database, then fill the backup budget

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-12 --delete C:\repos\Quotinator\.claude\temp\qt-startup-12-out --create-directory C:\repos\Quotinator\.claude\temp\qt-startup-12\backups
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-12 --port 18412 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-startup-12
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/import --method POST --file docs/automated-testing/startup-and-degradation/fixtures/sentinel-quote.json --expect 200
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-12-out\sentinel-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-12-out\sentinel-before.json --equals source="Quotinator Test Harness"
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-12 --bind C:\repos\Quotinator\.claude\temp\qt-startup-12
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --sparse C:\repos\Quotinator\.claude\temp\qt-startup-12\backups\filler.db 1073741824 --expect-length C:\repos\Quotinator\.claude\temp\qt-startup-12\backups\filler.db 1073741824
```

**Expected:** every command exits `0`: the prior release stores and serves the test's own
[sentinel quote](fixtures/sentinel-quote.json), and the filler is `1073741824` bytes. The bundled sources
are seeded too, but nothing in this document asserts on what they contain.

**On failure:** a prior release that cannot reach healthy is not this document's subject. A smaller
filler leaves room for the backup, so the migration would run and every step below would assert against
a healthy container.

### 2. Start the current build, and confirm it degraded rather than died

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-startup-12 --port 18412 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-12 --wait-listening
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:18412/api/v1/health --field status --in unhealthy,healthy --out C:\repos\Quotinator\.claude\temp\qt-startup-12-out\health.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-12-out\health.json --equals status=unhealthy --not-empty reason
docker inspect -f '{{.State.Running}}' qt-startup-12
```

**Expected:** the `json` command exits `0`, printing `status = unhealthy` and the reason, and
`docker inspect` prints `true`.

**`true` and `unhealthy` with a reason are the never-crash contract**, for a startup that refused the
step it came to perform: the application says it is degraded rather than serving from a schema behind
this build.

**On failure:** a container that is not running means the refusal killed the process. `status=healthy`
means the migration ran without its backup, which is #348's defect. `starting` or `down` means the wait
gave up after 180 seconds.

### 3. Confirm the OpenAPI surface answers and every database read is gated

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/openapi/v1.json --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes/random --expect 503 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18412/api/v1/quotes/search?q=the" --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/conversations --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/notifications --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/masterdata/sources --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/version --expect 503 --status
```

**Expected:** `200` from `/openapi/v1.json`, and `503` from every one of the seven endpoints.

**The schema is behind this build, so nothing is read from it.** A query the old schema cannot answer
would throw, and one it can answer would be serving through a schema the code does not agree with.

**On failure:** a `200` with a body means an endpoint answered from an unmigrated schema. A `500` means it
reached the database and threw rather than being gated.

### 4. Remove the obstacle, and confirm the database migrates

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-12 --bind C:\repos\Quotinator\.claude\temp\qt-startup-12
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-12\backups\filler.db
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-12 --port 18412 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-12
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/health --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes/random --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18412/api/v1/quotes/search?q=the" --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/conversations --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/notifications --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/masterdata/sources --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/version --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-12-out\sentinel-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-12-out\sentinel-after.json --equals source="Quotinator Test Harness"
dotnet script scripts/testing/http.csx -- --url http://localhost:18412/api/v1/notifications?pageSize=0 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-12-out\notifications.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-12-out\notifications.json --contains items=migrationapplied
```

**Expected:** the seven database reads gated while degraded each answer `200` here, which proves every one of them is a real endpoint rather than a path the gate refuses whatever it is. `/health` answers `200`, and both TestProbe commands exit `0`: the sentinel quote from step 1 is still there, and the notifications list holds a notification of kind `migrationapplied`, which the application writes for each migration it applies.

**This is the positive control.** Every assertion above is about a degraded container, so without a
passing case this document would stay green against a build that refused every migration. With room for
its backup, the same volume migrates and keeps the sentinel.

**On failure:** a `503` here means the degradation was not specific to the full budget. A missing
sentinel means the migration cost the operator their data.
## Observed effect

**Measured 2026-12-23** against `quotinator:local` built from #454's branch (image `9c44eab00d51`), on .NET 11
(`aspnet:11.0`), upgrading a `1.8.3` volume holding the sentinel quote, every command run as written, one at a time.

The process stays up and `/health` settles at `503 unhealthy`, the reason beginning *"Database migration
refused: no backup could be taken (BudgetExceeded). The backup folder has reached its storage ceiling, so no
new backup can be written. The database stays at its recorded schema version until the migration is
resumed."*, then naming the remedies (remove old backups, raise `Quotinator:MaxBackupStorageGb`, resume
through `POST /api/v1/admin/database/migrate` or a restart, or migrate without a backup with
`allowNoBackup=true`) and the knowledgebase link `docs/knowledgebase/no-backup-could-be-taken.md`.
`/openapi/v1.json` answers `200`, and all seven database reads answer `503`.

With the filler removed, the same data directory starts healthy: `/health` and all seven reads answer `200`,
the sentinel quote is still there, and the notifications list holds 33 notifications: one
`migrationapplied` for each migration applied, *Migration applied (Data v4)* to *(Data v30)* and *(App v6)*
to *(App v9)*, the unreleased what's-new notification, and the announcement `1.8.3` itself wrote.

**Before**, measured 2026-11-17 against `2fd67742`: the reason ended at the storage ceiling, and the first
`migrationapplied` notification was *Data v11*. Both changed with the work in between, not with .NET 11.

Resuming the refused migration from inside the application, which the reason now also offers, is
`backup/07`'s subject.
## Canary

A build from the commit before [#348](https://github.com/DutchJaFO/Quotinator/issues/348)'s refusal, under
a distinct tag, run through step 2. #348 is what made a migration with no backup refuse rather than run
unprotected, so on that build step 2 reads `status=healthy`: the migration runs without its backup.

Step 4 is the positive control inside every run: it removes the obstacle and reads `200`, so a build that
degraded unconditionally fails there.

**Where the canary has been run, 2026-10-31.** Against `e4078444`, the commit before #327, which also predates #348's refusal, as `quotinator:canary-327`: step 2 read `status=healthy` with no reason, the migration having run without its backup. A fuller pass on 2026-10-24 against the same commit read `200` from all seven database reads in step 3.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-12 --bind C:\repos\Quotinator\.claude\temp\qt-startup-12
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-12 --delete C:\repos\Quotinator\.claude\temp\qt-startup-12-out
```

**Expected:** the container is gone and the bind directory is removed, so the next run starts from
nothing.
