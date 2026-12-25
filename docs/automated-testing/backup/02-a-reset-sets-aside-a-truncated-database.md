# A reset sets aside a truncated database, not only an unrecognisable one

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #482, #348, #327

## Preconditions

**Beyond the profile.** A database the application created is cut to half its length while no container
runs: a genuine SQLite file with a valid header and missing pages, which is what an interrupted
write or a filled disk actually leaves behind. Both starts use `Quotinator__IncludeDefaultSources=false`:
no step depends on what the database holds, so it holds no quotes.

**Why this is its own document rather than a second case inside
[`01`](01-a-reset-sets-aside-a-database-it-cannot-read.md)** (developer decision, 2026-08-27): a
truncated database and a file that is not a database are different faults reaching SQLite through
different code paths, and each has a variable its own `Determinism` has to pin. Folding them together
would let one pass on the other's behalf. It matters more since #482: a truncated file's first page
still reads, so only a check that reads every page tells it apart from a healthy one.

## Determinism

- **Half the file, not a fixed byte count.** The database's size moves between releases; a literal length
  would silently stop truncating anything once the file became shorter than it.
- **The container is stopped cleanly before it is removed**, with `docker stop`. SQLite then folds the
  `-wal` into the main file and removes it, so the file that is cut is the whole database. `destroy` alone
  is `docker rm -f`, a kill: on `quotinator:canary-482` it left a main file of one 4,096-byte page with
  everything else in the `-wal`, and half of that page is no longer a damaged database but an empty one
  (2026-12-25).
- **The cut is refused while a `-wal` is there**, for the same reason: what it holds would be lost, or
  would let SQLite open the database anyway.
- **A copy of the truncated file is kept outside the data directory**, so step 5 can recognise the
  set-aside file by its content; its name carries a timestamp no step can predict.
- **The second start waits for *listening*, then polls `status`**, since degrading is the expected outcome
  and the startup wait page answers `503` too.
- **The damaged file throws, and is expected to.** SQLite reports missing pages by failing, so each check
  of the file logs one handled `SqliteException`: the second start's, and the first Reset's. Step 8
  counts those two and allows nothing else.
- **The log is read before the container is removed**, in step 2 for the first one and in step 8 for the
  second. Removing a container removes its log.

## Steps

### 1. Create a healthy database

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-02 --delete C:\repos\Quotinator\.claude\temp\qt-backup-02-out --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-02 --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-02-out
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-02 --port 18382 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-02 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18382/api/v1/health --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-02-out\health-seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-02-out\health-seeded.json --equals status=healthy
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-file C:\repos\Quotinator\.claude\temp\qt-backup-02\quotinatordata.db
```

**Expected:** every command exits `0`: the application reports `healthy`, and `quotinatordata.db` is a file.

**On failure:** a fresh start that cannot reach healthy is not this test's subject. Stop.

### 2. Stop and remove the container, and cut the database in half

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-02 --pattern "\[Runtime - Exception\]" --exactly 0
docker stop -t 15 qt-backup-02
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-02 --bind C:\repos\Quotinator\.claude\temp\qt-backup-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-absent C:\repos\Quotinator\.claude\temp\qt-backup-02\quotinatordata.db-wal --truncate-half C:\repos\Quotinator\.claude\temp\qt-backup-02\quotinatordata.db --copy C:\repos\Quotinator\.claude\temp\qt-backup-02\quotinatordata.db C:\repos\Quotinator\.claude\temp\qt-backup-02-out\original.db
```

**Expected:** nothing threw in the first container, the `docker stop` prints its name, and the `file`
command exits `0`: no `-wal` is left, and the length is printed before and after the cut. The sizes are
evidence, not the gate: step 3 fails if the cut did not take.

**On failure:** a `-wal` present means the stop was not clean, and the main file is not the whole database.
Start again from step 1.

### 3. Start the current build and confirm it degrades

```
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-02 --port 18382 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-02 --env Quotinator__IncludeDefaultSources=false --wait-listening
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:18382/api/v1/health --field status --in unhealthy,healthy --out C:\repos\Quotinator\.claude\temp\qt-backup-02-out\health.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-02-out\health.json --equals status=unhealthy
```

**Expected:** the `json` command exits `0` on `status = unhealthy`.

**On failure:** `healthy` means the truncation did not take. Re-run from step 1.

### 4. Reset, and confirm the application recovers

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18382/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18382/api/v1/health --expect 200 --status
```

**Expected:** `200` from the Reset, and `200` from `/health` after it.

**On failure:** a `409` with obstacle `SourceUnreadable` is the refusal #482 removed. A `200` followed by
an unhealthy `/health` means the Reset ran without replacing the file.

### 5. Confirm the file was set aside, and no backup was made of it

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-02\backups\unreadable "*.db" 1 --expect-identical-in C:\repos\Quotinator\.claude\temp\qt-backup-02-out\original.db C:\repos\Quotinator\.claude\temp\qt-backup-02\backups\unreadable --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-02\backups "*.db" 0
```

