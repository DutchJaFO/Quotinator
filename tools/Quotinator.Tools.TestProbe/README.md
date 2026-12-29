# Quotinator.Tools.TestProbe

A developer-only command-line tool that holds the logic `docs/automated-testing/` documents need
between single command invocations: waiting for a state, asserting on a JSON response, setting up and
checking files, and counting a container's log lines. Not part of the shipped product: never referenced
by `src/`, never built into the Docker image.

## Why this exists

[ADR 010](../../docs/architecture-decisions/010-repository-is-csharp-only.md) allows PowerShell only to
invoke a single command; any logic beyond that is C#, and logic that outgrows a single `.csx` becomes a
console project under `tools/`. The startup-degradation documents carried that logic in PowerShell
instead (polling loops, field tests, file counts, regex counts over `docker logs`), which is why their
T2 run was stopped (#327, 2026-10-24). This tool is where that logic lives now, tested like any other C#.

It does **not** make HTTP requests for a document's assertions or drive a browser:
[`http.csx`](../../scripts/testing/http.csx) and [`capture-page.csx`](../../scripts/testing/capture-page.csx)
already do that. Each writes the JSON it read to a file (`--body-out`, `--result-out`), and this tool's
`json` command reads that file (`--file`). **Every step is a single command; data passes between
commands through files, never through a shell pipe, here-string or variable** (ADR 010).

## Usage

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- <command> [options]
```

Every command exits `0` when its expectations hold and `1` when one does not, naming the expectation that
failed on stderr. That exit code is what stops a document at the step that failed. A command prints the
values it observed to stdout, so the run records what was seen and not only that it passed.

### `wait-field`: poll a JSON endpoint until a field holds one of the given values

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:18408/api/v1/health --field status --in unhealthy,healthy --out .claude/temp/qt-startup-08/health.json
```

Replaces a polling loop. A degraded container answers `503` while it is still starting, with
`status=starting`, so a wait on the status code cannot tell starting from degraded; a wait on the field
can. Prints the JSON body it finally read, and writes it to `--out` when given, so the next step's
`json --file` can assert on it. Gives up after `--timeout` seconds (default 180) and exits `1`.

### `json`: assert on a JSON document read from a file

```bash
dotnet script scripts/testing/http.csx -- --url http://localhost:18408/api/v1/health --expect 503 --body-out .claude/temp/qt-startup-08/health.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file .claude/temp/qt-startup-08/health.json --equals status=unhealthy --not-empty reason
```

`--file <path>` names the document. Without it the document is read from stdin, which no document step
uses, since a pipe is shell logic.

| Option | Holds when |
|---|---|
| `--equals <path>=<value>` | the field's value is exactly `<value>` (strings, numbers and booleans compared as their JSON text) |
| `--contains <path>=<text>` | the field is a string containing `<text>`, or an array with an element containing it |
| `--present <path>` | the field exists |
| `--absent <path>` | the field does not exist at all; a field sent as `null` does not hold, since omitting a field and sending it empty are different responses |
| `--not-empty <path>` | the field exists and is not `null`, an empty string or an empty array |
| `--greater-than <path>=<number>` | the field is a number greater than `<number>` (a seeded count above `0`) |
| `--equals-field <path>=<other path>` | the field's value is exactly the other field's value, for a contract that relates two fields of one response |
| `--length-equals-field <path>=<other path>` | the field is an array with as many elements as the other field's number |
| `--length-equals <path>=<number>` | the field is an array with exactly `<number>` elements |
| `--sum-equals <path>=<number>` | the numbers at `<path>` add up to exactly `<number>`. A `*` segment stands for every element of an array or every property of an object (`reports.*.entityTypes.*.stale`). A path that reaches no value, or an element without the field, does not hold: a sum of nothing is not a zero |
| `--sum-greater-than <path>=<number>` | the same sum is greater than `<number>` |
| `--lower-case <path>` | every value at `<path>` is text holding at least one letter and no upper-case one; `*` stands for every element, as for `--sum-equals` (`items.*.id`). Text without a letter does not hold, since it reads the same in either casing and proves nothing |
| `--line-count <path>=<number>` | the field is text of exactly `<number>` lines; an empty text has none |
| `--equals-json <path>=<file>#<path>` | the field's value is exactly the value at `<path>` in another JSON file, so two readings saved at different moments are compared without copying either into a document (`0.Recorded=before.json#0.Recorded`) |
| `--not-equals-json <path>=<file>#<path>` | the field exists and its value is anything but the value at `<path>` in another JSON file, for a reading that must have changed |
| `--greater-than-json <path>=<file>#<path>` | the field is a number greater than the value at `<path>` in another JSON file |
| `--length-equals-json <path>=<file>#<path>` | the field is an array with as many elements as the number at `<path>` in another JSON file (`files=capture.json#0.DataFiles`) |
| `--distinct-length-equals-json <array>:<field>=<file>#<path>` | `<field>` takes as many distinct values across the elements of `<array>` as the number at `<path>` in another JSON file, and every element carries it: two rows saying the same thing are counted once (`items:body=sum.json#sum`) |
| `--equals-xml <path>=<file>#<element>` | the field's value is exactly the text of the first `<element>` in the XML file, read now, so a value the repository owns is not copied into a document (`version=Directory.Build.props#Version`) |

**Narrowing an array before asserting on it**, for a list endpoint with no filter of its own:

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file .claude/temp/qt-backup-08-out/notifications.json --where items:metadataKind=backupquotareached --where items:isDismissed=false --length-equals items=1
```

`--where <array>:<field>=<value>` keeps only the elements of the array at `<array>` whose `<field>` renders
exactly as `<value>`; `--where <array>:<field>` keeps those where `<field>` exists at all (`availableActions.0`
for a non-empty list). Repeated, the conditions narrow in turn. They apply before every expectation, so
`items.0` then means the first matching element. A count of `0` through `--where` is only evidence
alongside a reading of the same filter that finds a row.

Every option is repeatable. A `<path>` is segments joined by dots: a property name, or a zero-based index
into an array (`database.quotes`, `items.0.quote`).

### `json-set`: change a saved response before sending it back

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- json-set --file .claude/temp/qt-export.json --set 0.decision=keep --out .claude/temp/qt-decided.json
```

Copies the document at `--file` to `--out` with each `--set <path>=<value>` made. `--set` is repeatable and
the source file is left as it was.

- Only text or `null` can be changed, and the new value is always text. Everything after the first `=` is
  the value.
- A property its object does not carry is added, and the output says so. The API leaves an empty field out of
  a response, so a row without a decision has no `decision` to replace.
- A missing parent, an index past the end, or a value of another kind fails, naming the path. When any edit
  fails, nothing is written.

### `file`: set up and check files for a test

| Option | Does |
|---|---|
| `--write-text <path> <text>` | Writes `<text>` to `<path>`, replacing anything there; a missing directory is created, as for `--sparse` |
| `--copy <source> <destination>` | Copies a file, replacing anything at the destination; a missing directory is created. For a fixture a container has to find on disk |
| `--truncate-half <path>` | Cuts the file to half its length and prints both lengths |
| `--sparse <path> <bytes>` | Creates a sparse file of `<bytes>` bytes |
| `--create-directory <path>` | Creates the directory if it is missing; fails when a file is in the way |
| `--delete <path>` | Deletes a file, or a directory with everything in it, if it exists |
| `--expect-file <path>` | Holds when `<path>` is a file |
| `--expect-directory <path>` | Holds when `<path>` is a directory |
| `--expect-empty-directory <path>` | Holds when `<path>` is a directory with nothing in it |
| `--expect-length <path> <bytes>` | Holds when the file is exactly `<bytes>` long |
| `--set-write-time <path> <utc>` | Sets the file's last write time to `<utc>` (for example `2020-01-01`, read as UTC), so it orders as the oldest of several. Fails when the file does not exist |
| `--expect-identical-in <path> <directory>` | Holds when some file directly in `<directory>` holds exactly the same bytes as `<path>`, compared by SHA-256: for a downloaded copy of a stored file whose name is only known at run time. Every file in the directory is read, so one still held locked fails the check |
| `--expect-not-empty <path>` | Holds when `<path>` is a file holding at least one byte |
| `--expect-absent <path>` | Holds when nothing, file or directory, exists at `<path>` |
| `--expect-matches <directory> <pattern> <minimum>` | Holds when at least `<minimum>` files in `<directory>` match `<pattern>` |
| `--expect-match-count <directory> <pattern> <count>` | Holds when exactly `<count>` files in `<directory>` match `<pattern>` |
| `--expect-text <path> <regex>` | Holds when the file's text matches `<regex>`, ignoring case: for a saved body that is not JSON, such as an HTML page |
| `--expect-no-text <path> <regex>` | Holds when the file exists and its text does not match `<regex>`, ignoring case |

### `log`: count a pattern in a container's log

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-05 --pattern "SQLite Error 14" --at-least 1
```

Counts occurrences, not matching lines, in `docker logs <container>` (stdout and stderr both). Takes
`--at-least <n>` or `--exactly <n>`, and prints the count.

**Counting only what was logged since a previous read**, which the suite index requires of a document
that stops or restarts its container:

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-01 --mark C:\repos\Quotinator\.claude\temp\qt-startup-01-out\after-restart.mark
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-01 --since-mark C:\repos\Quotinator\.claude\temp\qt-startup-01-out\after-restart.mark --pattern "\[Runtime - Exception\]" --exactly 0
```

`--mark <file>` records the newest line's timestamp; `--since-mark <file>` counts only lines stamped
after it. The timestamps are the Docker daemon's own (`docker logs --timestamps`), so the host clock
plays no part.

**Summing a number the log reports**, so a document compares a count against what the log says happened
without writing a figure down:

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-16 --pattern "applying (\d+) pending" --sum-out C:\repos\Quotinator\.claude\temp\qt-notif-16\applied.json
```

`--sum-out <file>` writes `{"matches":<n>,"sum":<s>}`: how many times the pattern matched, and the sum of
the whole number its first group captured each time. A pattern with no group, or a capture that is not a
whole number, fails rather than writing a sum that means something else. It combines with
`--since-mark`, and replaces `--at-least` and `--exactly`, which a later `json` command takes the place of.

### `url`: use a value from a saved response in a later request's URL

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18601/api/v1/import/actions/{actionId}/undo" --value actionId=C:\repos\Quotinator\.claude\temp\qt-import-01-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-01-out\undo-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-01-out\undo-url.txt --expect 204 --status
```

Fills each `{name}` in `--template` and writes the URL to `--out`, printing it. `--value <name>=<file>#<path>` takes a
field from a saved JSON response, with the same path syntax as `json`. `--upper-value` and `--lower-value` do the same
in that case, so a test proving a comparison ignores case sends both forms without assuming which one the server holds. A missing file or field, a value with no placeholder, or a
placeholder with no value exits `1` and writes nothing, so a later request cannot run against a half-built URL.

### `seed-sources`: check a seed's Sources for duplicates and undeclared date variants

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- seed-sources --sources C:\repos\Quotinator\.claude\temp\qt-import-14-out\sources.json --declared data/sources
```

Reads a saved `/masterdata/sources?pageSize=0` response. Fails on an exact duplicate (title, type and date, ignoring
case), a casing duplicate (one title and type under two spellings), a date variant the `sources[]` of no file in
`--declared` names, and an empty list, which would satisfy the other three.

### `seed-noops`: check every no-op resolution is accounted for

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- seed-noops --actions C:\repos\Quotinator\.claude\temp\qt-import-14-out\actions.json --rules data/sources
```

Reads a saved `/import/actions?pageSize=0` response. A `ResolvedToExisting` action is accounted for when a
`*conflict-rules.json` file in `--rules` covers its entity, or when the incoming side left empty every field that
differs, an absent field, a `null` and an empty array all counting as empty. Fails on any other, and on there being none
at all.

### `damage`: damage a database file through its documented format

```bash
dotnet run --project tools/Quotinator.Tools.TestProbe -- damage --rewrite-last-index-key C:\repos\Quotinator\.claude\temp\qt-startup-15-data\quotinatordata.db IX_CheckFixture_Rank 100
```

Builds a document's damaged database with the same helper the database check's unit tests use,
`DocumentedFormatFixtures` in `Quotinator.Data.Testing` (#490), rather than a second copy of the byte layout.
`--rewrite-last-index-key <db> <index> <value>` rewrites the last entry of an index in place, so the index no longer
agrees with its table: `PRAGMA integrity_check` finds it, and `PRAGMA quick_check` does not. The index must fit on its
root page and its first column must hold 8-bit integers, and the new value must be larger than the old, so key order
holds. Fails, writing nothing, when any of that does not hold. Run it only against a database no container has open.

## Design notes

- Each command is its own class with one job (`Commands/`); `CommandDispatcher` only selects the command
  and maps its result to an exit code, and `Program.cs` only hands it the console.
- The parsing and the expectations are pure functions, unit-tested in
  `tests/Quotinator.Tools.TestProbe.Tests` per `docs/testing-policy.md`, each with a case where it holds
  and a case where it must fail. The I/O around them (an HTTP call, `docker logs`, the file system) is a
  thin shim.
