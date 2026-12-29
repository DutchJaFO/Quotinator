# #454: The pages render when the configured key ring cannot be used

**Status:** In progress (T2)
**GitHub issue:** #454
**Tiers required:** T1, T2
**Depends on:** none. Blocks #503, #327, #455 and #456. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Wait for the release, then `checklist.md` → *Released*.** Every step but the closing one, step 12, is done, and
every Verification row is ✅. T2 passed on 2026-12-23 with one excepted failure, owned by #548 (step 10).

---

## What this changes

The issue body covers it. When `keys/` cannot be created or written, every page except `/about` answers a bare
`500`. After this issue those pages render in their degraded form, with the reason, on a key ring kept in memory.
`/health` stays `503 unhealthy`, and every page says that the keys will not survive a restart.

---

## Scope changes

**`startup-and-degradation/10`, `11` and `13` do not count exceptions in the log**, though the issue's table asked them
to check that none escapes. Each page's `200` shows that none escaped that request, and
`Startup_KeysDirectoryCannotBeCreated_NoExceptionEscapesAPageRequest` holds the rest. Step 7 gives the reason. The
issue's table is changed to say the same.

---

## Cross-check against the authoritative sources

Done 2026-12-23, per `process.md` → Planning, step 3.

### Issues

#326, #327, #332, #336, #455, #456 and #503 were read, and all are open.

- **#332 and #336** (milestone v1.9.0): #454 does not wait for either; its own body says so. #332's requirement 10
  plans a chain for the keys *location*: a configuration option, `{dataDir}/keys`, then a writable fallback
  location. This issue builds only the last resort, for when no location can be used. The option and the
  alternative location stay #332's.
- **#455**: the reason naming `keys/`, and a Reset not clearing the fault. Not touched here: the pages show the
  data-directory reason `/health` gives today. Decision C keeps this issue's notice independent of that defect.
- **#456**: what the degraded page offers. Not touched here.
- **#326** decided that no fallback was introduced there. The comment in `Program.cs` that records it is replaced in step 5.

### ADRs

- **ADR 022**: no exception escapes a request, and a caught exception is logged. Row 3 holds the first; step 4
  logs any failure to read the existing keys.
- **ADR 029**: a failing T2 step blocks this issue, and #454 is why `import-and-staged-actions/20` step 9 blocks #503.
- **ADR 026**: not involved. The notice is composed from state at render time, and no notification is stored.
- **ADR 010**: every script and measurement is C#.

### `CLAUDE.md`, *DataProtection keys*

The rule says not to revert to `UseEphemeralDataProtectionProvider`, and calls itself an unexamined default. The
fallback does not use it, for the reason in decision B. The issue requires the rule to say what the application now
does, and the measurements below to be kept for the ADR that follows #332 and #336.

### ASP.NET Core

- Microsoft's *Key management extensibility* page documents a replaceable key store: `IXmlRepository`, set through
  `KeyManagementOptions.XmlRepository`. It must be thread-safe and must treat the XML as opaque.
- *Default settings* says that with keys held only in the process, all of them are lost when it stops. Keys live 90
  days and are replaced automatically, so a ring that cannot be written fails later even when it can be read now.
- From the source at `v11.0.1`: `FileSystemXmlRepository.GetAllElements` calls `Directory.Create()` first, so an
  uncreatable folder fails every read. It also refuses to return a partial set, because an unreadable file may be a
  revocation. The framework's own `EphemeralXmlRepository` is `internal`.

### The code, as it stands

- `Program.cs:265-286` creates `keysDir`, records `DataDirectoryNotWritableReason` if it cannot be created or
  written, and calls `PersistKeysToFileSystem(keysDir)` regardless. The write probe is skipped once the data
  directory has failed, so nothing there answers *can the key ring be used* on its own.
- `/`, `/stats`, `/notifications`, `/rest-api` and `/import-review` are `InteractiveServer`, and show the reason
  through `StartupErrorModal` or `DegradedDatabaseBanner`. `/about` is static and shows none.
