# #473: Run the remaining 60 T2 documents, and convert the 39 that use PowerShell

**Status:** In progress (step 14)
**GitHub issue:** #473
**Tiers required:** T1, T2
**Depends on:** none. Blocks #501.

---

## Next action

**Step 14: hand over.** Steps 1 to 13 are done, T1 included. The changes to the other issues' plans and the closing
comment are drafts until the developer approves them.

### Decision, 2026-12-29

**Four log reads older than this issue stay for now, and one issue per document removes them**, all in v1.9.0: #553 for
`backup/06` steps 2 and 5, #554 for `db/01` step 1, and #555 for `import/17` step 2, the file report line. The steps and
the README's rule name them.

### Decisions, 2026-12-25

| Subject | Decision |
|---|---|
| Missing endpoints | #549 and #550, in v1.9.0, as the README's rule on database reads requires |
| #473's own text | Its title and body are corrected |
| `import/31` | It stays on the awaiting list until #400. Requirement 8, which becomes 11 in the corrected body, says so |
| `notif/03` | #473 asserts all its reads. Those in steps 2 and 3, of databases that older builds left, stay for good; the README has the exception. Only step 5's read waits for #549 |
| The old guard | The new guard replaces `EveryAutomatedTestingCodeBlock_IsPowerShell` and keeps its other checks |
| `notif/11` | It is split. The four seeding variants become `notif/17`, so the total is 61 |
| First runs | Every document gets one, as it stands. Earlier recorded runs do not replace it |

---

## What this changes

The issue covers it. 60 documents are left, in eight parts, and become 61 when `notif/11` is split. 39 carry
PowerShell. The other 21 already use single commands and are checked against the rules added since they were measured.

`import/`, `notif/`, `id/`, `api/` and `db/` below stand for the full category folder names.

### What the issue says that is no longer true

Checked against `1507c303`, 2026-12-24.

| The issue says | Today |
|---|---|
| 60 documents carry PowerShell blocks, 423 blocks | 39 of the 60 do, 256 blocks. #503, #490 and others converted the rest |
| None of the 60 can be run as written; none is run until it is fixed | Each is run as written first, then converted and run again: README, *A document is reviewed every time it is used, and run before it is converted* |
| The suite has three rules these documents predate | The README also requires reading an endpoint before the database, one browser session per test, and reading the log only for unhandled exceptions |
| Item 4 lets a log line stay with a reason | Only unhandled exceptions are read from the log. Reads already in the suite wait for #506 and #525 |
| *Observed effects awaiting measurement* becomes empty | `import/31` is on that list and belongs to #400, so it stays |
| The title and table call all 60 documents still to convert | 60 to run, 39 to convert, 21 to check |

Still true: the 60 document names, the background on #327, and that the milestone-close run needs this.

---

## Cross-check against the authoritative sources

- **ADR 010**: every conversion moves shell logic into TestProbe or a `.csx`; step 2 adds what is missing.
- **ADR 022**: `api/05` and `import/28` have logged exceptions as their subject and keep reading the log.
- **ADR 029**: a failing step blocks. #503's decision I excepts, for this milestone, `db/02` step 7 (#404) and
  `import/16` step 3 and `import/17` step 2 (#347). The steps after them do not run and are recorded so.
- **ADR 012 and ADR 024**: identity comparisons are tested in both casings with a non-match; `import/29` tests a
  content comparison and stays case-sensitive.
- **`docs/testing-policy.md`**: a changed tool means the documents using it are executed again: step 12.
- **Schemas**: new fixtures follow `schemas/`; the import file format is unchanged.

### Tooling

Existing tools cover most needs: TestProbe `json`, `file`, `log`, `url` and `wait-field`, and `http.csx`,
`capture-page.csx`, `dismiss-notifications.csx`, `conflict-rule.csx`, `corrupt-csv-cell.csx` and `execute-sql.csx`.
Five needs have none:

| Need | Used by | Addition |
|---|---|---|
| An id is lowercase when its value is unknown | `id/04` | TestProbe `json --lower-case <path>` |
| A value differs from one in another response | `notif/08` | TestProbe `json --not-equals-json <path>=<file>#<path>` |
| A text has a number of lines | `notif/04` | TestProbe `json --line-count <path>=<n>` |
| A saved JSON file with one value changed | `import/13` | TestProbe `json-set --file --set <path>=<value> --out` |
| A request with an `Accept-Language` header | `notif/04`, `08` | `http.csx --accept-language <value>` |

A path into a field that holds JSON as text, such as `metadata`, already works, `*` in a sum included.

`notif/12` needs a reseed slow enough to observe. Its first run gives the duration; a committed fixture is used if
one of reasonable size is slow enough, otherwise a `.csx` generates it.

### Database reads

A search that joined continued lines first found 41 reads in 14 of the 60 documents. Every field named below was read
in the endpoint and its response model. No conversion adds a read.

| Document | Step: value read | Endpoint and field that return it |
|---|---|---|
| `backup/06` | 1, 2, 5, 6, 7: genre rows, none or some | `GET /quotes/{id}` `genres`, on the document's own quote |
| `backup/07` | 1: version the release recorded | `GET /version` `database.schemaVersion` on the 1.8.3 container, before it is destroyed |
| `backup/07` | 5: version recorded after a refused migration | **None**: #550 |
| `db/01` | 9: captured files, converter, options, batch links | `GET /import/file-resources` `origin`, `homeDirectoryKey`, `fileName`, `converter`, `converterOptions`, `linkedBatchCount` |
| `import/05` | 8, 9: batches live and removed, oldest live batch | `GET /import/batches` `totalCount` and `items` (newest first, removed ones left out); `GET /import/batches/{id}` `404` for a removed one |
| `import/07` | 8: text and completeness | `GET /masterdata/stagedirections/{id}` and `/soundcues/{id}` `text`, `completenessStatus` |
| `import/09` | 2, 4, 6: character-to-source links, characters of one name | `GET /masterdata/characters` `name`, `sources` |
| `import/10` | 3 to 6: title, type, date | `GET /masterdata/sources` `title`, `type`, `date` |
| `import/15` | 3: merged fields | `GET /import/actions` `mergedFields` |
| `import/22` | 6: a source's season | `GET /masterdata/sources` `season`, with `/masterdata/seasons` `number`, `title`, `subtitle` |
| `notif/02` | 3, 7: title, kind, payload | `GET /notifications` `title`, `metadataKind`, `metadata` |
| `notif/02` | 3, 4: the version that wrote it, version history | **None**: #549. `appVersionId` is an id nothing resolves |
| `notif/03` | 2, 3: whether the version table and its `Application` column exist, and the recorded version | **None**, and none can be added: 1.8.3 and `e94e9c82` already exist. The reads stay |
| `notif/03` | 5: version history | **None**: #549 |
| `notif/05` | 3, 4: version history | **None**: #549 |
| `notif/06` | 1: data schema version of an old build | Not needed: step 2, read after a restart of that build, shows the rows it has not backfilled |
| `notif/06` | 2, 3: title and payload | `GET /notifications` `title`, `metadataKind`, `metadata`; the old build returns all three |
| `notif/09` | 2: announcement present, translations absent | 1.8.3's `GET /notifications` `message`, and no `language` field, read before the container is destroyed |
| `notif/09` | 6: announcement kept, translations stored | `GET /notifications?lang=` `body`, `language`, `isTranslated`, for `en`, `nl` and `de` |

Reads that stay go through `DbInspector --json-out` and a TestProbe `json` assertion, so #501's guard passes them,
and the step names its issue, or the older build it reads.

`execute-sql.csx` writes stay where no endpoint can produce the state: `backup/06`, `import/21`, `import/27`,
`notif/02`, `06`, `13` and `14`.

### Missing endpoints

No open issue covered these. #525 reports the migrations one start applied, and #512 moves content counts.

**#549** gives each notification the version that wrote it, so no second call is needed (developer decision,
2026-12-25), and lists every version a database has been through. `notif/02`, `03` step 5 and `05` read the current
build's table until it lands.

