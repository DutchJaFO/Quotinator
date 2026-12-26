# Audit export, date-range discovery, and conflict-resolution data auto-purge

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #249

## Preconditions

**Beyond the profile.** This test runs **three containers of its own**, because each needs a different
configuration and a configuration is fixed at start: `qt-db-02-default` (`18302`) with auto-purge on,
`qt-db-02-noautopurge` (`20302`) with it off, and `qt-db-02-cap` (`19302`) with an export cap of one row.

**The content is this test's own.** The bundled files are off (`Quotinator__IncludeDefaultSources=false`),
and each container starts with the same two files in the imports folder of its own bind directory: one
quote, and the same quote with another text, with a manifest naming both. Loading them stores the quote and then changes it, which is
the audit activity the export and date-range steps read. The purge-on-import and scoped-clear steps import
further files of this test's own.

**The setting compared is `Quotinator__AutoPurgeUserImportActions`**, since these are user imports. It is
given to both containers, `true` and `false`, rather than one being left to a default.

## Determinism

- **Everything is read through the API**, so no step copies a database or stops a container to read
  one. The remaining import actions come from `GET /import/actions`, and the purge traces and change rows
  from `GET /admin/audit/export`, narrowed with `--where`.
- **The purge traces equal the number of batches the start loaded**, one per batch and one batch per file.
- **Nothing is held for review.** [The manifest](fixtures/audit-load-manifest.json) names the two files in
  order and sets `newest-wins`, so the second file's text is applied over the first.
- **Each configuration gets a fresh container with no prior data.** The auto-purge-off run in particular
  is meaningless against a database where the other already purged.
- **The purge-on-import step imports this test's own quotes**
  (`database-lifecycle/fixtures/audit-purge-purged.json` and `audit-purge-kept.json`), so each import is an
  Add with nothing to decide, and the two batches differ only in `purgeOnSuccess`.
- **The scoped-clear step imports the quote's first text again with `newest-wins`**, so applying it writes a
  real change row for the clear to leave alone.
- **The log is read before each container is removed.** Step 6 ends by uploading a malformed file, which
  makes the application throw, and finds that in the log: the positive control, showing that this build logs
  what it throws.

## Explicitly not covered here

**`Quotinator__AutoPurgeBundledImportActions`**, the same setting for the bundled files. It decides nothing
but which batches are purged, and `Quotinator.Core.Tests`' `DatabaseInitializerTests` holds that each of the
two settings governs its own.

## Steps

### 1. Start the first container on two files, with auto-purge on

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-db-02-out --delete C:\repos\Quotinator\.claude\temp\qt-db-02-default --delete C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge --delete C:\repos\Quotinator\.claude\temp\qt-db-02-cap --create-directory C:\repos\Quotinator\.claude\temp\qt-db-02-out
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy docs/automated-testing/database-lifecycle/fixtures/audit-load-manifest.json C:\repos\Quotinator\.claude\temp\qt-db-02-default\imports\manifest.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json C:\repos\Quotinator\.claude\temp\qt-db-02-default\imports\stored.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json C:\repos\Quotinator\.claude\temp\qt-db-02-default\imports\changed.json
dotnet script scripts/testing/test-env.csx -- create --name qt-db-02-default --port 18302 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-db-02-default --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=true
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\quote.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\quote.json --equals "quote=A different test text, which conflicts with the stored one."
```

**Expected:** every command exits `0`: the app reports healthy, and the quote holds the second file's text,
so both files were loaded, in order.

**On failure:** the audit activity every check below reads is produced by that load. Without it there is
nothing to export or date-range, and an empty result would read as an endpoint defect. Stop.

### 2. Discover the audit date range, with no key

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/date-range --no-key --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\range-seeded.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\range-seeded.json --not-empty earliestDate --not-empty latestDate
```

**Expected:** `200` with both dates set, from the load's own activity. Called with `--no-key`
deliberately: no `X-Api-Key` is required here, matching `GET /admin/audit`, and sending one would leave
that untested.

