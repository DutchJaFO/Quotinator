# Knowledgebase entries

Operator-facing answers: what a message means, whether it costs anything, and what to do about it. The
code protocol, the area list and the allocation rules live in [`../knowledgebase.md`](../knowledgebase.md);
this folder holds the content.

New entries start from [`entry-template.md`](entry-template.md). Entry codes are not allocated yet:
per `knowledgebase.md`'s bootstrapping rule, entries come first and codes are assigned during the sweep
[#333](https://github.com/DutchJaFO/Quotinator/issues/333) performs.

| Entry | Prevents functioning? | Affected versions |
|---|---|---|
| [An antiforgery token could not be decrypted](antiforgery-token-could-not-be-decrypted.md) | No | 1.9.0-alpha onwards |
| [A cancelled socket or transport connection](transport-connection-cancelled-during-a-request.md) | No | 1.9.0-alpha onwards |
| [An uploaded file is rejected as invalid JSON](uploaded-file-is-rejected-as-invalid-json.md) | No | up to 1.9.0-alpha |
| [Repeated "a suitable constructor could not be located" at startup](repeated-suitable-constructor-exceptions-at-startup.md) | No | 1.9.0-alpha only |
| [A quote id that worked before an upgrade answers 404](a-quote-id-stops-working-after-an-upgrade.md) | No | upgrades from 1.8.2 or earlier |
| [Content was not loaded, or a migration did not run, because no backup could be taken](no-backup-could-be-taken.md) | Yes, when a migration was refused | 1.9.0-alpha onwards |
| [Backups have reached their quota](backups-have-reached-their-quota.md) | No | 1.9.0-alpha onwards |
| [Every database count reads 0 after a startup problem](degraded-startup-shows-every-count-as-zero.md) | No | 1.9.0-alpha onwards |
| [Two backups of the same database show different version numbers](two-backups-of-one-database-show-different-versions.md) | No | v1.8.0 through 1.9.0-alpha |
| [A correction that only changes capitalisation does not take effect](a-casing-correction-cannot-be-made.md) | No | 1.8.0 onwards |
| [Every page shows an error, or says its keys will be lost, while /health says the data directory cannot be written](every-page-fails-when-the-keys-directory-cannot-be-created.md) | Yes | 1.9.0-alpha onwards |
| [Startup reports that the database file is damaged or cannot be opened](the-database-file-cannot-be-read.md) | Yes | 1.9.0-alpha onwards |
| [Startup reports that the database's schema does not match the one its recorded version defines](the-schema-does-not-match-its-recorded-version.md) | Yes | 1.9.0-alpha onwards |
| [A test environment reports it was removed, but docker could not remove it](a-test-environment-reports-removal-that-did-not-happen.md) | No | test tooling, not the application |
| [/version reports old counts after an import](version-counts-are-stale-after-an-import.md) | No | 1.9.0-alpha, the only version measured |
| [A file added to imports is not loaded by a reseed until the container restarts](a-reseed-does-not-see-files-added-after-startup.md) | No | 1.9.0-alpha, the only version measured |
| [A quote's date is missing after an import that reported success](a-quote-date-is-lost-when-its-source-is-declared-without-one.md) | No | 1.9.0-alpha, the only version measured |
| [The database is empty after a Reset from a notification or the degraded page, and no notification says so](a-reset-from-a-notification-leaves-no-reseed-recommendation.md) | No | 1.9.0-alpha, the only version measured |
| [The review list is empty, but a file is waiting for review](an-unknown-status-on-import-actions-answers-200.md) | No | 1.9.0-alpha, the only version measured |
| [The log shows the same exception thrown several times](one-exception-is-logged-as-thrown-several-times.md) | No | 1.9.0-alpha, the only version measured |
| [A notification's metadata mixes field-name styles, and shows a number for its reason](notification-metadata-field-names-differ-by-kind.md) | No | 1.9.0-alpha, the only version measured |
| [The notification raised by a Reset names no application version](a-reset-notification-names-no-app-version.md) | No | 1.9.0-alpha, the only version measured |
| [A reseed loaded nothing, and the notification recommending it closed as if it had worked](a-reseed-recommendation-does-not-say-what-it-would-load.md) | No | 1.9.0-alpha, the only version measured |
| [Notifications written at the same moment are listed out of order](notifications-written-together-list-out-of-order.md) | No | 1.9.0-alpha, the only version measured |
| [The audit export gives every row the export's own moment as its creation date](audit-export-dates-are-the-export-moment.md) | No | 1.9.0-alpha, the only version measured |
| [In the audit export, an imported change's old value is text that has to be decoded twice](imported-changes-are-recorded-in-different-forms.md) | No | 1.9.0-alpha, the only version measured |
| [An expanded file breakdown in the startup popup is cut off on the right](an-expanded-popup-row-is-cut-off-on-the-right.md) | No | 1.9.0-alpha, the only version measured |
| [Two "A task was canceled" errors appear about three minutes after a page was closed](two-task-cancelled-exceptions-three-minutes-after-a-page-closes.md) | No | 1.9.0-alpha, the only version measured |
| [A page capture starts a fresh browser because the page produced no frames](a-page-capture-stops-producing-frames.md) | No | test tooling, not the application |
| [A source added to the imports manifest by its download URL alone is never loaded](a-source-named-only-by-its-download-url-is-never-loaded.md) | No | 1.9.0-alpha, the only version measured |
| [A request with an id that is not a valid id answers 404, as if the record did not exist](a-malformed-id-answers-404.md) | No | 1.9.0-alpha, the only version measured |
| [Files named quotinatordata.db-wal and quotinatordata.db-shm appear beside the database](database-wal-and-shm-files-beside-the-database.md) | No | all |
| [The what's-new notification could not be seeded, after a reset](whats-new-notification-fails-to-seed-after-a-reset.md) | No | 1.9.0-alpha onwards |
| [Generating conflict rules answers 500 for a source](generating-conflict-rules-answers-500.md) | Yes, for that endpoint | 1.9.0-alpha onwards |
| [A dialog fills almost the whole window on a tall screen](a-dialog-fills-almost-the-whole-window.md) | No | 1.9.0-alpha onwards |
| [Quotes come back after a restart, although the database was reset](a-reset-is-undone-by-the-next-restart.md) | No | 1.9.0-alpha onwards |
| [Startup reports that there is not enough free space to check the database](the-database-could-not-be-checked.md) | Yes | 1.9.0-alpha onwards |
| [A source refresh test fails when GitHub does not answer](a-source-refresh-test-fails-when-github-does-not-answer.md) | No | test suite, not the application |
| [Applying an import batch answers 200, but nothing was imported](applying-a-batch-that-does-not-exist-answers-200.md) | No | 1.9.0-alpha, the only version measured |
| [A restore or build reports "Failed to load prune package data"](restore-reports-failed-to-load-prune-package-data.md) | No | building with a .NET 11 SDK, not the application |