**#550** adds the recorded and expected schema versions to `GET /admin/database/integrity`, which already answers
while the database is degraded. #428, which `backup/07` names for the missing `/version` block, withholds counts on
purpose and does not cover this. `backup/07` step 5 reads the table until it lands.

---

## The documents

*Waits* lists the issues of this milestone with an open T2 whose own scope includes the document, from their
Verification tables, #503's audit and each document's `Traces to`.
**#411 is left out because its scope is every document.** #457's
scope is #490's documents, per its step 15.

Every PowerShell document also needs, where it lacks them: single commands, committed fixtures, its own data with
`Quotinator__IncludeDefaultSources=false`, the malformed-upload control beside its exception count, and a measured
*Observed effect*. *Needs* lists what comes on top.

### Part 1: upgrades from 1.8.3, step 4

| Document | Waits | Needs |
|---|---|---|
| `notif/02` | #312 | PowerShell. Reads: see above. No migration log lines |
| `notif/03` | #304, #305, #312, #457, #490 | Assert the four reads with the commands in step 4. Own data |
| `notif/04` | #312, #413 | PowerShell. Line count, `Accept-Language`, wait for the announcement. No migration number |
| `notif/05` | #312 | PowerShell. Assert its reads. Its *Canary* names a pin the document no longer has |
| `notif/06` | #312 | PowerShell. Commit the SQL fixture. No schema numbers |
| `notif/09` | #319, #457, #490 | Replace four reads. Wait for 1.8.3's announcement before reading it, and read it before the container is destroyed. Own data, exception control |

### Part 2: notifications, step 5

| Document | Waits | Needs |
|---|---|---|
| `notif/08` | #319 | PowerShell. `Accept-Language`, differing text, language in both casings |
| `notif/10` | #304 | PowerShell. Port `18510`, the standard key, no count of 799 |
| `notif/11` | #302, #372, #373, #377 | PowerShell. Keeps steps 1 to 6 and 8: how the confirmations behave. Port `18511`, the standard key, own files instead of bundled names |
| `notif/17`, new | #302 | Step 7 of `notif/11`: which files are found in the four seeding variants. Port `18517`; see step 5 |
| `notif/12` | #367 | PowerShell. Port `18512`, slow own data, both browser scripts as page scripts, no log count |

### Part 3: reseeding, step 6

| Document | Waits | Needs |
|---|---|---|
| `import/21` | #372, #373 | PowerShell. Port `18621`, the standard key, a bind directory instead of copying the database |
| `import/22` | #375 | PowerShell. Own season file; drop step 6 |
| `import/23`, `import/24` | #382 | PowerShell. Imports folder in place before the first start; no log read |
| `import/25`, `import/26` | #376 | PowerShell. As above; no count of bundled files |

### Part 4: review and exceptions, step 7

| Document | Waits | Needs |
|---|---|---|
| `import/04` | #389 | PowerShell. Own conflict fixture |
| `import/27` | #369 | PowerShell. Two manual browser steps as page scripts |
| `import/28` | #370 | PowerShell. Commit the generated fixtures |
| `import/29` | #409 | PowerShell. Commit the generated fixtures |
| `import/30` | #410 | PowerShell. Commit the imports folder |
| `api/05` | #397 | PowerShell. The log is its subject |

### Part 5: backups, step 8

None carries PowerShell. All need their own data and the exception control.

| Document | Waits | Needs besides |
|---|---|---|
| `backup/01`, `backup/02` | #348, #457, #482, #490 | Nothing |
| `backup/03` | #348, #457, #482, #490 | Nothing; its canary belongs to #502 |
| `backup/04` | #339, #348, #457, #482, #490 | Nothing; its canary belongs to #502 |
| `backup/05` | #348 | No schema numbers in *Observed effect* |
| `backup/06` | #348 | Replace six reads |
| `backup/07` | #348, #457, #490 | Replace one read; the other names #550 |
| `backup/08` | #348 | Nothing |

### Part 6: the other documents without PowerShell, and `id/02`, step 9

After this part #411 is the only issue still waiting.

| Document | Waits | Needs |
|---|---|---|
| `import/16` | #339, #348, #420 | Bundled content is its subject. No exception control: it counts no exceptions, and the README allows no new log read |
| `import/17` | #339, #348 | As `import/16` |
| `import/20` | #389 | Exception control. Port `18620` |
| `id/02` | #339 | PowerShell. An id that matches nothing |
| `db/02` | #305 | Own data, exception control |
| `api/06` | none | Own data |
| `db/01` | none | Bundled files are its subject. Replace one read; exception control |
| `import/11` | none | Own data, exception control |
| `notif/13` | none | Port `18513` |
| `notif/14` | #377, #457, #490 | Own data, so no bundled counts; the standard key |
| `notif/15` | none | Own data, exception control |
| `notif/16` | none | Own data: a fixture in a bind directory, since step 1 needs a quote count above zero. Exception control. Its cleanup must not remove the shared 1.8.3 image; #525 owns its log read |

### Part 7: import workflow, step 10

No issue but #411 waits. All eight carry PowerShell.

| Document | Needs |
|---|---|
| `import/02`, `import/03` | Own conflict fixture. `import/03` has never been measured |
| `import/05` | Replace three reads. It says no batch listing exists; one does |
| `import/06` | Assert what it prints |
| `import/07` | Replace two reads. Remove a loop that decides nothing |
| `import/08` | Remove a loop that decides nothing |
| `import/09` | Replace four reads |
| `import/10` | Replace four reads. Own file with a dated source and an entry without a date |

### Part 8: rules, casing and API surface, step 11

No issue but #411 waits. All ten carry PowerShell.

| Document | Needs |
|---|---|
| `import/12` | Own character with a fixed id |
| `import/13` | `json-set` for the exported decision |
| `import/15` | A rule file in its own imports folder, instead of editing a bundled one and building the image three times. Replace one read |
| `import/18` | Own rule and alias files, so its alias check can fail |
| `api/03` | An accented fixture and a query that matches nothing; no image build |
| `api/04` | Own quote. Read each operation by its path. No log tags |
| `id/01`, `id/03` | Uppercase-id fixtures. Read the conversation back instead of counting log lines |
| `id/04` | `--lower-case` |
| `id/05` | One fixture with every entity type, and an id that matches nothing |