**Expected:** the command exits `0`: exactly one file in `backups/unreadable/`, byte for byte the truncated
file, and no file in `backups/` itself.

**This is the case a weaker check would get wrong.** The truncated file's header and first page are
intact, so a Reset that only opened the file would judge it readable and copy it into `backups/` as a
backup. Restoring that would put the damaged database back.

**On failure:** a file in `backups/` itself means a damaged file was kept as a backup.

### 6. Read the notification that says so

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18382/api/v1/notifications --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-02-out\notifications.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-02-out\notifications.json --where items:metadataKind=unreadabledatabasesetaside --length-equals items=1 --contains items.0.body="Pages layer was Failed"
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-backup-02-out\notifications.json "to the .{1,8}unreadable.{1,8} folder inside the backups folder"
```

**Expected:** exactly one notification of that kind, saying that the check's Pages layer failed, and that
the file is in the `unreadable` folder. The folder is matched with the words around it, because the file's
own name holds *unreadable* too.

**On failure:** another layer means the file was refused for something other than its missing pages. No
notification means the operator was not told what was set aside.

### 7. Reset the now-healthy database, the positive control

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18382/api/v1/admin/database/reset --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-02\backups "*.db" 1 --expect-match-count C:\repos\Quotinator\.claude\temp\qt-backup-02\backups\unreadable "*.db" 1 --expect-identical-in C:\repos\Quotinator\.claude\temp\qt-backup-02-out\original.db C:\repos\Quotinator\.claude\temp\qt-backup-02\backups\unreadable
dotnet script scripts/testing/http.csx -- --url http://localhost:18382/api/v1/health --expect 200 --status
```

**Expected:** the Reset answers `200`, one backup is now in `backups/`, the reserved folder still holds only
the file step 5 found, and `/health` stays `200`.

**The positive control.** A readable database is backed up and never set aside, so steps 4 to 6 are about
the truncation and nothing else.

### 8. Only the damaged file threw

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-02 --pattern "\[Runtime - Exception\] \S+ handled: SqliteException" --exactly 2
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-02 --pattern "thrown: (?!SqliteException)" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-02 --pattern "\[Runtime - Exception\] \S+ not handled" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18382/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-02 --pattern "thrown: (?!SqliteException)" --at-least 1
```

**Expected:** every command exits `0`: the two checks of the damaged file each handled one
`SqliteException`, no other type was thrown and nothing went unhandled. The malformed upload is the
positive control: the pattern that found nothing finds its exception.

**On failure:** a count prints a number only. Read the types with `docker logs qt-backup-02` before the
cleanup removes them.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`, the database truncated from
458,752 to 229,376 bytes: every step and the cleanup passed.

The start degrades to `unhealthy`, and the Reset answers `200` with `/health` back at `200`. The truncated
file is moved to `backups/unreadable/quotinatordata_unreadable_20261225T223019388Z.db`, byte-identical to the
truncated original, with no backup of it in `backups/`. The notification has the same title as in
[`01`](01-a-reset-sets-aside-a-database-it-cannot-read.md), naming this file, and its body says the check's
Pages layer was Failed: a truncated file is told apart from a readable one by the same check, not by a
second path, and the notification names the layer that showed it.

The control Reset of the rebuilt database took its own backup and left the set-aside file where it was. The
log held two handled `SqliteException`s, *database disk image is malformed*, both from the Pages layer: one
at the start and one at the first Reset. Nothing else was thrown before the malformed upload.

## Canary

Build `69800a23`, the commit before #482's first commit, as `quotinator:canary-482`, shared with `backup/01`,
and run steps 1 to 4. Steps 1 to 3 are the control and read the same on both builds: the file is half its
original length and the start degrades. Step 4's Reset must answer `409`, and its `/health` `503`. The step
prints status codes only; the obstacle behind the `409` is `SourceUnreadable`, read in the 2026-11-09 run
below.

**Where the canary has been run, 2026-12-25.** Against `69800a23`, on the converted steps: steps 1 to 3
passed, the cut being from 458,752 to 229,376 bytes there too, and step 4's Reset answered `409` and
`/health` `503`.

**Run 2026-11-09** against `69800a23`, with bundled content: steps 1 to 3 passed, and step 4 answered `409`
with `backupObstacle=SourceUnreadable`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-02 --bind C:\repos\Quotinator\.claude\temp\qt-backup-02
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-02 --delete C:\repos\Quotinator\.claude\temp\qt-backup-02-out
```

**Expected:** the container and both directories are gone.
