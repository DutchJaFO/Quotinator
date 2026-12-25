# A reset refuses when its volume has no room for a backup, instead of wiping behind a 200

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #348, #490

## Preconditions

**Beyond the profile.** The data directory is a **tmpfs with a hard size ceiling** rather than a volume
or a bind mount, so the space available to a backup is a property of the test rather than of whatever the
host happens to have free. The ceiling is deliberately roomy: the test seeds into it normally, then fills
the space it does not want, computing that from what it measures rather than from a figure written here.
The container starts with `Quotinator__IncludeDefaultSources=false`, so every quote it holds is one this
document imports: the sentinel, and a file of 1,000 that
[`slow-import.csx`](../../../scripts/testing/slow-import.csx) writes to give the database its size.

**The room is measured on the volume itself.** Until #490 the application measured the root file system
of the container rather than the volume mounted at `/data`, about a terabyte free, so no pre-flight could
refuse here and the copy met the real limit instead: this document was then titled *the disk fills during
the backup*. Since #490 the room is measured on the mount, so the pre-flight refuses before any copy
starts. **The Reset's own check needs no room** (ADR 028, since 2026-11-16: a `-wal` holding data is
applied in memory), so it passes on this sound database whatever the write-ahead log holds, and only the
backup is refused.

## Determinism

- **The room is measured, not calibrated.** The condition is that the volume has less room than the
  copy needs, and the test establishes it by measuring: it reads the free space and the database's own
  size, then writes a filler leaving half the database's size free. Whatever the database's size, the
  free space left is always half of what a copy costs. The tmpfs ceiling is only "comfortably larger than
  a seed", not a calibrated value, and nothing below asserts a byte count.
- **This replaces two figures that went stale twice** (2026-09-28). The ceiling had been calibrated so a
  seed just fitted and a copy just did not, and both halves of that drifted: a copy stopped being smaller
  than its source, because this database no longer carries free pages for SQLite to skip, and the free
  space swung by megabytes with the size of the write-ahead log, reading 3,352 KB and 3,272 KB on two
  successive runs of the same image. Each drift was caught only by a reader noticing a stale number, which
  is exactly what a derived value removes.
- **A copy costs what the database costs**, so leaving half of it free is half a copy short.
- **The half left free must still hold a new, empty database.** A Reset builds one beside the old file
  before replacing it, so step 6's Reset needs that room even without a backup. The 1,000 imported quotes
  make the database many times the size of an empty one; with the sentinel alone, half the database was
  224 KB, and that Reset answered `500` on SQLite's *database or disk is full*, leaving the old database
  as it was (2026-12-25).
- **tmpfs, not a bind mount.** A bind mount inherits the host filesystem's free space, which no test can
  control; filling a real disk to provoke this would be both slow and hostile to the machine running it.
- **The data does not survive the container**, which is acceptable here only because this test never
  restarts. A scenario needing its database across a restart must not use this flag.
- **The test's own quote is read before and after.** The failure this guards against reported success
  while destroying data, so "it refused" is not enough on its own: the data has to still be there. The
  [sentinel quote](../startup-and-degradation/fixtures/sentinel-quote.json) is in no bundled file, so
  nothing here depends on what the bundled sources hold.
- **The fill is [`fill-volume.csx`](../../../scripts/testing/fill-volume.csx)**, which reads the free space
  and the database's size inside the container, writes the filler, and reads the free space again, so the
  derivation above is one command, and it fails when the fill did not take.
- **The container is not stopped before the log is read.** Stopping logs exceptions of its own.

## Explicitly not covered here

- **A disk that fills after the pre-flight passed** (`DiskFilledDuringBackup`): this filler can no longer
  provoke it, because the pre-flight now sees the same limit the copy meets. Provoking it needs another
  writer filling the volume during the copy, which no step here controls.
- **A volume with too little room for even an empty database.** What a Reset confirmed with
  `allowNoBackup=true` answers there is not asserted by any document.

## Steps

