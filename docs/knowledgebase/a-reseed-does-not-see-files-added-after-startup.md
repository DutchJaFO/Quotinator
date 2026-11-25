# A file added to imports is not loaded by a reseed until the container restarts

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha, the only version measured
**GitHub issue:** [#513](https://github.com/DutchJaFO/Quotinator/issues/513)

## Symptom

A content file, and a `manifest.json` naming it, are placed in `{dataDir}/imports/` while the application is running.
`GET /api/v1/admin/database/seed/preview` then answers:

```
{"files":[],"reports":[]}
```

and `POST /api/v1/admin/database/reseed`, or a notification's reseed option, loads nothing from the new file.

## Does it prevent the app or API from functioning?

**No.** The application and everything already loaded keep working. Only the new file is not read.

## Cause

The list of files a seed reads is built once, when the application starts, by scanning the bundled sources folder and
`{dataDir}/imports/`. The seed preview, the reseed and a notification's reseed options all reuse that list, so a file
added or a manifest edited after startup is not part of it.

## Remedy

Restart the container: the next start scans `imports/` again and lists the file, and a reseed then loads it. Nothing is
lost by waiting. No new issue should be filed for this: #513 covers it.

## Notes

Seen 2026-11-25 during #503's T2 runs. This entry goes when #513 is fixed.
