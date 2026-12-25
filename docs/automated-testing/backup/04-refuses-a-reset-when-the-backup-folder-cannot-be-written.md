# A reset refuses when the backup folder cannot be written, and stops re-offering the override

**Smoke:** no
**Environment:** Constrained
**Deterministic:** yes
**Traces to:** #348

## Preconditions

**Beyond the profile.** The data directory is mounted read-only (`--read-only-data`) **after** a normal
run, with `backups/` already inside it. Both halves matter: the folder must already exist, because
this test is about a folder that exists and cannot be written to, which is a different fault from one
that cannot be created, and has a different member of the outcome enum.

Every start uses `Quotinator__IncludeDefaultSources=false`, so the only quote the database holds is the
[sentinel](../startup-and-degradation/fixtures/sentinel-quote.json) this document imports.

## Determinism

- **`backups/` must exist before the read-only run.** Without it, `Directory.CreateDirectory` fails and
  the outcome is `DestinationDirectoryNotWritable`, a different member, covered by a unit test. The
  application creates the folder with its first backup, and nothing here takes one before the read-only
  run, so step 1's first command creates it.
- **The sentinel is read once the mount is writable again.** The read-only start is degraded and answers
  `503` for quotes, so whether the refused Resets left the data alone is read in step 4, before the Reset
  that succeeds.
- **The read-only container throws, and is expected to.** The application finds out whether a directory
  can be written by writing a file in it, so each probe logs an `IOException`. The Reset with the override
  is refused inside the rebuild, by a `DatabaseResetRefusedException` that becomes the `409`; step 2's
  Reset is refused before that, without one. Step 3 therefore allows those two types and no other, and the
  `IOException` lines are what show the log was read. One exception logs more than one `thrown:` line, so
  the refusal is counted by its single `handled:` line.
- **`--read-only-data`, not `--read-only`.** The root filesystem being unwritable is
  [`startup-and-degradation/04`](../startup-and-degradation/04-migration-replay-under-restricted-write.md)'s
  subject and the application survives it by design.
- **The database must already be migrated.** A read-only mount *plus* a pending migration degrades at
  startup before a reset can be attempted, and that is
  [`startup-and-degradation/05`](../startup-and-degradation/05-degraded-pages-survive-a-migration-failure.md).
  Here the same image seeds and then re-enters, so nothing is pending.
- **Two calls, deliberately.** The second repeats the first *with* the override, because the assertion
  is about what the response says the second time.

## Steps

### 1. Start a healthy database with `backups/` beside it, and store the test's own quote

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-04 --delete C:\repos\Quotinator\.claude\temp\qt-backup-04-out --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-04\backups --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-04-out
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-04 --port 18384 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-04 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18384/api/v1/import --method POST --file docs/automated-testing/startup-and-degradation/fixtures/sentinel-quote.json --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-directory C:\repos\Quotinator\.claude\temp\qt-backup-04\backups
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** the environment reports healthy, the import answers `200`, and both TestProbe commands exit
`0`: `backups/` exists, and nothing threw. Step 4 holds the control for the count.

**On failure:** if `backups/` is absent the next step tests the wrong member entirely. A failed import
leaves step 4 nothing to look for. Stop on either.