### 1. Seed into a size-capped data directory, and store the test's own quote

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-03-out --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-03-out
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-03 --port 18383 --image quotinator:local --tmpfs-data 64m --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/slow-import.csx -- --out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\large.json --quotes 1000
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/import --method POST --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\large.json --expect 200 --status --timeout 120
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/import --method POST --file docs/automated-testing/startup-and-degradation/fixtures/sentinel-quote.json --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\sentinel-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\sentinel-before.json --equals source="Quotinator Test Harness"
```

**Expected:** the environment reports healthy, both imports and the quote answer `200`, and the `json`
command exits `0`: the sentinel is stored and readable by its id.

**On failure:** a start that cannot complete is not this test's subject. If it ever outgrows the ceiling,
raise it: no assertion below depends on its value.

### 2. Leave less room than a copy needs, measured rather than assumed

```
dotnet script scripts/testing/fill-volume.csx -- --container qt-backup-03 --file /data/quotinatordata.db
```

**Expected:** the command exits `0`, printing `roomForACopy=False`.

**Nothing here is a figure this document chose.** A copy costs what the database costs, so leaving half
of that free is always half a copy short, whatever the database has grown to. The two sizes printed are
evidence, not the gate: the gate is `roomForACopy`.

**On failure:** exit code `1` with `roomForACopy=True` means the fill did not take, and the backup below
would succeed, so the test would pass without ever reaching its own condition.

### 3. Attempt a reset, which must refuse

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18383/api/v1/admin/database/reset --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset.json --equals backupObstacle=InsufficientDiskSpace
```

**Expected:** `409`, and the `json` command exits `0` on `InsufficientDiskSpace`.

**On failure:** a `200` is the exact regression this document exists to catch. See Observed effect.
`DiskFilledDuringBackup` means the pre-flight measured the wrong file system again and the copy met the
limit instead, the defect #490 fixed. A `500` means the failure escaped unhandled instead of being
reported.

### 4. Confirm the test's own quote is still there

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\sentinel-after-refusal.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\sentinel-after-refusal.json --equals source="Quotinator Test Harness"
```

**Expected:** `200`, and the `json` command exits `0`: the sentinel is unchanged.

**On failure:** a `404` means the reset ran despite refusing: the database was destroyed, with no restore
point. This assertion is the substantive one; step 3's status code alone
would not catch it.

### 5. Give it room back, and confirm a reset then works

```
docker exec qt-backup-03 rm /data/filler.bin
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18383/api/v1/admin/database/reset --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-with-room.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-with-room.json --equals backup.outcome=Succeeded --present backup.name
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 404 --status
```

**Expected:** the reset answers `200` with `backup.outcome = Succeeded` and the backup's name, and the
sentinel now answers `404`: this time the reset ran and took its backup, which is what separates step 4's
`200` from a sentinel that would have survived anything.

**The remedy is applied to the same container**, so the only thing that changed between the refusal and
the success is the space the filler was occupying. A second container at a different ceiling would have
left the size of the mount as another difference, and this step exists to rule every other difference out.

**The positive control, and the remedy.** Steps 3 and 4 assert a refusal and untouched data; both would
hold against a build that refused every reset. Removing the filler must make the same call succeed, which
is also what proves the refusal's first remedy, to free disk space on the volume, is real advice.

**On failure:** a `409` with the filler gone means the refusal is not caused by the space at all, and this
document's whole premise is wrong. Investigate rather than giving it more room until it passes.

### 6. Fill it again, and confirm a Reset proceeds without a backup once the operator confirms

Both files are imported again and the volume filled again, measured against the rebuilt database, so the
Reset has something to remove and again no room for a backup.

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/import --method POST --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\large.json --expect 200 --status --timeout 120
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/import --method POST --file docs/automated-testing/startup-and-degradation/fixtures/sentinel-quote.json --expect 200 --status
dotnet script scripts/testing/fill-volume.csx -- --container qt-backup-03 --file /data/quotinatordata.db
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18383/api/v1/admin/database/reset --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-refilled.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-refilled.json --equals backupObstacle=InsufficientDiskSpace --contains "remedies=allowNoBackup"
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18383/api/v1/admin/database/reset?allowNoBackup=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-override.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-03-out\reset-override.json --equals quotes=0 --equals backup.outcome=Skipped --equals backup.obstacle=InsufficientDiskSpace --absent backup.name
dotnet script scripts/testing/http.csx -- --url http://localhost:18383/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 404 --status
```

**Expected:** both imports answer `200`; the fill exits `0` with `roomForACopy=False`; the Reset without
the override answers `409` on `InsufficientDiskSpace`, naming `allowNoBackup` among its remedies; with it,
the Reset answers `200` with no quotes, `backup.outcome = Skipped` naming `InsufficientDiskSpace`, and no
backup name; and the sentinel answers `404`.

