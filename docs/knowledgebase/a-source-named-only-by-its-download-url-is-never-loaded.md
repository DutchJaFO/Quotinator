# A source added to the imports manifest by its download URL alone is never loaded

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha, the only version measured
**GitHub issue:** [#543](https://github.com/DutchJaFO/Quotinator/issues/543)

## Symptom

A source listed in `{dataDir}/imports/manifest.json` with a `downloadUrl`, but with no copy of its file in
`{dataDir}/imports/`, is never downloaded and never loaded. `POST /api/v1/admin/sources/refresh` lists no result for
it, and no log line names the file.

## Does it prevent the app or API from functioning?

**No.** Everything else loads and is served. What it costs is the content of that one source, which never arrives.

## Cause

The manifest is read before anything is downloaded, and an entry whose file is not already there is left out at that
point, so the download that would have produced the file is never attempted.

## Remedy

Place a copy of the file in `{dataDir}/imports/` under the name the manifest gives it. With
`Quotinator__AutoUpdateSources=true` the application then refreshes it from the `downloadUrl` as it does any other
downloadable source. No new issue should be filed for this: #543 covers it.

## Notes

Found 2026-12-19 from reading the code while planning #462, not yet measured on a running container.