### What can run at the same time

Every document has its own container and volume, so documents of any part can run together, except:

- **`api/03` and `import/15` as written** build `quotinator:local`. Each runs alone, and the image is built again
  from the unchanged source afterwards.
- **`notif/16` as written** removes the 1.8.3 image that `notif/02` to `06`, `notif/09` and `backup/07` use. It runs
  when none of them does, nor `db/04` and `startup-and-degradation/12` in step 12.
- **`notif/11` as written** uses `notif/14`'s port `19514`. They run apart.

Agents run the documents, one agent per document, each command in order and exactly as written. Conversions touch
separate files, except the README, `Quotinator.slnx` and the tools: only the executing session edits those.

**The tools are built and started once before any agent starts.** Measured 2026-12-25, eight processes at a time:

| State of the tool | Result |
|---|---|
| `dotnet run --project tools/Quotinator.Tools.TestProbe`, already built | 48 runs, none failed |
| The same, with a source file changed since the build | 24 runs, 1 failed: `CS2012`, the output file was in use |
| A `.csx` script never run before | 8 runs, 8 failed; at least 6 because its project file was in use |
| The same script, once it had run | 8 runs, no conflict |

Each tool's build records the commit it was built from, so a commit makes every build out of date as well. Before
each round of agents, and again after any commit or tool change, the executing session runs these alone:

```
dotnet build tools/Quotinator.Tools.TestProbe
dotnet build tools/Quotinator.Tools.DbInspector
```

It also starts each script in `scripts/testing/` that the round uses once, without arguments: the script prints its
usage and is compiled. While agents run, nobody commits or changes a tool. The documents' own commands stay as
they are. A `CS2012` or a file in use is an environment failure, and the document is run again from its first step.

### Documents that need more than a minute

No duration has been recorded; each first run records one. These are expected to exceed it:

| Document | Why |
|---|---|
| `notif/03`, `notif/06` | Build an image of an older commit. The build stays outside the measured time |
| `backup/06`, `backup/07`, `backup/08`, `import/20`, `db/01`, `db/02`, `notif/13`, `notif/14` | 47 to 75 commands each, many of them page reads or restarts |
| `notif/11` as written | Five containers; the split removes four |
| `notif/17` | Four containers, one after another |
| `notif/12` | The reseed has to be slow enough to observe, then is interrupted by a restart |
| `import/15` as written | Three image builds; the conversion removes them |

A document over a minute after conversion is reported with its time and its cause, not split without the
developer's answer.

---

## Steps

### 1. File the issues and correct #473

**Status:** ✅ Done, 2026-12-25

#549 and #550 are filed in v1.9.0. #473's title and body are corrected, with its title in `overview.md`. The README
has the exception for `notif/03`.

### 2. Add the tool options

**Status:** ✅ Done, 2026-12-25

The five additions under *Tooling*. Signatures first, then tests in `tests/Quotinator.Tools.TestProbe.Tests`, each
option with a case that holds, one that must fail and one on a missing path, seen red before the code is written.
`http.csx` has no test project: `notif/08` proves its option, by asking for two languages. Add each C# file touched
in steps 2 and 3 to the IDE0008 and IDE0090 lists in `.editorconfig`. Update TestProbe's README. Commit.

Red run: 46 failed, all of them the new tests, 245 passed. An earlier run had only 33 red, because an unknown kind
already evaluated to "does not hold", which the must-fail cases accept; the signature then threw for the new kinds.
Green run: 291 passed.

`json-set` also adds a property its object lacks, and says so: the API leaves an empty field out, so an exported row
without a decision has no `decision` to replace. `--lower-case` takes a `*` path and refuses text without a letter,
which proves nothing about casing. `--accept-language` is not proven until `notif/08` runs in step 5.

### 3. Replace the PowerShell guard

**Status:** ✅ Done, 2026-12-25

`RepositoryStructureTests.NoAutomatedTestingDocument_CarriesAPowerShellBlock` replaces
`EveryAutomatedTestingCodeBlock_IsPowerShell`, and reads the index as the old one does. Its rule in
`AutomatedTestingSuite` replaces `CodeBlocksThatAreNotPowerShell`. Tests in `AutomatedTestingSuiteTests`, on
supplied documents:

| Case | Result |
|---|---|
| A `powershell`, `pwsh` or `ps1` fence, in any casing | reported |
| A `bash`, `sh`, `shell` or `zsh` fence | reported |
| A Unix command in any fence, unlabelled ones included | reported |
| A filtered `.Count` without `@(...)`, in any fence | reported |
| A PowerShell variable, cmdlet, .NET type literal or backtick continuation, in any fence | reported |
| A loop, condition or other script block, and a pipe, `;`, `&&` or redirect, in any fence but `js` and `markdown` | reported |
| The same signs inside a quoted argument, a Docker template, a placeholder, a header or a value spelled like a cmdlet | passes |
| A page script's own loop in a `js` fence, and the template's `yes \| no` in a `markdown` one | passes |
| A fence that is never closed | reported |
| An unlabelled fence of single commands | passes |
| A Unix form inside a `sh -c` command | passes |
| A Unix command named in prose | passes |
| An empty document set | reported |

The messages name the suite's own tools as the replacement, no longer a PowerShell form. The rule's tests are red
first, then green. The live test is red and names 39 documents. Both are committed here: the live test stays red on
the feature branch until step 11.

The rule is `AutomatedTestingSuite.CodeBlocksThatCarryAShell`. Red run: 26 failed, 25 for the rule and the live test.
Then the 25 passed, and the live test failed naming 39 documents. It was the only failure in the full suite on
Windows: 5,507 of 5,508 passed.

The old rule skipped a whole fence that held a `sh -c`. The new one skips only that line, so a Unix command beside it
is reported. No document splits a `sh -c` command over lines.

**PowerShell in a fence that names no shell** was reported only for a filtered `.Count`, so deleting the labels would
have turned the guard green. The four PowerShell rows above close that (developer decision, 2026-12-25). Red run: 59 of
63 failed, all 37 new cases among them; the 4 that passed never reach the new code. Then all 62 rule tests passed,
and the live test failed on the same 39 documents. All 39 are reported for their shell logic alone, on 13 lines or
more each, so losing its labels does not get one past the guard. A variable inside double quotes is reported, since
PowerShell expands it there.

### 4. Part 1: `notif/02` to `06`, `notif/09`

**Status:** ✅ Done, 2026-12-25

Build `quotinator:local` and the solution once, before the first run. No later step changes `src/`, so the image
holds for every part; record its commit.

For each document, in this and every following part:

1. Run it exactly as written. Record every step's result and the duration.
2. Settle each failure's cause: document, application or environment. A PowerShell document's first run is never
   its T2 result.
3. Convert it, or correct what its *Needs* names.
4. Run it again. Explain every difference from the first run.
5. Where the conversion changed what the document detects, run its canary, or record why its positive control is
   enough.
