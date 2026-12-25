# A full backups folder is resolvable from inside the application

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #349, #348

## Preconditions

A normal run on a writable bind mount. The backups folder is filled to its ceiling with a real file inside
`backups/`, which is the same condition an installation reaches on its own after enough migrations and
resets. Only the final step restricts the filesystem, by mounting the same data directory read-only.

Both starts use `Quotinator__IncludeDefaultSources=false`: no step depends on what the database holds, so
it holds no quotes.

This is the one obstacle of the five that an operator can resolve without leaving the application, and
until #349 there was no way to do it: the remedy named an action with no route. The document exists to
prove the loop closes.

## Determinism

- **The ceiling, not the quota.** The filler is the whole of `MaxBackupStorageGb`, so any backup would
  pass the ceiling. Filling only past the 90% operating quota refuses nothing since #348: a backup there
  is still taken, from the reserve below the ceiling, and a warning raised instead.
- **`MaxBackupStorageGb` stays at its default 1 GB**, so the filler is sized from that. A smaller budget
  cannot be configured, since the setting is whole gigabytes.
- **One filler file, sparse.** `SetLength` allocates without writing a gigabyte of content, so the step is
  fast and does not depend on the host's write throughput.
- **The stored backup is readable from the host, and that is itself part of what this document
  proves.** It was not, on the first run: the connection that writes a backup was pooled, so its file
  handle survived disposal and the file stayed locked for the life of the process. The first version of
  this document worked around it by hashing inside the container and blamed the host filesystem; the
  cause was ours, and it is fixed at source (`Pooling=false` on the destination connection). Hashing
  from the host now is the check that the leak has not returned.
- **The download is saved byte for byte** (`http.csx --save`), since `--body-out` decodes a body as text
  and would corrupt a database file. It is then matched against the stored backups by content
  (`TestProbe file --expect-identical-in`), because the stored file's name is a timestamp known only at
  run time.
- **The read-only container throws, and is expected to.** The application finds out whether a directory
  can be written by writing a file in it, and that a backup cannot be removed by removing it: each logs an
  `IOException`. After a removal is asked for, refused or not, it re-checks the backup notifications, and on a read-only mount SQLite
  cannot open the database to update them: one `SqliteException`, logged once for each method it passes
  through. Step 7 allows those two types and no other, and the `IOException` lines are what show the log
  was read. The writable container's log is read in step 6, before the restart removes it.

## Steps

### 1. Create a healthy database

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-05 --delete C:\repos\Quotinator\.claude\temp\qt-backup-05-out --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-05\backups --create-directory C:\repos\Quotinator\.claude\temp\qt-backup-05-out
dotnet script scripts/testing/test-env.csx -- create --name qt-backup-05 --port 18385 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-05 --env Quotinator__IncludeDefaultSources=false
```

**Expected:** the environment reports healthy.

### 2. Confirm status says a backup is possible, and take one

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups/status --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-before.json --equals canBackUp=true --equals storage.usedBytes=0 --equals storage.reserveInUse=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18385/api/v1/admin/backups/create --expect 201 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\created.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\created.json --not-empty name --greater-than sizeBytes=0
```

**Expected:** status answers `200` and create `201 Created`, and both `json` commands exit `0`: a backup is
possible with nothing used and the reserve not in use, and the created backup has a name and a non-zero
size.

**This is the positive control for the refusals.** Steps 3 and 4 assert that a backup is refused, and a
build that refused every backup would satisfy both without this step.

**On failure:** if create refuses here the environment is not clean, and nothing below is measuring the
quota.

### 3. Fill the folder to its ceiling, and confirm status now says a backup is not possible

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --sparse C:\repos\Quotinator\.claude\temp\qt-backup-05\backups\filler.db 1073741824 --expect-length C:\repos\Quotinator\.claude\temp\qt-backup-05\backups\filler.db 1073741824
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups/status --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-full.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-full.json --equals canBackUp=false --equals obstacle=BudgetExceeded --equals storage.reserveInUse=true --length-equals remedies=3 --contains "remedies.0=GET /api/v1/admin/backups" --contains "remedies.0=DELETE /api/v1/admin/backups/{name}"
```

**Expected:** the filler is `1073741824` bytes, and the `json` command exits `0`: no backup is possible,
the obstacle is `BudgetExceeded`, the reserve is in use, and of three remedies the first names
`GET /api/v1/admin/backups` and `DELETE /api/v1/admin/backups/{name}`.

**On failure:** `canBackUp=true` here means the status endpoint is not measuring against the ceiling,
and step 4's refusal would be for some other reason.

### 4. Confirm a reset now refuses, naming the same obstacle

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18385/api/v1/admin/database/reset --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\reset-refused.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\reset-refused.json --equals backupObstacle=BudgetExceeded --contains "remedies.0=GET /api/v1/admin/backups" --contains "remedies.0=DELETE /api/v1/admin/backups/{name}"
```

**Expected:** `409`, and the `json` command exits `0`: the obstacle is `BudgetExceeded`, and the first
remedy names both endpoints.

**The remedy naming the endpoints is the assertion, not decoration.** #348 shipped this text describing an
action the operator had no way to perform; the point of this step is that it now tells them exactly which
call resolves it.