### 3. Export the audit trail as a downloaded file

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/export --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-seeded.json --headers-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-seeded-headers.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-seeded-headers.json --contains "Content-Disposition=attachment; filename=" --contains Content-Disposition=quotinator-audit-export- --contains Content-Disposition=.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-seeded.json --present entries.0 --present changes.0
```

**Expected:** every command exits `0`: the response is an attachment named
`quotinator-audit-export-….json`, and it holds both `entries` and `changes`.

### 4. Every batch's actions are purged, each leaving a trace

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18302/api/v1/import/actions?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-default.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-default.json --equals totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18302/api/v1/import/batches?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\batches.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\batches.json --equals totalCount=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-seeded.json --where entries:tableName=Import_Action --where entries:operation=Purged --length-equals-json entries=C:\repos\Quotinator\.claude\temp\qt-db-02-out\batches.json#totalCount
```

**Expected:** every command exits `0`: no import action remains, two batches were loaded, and the export
holds one `Purged` trace on `Import_Action` per batch, even though the actions themselves are gone.

**Step 5 is the positive control for the `0`**: the same files with auto-purge off leave actions to count.

**The traces are what distinguish *purged* from *never staged*,** since an empty action list is produced
by both.

### 5. The same files with auto-purge off keep their actions

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy docs/automated-testing/database-lifecycle/fixtures/audit-load-manifest.json C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge\imports\manifest.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge\imports\stored.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge\imports\changed.json
dotnet script scripts/testing/test-env.csx -- create --name qt-db-02-noautopurge --port 20302 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:20302/api/v1/import/actions?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-noautopurge.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-noautopurge.json --greater-than totalCount=0
dotnet script scripts/testing/http.csx -- --url http://localhost:20302/api/v1/admin/audit/export --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-noautopurge.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-noautopurge.json --where entries:tableName=Import_Action --where entries:operation=Purged --length-equals entries=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-noautopurge --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-02-noautopurge --bind C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge
```

**Expected:** every command exits `0`: actions remain and no purge trace was written, matching the
pre-#249 behaviour, and nothing was thrown.

**Step 4's trace count is this `0`'s positive control**, read through the same filter on the same kind of
export.

### 6. Reject an export above the row-count cap

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy docs/automated-testing/database-lifecycle/fixtures/audit-load-manifest.json C:\repos\Quotinator\.claude\temp\qt-db-02-cap\imports\manifest.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json C:\repos\Quotinator\.claude\temp\qt-db-02-cap\imports\stored.json --copy docs/automated-testing/import-and-staged-actions/fixtures/review-quote-conflict.json C:\repos\Quotinator\.claude\temp\qt-db-02-cap\imports\changed.json
dotnet script scripts/testing/test-env.csx -- create --name qt-db-02-cap --port 19302 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-db-02-cap --env Quotinator__IncludeDefaultSources=false --env Quotinator__AdminAuditExportMaxRows=1
dotnet script scripts/testing/http.csx -- --url http://localhost:19302/api/v1/admin/audit/export --expect 422 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-capped.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-capped.json --not-empty detail
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-cap --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:19302/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-cap --pattern "thrown: JsonReaderException" --at-least 1
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-02-cap --bind C:\repos\Quotinator\.claude\temp\qt-db-02-cap
```

**Expected:** every command exits `0`: the export is refused with a `detail`, never silently truncated, and
nothing was thrown until the malformed upload, which was. Step 3's export of the same files holds an entry
and a change, two rows at least, so the cap of one is exceeded.

### 7. An import with `purgeOnSuccess=true` cannot be reversed

```
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18302/api/v1/import?purgeOnSuccess=true" --file docs/automated-testing/database-lifecycle/fixtures/audit-purge-purged.json --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-purged.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-purged.json --not-empty batchId
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18302/api/v1/import/actions?batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-purged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-purged-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-purged-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-purged.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-purged.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18302/api/v1/import/actions/reverse?batchId={batchId}" --value batchId=C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-purged.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-db-02-out\reverse-purged-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-db-02-out\reverse-purged-url.txt --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-default --pattern "\[Runtime - Exception\]" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-default --mark C:\repos\Quotinator\.claude\temp\qt-db-02-out\after-reverse.mark
```

**Expected:** every command exits `0`: the import applies, its batch keeps no actions, reversing it, the
most recent batch, is refused `422` because there is nothing left to reverse, and the refusal throws
nothing ([ADR 022](../../architecture-decisions/022-exceptions-only-for-undetectable-conditions.md)).