**This is the confirmation the refusal asks for.** With no room there can be no backup, so the Reset
refuses and says so, and `allowNoBackup=true` is the operator confirming they accept none. The refusal is
repeated here, against the database this step refilled around, so the override is the only difference
between the `409` and the `200`.

**On failure:** a `409` with the override means the confirmation does not reach a Reset that has no room.
A `500` with it means the room left does not hold a new, empty database: see Determinism.
`backup.outcome = Succeeded` means a backup was written to a volume this step had just shown to be full,
so the fill did not hold. `SetAside` naming the Storage layer means the check stopped for want of room
again, the defect #490 removed when it moved the check into memory. A sentinel answering `200` means the
Reset reported success and replaced nothing.

### 7. None of it threw

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-03 --pattern "\[Runtime - Exception\]" --exactly 0
docker exec qt-backup-03 rm /data/filler.bin
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18383/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-03 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`: both refusals are outcomes, not exceptions. The malformed upload is
the positive control for the zero count, sent with the filler gone so that a full volume cannot be what
refuses it.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup
passed. The fills left 4,092 KB against an 8,184 KB database, and 4,076 KB against 8,156 KB
(`roomForACopy=False`). The Reset answered `409` on `InsufficientDiskSpace` both times, the second naming
`allowNoBackup` among its remedies, and the sentinel was still there after the first. With the filler
removed the same container's Reset answered `200`, `backup.outcome = Succeeded`, and the sentinel answered
`404`. With the override the refilled Reset answered `200`, `quotes = 0`, `backup.outcome = Skipped`
naming `InsufficientDiskSpace` and no backup name, and the sentinel answered `404`. Nothing threw, and the
malformed upload logged `1` `JsonReaderException`.

**On `2fd67742`, 2026-11-17, step 6 failed**: the Reset with the override answered `409`.
The pre-flight refused only when no space at all was free, so with some room but less than the database
it said a backup could be taken, the override never applied, and the backup attempt, which weighs the
room against the database's size, refused. Step 3's `409` had come from the attempt, not the pre-flight.
`272fa048` makes the pre-flight weigh the same thing. The mismatch had been hidden while the room was
measured on the wrong file system, about a terabyte free, where neither check could fire.

**Measured 2026-08-28** against `quotinator:local`, and this document exists because the first
measurement found something worse than the bug it was written for.

**Before the fix**, this exact scenario returned **`200 OK`**. The log showed
`[Database - Backup] backing up v5 → …` with no completion line, the backup file on disk was exactly the
1,380,352 bytes that had been free, truncated, and the reset went on to rebuild the database regardless.
The Reset's rebuild had taken the backup result and read only its path, never whether it succeeded.

So the operator would have been told their reset worked, with their data gone and the only restore point
an unusable fragment. That is strictly worse than the unhandled `500` #348 set out to remove, because it
looks like success.

**After #348's fix** the same call answered `409` with `backupObstacle: DiskFilledDuringBackup`, the quotes
unchanged. Since #482 a failed copy also deletes the file it was writing, so no fragment is left, and since
#490 the pre-flight refuses first, with the obstacle step 3 asserts.

## Canary

Build `4cfe1006`, the commit before step 8 of
[#348](https://github.com/DutchJaFO/Quotinator/issues/348)'s plan, as `quotinator:canary348`, and run
steps 2 to 4 against it.

Step 3 must answer `200` and step 4 must then find the quotes gone. That pair is the defect this
document's title names: the backup failed for want of room, the reset carried on regardless, and the
caller was told it had succeeded. A `409` naming `DiskFilledDuringBackup` is what #348 added.

**Step 2 is the precondition that makes the rest meaningful, and it is measured rather than assumed.**
`roomForACopy=False` is established from the actual free space and the actual database size, so a run
where the cap turned out to be generous enough fails there instead of silently testing nothing.

Remove the container, image and worktree afterwards.

**The #490 canary.** Build `9b59f414`, the commit before the room was measured on the volume, as
`quotinator:canary-490-space`, and run steps 1 to 3. Step 3's `json` command must fail on
`backupObstacle`: that build cannot see the volume is full, so the Reset either answers `409` with
`DiskFilledDuringBackup`, the backup's copy meeting the limit, or `200`, the check's own copy failing and the
healthy file set aside, depending on what the write-ahead log holds. Either is the defect.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-03
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-03-out
```

**Expected:** the container and the output directory are gone.