### 5. Apply the remedy through the endpoints, and confirm the reset then works

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list.json --equals totalCount=2 --contains items=filler.db
dotnet script scripts/testing/http.csx -- --method DELETE --url http://localhost:18385/api/v1/admin/backups/filler.db --expect 204 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups/status --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\status-after.json --equals canBackUp=true --equals storage.reserveInUse=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18385/api/v1/admin/database/reset --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\reset.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\reset.json --equals backup.outcome=Succeeded --present backup.name
```

**Expected:** the list reports two files, the filler among them; the delete returns `204`; status returns
to a backup being possible with the reserve not in use; and the reset returns `200`, naming the backup it
took.

**This closes the loop the issue was filed for:** the obstacle was reached, the message named a remedy,
the remedy was performed through the API alone with no filesystem access, and the action that had refused
now succeeds.

### 6. Confirm the download returns the backup byte for byte

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list-after.json --length-equals items=2 --equals-json items.0.name=C:\repos\Quotinator\.claude\temp\qt-backup-05-out\reset.json#backup.name
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18385/api/v1/admin/backups/{name}/content" --value name=C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list-after.json#items.0.name --out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\content-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\content-url.txt --expect 200 --save C:\repos\Quotinator\.claude\temp\qt-backup-05-out\downloaded.db
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-identical-in C:\repos\Quotinator\.claude\temp\qt-backup-05-out\downloaded.db C:\repos\Quotinator\.claude\temp\qt-backup-05\backups
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-05 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18385/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-05 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** the list holds the two backups, the reset's first; the download answers `200`, and the
`file` command exits `0`, naming the stored backup the download is identical to. Nothing threw in any step
so far, until the malformed upload, which is the positive control for that count.

**Two assertions in one.** A match says the download is byte for byte. Reading the *stored* files from the
host at all says no handle is still held on them: the leak that made an immediate download fail with an
unhandled `500` in T1. A check that cannot open a stored file is that leak returning, not a test problem.

**On failure:** a downloaded backup that does not match the stored file is not a restore point, whatever
the status code said.

### 7. Confirm a removal the filesystem refuses says so, rather than failing raw

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-backup-05 --port 18385 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-backup-05 --read-only-data --env Quotinator__IncludeDefaultSources=false --wait-listening
dotnet script scripts/testing/http.csx -- --url http://localhost:18385/api/v1/admin/backups --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list-read-only.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18385/api/v1/admin/backups/{name}" --value name=C:\repos\Quotinator\.claude\temp\qt-backup-05-out\list-read-only.json#items.0.name --out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\delete-url.txt
dotnet script scripts/testing/http.csx -- --method DELETE --url-file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\delete-url.txt --expect 409 --body-out C:\repos\Quotinator\.claude\temp\qt-backup-05-out\delete-refused.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-backup-05-out\delete-refused.json --contains "detail=could not be removed" --contains detail=read-only
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-05 --pattern "thrown: (?!IOException|SqliteException)" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-05 --pattern "\[Runtime - Exception\] \S+ not handled" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-backup-05 --pattern "thrown: IOException" --at-least 1
```

**Expected:** the listing still answers `200` on the read-only mount, and the removal answers `409` with a
detail saying the backup exists but could not be removed, and naming a read-only data directory as a
cause. Nothing but `IOException` and `SqliteException` was thrown in this container, `IOException` at least
once, and nothing went unhandled.

**On failure:** a type other than those two is something no part of this step should cause. Read it with
`docker logs qt-backup-05` before the cleanup removes it.

**This is the case the endpoint is most likely to meet in anger:** a read-only mount is what degrades
startup in the first place, and removing old backups is what the operator is then told to do. The
listing still answers on the same mount, so the operator can see what is there even while unable to
remove it.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup passed.
A fresh install reports a backup possible with `0` bytes used; `create` answers `201` with a backup of
`458,752` bytes. With the 1 GB filler in place the status reads `BudgetExceeded`, reserve in use, three
remedies, the first naming the list and delete endpoints, and a reset answers `409` with the same obstacle
and remedy. Listing shows both files; deleting the filler answers `204`, status recovers, and the reset
answers `200`. The downloaded backup, also `458,752` bytes, is identical to the stored backup the reset took,
read from the host. Nothing was thrown up to there before the malformed upload. On a read-only mount the
listing still answers and the removal answers `409`, naming the read-only data directory; that container
logged `7` `thrown: IOException` lines, no type but that and `SqliteException`, and nothing unhandled.

The two stored backups carry different version numbers in their names, one from `create` and one from the
reset, for the same database: see the Knowledgebase entry
[*Two backups of the same database show different version numbers*](../../knowledgebase/two-backups-of-one-database-show-different-versions.md).

**The first pass, on 2026-08-29, found two application defects, both fixed since.** `DELETE` against a
read-only data directory answered an unhandled `500`, because `File.Delete` threw and nothing caught it:
that is step 7's subject. And downloading a backup created moments earlier answered an unhandled `500`,
found in T1: `Microsoft.Data.Sqlite` pools connections by default, so the connection that wrote a backup
kept its file open for the life of the process. That one is invisible inside a Linux container, where an
open handle blocks neither a second open nor an unlink, which is why step 6 reads the stored files from
the host.

## Canary

Build the commit before [#349](https://github.com/DutchJaFO/Quotinator/issues/349)'s first code
change, under a distinct tag, and run steps 2 to 7 against it.

Steps 5, 6 and 7 must answer `404`. Listing, deleting and downloading a backup are the endpoints #349
added, and this document's title is the claim they establish: that a full folder can be resolved from
inside the application instead of by reaching into the volume. Without them the only remedy is a shell
on the host, which is the state #349 ended.

Steps 2 to 4 belong to [#348](https://github.com/DutchJaFO/Quotinator/issues/348) and are expected to
pass on that build. They are the control: the folder genuinely reached its ceiling and the reset
genuinely refused, so the `404`s in steps 5 to 7 are about the missing remedy rather than about a
container that never got into the state.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-backup-05 --bind C:\repos\Quotinator\.claude\temp\qt-backup-05
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-backup-05 --delete C:\repos\Quotinator\.claude\temp\qt-backup-05-out
```

**Expected:** the container and both directories are gone.
