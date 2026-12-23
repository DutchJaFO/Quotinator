# A data directory that cannot be created degrades instead of crashing

**Smoke:** yes
**Environment:** Fresh + Constrained
**Deterministic:** yes
**Traces to:** #327, #326, #454

## Preconditions

**Beyond the profile.** `/data` is mounted read-only (`--read-only-data`) and the data directory is
configured one level beneath it (`Quotinator__DataDir=/data/quotinator`), so the directory does not exist
and cannot be created. This is the earliest degraded path the application has: `Directory.CreateDirectory`
fails at configuration time, before Kestrel binds, and so does the `keys/` directory inside it. Nothing
has ever been written, so there is no database to open either.

The container binds its data directory to a host path (`--bind`), so the host can confirm nothing was
written into it.

**The state this establishes.** The configuration-time guard records the failure, Kestrel binds, and the
initializer's own attempt to open the database then fails too. `/health` answers `503` with the
data-directory reason.

## Determinism

- **The parent mount is read-only, rather than a file placed where the directory belongs.** Both make
  `CreateDirectory` throw, and `StartupResilienceTests` uses the file, which is deterministic on every
  platform. This document uses the real-world cause instead, the one an operator actually meets.
- **`create` with `--read-only-data` gives the container its own key ring**, since a brand-new volume
  that cannot be written has none to share (`test-env.csx`'s note on `--read-only-data`). So no `keys/`
  directory exists or can be created, which is the state step 3 reads the pages in.
- **The data directory is configured with `--unset` and then `--env`**, so the profile's own
  `Quotinator__DataDir=/data` is removed rather than relying on the later `-e` winning.
- **Wait for `unhealthy`, not for a `503`.** The startup wait page answers `503` with
  `status=starting` until initialisation finishes, so a wait on the status code can return before the
  degraded state is settled. Step 1 polls the `status` field, the technique
  [`01`](01-seeding-backup-degraded-startup-and-reset-recovery.md) established for the same reason.
  Initialisation fails within a second here, since there is nothing to seed, but a wait that is right
  only because it happens to be fast is a guess.
- **No WAL sidecar state to pin.** No database file exists, so there is nothing for SQLite to replay.
## Explicitly not covered here

- **What the recovery routes offer.** This document proves the application says it is degraded, on
  `/health` and on its pages, instead of crashing. `backup/04` provokes an unwritable backup folder to
  assert the Reset path.
- **A file where the directory belongs.** That sabotage is
  `StartupResilienceTests.Startup_DataDirectoryCannotBeCreated_*`, in-process, where it is
  deterministic across platforms.
## Steps

### 1. Start with the data directory unobtainable, and confirm it degraded rather than died

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-10 --delete C:\repos\Quotinator\.claude\temp\qt-startup-10-out --create-directory C:\repos\Quotinator\.claude\temp\qt-startup-10
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-10 --port 18410 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-10 --read-only-data --unset Quotinator__DataDir --env Quotinator__DataDir=/data/quotinator --wait-listening
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:18410/api/v1/health --field status --in unhealthy,healthy --out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\health.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-10-out\health.json --equals status=unhealthy --not-empty reason
docker inspect -f '{{.State.Running}}' qt-startup-10
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-empty-directory C:\repos\Quotinator\.claude\temp\qt-startup-10
```

**Expected:** the `json` command exits `0`, printing `status = unhealthy` and the reason;
`docker inspect` prints `true`; and the `file` command exits `0`, the bind directory empty.

**`true` and `unhealthy` with a reason are the point of this document.** `true` is the never-crash
contract, for a failure that happened before Kestrel bound. `unhealthy` with a reason is the application
saying it is degraded. The empty bind directory confirms the mount really refused: a directory
that was created would mean the sabotage did not land.

**On failure:** a container that is not running means the configuration-time failure killed the process,
which is the defect this document exists to catch. `status=healthy`, or files in the bind directory, means
`/data` was writable, so every step below would assert against a healthy container: stop. `starting` or
`down` means the wait gave up after 180 seconds.

### 2. Confirm the OpenAPI surface answers and every database read is gated

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/openapi/v1.json --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/quotes --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/quotes/random --expect 503 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18410/api/v1/quotes/search?q=the" --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/conversations --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/notifications --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/masterdata/sources --expect 503 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/version --expect 503 --status
```

**Expected:** `200` from `/openapi/v1.json`, and `503` from every one of the seven endpoints.

**The spec is how the way out is discovered**, so a degraded container that stopped serving it would
leave the operator with no documented next step. The seven endpoints read the database, which does not
exist, so each refuses rather than answering from nothing.

**On failure:** a `200` with a body from any of the seven means an endpoint answered without a database,
and whatever it returned is not a result. A `500` means it reached the database and threw rather than
being gated.

### 3. Confirm the pages render, and say what is wrong

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/ --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\home.html
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/stats --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\stats.html
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/notifications --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\notifications.html
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/rest-api --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\rest-api.html
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/import-review --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\import-review.html
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/about --accept text/html --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-startup-10-out\about.html
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\home.html "The data directory cannot be written" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\stats.html "The data directory cannot be written" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\notifications.html "The data directory cannot be written" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\rest-api.html "The data directory cannot be written" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\import-review.html "The data directory cannot be written"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\home.html "They will be lost at the next restart" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\stats.html "They will be lost at the next restart" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\notifications.html "They will be lost at the next restart" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\rest-api.html "They will be lost at the next restart" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\import-review.html "They will be lost at the next restart" --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-10-out\about.html "They will be lost at the next restart"
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/health --expect 503 --status
```

**Expected:** `200` from all six pages. Both `file` commands exit `0`: the five interactive pages show the
reason, and all six say the keys will be lost at the next restart. `/health` still answers `503`. An
exception that escaped a page request would have answered `500`.

**The interactive pages need a key ring, and `keys/` cannot hold one here**, so the application keeps the
keys in memory. `/about` needs none, so it shows only the notice.

**On failure:** a `500` from the five while `/about` answers `200` means the pages have no key ring to use. A
page without the reason leaves the operator with nothing to act on. `200` from `/health` means the pages
rendering hid the fault.

### 4. Remove the sabotage, and confirm the container is healthy

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-startup-10 --port 18410 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-10 --unset Quotinator__DataDir --env Quotinator__DataDir=/data/quotinator
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/health --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/quotes --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/quotes/random --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18410/api/v1/quotes/search?q=the" --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/conversations --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/notifications --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/masterdata/sources --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18410/api/v1/version --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-file C:\repos\Quotinator\.claude\temp\qt-startup-10\quotinator\quotinatordata.db --expect-matches C:\repos\Quotinator\.claude\temp\qt-startup-10\quotinator\keys "*.xml" 1
```

**Expected:** the seven database reads gated while degraded each answer `200` here, which proves every one of them is a real endpoint rather than a path the gate refuses whatever it is. The container reaches healthy, `/health` answers `200`, and the `file` command exits `0`: the database was created, and the key ring is in the configured folder again.

**This is the positive control.** Every assertion above is about a degraded container, so without a
passing case this document would stay green against a build that degraded on everything. The same
configuration on a writable mount creates the directory and the database.

**On failure:** a `503` here means the degradation was not specific to the read-only mount, which makes
every assertion above worthless.
## Observed effect

**Measured 2026-12-23** against `quotinator:local` built from #454's branch (image `9c44eab00d51`), on .NET 11
(`aspnet:11.0`), every command run as written, one at a time.

The process stays up, `/health` answers `503 unhealthy` with the data-directory reason, *"The data directory
cannot be written. This usually means the volume is mounted read-only, or the container user lacks write
permission on it. Restore write access to the data directory and restart. A database Reset cannot resolve
this: it writes too."*, and the host directory stays empty. `/openapi/v1.json` answers `200` and all seven
database-reading endpoints answer `503`. All six pages answer `200`: the five interactive ones show the reason,
and all six say the keys will be lost at the next restart. With the mount writable, the same container's restart
answered `200` on `/health` and all seven reads, and created the database and one key file in the directory, which
is step 4's positive control.

The Reset's refusal in this state is not read by the steps.

## Canary

A build from the commit before [#326](https://github.com/DutchJaFO/Quotinator/issues/326)'s first code
change, under a distinct tag, run through step 1. #326 is what turned this failure into a degraded state,
so on that build the configuration-time `CreateDirectory` throws before Kestrel binds: step 1's
`docker inspect` reads `false` and nothing answers on the port.

Step 4 is the positive control inside every run: it removes the sabotage and reads `200`, so a build
that degraded unconditionally fails there.

**Where the canary has been run, 2026-10-31.** Against `c8322590`, the commit before #326, as `quotinator:canary-326`: nothing answered on the port, and `docker inspect` read `false` with exit code `139`. Against `e4078444`, the commit before #327, as `quotinator:canary-327`: step 1 read `unhealthy` with the data-directory reason, and step 2 read `200` from `/api/v1/version`.

**Step 3's canary, 2026-12-23.** Against a `4d2f0471` build, from before #454's fix, as `quotinator:canary-454`: the five interactive pages answered `500`, and `/about` answered `200` without the notice.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-10 --bind C:\repos\Quotinator\.claude\temp\qt-startup-10
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-10 --delete C:\repos\Quotinator\.claude\temp\qt-startup-10-out
```

**Expected:** the container is gone and the bind directory is removed, so the next run starts from
nothing.
