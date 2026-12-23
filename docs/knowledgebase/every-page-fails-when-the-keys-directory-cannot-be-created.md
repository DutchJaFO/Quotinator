# Every page shows an error, or says its keys will be lost, while /health says the data directory cannot be written

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha onwards; the pages answer `500` only on 1.9.0-alpha builds without #454
**GitHub issue:** #454, #455, #332

## Symptom

`/api/v1/health` answers `503`:

```
{"status":"unhealthy","reason":"The data directory cannot be written. This usually means the volume is mounted read-only, or the container user lacks write permission on it. Restore write access to the data directory and restart. A database Reset cannot resolve this: it writes too."}
```

The pages show that reason, and every page carries this line:

```
The keys that protect open pages are kept in memory, because their folder cannot be used. They will be lost at the next restart.
```

The log carries this warning once, at startup:

```
[DataProtection] /data/keys cannot be created or written: new keys are kept in memory and will not survive a restart
```

**On a 1.9.0-alpha build without #454**, every page except `/about` answers `500` instead, and the log carries, once
per page request:

```
Microsoft.AspNetCore.DataProtection.KeyManagement.KeyRingProvider[{ Id: 48, Name: "ErrorOccurredWhileReadingKeyRing" }] An error occurred while reading the key ring.
```

## Does it prevent the app or API from functioning?

**Yes.** The application is degraded: every endpoint that reads the database answers `503`. The pages, the API
reference at `/scalar/v1` and the spec at `/openapi/v1.json` still answer.

## Cause

The `keys/` folder inside the data directory, where the key ring the pages depend on is kept, could not
be created or written at startup. Three causes produce it:

- **A file named `keys` occupies the path** in the data directory, so no folder can be created there.
  The rest of the data directory may be perfectly writable, and the database may be healthy; the
  `/health` reason still names the data directory as a whole.
- **The whole data directory cannot be written or created**, for example a volume mounted read-only, or
  a configured data directory below a read-only mount.
- **The `keys` folder exists but cannot be written**, for example a separate read-only mount at `keys/`,
  or a folder whose permissions deny the container user. The rest of the data directory may be writable.

If the folder still holds keys that can be read, the application goes on using them, and the line about lost keys
appears only once it has had to make a new one.

## Remedy

Look at the data directory from outside the container.

- **If a file named `keys` is there**, remove it (or move it aside), then restart. The application
  creates the folder and its key ring itself.
- **If the `keys` folder exists**, give the container user write access to it (or remount it writable),
  then restart.
- **Otherwise**, restore write access to the data directory: remount the volume writable, or correct
  the container user's permissions on it, then restart.

A database Reset does not help with any of these causes. With the first cause it runs, and can even turn
`/health` healthy, but the keys stay in memory, and the pages keep saying so, until the `keys` path is free and
the application has been restarted.

## If the folder cannot be made writable

The pages work without it, but `/health` stays `503` and the database endpoints stay closed. In plain Docker, a
memory-backed mount over the folder avoids that: `docker run ... -v <data>:/data --tmpfs /data/keys ...`. The
application sees a writable `keys/` and starts healthy. This is not available in the Home Assistant add-on, whose
mounts the supervisor decides; its `tmpfs` option covers `/tmp` only.

**What keys in memory cost.** They are lost on every restart. Measured on 2026-12-23: every page still answered
after a restart, and a browser tab left open across it went on working. A browser that still holds an old cookie logs
one pair of errors on its first page and is then given a fresh cookie; see
[An antiforgery token could not be decrypted](antiforgery-token-could-not-be-decrypted.md). Prefer fixing the
folder.

## Notes

Found by #327's `startup-and-degradation/10` and `11` (2026-10-23). #454 made the pages render in this state; #455
tracks the reason naming the keys folder rather than the data directory, and a Reset no longer clearing the fault.
[#332](https://github.com/DutchJaFO/Quotinator/issues/332) plans a configurable keys location with a writable
fallback, so the keys can survive a restart when the preferred location cannot be written.
