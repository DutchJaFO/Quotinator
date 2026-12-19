# A request with an id that is not a valid id answers 404, as if the record did not exist

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha, the only version measured
**GitHub issue:** [#544](https://github.com/DutchJaFO/Quotinator/issues/544)

## Symptom

A request whose path or `batchId` carries something that is not an id, `GET /api/v1/masterdata/sources/not-a-guid`
for example, answers `404` with the same message as an id that names no record, such as "No import batch exists with
that id."

## Does it prevent the app or API from functioning?

**No.** No content is read or changed. What it costs is a misleading answer: every other invalid input parameter
answers `422`, so a mistyped id reads as a missing record rather than as bad input.

## Cause

These routes check whether the id parses, and answer a value that does not with their not-found response rather than
as invalid input.

## Remedy

Check that the id is a UUID such as `3f2b6c1e-8d4a-4f7b-9c2e-1a5d6e7f8a9b`. A `404` for a well-formed id does mean
the record does not exist. No new issue should be filed for this: #544 covers it.

## Notes

Found 2026-12-19 from reading the code while planning #469, not yet measured on a running container. #469 makes
`POST /api/v1/import/actions/apply` answer a malformed `batchId` with `422`; #544 takes every other route.