6. Write the *Observed effect* with its date, remove its row from the README's awaiting list, and run the guard
   tests, of which only step 3's live half may be red.

A defect in the application is drafted as an issue with a Knowledgebase entry. Its step keeps asserting the correct
result, in a step of its own, and ADR 029 decides what it blocks.

The part is committed when all its documents have passed. The commit names them, and this step records one line per
document: first run, change, second run, duration.

**`notif/03`'s reads.** The container is stopped before each read, after its exception count. These commands were
tried on 2026-12-24 for #501 against a hand-made database, where every altered value failed. A query meant to fail
cannot be asserted through `--json-out`, so the two missing-schema reads count what exists instead.

Step 2, the database 1.8.3 left; `NotificationTable=1` is the positive control:

```
docker stop -t 15 qt-notif-03
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-03-data\quotinatordata.db --sql "SELECT (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'System_Notification') AS NotificationTable, (SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'System_AppVersion') AS VersionTable" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-03-out\released-schema.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-03-out\released-schema.json --equals 0.NotificationTable=1 --equals 0.VersionTable=0
```

Step 3, the database `e94e9c82` left; `VersionColumn=1` is the positive control:

```
docker stop -t 15 qt-notif-03
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-03-data\quotinatordata.db --sql "SELECT Version FROM System_AppVersion" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-03-out\intermediate-version.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-03-out\intermediate-version.json --equals-xml 0.Version=C:\repos\Quotinator\.claude\temp\wt-pre-312\Directory.Build.props#Version --absent 1
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-03-data\quotinatordata.db --sql "SELECT (SELECT COUNT(*) FROM pragma_table_info('System_AppVersion') WHERE name = 'Version') AS VersionColumn, (SELECT COUNT(*) FROM pragma_table_info('System_AppVersion') WHERE name = 'Application') AS ApplicationColumn" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-03-out\intermediate-columns.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-03-out\intermediate-columns.json --equals 0.VersionColumn=1 --equals 0.ApplicationColumn=0
```

Step 5, the current build's database, after its `/version` commands. This step names #549:

```
docker stop -t 15 qt-notif-03
dotnet run --project tools/Quotinator.Tools.DbInspector -- --db C:\repos\Quotinator\.claude\temp\qt-notif-03-data\quotinatordata.db --sql "SELECT Application, Version, SequenceNumber, Application IS NULL AS NoApplication FROM System_AppVersion ORDER BY SequenceNumber" --json-out C:\repos\Quotinator\.claude\temp\qt-notif-03-out\version-history.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-03-out\version-history.json --equals 0.Application=Quotinator.Api --equals 0.Version=1.8.3 --equals 0.SequenceNumber=0 --equals 1.NoApplication=1 --equals-json 1.Version=C:\repos\Quotinator\.claude\temp\qt-notif-03-out\intermediate-version.json#0.Version --equals 1.SequenceNumber=1 --equals 2.Application=Quotinator.Api --equals-json 2.Version=C:\repos\Quotinator\.claude\temp\qt-notif-03-out\version.json#version --equals 2.SequenceNumber=2 --absent 3
```

**Each document is committed as soon as it is complete**, in a commit of its own (developer decision, 2026-12-25),
between two rounds of runs, since nobody commits while one is under way.

**Results.** `quotinator:local` was built from `9cabd092`. A duration is the sum of the document's own commands,
cleanup included and image builds left out, with other documents running beside it.

- **`notif/03`**: first run passed, 132 s. Change: own data; the four reads asserted, each with the container stopped.
  Second run passed, 37 s, with the same values: it no longer loads the bundled quotes. No new canary run: what must
  fail on a broken build is step 4, whose checks did not change, and the changed reads each count something that must
  exist beside what must not.
- **`notif/04`**: first run passed, 124 s. Change: single commands, own data, one container name, `language` and the text
  of every body asserted, a positive control for the exception count. Its first try after conversion failed at step 1: the
  document waited for type `information`, and 1.8.3 writes `warning`. Corrected; the next run passed, 32 s, with the same
  values as the first. Both canaries failed where the document says.
- **`notif/05`**: first run passed, 193 s. Change: single commands, own data, every version row asserted, the released and
  running versions compared before anything rests on it, a positive control for the exception counts, and a *Canary* without
  the `Directory.Build.props` pin the document no longer had. Its first try after conversion failed at step 1 on the same
  wrong type as `notif/04`. Corrected; the next run passed, 43 s, with the same values as the first. The canary failed in
  steps 2 and 3, as the document says.