**On failure:** an exception count above `0` means the refusal was reached by throwing
`ImportBatchStateException` for a condition the service had just checked, which ADR 022 forbids. That is
the bug [#404](https://github.com/DutchJaFO/Quotinator/issues/404) owns, converting it to a reported
refusal; [#475](https://github.com/DutchJaFO/Quotinator/issues/475) is why the one exception is counted
twice. Stop: do not run step 8.

The mark taken at the end lets step 10 assert that nothing throws after this point.

### 8. Positive control: the same import without the purge can be reversed

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18302/api/v1/import --file docs/automated-testing/database-lifecycle/fixtures/audit-purge-kept.json --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-kept.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18302/api/v1/import/actions?batchId={batchId}&pageSize=0" --value batchId=C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-kept.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-kept-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-kept-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-kept.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\actions-kept.json --greater-than totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18302/api/v1/import/actions/reverse?batchId={batchId}&preview=true" --value batchId=C:\repos\Quotinator\.claude\temp\qt-db-02-out\import-kept.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-db-02-out\reverse-kept-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-db-02-out\reverse-kept-url.txt --expect 200 --status
```

**Expected:** every command exits `0`: the batch keeps its actions, and a reversal of it previews as
possible. `preview=true` changes nothing.

**This is what makes step 7's `0` and `422` the purge's doing**: an identical import, differing only in
`purgeOnSuccess`, keeps its actions and can be reversed.

### 9. An unscoped clear empties both audit tables, leaving only its own trace

```
dotnet script scripts/testing/http.csx -- --method DELETE --url http://localhost:18302/api/v1/admin/audit --expect 204 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/export --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-cleared.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-cleared.json --length-equals entries=1 --equals entries.0.operation=Purged --length-equals changes=0
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/date-range --no-key --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\range-cleared.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\range-cleared.json --equals-field earliestDate=latestDate --equals-json earliestDate=C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-cleared.json#entries.0.performedAt
```

**Expected:** every command exits `0`: after the clear the export holds one entry, the clear's own
`Purged` trace, and no change rows; and the date range is that one entry's moment, not the load's
earlier activity.

**The unscoped clear empties `Audit_Change` too**, not only `Audit_Entry`: the defect T1 found was an
export and date range still showing data after a clear.

### 10. A table-scoped clear leaves `Audit_Change` untouched

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18302/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/export --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json --length-equals changes=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json --where entries:tableName=Import_Batch --present entries.0
dotnet script scripts/testing/http.csx -- --method DELETE --url "http://localhost:18302/api/v1/admin/audit?table=Import_Batch" --expect 204 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18302/api/v1/admin/audit/export --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-after-scoped.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-after-scoped.json --length-equals changes=1 --equals-json changes.0.id=C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json#changes.0.id --equals-json changes.0.occurredAt=C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json#changes.0.occurredAt --equals-json changes.0.oldValue=C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json#changes.0.oldValue --equals-json changes.0.newValue=C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-before-scoped.json#changes.0.newValue
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-02-out\export-after-scoped.json --where entries:tableName=Import_Batch --length-equals entries=1 --equals entries.0.operation=Purged
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-02-default --since-mark C:\repos\Quotinator\.claude\temp\qt-db-02-out\after-reverse.mark --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** every command exits `0`: the import, which gives the quote its first text back, writes one
change row and entries on `Import_Batch`; a clear scoped to `Import_Batch` replaces those entries with its own single `Purged`
trace on that table, as the unscoped clear does, and leaves the change row as it was, its id, moment and
values unchanged; and nothing has thrown since step 7.

**The non-empty before-readings are what make this an assertion at all.** Run straight after step 9 the
change list is empty, and "unchanged" then holds equally well when a scoped clear wrongly wipes the
table, which is how this step read until #339's full run. The `Import_Batch` entries going is the scoped
clear having done something, so its leaving `changes` alone is not a clear that did nothing.

**The clear is scoped to `Import_Batch` because that is where the import's entries are.** Applying the
conflict writes a change row for the quote but no `Audit_Entry` row on `Quotinator_Quote`, so the
earlier form's clear scoped to that table removed nothing, and could not have shown it did anything.

**The change row is compared field by field, not whole**, because the export does not read a row's
`dateCreated` from the table: `Sql.SystemChangeLog.SelectInRange` selects no `RecordBase` column, so the
field holds the moment of the export, and two exports of one unchanged row differ there.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: steps 1 to 6 passed, and step 7
failed at its exception count (#404), where the run stopped. **Steps 8 to 10 below are the reading of
2026-11-08**, on the bundled content and from before the stop rule, when a run still went on past the
failure:

| Step | Observed |
|---|---|
| 1 | the quote with the second file's text |
| 2 | `earliestDate = 2026-12-25T22:58:03.4583084`, `latestDate = 2026-12-25T22:58:03.9759118` |
| 3 | `attachment; filename="quotinator-audit-export-20261225225819.json"`; `10` entries and `3` changes |
| 4 | `0` remaining actions; `2` batches; `2` `Purged` traces on `Import_Action` |
| 5 | `4` remaining actions with auto-purge off; `0` traces; `0` exceptions |
| 6 | `422`, whose detail names `13` rows and the limit of `1`; `0` exceptions, and `1` after the malformed upload |
| 7 | the purged batch `0` actions, its reversal `422`; **`2` exception lines, expected `0`** |
| 8 | the kept batch `2` actions, its reversal previewed `200` |
| 9 | `204`; one entry, `Purged`, `0` changes; the date range one moment, `20:59:25.84`, equal to that entry's |
| 10 | `1` change row; two `Import_Batch` entries before the scoped clear, its own `Purged` trace after; the change row's id, moment and values unchanged; `0` exceptions since step 7 |

The header carries no row count; the export's own `entries` and `changes` are what is read.

**The conversion found three things the earlier form could not see**, because it printed figures rather
than asserting on them:

- **Step 7's refusal throws.** `ReverseBatchAsync` checks that the batch has no actions and then throws
  `ImportBatchStateException`, which reaches the response as `422` and is logged twice as a thrown
  exception. ADR 022 forbids throwing for a condition just checked;
  [#404](https://github.com/DutchJaFO/Quotinator/issues/404) and
  [#475](https://github.com/DutchJaFO/Quotinator/issues/475) own it, so step 7 fails on every build before #404.
- **The earlier scoped clear could not have done anything.** It cleared `Quotinator_Quote`, where the
  conflict import writes no `Audit_Entry` row at all, so "the change rows are unchanged" held whether or
  not a scoped clear works. Step 10 now clears `Import_Batch`, where the import's entries are.
- **The export does not report a row's stored `RecordBase` dates.** Neither export query selects
  `DateCreated`, `DateModified`, `DateDeleted` or `IsDeleted`, so every row's `dateCreated` is the moment
  of the export: one unchanged change row read twice differs there. Step 10 compares the change row field by field for that reason.

**The unscoped-clear behaviour was found live during T1**: date-range and export kept showing data
after a clear, because the endpoint had only ever cleared `Audit_Entry`, even though #249 treats both
tables as one combined concern everywhere else.

## Canary

**The purge half is controlled inside the run**, by steps 4 and 5, and 7 and 8. Steps 4 and 5 are the
same load with `Quotinator__AutoPurgeUserImportActions` the only difference: step 4 must read `0`
remaining actions and one trace per batch, step 5 more than `0` and no trace. Steps 7 and 8 are the same
import with `purgeOnSuccess` the only difference: one refuses its reversal, the other previews it. If
purging did nothing, each pair would read alike, and the document fails.

**The export half needs a pre-fix build.** Build the commit before
[#249](https://github.com/DutchJaFO/Quotinator/issues/249)'s first code change, under a distinct tag,
and run steps 2, 3 and 6 against it: the date-range and export endpoints do not exist there, so each
answers `404` rather than the header and the `422` cap this document asserts.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-02-default --bind C:\repos\Quotinator\.claude\temp\qt-db-02-default
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-02-noautopurge --bind C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-02-cap --bind C:\repos\Quotinator\.claude\temp\qt-db-02-cap
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-db-02-out --delete C:\repos\Quotinator\.claude\temp\qt-db-02-default --delete C:\repos\Quotinator\.claude\temp\qt-db-02-noautopurge --delete C:\repos\Quotinator\.claude\temp\qt-db-02-cap
```

**Expected:** the three containers and the four directories are gone.