- `StartupSummaryLogger` prints `DataProtection: {KeysDir}` whether or not the folder is in use.
- `StartupResilienceTests` already has a factory for each fault: `FactoryWithKeysDirectoryBlocked`,
  `FactoryWithDataDirectoryPathOccupiedByAFile` and `FactoryWithKeysDirectoryNotWritable`.

---

## Measurements

Taken 2026-12-23 against `quotinator:local` (`40a9ead95709`, built from `4d2f0471`). The fallback was the same image
plus a throwaway assembly that replaced `KeyManagementOptions.XmlRepository`; it is not in the repository. Containers
were started with `docker run`, not `test-env.csx`, because the fallback needed its own image and environment.

### The three faults

| Fault | Today | With an in-memory ring |
|---|---|---|
| The data directory cannot be created | `/`, `/stats`, `/notifications`, `/rest-api`, `/import-review`: `500` | all five `200`, with the reason |
| `keys/` is a file | the same five: `500` | all five `200`, with the reason |
| `keys/` is empty and mounted read-only | the same five: `500` | all five `200`, with the reason |

`/about` answered `200` and `/health` `503 unhealthy` in all six runs. This completes the issue's table, which had
not read `/rest-api` and `/import-review` for the second and third fault.

With `keys/` a file and the ring in memory, the startup modal's **Continue** opened `/rest-api` in a browser, so the
interactive circuit works. With the data directory uncreatable, the six page reads logged no exception.

With the read-only mount removed, the unmodified image started healthy on the same data directory and wrote one key
file to `keys/`.

### What losing the ring costs

The container with `keys/` as a file was restarted, which discarded its ring:

- Every page answered `200` again, and a browser tab left open across the restart showed the working page.
- A request with a cookie from before the restart answered `200`. The log carried handled `CryptographicException`
  and `AntiforgeryValidationException` lines at `Error`, and none at `Critical`.

### A ring that can be read but not written

A data directory holding a valid key file was mounted read-only, and sent a cookie that key had protected:

| Key ring | Pages | The old cookie |
|---|---|---|
| Today's, reading `keys/` | `200` | accepted, no exception |
| In memory, starting empty | `200` | not decrypted: an exception pair logged, a new cookie issued |
| In memory, starting with the keys in `keys/` | `200` | accepted, no exception |

---

## Decisions

### A. The fallback key ring ships, and the static page does not

**Settled by measurement, under the developer's decision of 2026-11-01**: the fallback is tried first, and the
static page ships only if it does not succeed. It succeeded for all three faults.

### B. An in-memory `IXmlRepository` that starts with the keys it can read

**Settled by measurement.** When the key folder cannot be created or written, `KeyManagementOptions.XmlRepository`
becomes a repository that keeps new keys in memory and starts with whatever `keys/` already holds.

Rejected:

- **An empty ring, which is also what `UseEphemeralDataProtectionProvider` gives**: with a readable `keys/` it
  discards keys that work today, as the last table shows.
- **A temporary folder**: it needs another writable location, which a read-only root filesystem does not offer, and
  choosing an alternative location is #332's.
- **Keeping today's ring whenever `keys/` is readable**: it fails once the current key nears expiry and a new one
  cannot be stored.

If the existing keys cannot all be read, none are used, since the unreadable file may be a revocation. That is the
framework's own rule.

### C. The notice stands on every page