- **`notif/06`**: first run failed at step 3, 160 s with the image build, which its fence did not let be timed apart. The step
  searched the log for `pending "Data" migration(s)`. The cause is the document: since `2e8dc97b` (#371) the phase is logged
  as an enum, without quote marks. The backfill itself read as expected. Change: single commands, own data, the three rows
  in a committed fixture, the starting state read from `GET /notifications` instead of the schema version, no log line about
  migrations. Second run passed, 43 s, with the same values. No separate canary: the build before the backfill is part of
  every run, and step 3 asserts that the field step 4 requires is absent there.
- **`notif/09`**: first run passed, 158 s. Change: own data; the four database reads replaced by `GET /notifications` on both
  builds, so none is left; every title and body compared with its translation file; a positive control for the exception
  counts. It also claimed that the English text survives the upgrade unchanged, which two migrations contradict; it now
  claims that the row stays the same one. Its first try after conversion failed at step 4: a comparison read the first
  notification in the reference file instead of the announcement. Corrected; the next run passed, 36 s, with the same titles,
  languages and counts as the first. The canary failed in step 3, as the document says.
- **`notif/02`**: first run failed at step 2, 126 s up to there, on the same quote marks as `notif/06`: the document's fault.
  Change: single commands, own data, one container name, title, kind and payload read from `GET /notifications`, the
  text-only row in a committed fixture, no log line about migrations, a positive control for the exception counts. After
  conversion it failed twice through the document: at step 1 on the same wrong type as `notif/04`, and at step 3 on a
  pattern that expected `\u0022` where the response has `\"`, which its own control caught. The next run passed, but its two
  attribution queries would have dropped a notification without an attribution; they now keep it. The final run passed,
  56 s, the closest of the six to a minute. The canary failed in steps 2 and 3, as the document says.

### 5. Part 2: `notif/08`, `notif/10` to `12`, `notif/17`

**Status:** ✅ Done, 2026-12-25

As step 4. `notif/11` gets its first run whole, before the split. Every check it makes then goes to one document:

| `notif/11` today | Goes to |
|---|---|
| Steps 1 to 6: a cold start and a reseed confirm each file, the counts add up and include `resolvedToExisting`, other types than quotes are counted, a second reseed adds nothing, a dismissal lets it confirm again, and the reseed's own dismissal leaves confirmations alone | `notif/11` |
| Step 7: the four variants, each dismissed before its reseed, with no exception before the stop | `notif/17` |
| Step 7, no files: no confirmation, and `/health` still healthy | `notif/17` |
| Step 7, bundled and user files: one file name twice, told apart by `origin`, both with the same entity types | `notif/17` |
| Step 8: the startup popup shows the confirmations after a restart, and none once dismissed | `notif/11` |

`notif/17` runs the variants one after another as `qt-notif-17` on `18517`, each on a new bind directory of its
own, holding the user file where the variant has one. It compares the variants with each other instead of with step 2's count: bundled files alone give more than
zero confirmations, all of bundled origin, and with one user file added there is exactly one more, of user origin.
So no number of bundled files is written down. Number `17` and port `18517` are free, checked 2026-12-25.

In the same commit: `notif/17` in the README's index, `Quotinator.slnx`, and the port the scheme gives it. The
README's port table lists ranges, `1850x` for this category; it gains `1851x`, which `15` and `16` already use.
Both documents are run against `notif/11`'s canary, `aed54b2d`, where each must fail.

**Results.** Image and durations as in step 4.

- **`notif/08`**: first run passed, 58 s. Change: single commands, own data, title and body compared with the translation
  files, a positive control for the exception count. Second run passed, 35.5 s. The canary failed in steps 2 to 5, as the
  document says, and in 6 and 7; the document now says what 7 must do.
- **`notif/10`**: first run passed, 104 s, on 795 bundled quotes. Change: single commands, own data (the reset document's
  file), a positive control for the exception count, and a title that names what the document shows. Second run passed,
  38.4 s. On the canary, `46577c38`, steps 1 and 3 passed and 2, 4 and 5 failed, as the document says.
- **`notif/11`**: first run, whole: steps 1 to 7 passed, step 8's popup too but not the two readings it compares with, 178 s.
  Change: split as in the table above, single commands, own data, every count per file asserted, a positive control for the
  exception counts. After conversion it failed twice through the document, on TestProbe options used wrongly, at step 1 and
  at step 7. The next run passed; it includes a pause between two commands, so no duration is claimed for it. The canary
  failed in steps 1 and 2, as the document says, and also on the quote's character, which the document now names.
- **`notif/17`**: new, from step 7 of `notif/11`, whose first run is its own. Its first run passed, over a minute: 197 s of
  commands, 141 s of them the first starts of the two variants that load the bundled files, which are its subject. The canary
  failed in steps 4, 6 and 8 and passed in the others, as the document says.
- **`notif/12`**: first run passed, 106 s. Change: single commands, own data, a file written at the size each run needs, the
  page read in the command that starts the run, the reseeds counted in import batches, a positive control for the exception
  counts. Second run passed, still over a minute: 112 s beside other documents, since a reseed has to last long enough to
  be read (12.5 s) and to be interrupted (19 s for the stop). The canary failed in step 2, as the document says. It ran twice:
  the first time nothing showed that a reseed had been under way, so its section gained a read of the batches.

### 6. Part 3: `import/21` to `26`

**Status:** ✅ Done, 2026-12-25

As step 4.

**Results.** Image and durations as in step 4.

- **`import/21`**: first run failed at step 4, 71 s. It expected `unchanged` to equal `incoming` for every bundled file; 24
  rows are counted as `resolvedToExisting` instead, a counter #377 added after the document was written. The counters add up
  for every file, so the document was out of date and the application is right. Change: single commands, own files, one row
  removed and repaired in a stopped database, a positive control for the exception count. Second run passed, 64 s beside four
  others: 41 commands and a restart. On the canaries, `3e9bb19c` lost the local quote and both batches, and `e2693ef7` reported
  3 quotes as modified, as the document says.
- **`import/22`**: first run passed, 73 s. Change: single commands, own data instead of the bundled Avatar seasons, a second
  season so that a wrong one would show, a positive control for the exception count. Second run passed, 44 s. On the canary,
  `5870db81`, steps 1 and 5 passed and 2 to 4 failed, as the document says.
- **`import/23`**: first run passed; its commands took 61 s, and the run was paused. It never showed that the row was
  `Complete`: the step it named for that did not exist. Change: single commands, own files from the first start, no log line, and
  a new step in which a rule that does write is blocked, which is that proof. Second run passed, 54 s. On the canary,
  `1cb25a4d`, step 3 failed with one blocked action, as the document says.
- **`import/24`**: first run passed; its commands took 63 s, and the run was paused. Change: as `import/23`, a reading of no
  blocked action before the reseed, and, after its second run passed, a check of both texts and of no ambiguous field, so that
  the rule is seen to have resolved it. The run with that check passed, 42 s. On the canary, `1cb25a4d`, all three steps passed,
  as the document says.
- **`import/25`**: first run failed at step 3, 59 s: it waits for a log line it quotes with a colon where the application
  writes a dash. Change: single commands, own files from the first start, the reseed's own answer instead of the log line, a
  positive control for the exception count. Second run passed, 46 s. On the canary, `100a5cc2`, steps 2 and 3 failed with two and
  then three pending actions, as the document says.
- **`import/26`**: first run failed at step 3, 60 s, on the same log line as `import/25`. Change: as `import/25`, with each
  film's own action read by its title. Second run passed, 32 s. On the canary, `100a5cc2`, steps 1 and 2 passed and step 3
  failed with the first film's action there twice, as the document says.

### 7. Part 4: `import/04`, `import/27` to `30`, `api/05`

**Status:** ✅ Done, 2026-12-25

As step 4.

**Results.** Image and durations as in step 4.

- **`import/04`**: first run passed, 63 s, 59 s of them the first start on the bundled files. Its claim that the actions are
  followed by their id was not shown by what it read. Change: single commands, own data, each action compared with itself by id.
  Second run passed, 54 s beside other documents. On the canary, `ca3aefae`, step 3 answered `422` and step 4 found the quote's
  action still `Pending`, as the document says.
- **`import/27`**: first run passed, 84 s, 74 s of them the first start on the bundled files, with two steps done by hand in a
  browser. Change: single commands, own files, a page script that dismisses the row, a positive control for the exception
  counts. Second run passed, 87 s; it was then shortened by putting several page checks in one command, and its log count was
  made to cover the restart. The run after that passed, 59 s. The canary, `806a0ab0`, passed steps 1 and 2 and failed 3 to 5.
  Step 5 failed earlier than its row in the document's table said, on finding no row with the file's name; the row is corrected.
- **`import/28`**: first run passed, 15 s. Change: single commands, own data, the three conflicts counted on every surface, a
  positive control for the exception count. Second run passed, 42 s. The canary, `ef561186`, passed steps 1 to 3 and failed step
  4 with 8 exception lines, all `UnresolvedFieldConflictException`, as the document says.
- **`import/29`**: first run passed, 15 s. It claimed the stored text without a step that read it. Change: single commands, own
  data, that step, a positive control for the exception count. Second run passed, 56 s. On the canary, `b08c69c6`, the case-only
  quote had no field to decide and was decided with `204`, while the control was refused, as the document says.
- **`import/30`**: first run failed at step 2, 12 s. Its rule did not record the incoming text it was written for, so it was out
  of date and the quote it names was added instead of held: the document's own file was wrong. Change: single commands, own
  files with that rule corrected, a counterpart for each reason, a positive control for the exception count. Second run passed,
  77 s. Seven checks, one per quote, then became one check per list, which names the same seven ids and the size of each list;
  the run after that passed, 41 s. On the canary, `85a35412`, all five decisions answered `500`. The document foretold that for
  the four held Adds and not for the applied one in step 3, and now names both.
- **`api/05`**: first run passed, 62 s, showing one of the five exception lines. Change: single commands, own data. Second run
  passed, 15 s. The canary, `5774f942`, passed steps 1 and 2 and failed step 3 with no exception line, as the document says.

### 8. Part 5: `backup/01` to `08`

**Status:** ✅ Done, 2026-12-25

As step 4.

**Results.** Image and durations as in step 4.

- **`backup/01`**: first run passed, 107 s. Change: own data, a damaged file longer than the header the check reads, the reason
  asserted, a positive control for the exception counts. Second run passed, 38 s; it then also asserted the check's finding, and
  the run after that passed, 40 s. On the canary, `69800a23`, step 4's Reset answered `409`, as the document says.
- **`backup/02`**: first run passed, 106 s. Change: own data, the failed layer asserted, the handled exceptions counted, a positive
  control. Second run passed, 41 s. The canary, `69800a23`, then failed its control in step 3: the container was killed, which
  left almost nothing in the main file, so half of it was an empty database and not a damaged one. The container is now stopped
  cleanly first. The run after that passed, 43 s, and on the canary step 4's Reset answered `409`, as the document says.
- **`backup/03`**: first run passed, 29 s. Change: own data, a positive control for the exception count. Second run failed at step
  6: with one quote the database was so small that half of it left too little room to build a new one. That was the document's
  data, now `1,000` written quotes. The run after that passed, 42 s. Its canary belongs to #502. Found: with too little room for
  a new database, that Reset answers an unhandled `500`: #556, whose own new document will assert the refusal.
- **`backup/04`**: first run passed, 106 s. Change: own data, the database shown intact before the last Reset, the exceptions
  counted, a positive control. Second run failed at step 3, 29 s: the document allowed only `IOException`, and the refusal itself
  is an exception, handled into the `409`. It is now named and counted. The run after that passed, 48 s. Its canary belongs to
  #502.
- **`backup/05`**: first run passed, 110 s. Change: own data, the refused Reset's remedy and the backup it later took asserted, no
  schema numbers, the exceptions counted, a positive control. Second run failed at step 7, 51 s: after a refused removal the
  application cannot update its notifications on a read-only mount, one `SqliteException` that the document did not allow for. It
  is now named. The run after that passed, 55 s. No canary run: what the steps detect is unchanged, and step 2 is their control.
- **`backup/06`**: first run passed, 219 s. Change: `200` quotes of its own, the six genre reads through `GET /quotes?genre=`, a
  positive control. Second run passed, 155 s: three starts, three browser sessions and three reseeds through the page. The canary,
  `4cfe1006`, passed step 1 and failed steps 2 to 4 as the document's table says; the table now describes the present setup.
- **`backup/07`**: first run passed, 171 s. Change: one quote of its own, imported into 1.8.3 and found again after the migration,
  the first version read from the API, the remaining read naming #550, a positive control. The exception count on 1.8.3 is gone:
  that release has no such log line, so it could not fail. Second run failed at step 1, 13 s: the document counted the quote
  through `/version`, which counts at startup only. It now reads the quote. The run after that passed, 97 s: four starts and two
  browser sessions. #348's canary, `4cfe1006`, passed step 1 and failed 2, 3 and 5, as the document says. #490's was not run: the
  checks it is for are unchanged.
- **`backup/08`**: first run passed, 166 s. Three of its explanations claimed more than the steps show. Change: own data, those
  texts, a positive control. Second run passed, 93 s: some 65 commands, a restart and a browser session. The canary, `4cfe1006`,
  passed steps 1 and 2 and failed 3 to 6. The document said `reserveInUse` means nothing there; the build reports it, and refuses
  at the quota instead. The text is corrected.

### 9. Part 6: `id/02`, `api/06`, `db/01`, `db/02`, `import/11`, `16`, `17`, `20`, `notif/13` to `16`

**Status:** ✅ Done, 2026-12-26

As step 4.

**Results.** Image and durations as in step 4.

- **`id/02`**: first run passed, 61 s. Change: single commands, one quote of its own, an id that matches nothing in both casings.
  Second run passed, 17 s. On the canary, `457ac624`, the import answered `500`: that build cannot store the genre of a quote
  whose id is in uppercase. The document's quote now has no genre. The run after that passed, 15 s; the canary stored the quote and
  failed step 2 with `404` and step 3's id check, as the document says.
- **`api/06`**: first run passed, 150 s. Change: own data. Second run passed, 31 s. Its control is inside the run.
- **`db/01`**: first run passed, 150 s. Change: the database read is gone, since the file-resource list now carries all of it, a
  positive control. Second run passed, 87 s: some 50 commands and a restart, on the bundled content, which is its subject. No
  canary run: what the steps detect is unchanged.
- **`db/02`**: first run passed steps 1 to 6, 180 s, and failed step 7 on two exception lines: #404, which #503's decision I
  excepts. Change: two files of its own, so the setting it compares is now the one for user imports, a positive control. Second
  run failed at step 1, 13 s: the document took `newest-wins` for the default policy, which is review. A manifest now states it.
  The run after that passed steps 1 to 6 and failed step 7 the same way, 64 s, pausing at a usage limit. Steps 8 to 10 did not
  run. No canary run: what the steps detect is unchanged, and the purge half has its control inside the run. Found: the export
  holds a change's old value encoded twice. #557 covers that and two other differences in how changes are recorded, and
  makes this document check the recorded values.
- **`import/16`**: first run passed steps 1 and 2 and failed step 3 on the missing evaluation line, 72 s: #347, which #503's
  decision I excepts. No command needed changing, so that run stands. It counts no exceptions, so it got no control for them.
  `import/33` is its control.
- **`import/17`**: first run passed step 1 and failed step 2 on the missing evaluation line, 71 s: #347 again, excepted. Step 3 did
  not run. No command needed changing, so that run stands. Its *Canary* said a build before #153 reports false staleness; #153
  added the check, so that build reports none. The text is corrected, and `import/34` is its control.
- **`import/11`**: first run passed, 70 s. Nothing showed that the applied batch held anything to write. Change: own data, a batch
  that changes the stored quote, its text read before and after the apply. Second run passed, 25 s. It counts no exceptions, so it
  got no control for them. No canary run: the refusals it detects are unchanged.
- **`import/20`**: first run passed, 94 s. Change: ports `18620` and `19620`, the alerts read between the two reseeds, a positive
  control. Second run passed, 82 s: some 65 commands, two containers, a restart and a browser session. No canary run: what the
  steps detect is unchanged.
- **`notif/15`**: first run passed, 94 s. Change: own data, a positive control, one repeated log read gone, the row's reading must be
  visible. Second run passed, 38 s. No canary run: what the steps detect is unchanged.
- **`notif/16`**: first run passed, 130 s. Its check for empty bodies could not fail, since the body wraps the description in a fixed
  sentence. Change: own data, the description itself checked, a positive control, the exception count on 1.8.3 gone, that image no
  longer removed. Second run passed, 70 s: two images, three starts and a browser session. No canary run: a build before #371
  writes no such notification, so it cannot exercise the new check.
- **`notif/13`**: first run passed, 106 s. Change: ports `18513` and `19513`, two sentences about the dialog's height corrected. Second
  run passed, 100 s: some 55 commands, two containers, two restarts and page readings. No canary run: what the steps detect is
  unchanged.
- **`notif/14`**: first run passed, 237 s. Change: two files of its own instead of the bundled content, port `18514`, the standard
  key. Second run passed, 135 s: some 70 commands, four further starts, a Reset and four browser sessions. No canary run: what the
  steps detect is unchanged.

### 10. Part 7: `import/02`, `03`, `import/05` to `10`

**Status:** ✅ Done, 2026-12-26

As step 4.

**Results.** Image and durations as in step 4.

- **`import/06`**: first run passed, 58 s. Change: what it printed is now checked, no bundled content. Second run passed, 8 s. The
  canary, `44248bc2~1`, answered the bare `400` in steps 2 and 3, as the document says.
- **`import/02`**: first run passed, 60 s. It decided to keep the stored text, so nothing was applied or undone. Change: own conflict
  pair, a decision that changes the quote, its text read after the apply, the preview and the reversal. Second run passed, 38 s.
  The canary, `199a2b79~1`, answered `422` in steps 5 and 6, as the document says.
- **`import/03`**: first run passed, 59 s, its first as written. Change: own conflict pair, previewed under `newest-wins` so the
  apply writes something, the quote's text and the number of batches read before and after. Second run passed, 31 s. The canary,
  `44248bc2~1`, refused step 4 with `400`, as the document says; it now also names what fails there for another reason.
- **`import/05`**: first run passed, 68 s. Change: the three database reads are gone, since `GET /import/batches` answers them; an
  older batch of its own; the refused out-of-order reversal is followed by the same call in the right order. Second run passed,
  53 s. The canary, `51e3cd2d~1`, answered `404` to every reversal. It cannot read batches either, nor test the resurrection; the
  document now says so.
- **`import/07`**: first run passed, 67 s. Change: own fixtures; the loop and the database reads are gone; the corrected texts are
  read before they are reversed, which nothing did. Second run passed, 69 s; with the preview put back and both rows read after
  the `review` import, passed again, 65 s, for some 60 commands. The canary, `ff9b9223~1`, staged neither entity. It answers `202`
  all the same, for the quote; the document said `200` and is corrected.
- **`import/08`**: first run passed, 67 s. Change: own fixtures; the loop is gone; the second Person is read before its reversal, so
  the `404` afterwards is the reversal's. Second run passed, 45 s. The canary, `8756b370~1`, staged nothing for the Person. It
  answers `202` for the quote, as with `import/07`, and has no people endpoint; the document now says so.
- **`import/09`**: first run passed, 72 s. Change: two films of its own; the four database reads are gone; each Character's own link
  is read, where only the number of rows was. Second run passed, 28 s. No canary: the build before #179 gives the same two
  Characters, through another column, and cannot list them. The document claimed otherwise and is corrected.
- **`import/10`**: first run passed, 65 s. Change: three films of its own, one for each way a date can arrive; the database reads are
  gone; it now names #245 as well, whose backfill it also tests. Second run passed, 22 s. The canary, `00ffc94a~1`, had no date
  for either film that should have one.

### 11. Part 8: `import/12`, `13`, `15`, `18`, `api/03`, `04`, `id/01`, `03` to `05`

**Status:** ✅ Done, 2026-12-29

As step 4. The live guard is then green. Correct the README: the PowerShell deviation is gone, and the awaiting list
holds only `import/31`, naming #400. Row 11 of #339's plan names the old guard; point it at the new one.

**Results.** Image and durations as in step 4.

- **`import/12`**: first run passed, 60 s. Its loop decided nothing, and nothing showed that a Character was linked to its film.
  Change: own fixtures, every import's outcome checked, each Character's film read. Second run passed, 53 s. The canary,
  `89e019b3~1`, stores no Character that only a file states, so it failed from step 2 on; the document expected step 3 and is
  corrected.
- **`import/13`**: first run passed, 15 s. The apply was checked by its status only. Change: the PowerShell is gone, the stored text
  read after the apply, the two actions of the malformed file read by their state, the reasons of the refusals checked. Second run
  passed, 69 s, for some 46 commands. The canary, `82d8d65e~1`, answered `404` to every export, as the document says; it now also
  says that three of the bulk-decide calls then have no file to send.
- **`import/18`**: first run passed, 59 s. Its alias check found no candidates and could not fail, and nothing was read after the
  removal. Change: own rule file, alias file and quotes in the imports folder, two near-duplicate titles that must come back as a
  candidate, the rules read again after the removal. Its files now have the origin `UserImports`, where the bundled ones had
  `Bundled`. Second run passed, 43 s. The canary, `463b9901~1`, answered `404` to every call, as the document says.
- **`api/04`**: first run passed, 54 s. It counted a few summaries, and one name in the log. Change: each operation read by its path,
  all 15 `List x` and all 12 `X by ID` summaries, the old names searched for in the whole spec, no log. Second run passed, 25 s;
  with those searches in commands of their own, passed again, 31 s. The canary, `2d3437b8~1`, failed steps 2 to 4 on every old
  name, as the document says.
- **`id/01`**: first run passed, 30 s. Its one uppercase id is found on the build before #209 too; that defect was a `404`
  for a lowercase one. Change: films and people with ids in both casings, and a conversation that names its records in the other casing,
  the one check that needs ids canonicalized when they are stored. Second run failed step 5, 27 s: the fixture held no quote,
  and the import refuses such a file. With one, passed, 31 s. The canary, `c4f65435~1`, failed steps 2, 3 and 5; the log of a
  repeat gave the foreign key as step 5's cause.
- **`id/03`**: first run passed, 54 s. It counted log lines and never read the conversation. Change: own fixture, no bundled content,
  the conversation read back with its line and quote. Second run passed, 15 s. The canary, `efe1ffe7~1`, answered `500` to the
  import; the log of a repeat gave the foreign key as the cause.
- **`id/04`**: first run passed, 25 s. Change: own conflict pair with an uppercase id, `--lower-case` on every id, all audit entries
  read instead of one. Second run passed, 16 s. The canary, `efe1ffe7~1`, failed steps 3 and 4 on every id; step 2 passed there,
  where the document expected it to fail, and is corrected.
- **`id/05`**: first run passed, 23 s. Change: one record of every entity type, the seasons list, the ids of the records referred to, a
  Source by an id that exists nowhere, and what the text claims to cover. Second run passed, 40 s; with the Source's season checked
  too, passed again, 42 s. The canary, `efe1ffe7~1`, gave uppercase ids in every list and in step 3, as the document says.
- **`api/03`**: first run passed, 48 s, building the image itself. With the setting off, a title stored wrongly would have passed
  as well. Change: own fixture, no image build, a query in the title's own case that must match with the setting off, and one without
  the accent that must match nothing with it on. Second run passed, 25 s. No canary run: the control is inside the run.
- **`import/15`**: first run passed, 109 s, with three image builds. Each of its two containers read its rule file once, so it could
  not show a decision kept from an earlier read. Change: one container, a rule file in the imports folder that is changed twice
  between a Reset and a Reseed, no image build, no database read, and the stored quote read too. Second run failed step 2, 21 s:
  a `Keep` rule makes the quote `Unchanged`, where the new text expected `Modify`. Corrected, passed, 24 s. The canary,
  `ef063340~1`, failed steps 2 and 3; the old text's claim that a cache was the cause there was wrong.

The live guard is green: 206 of 206 in `Quotinator.Api.Tests.Solution`. No document uses `conflict-rule.csx` or
`stage-import-conflict.csx` any more.

### 12. Run what the tool changes touched, and the smoke set

**Status:** ✅ Done, 2026-12-29

Every document outside the 61 that uses TestProbe or `http.csx` runs once more on the image from step 4. That is at
most 32 documents and includes the 21 smoke documents. #503's decision I names the steps expected to fail.

**Results.** 31 documents, against `quotinator:local` built from the unchanged source of `9cabd092`. `import/31` uses
neither tool.

| Documents | Result |
|---|---|
| `api/01`, `02`; `backup/09`, `10`; `db/03`, `04`; `import/01`, `14`, `19`, `32`, `33`, `34`; `notif/01`, `07`; `startup-and-degradation/02` to `16` | Every step passed |
| `db/05` | Steps 1 to 4 passed. Step 5 failed on #468, excepted: `/version` reads `0` after an import. Step 6 not run |
| `startup-and-degradation/01` | Steps 1 and 2 passed. Step 3 failed on #548, excepted: four `SocketException` lines where two are expected. Steps 4 to 7 not run |

`startup-and-degradation/06`, `08` and `09` were cut off by a usage limit and run again from step 1.

### 13. Build, unit tests and T1

**Status:** ✅ Done, 2026-12-29

The full build and test run on Windows and on Linux, then the developer's own start for T1.

**Results, 2026-12-29.** The Release build and both suites report 0 warnings and 0 errors. Windows: 5,546 of 5,546
passed, in 8 min 40 s. Linux, in `quotinator:tests`: 5,546 of 5,546 passed, in 7 min 59 s.

**T1, 2026-12-29:** the developer started the application in Visual Studio at 13:39 and confirmed that it starts. It ran
from `6cff4d3e` on `feature/notification-system`, whose `src/` is identical to this branch's. Their log shows
`1.9.0-alpha` ready, every layer of the main database's final check passed, and an older database migrated from Data
version 3 to 30 and App version 5 to 9. A Reset and a reseed after that both completed.

### 14. Hand over

**Status:** 🟡 In progress

- Give each issue under *Waits* the documents that now pass, so its T2 can cite this record. #302's plan, row 29,
  names step 7 of `notif/11`, which is now `notif/17`.
- **#501's plan must be revised before it is executed.** Its guard was to start red on `notif/03`, and its steps 2 to
  7 convert that document. #473 has done the conversion, so the guard needs another red proof, and what is left of
  the document's part is the proof against altered databases.
- Then `docs/workflow/checklist.md`, *Waiting for release*.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | Each document step is a single command, and shared logic is a tested tool option | Unit test | `NoAutomatedTestingDocument_CarriesAPowerShellBlock` passes; the TestProbe tests for its four additions pass, seen red in step 2; `notif/08` passes with `--accept-language` |
| 2 | ✅ | Each document supplies its own data and asserts nothing about bundled content | Live | `rg --files-without-match "IncludeDefaultSources=false" docs/automated-testing` lists, of the 61, only `db/01`, `import/16` and `import/17`, whose subject is bundled content |
| 3 | ✅ | A case-insensitive comparison is tested in both casings with a value that must not match | Live | `id/02`, `id/05` and `notif/08` pass, each sending both casings and a value that matches nothing; steps 4 to 11 name any other document that makes such a comparison |
| 4 | ✅ | Results rest on responses and data; the log is read only for exceptions, or where an issue owns the read | Live | `rg "TestProbe -- log" docs/automated-testing`: in the 61, each pattern is an exception count, a step whose subject is the log, or a read whose step names its issue: #347, #525, #553, #554 or #555 |
| 5 | ✅ | No step reads the database where an endpoint returns the value, and each read left is asserted and names its issue or the older build it reads | Live | `rg -l DbInspector docs/automated-testing` lists, of the 61, only `backup/07` and `notif/02`, `03`, `05` |
| 6 | ✅ | Each of the 60 was run as it stood, and each of the 61 was run after its last change; a document that counts exceptions does so beside a positive control | Live | Steps 4 to 11 hold one line per document, 61 in all, every step green or excepted by #503's decision I |
| 7 | ✅ | Each defect found has an issue and a Knowledgebase entry, and its step asserts the correct result, or its issue names the document that will | Live | `gh issue view <N>` for each defect named in steps 4 to 11; `KnowledgebaseLink_NamesAnEntryThatExists` passes |
| 8 | ✅ | The canary was run where a conversion changed what the document detects | Live | Steps 4 to 11 name the failing step and the commit, or why the positive control is enough |
| 9 | ✅ | *Observed effects awaiting measurement* holds only `import/31`, until #400 | Unit test | `TheAwaitingMeasurementList_MatchesTheUnmeasuredDocuments` passes with only `import/31` listed |
| 10 | ✅ | The index no longer describes PowerShell documents as a known deviation | Live | `rg "corrected by #473" docs/automated-testing/README.md` finds nothing |
| 11 | ✅ | A guard fails on any document carrying a PowerShell block | Unit test | `NoAutomatedTestingDocument_CarriesAPowerShellBlock`, red in step 3 naming 39 documents; its rule's tests, one per case in step 3 |
| 12 | ✅ | Every expected test started red | Live | Step 2 and step 3 record the red runs; each document's first run is in steps 4 to 11 |
| 13 | ✅ | No regression in the documents that use a changed tool | Live | Step 12's record |
| 14 | ✅ | T2 passes, apart from the steps #503's decision I excepts: the smoke set and all 61 documents | Live | Rows 6 and 13 |
| 15 | ✅ | No regression in the unit tests, on Windows and Linux | Unit test | `dotnet build --configuration Release`; `dotnet test --configuration Release --verbosity normal -m:1`; `docker build -f docker/Dockerfile.tests -t quotinator:tests .` and `docker run --rm quotinator:tests`: 0 warnings, 0 errors |
| 16 | ✅ | T1: the application starts | Live | Step 13, the developer's own start |
| 17 | ✅ | Splitting `notif/11` lost no check | Live | Step 5's table: each check is found in the document it names, and both fail against `aed54b2d` |
| 18 | ❌ | The findings are in the closing comment | Live | `gh issue view 473 --comments` shows this table |