### 2. Re-enter with the data directory read-only, and attempt a reset

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-04 --port 18384 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-04 --read-only-data --env Quotinator__IncludeDefaultSources=false --wait-listening
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18384/api/v1/admin/database/reset --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset.json --equals backupObstacle=DestinationFileNotWritable --length-equals remedies=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset.json "allowNoBackup"
```

**Expected:** `409`, and both TestProbe commands exit `0`: obstacle `DestinationFileNotWritable`, two
remedies, one of them naming `allowNoBackup`.

The override *is* offered here, correctly: at this point nothing has disproved it.

**On failure:** `DestinationDirectoryNotWritable` means `backups/` was not present after all. Re-run
from step 1. A `500` means the refusal is not reached.

### 3. Take the offered override, and read what comes back

```
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18384/api/v1/admin/database/reset?allowNoBackup=true" --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset-override.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset-override.json --equals resetObstacle=DataDirectoryNotWritable --absent backupObstacle --length-equals remedies=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset-override.json "remedies" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset-override.json "allowNoBackup" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-backup-04-out\reset-override.json "cannot be read"
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "thrown: (?!IOException|DatabaseResetRefusedException)" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "\[Runtime - Exception\] \S+ handled: DatabaseResetRefusedException" --exactly 1
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "\[Runtime - Exception\] \S+ not handled" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "thrown: IOException" --at-least 1
```

**Expected:** `409` again, since the override cannot help: the data directory the reset itself must
write to is the thing that is read-only. The override takes the Reset past its backup, so what stops it
now is named as itself: `resetObstacle=DataDirectoryNotWritable`, no `backupObstacle`, one remedy, no
mention of `allowNoBackup`, and nothing claiming the database cannot be read. Before #348's step 29 the
override never got past the backup, and this answered `backupObstacle=DestinationFileNotWritable`.

The four `log` commands exit `0`: over this container's start and both refusals, nothing was thrown
beyond the write probes' `IOException` and the one refusal, which was handled, and nothing went
unhandled.

**This is the assertion that matters, and step 2 is its control.** The first response offered a remedy;
the caller took it; it failed. Offering it again would send the operator round the same loop, which is
worse than offering nothing. The same read that found `allowNoBackup` in step 2 finds it absent here, and
one remedy confirms removing it left something actionable behind rather than an empty list.

**On failure:** `allowNoBackup` in the response means the guidance has regressed to repeating advice the
request itself just disproved. A `backupObstacle` means the override is again stopped by the Reset's own
backup rather than taking effect (#348 step 29). *Cannot be read* means the refusal describes a readable
database as unreadable. A failed `log` count prints a number only: read the types with
`docker logs qt-backup-04` before the cleanup removes them.

### 4. Remount writable, confirm nothing was lost, and that a reset then works

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-04 --port 18384 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-04 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18384/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-04-out\sentinel.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-04-out\sentinel.json --equals source="Quotinator Test Harness"
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18384/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18384/api/v1/quotes/5e7a1c3d-9b2f-4e6a-8d0c-b1f2a3e4c5d6 --expect 404 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18384/api/v1/health --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18384/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-04 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** healthy, with the sentinel still there: neither refused Reset touched the data. The Reset
then answers `200`, the sentinel `404`, and `/health` still `200`. Nothing threw, until the malformed
upload, which is the positive control for this count and step 1's.

**The positive control for the refusals.** Steps 2 and 3 both assert one, so both would hold against a
build that refused every reset. The same data directory, mounted without the read-only flag, must
succeed. It is also the proof that restoring write access and retrying the Reset, the one remedy left
standing after step 3, actually resolves the condition.

**On failure:** a `409` here means the refusal has nothing to do with the mount being read-only, and
steps 2 and 3 prove nothing about it. A sentinel answering `404` before the Reset means a Reset that
reported a refusal had replaced the database.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup
passed.

The first attempt answers `409` with `DestinationFileNotWritable` and two remedies: restore write
access, or retry with the override. The second attempt, using that override, answers `409` again,
titled *Reset refused: the database could not be replaced*, with `resetObstacle=DataDirectoryNotWritable`
and no `backupObstacle`. Its detail says the data directory cannot be written, so the new database can
be neither built nor put in place of the old one, and that nothing was moved or changed. Its one remedy
is to restore write access and retry; the disproved option is gone. The read-only container logged `16`
`thrown: IOException` lines, all from write probes, and one handled `DatabaseResetRefusedException`.
Remounted writable, the sentinel was still there; the same directory's reset then answered `200` and the
sentinel `404`, after which `/health` still read `200`. Neither writable container threw anything before
the malformed upload.

**Measured 2026-11-08**, against `ea9bd594`, before step 29: the second attempt answered
`backupObstacle=DestinationFileNotWritable` with the same one remedy. The override never got past the
Reset's own backup then, so the backup folder was blamed instead of the data directory.

This scenario also found a defect in the pre-flight itself. `Directory.CreateDirectory` on a directory
that already exists is a no-op that succeeds happily on a read-only mount, so the check reported ready
and the reset failed later with `SQLite Error 14` inside the table drop, an unhandled `500`. The check
now writes and deletes a zero-byte probe file, which is the only way to answer the question it claims to
answer.

## Canary

Build `4cfe1006`, the commit before step 8 of
[#348](https://github.com/DutchJaFO/Quotinator/issues/348)'s plan, as `quotinator:canary348`, and run
steps 2 and 3 against it.

Step 2 must fail to report `409` with `obstacle=DestinationFileNotWritable`: an unwritable backup
folder had no refusal of its own before #348. Record whether that build answers `500` or proceeds with
the reset, since the two say different things about what was at risk.

Step 3 is the half this document adds beyond its siblings, and it is where the second reading matters.
The override is offered, taken, and must still be refused, because the directory the reset itself needs
is the one that cannot be written. A build that accepted the override here would have wiped the
database on the strength of an option that could not work.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-04 --bind C:\repos\Quotinator\.claude\temp\qt-backup-04
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-04 --delete C:\repos\Quotinator\.claude\temp\qt-backup-04-out
```

**Expected:** the container and both directories are gone.