**Answered by the developer, 2026-12-23.** One line in the shared layout, so all six pages carry it, `/about`
included. It does not depend on `DatabaseHealthState`, which a successful Reset clears while the keys are still only
in memory (#455).

It shows once a key exists only in memory, not merely because the fallback is active. With a readable `keys/` that
holds a usable key, nothing would be lost at a restart, and the notice would be false. On `/`, the startup modal
covers it until **Continue**, which leads to a page that shows it.

---

## Steps

### 1. Measure the fallback, and answer decision C

**Status:** ✅ Done 2026-12-23. *Measurements* and *Decisions* hold the result.

### 2. Add the touched C# files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done 2026-12-23. The five existing files were already in both lists; the three new ones were added.

`.editorconfig`, both lists, each file not already there: `Program.cs`, `StartupSummaryLogger.cs`,
`src/Quotinator.Api/Logging/LogMessages.cs`, the new files of steps 4 and 6, and every test file of step 3.

### 3. Write the failing tests

**Status:** ✅ Done 2026-12-23. Against stubs that compile and change nothing (an empty repository that is not used, the
strings of step 6, and a banner parameter that is ignored), 38 cases failed, each on its own assertion. Of the new
cases, five passed: the two controls named below, both `GetAllElements_FolderMissing_ReturnsNone` rows, and the banner
row for a folder in use. Their mutations are recorded in step 8.

In `StartupResilienceTests`, red against the current code. Each page test runs `/`, `/stats`, `/notifications`,
`/rest-api` and `/import-review` as data rows:

- `Startup_KeysDirectoryCannotBeCreated_BlazorPagesRenderDegradedUiRatherThan500`
- `Startup_DataDirectoryCannotBeCreated_BlazorPagesRenderDegradedUiRatherThan500`
- `Startup_KeysDirectoryNotWritable_BlazorPagesRenderDegradedUiRatherThan500`
- `Startup_KeysDirectoryCannotBeCreated_PagesShowTheReason`: the page contains the reason `/health` gives.
- `Startup_KeysDirectoryCannotBeCreated_NoExceptionEscapesAPageRequest`: a capturing
  `ILogger<UnhandledRequestExceptionHandler>`, registered in the test host, receives nothing.
- `Startup_KeysDirectoryCannotBeCreated_EveryPageSaysTheKeysWillNotSurviveARestart`: also `/about`, compared with
  the string from `UI.en-GB.json`.
- `Startup_KeysDirectoryCannotBeCreated_TheNoticeOutlivesTheHealthState`: after `DatabaseHealthState.MarkHealthy()`
  on the running host, `/about` still carries the notice.

Controls that pass before and after, each proven by a mutation recorded here:

- `Startup_KeysDirectoryCannotBeCreated_HealthStaysUnhealthy`: `503` before and after the pages are read.
- `Startup_HealthyKeysDirectory_UsesTheConfiguredLocation`: a key file is in `keys/`, and no page carries the notice.

Beside the new repository, `InMemoryKeyRepositoryTests`:

- `GetAllElements_ExistingKeysReadable_ReturnsThem`
- `GetAllElements_OneExistingKeyUnreadable_ReturnsNone`
- `GetAllElements_FolderMissing_ReturnsNone`
- `StoreElement_KeepsTheKeyAndReportsItUnsaved`
- `HasUnsavedKeys_OnlyExistingKeys_IsFalse`

In `StartupSummaryLoggerTests`, `LogReady_KeysKeptInMemory_BannerSaysSo`, with the existing banner tests as its control.

### 4. The in-memory key repository

**Status:** ✅ Done 2026-12-23.

`src/Quotinator.Api/KeyRing/InMemoryKeyRepository.cs`, an `IXmlRepository`:

- It reads the `*.xml` files in the configured folder once, when created. A missing folder gives none. A read failure
  gives none and is logged with its exception.
- It returns copies and locks around its list, as the framework's in-memory repository does.
- `HasUnsavedKeys` is true once `StoreElement` has been called.

### 5. Choose the key ring at startup

**Status:** ✅ Done 2026-12-23.

In `Program.cs`:

- One value answers whether `keysDir` can be created and written, whatever happened to the data directory. If it
  cannot, `dataDirectoryFailure` is recorded as today, so `/health` and its reason do not change.
- If it can, `PersistKeysToFileSystem(keysDir)` as now. If it cannot, `InMemoryKeyRepository`, registered as a
  singleton and set through `KeyManagementOptions`.
- The choice is made once per start, so the configured folder is used again after the fault is removed and the
  application restarted.
- A `[DataProtection]` warning says the keys are in memory and will not survive a restart, and the closing banner's
  `DataProtection:` line says so instead of naming a folder that is not in use.
- The comment stating that no fallback exists is replaced.

### 6. The notice

**Status:** ✅ Done 2026-12-23.

- `Components/Controls/UnsavedKeysNotice.razor` with its code-behind, in `MainLayout` above the page body. It
  renders nothing unless `HasUnsavedKeys` is true.
- One key in `UI.en-GB.json`, `UI.nl.json` and `UI.de.json`. English: *"The keys that protect open pages are kept in
  memory, because their folder cannot be used. They will be lost at the next restart."*

### 7. Update the documents

**Status:** ✅ Done 2026-12-23; each T2 document's *Observed effect* took step 10's reading, with the exceptions that step names. Also
edited: `docs/automated-testing/README.md`, whose `--read-only-data` entry said a new volume has no key ring at all.

- **`startup-and-degradation/10`, `11` and `13`**: a step while degraded that reads the five pages, expects `200`
  with the reason and the notice, and reads `/about` for the notice. They do not count exceptions in the log, though
  the issue asks for it: the suite allows no new log read, and a zero count needs a positive control these runs do not
  have. A `200` shows that no exception escaped that request, and row 3's unit test holds the rest. After the
  restart, `10` and `11` check for a key file in the configured folder, as `13` already does. Their statements that the pages fail, and that #454 owns it, go.
- **`startup-and-degradation/05`**: its *Determinism* says every page answers `500` without a readable key ring,
  which stops being true.
- **`notifications-and-changelog/13`** step 9: `/notifications` is expected to answer `200`, not to keep its `500`.
  Step 7a converts the document.
- **`import-and-staged-actions/20`** step 9: not edited here. #503 changes it to expect `200`; step 10 runs it.
- **`CLAUDE.md`**, *DataProtection keys*: what the application does when `keys/` cannot be used, with a link to
  *Measurements* here. The open question stays open for the ADR after #332 and #336.
- **`docs/knowledgebase/every-page-fails-when-the-keys-directory-cannot-be-created.md`**: the pages render, the
  in-memory ring is built in, and what a restart costs is now measured.
- **`docs/docker.md`**: what happens when the volume cannot be written.
- **`docs/vocabulary.md`**: *key ring*, if it is not there.

### 7a. Convert `notifications-and-changelog/13` to single commands

**Status:** ✅ Done 2026-12-23, and run as written in step 10. Developer, 2026-12-23: *convert document 13 under
#454*. #473 is left as it is.

The document was PowerShell and read bundled content, so the suite's rules did not allow it to run. Every step is
now single commands on this test's own files, and each check it made is kept:

- New: `fixtures/notification-layout/`, and the page scripts `notification-titles-and-bodies.js`,
  `notification-detail-fit.js` and `notification-decide-choices.js`, all listed in `Quotinator.slnx`.
- `notification-statuses-under-all.js` also returns each row's resolution line, a field
  `import-and-staged-actions/20` does not read.
- The two-line body is written by step 1 instead of read from the changelog. That a producer writes line breaks is
  `notifications-and-changelog/14`'s step 6.
- Its zero exception counts gain a positive control, the malformed upload `14` uses.
- No new TestProbe option was needed.

Its *Observed effect* is now measured, its row is gone from *Observed effects awaiting measurement* in
`docs/automated-testing/README.md`, and that section's count is 32.

### 8. Full build and test run

**Status:** ✅ Done 2026-12-23.

The cases that passed in step 3 were each proven by a mutation on 2026-12-23, undone afterwards. Eight cases failed
as intended:

| Mutation | Fails |
|---|---|
| The missing-folder check removed | both `GetAllElements_FolderMissing_ReturnsNone` rows |
| The keys read before a failure are returned | both `GetAllElements_OneExistingKeyUnreadable_ReturnsNone` rows |
| `HasUnsavedKeys` starts true | `HasUnsavedKeys_OnlyExistingKeys_IsFalse` |
| The in-memory ring always used, and the failure not recorded | `Startup_KeysDirectoryCannotBeCreated_HealthStaysUnhealthy`, `Startup_HealthyKeysDirectory_UsesTheConfiguredLocation` |
| The banner always says *in memory* | the banner row for a folder in use |

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0 warnings,
0 errors. Then Linux: `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and
`docker run --rm quotinator:tests`. Boyscout pass on the touched C# files only.

| Run, 2026-12-23 | Result |
|---|---|
| Windows | 5,445 passed, 0 warnings, 0 errors |
| Linux, non-root (`quotinator:tests`) | 5,445 passed, 0 warnings, 0 errors |

Documents changed during and after these runs. The 152 `Solution` tests, which read them, were run again after the last
edit, and pass.

### 9. T1

**Status:** ✅ Done 2026-12-23. The developer started the application in Visual Studio from
`feature/notification-system` at `d0c560b4`, and its log reached *Quotinator ready* with no error. An earlier start the
same day, at `87fb78e3`, did not hold the fix and does not count.

### 10. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done 2026-12-23. One step failed, the one excepted below.

- **Canary first**: the new page steps of `startup-and-degradation/10`, `11` and `13` against an image built from the
  commit before step 4, tagged `quotinator:canary-454`. Each must fail, reading `500`.
- Then, against `quotinator:local` built from this branch: the smoke set, which includes those three, and
  `startup-and-degradation/05`, `notifications-and-changelog/13` and `import-and-staged-actions/20`. Step 9 of the
  last must be #503's version, which expects `200`.
- Every step passes (ADR 029), or is excepted by [#503's decision
  I](503-a-failing-t2-step-blocks-the-issue-plan.md#i-known-failures-owned-outside-this-milestone), which holds for
  this milestone only. In this scope that is one step: `startup-and-degradation/01` step 3, which fails on #548. It is
  recorded red, and accepted only if it fails exactly as listed: `4` `thrown: SocketException` lines where exactly `2`
  are asserted. Any other reading, or an earlier failure, blocks this issue. The document stops there, so its steps 4
  onward stay unverified, and the record says so.
- Each document's *Observed effect* takes this run's reading, except `startup-and-degradation/01`, whose run stopped at
  its excepted step, and `import-and-staged-actions/20`, which #503 owns.

**Canary**, against `quotinator:canary-454`, image `40a9ead95709`, built from `4d2f0471`, whose `src/`, `docker/` and
`data/` are identical to `37dcee2f`, the commit before step 4. For all three documents, steps 1 and 2 passed and step 3
failed: the five interactive pages answered `500`, and `/about` answered `200` without the notice. An earlier canary
the same day left out commands of steps 1 and 3 and is withdrawn.

**This branch**, against `quotinator:local`, image `9c44eab00d51`. Every command was run as written, with
`C:\repos\Quotinator` replaced by this worktree, and every cleanup was run:

| Documents | Result |
|---|---|
| `startup-and-degradation/10`, `11`, `13` | Passed |
| `startup-and-degradation/03`, `05`, `06`, `08`, `09`, `12`, `14`, `15` | Passed |
| `startup-and-degradation/01` | Steps 1 and 2 passed. **Step 3 failed** exactly as excepted: `4` `thrown: SocketException` lines where `2` are asserted (#548). The rest of step 3 and steps 4 onward are unverified |
| `api-surface/01`, `02` | Passed |
| `database-lifecycle/03` | Passed |
| `import-and-staged-actions/01`, `14`, `19`, `20`, `32` | Passed; `20` step 9 read `200` |
| `notifications-and-changelog/01`, `07`, `13` | Passed; `13` step 9 read `200` |

`notifications-and-changelog/13` was run twice. Its first run failed at step 8, where the new
`notification-detail-fit.js` also counted the breakdown's heading and total rows in the startup modal, `12` for `10`.
The script was corrected and the document run again from step 1.

### 11. Changelog

**Status:** ✅ Done 2026-12-23. One `fixed` entry in `changelog.en.json`, `nl.json` and `de.json`, #454 in
`unreleased.issues`, and `CHANGELOG.md` regenerated. No `highlights` entry: #326's already tells the user that
Quotinator starts without a writable data folder and keeps its pages reachable, which this issue makes true.

### 12. At closing: the Knowledgebase entry

**Status:** ⬜ A closing step, with no Verification row (developer decision, 2026-12-22). The entry also names #455
and #332, so when #454 closes it is kept or deleted under `docs/knowledgebase.md` → *Retention* according to what it
still describes.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | The five interactive pages render when `keys/` cannot be created, the data directory cannot be created, or `keys/` cannot be written | Unit test | `StartupResilienceTests.Startup_KeysDirectoryCannotBeCreated_BlazorPagesRenderDegradedUiRatherThan500`, `.Startup_DataDirectoryCannotBeCreated_BlazorPagesRenderDegradedUiRatherThan500`, `.Startup_KeysDirectoryNotWritable_BlazorPagesRenderDegradedUiRatherThan500`, red before step 4 |
| 2 | ✅ | Those pages show the reason | Unit test | `StartupResilienceTests.Startup_KeysDirectoryCannotBeCreated_PagesShowTheReason`, red before step 4 |
| 3 | ✅ | No exception escapes a page request | Unit test | `StartupResilienceTests.Startup_KeysDirectoryCannotBeCreated_NoExceptionEscapesAPageRequest`, red before step 4 |
| 4 | ✅ | `/health` stays `503 unhealthy` while the fallback is in use | Unit test | `StartupResilienceTests.Startup_KeysDirectoryCannotBeCreated_HealthStaysUnhealthy` passes before and after |
| 5 | ✅ | Every page says the keys will not survive a restart, whatever the health state says | Unit test | `StartupResilienceTests.Startup_KeysDirectoryCannotBeCreated_EveryPageSaysTheKeysWillNotSurviveARestart` and `.Startup_KeysDirectoryCannotBeCreated_TheNoticeOutlivesTheHealthState`, red before step 6; `TranslationCompletenessTests` pass |
| 6 | ✅ | A usable `keys/` is still used, with no notice | Unit test | `StartupResilienceTests.Startup_HealthyKeysDirectory_UsesTheConfiguredLocation` passes before and after |
| 7 | ✅ | Keys that can be read but not written stay in use, and the notice shows only when a key is unsaved | Unit test | `InMemoryKeyRepositoryTests`, all five |
| 8 | ✅ | The startup log says when the keys are in memory | Unit test | `StartupSummaryLoggerTests.LogReady_KeysKeptInMemory_BannerSaysSo` |
| 9 | ✅ | Live, for all three faults: the pages answer `200` with the reason and the notice, and after the fault is removed and a restart a key file is in the configured folder | Live | `startup-and-degradation/10`, `11` and `13` fail against `quotinator:canary-454` and pass against this branch; step 10's record |
| 10 | ✅ | The documents that accepted the `500` now require `200` | Live | `notifications-and-changelog/13` step 9 and `import-and-staged-actions/20` step 9 pass; step 10's record |
| 11 | ✅ | The measurements are recorded for the ADR, and `CLAUDE.md` says what the application does | Live | Read *DataProtection keys* in `CLAUDE.md`: it describes the fallback and links *Measurements* in this plan |
| 12 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1` and the Linux run, 0 warnings, 0 errors |
| 13 | ✅ | T1: the application starts | Live | Step 9, the developer's own start and its log |
| 14 | ❌ | T2 passes: step 10's whole scope, every step green or excepted by #503's decision I | Live | Step 10's record. Set back 2026-12-29 (#473); see *Next action* |
| 15 | ✅ | `notifications-and-changelog/13` runs as written: single commands, its own data, every check kept | Live | Every step and the cleanup pass; its *Observed effect* is measured and its row is gone from the awaiting-measurement list, which `TheAwaitingMeasurementList_MatchesTheUnmeasuredDocuments` holds |
