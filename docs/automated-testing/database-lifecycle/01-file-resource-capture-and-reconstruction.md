# Captured source files are recorded with provenance and reconstruct byte-for-byte

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #251, #252

## Preconditions

**Beyond the profile.** One container of this test's own, `qt-db-01`, publishing `18301`. The capture
happens during startup, so what this test inspects *is* the profile's own first boot, and a container
that has not finished seeding has nothing to inspect.

**The bundled files are on, because they are the subject**: a file supplied by an operator is captured with
another origin.

## Determinism

- **Fresh container, first boot only.** The `prunedCount` of `0` depends on exactly one startup having
  captured each file; `create` starts on a new volume.
- **No bundled file is named.** The data this test inspects is whatever the bundled seed captured, so
  the captured rows are related to `data/sources/manifest.json` (one per file entry, plus the manifest
  itself) and the batch links to the seed batches. A file added to or removed from the manifest changes the
  figures and not the document. The one name used is `manifest.json`, which the capture records under that
  name by design.
- **One figure is written down: `2` manifest entries declare a converter.** Step 9 asserts it of the manifest
  first and of the captured rows second, so when the manifest changes, the first of the two fails and says
  that the figure is out of date.
- **The manifest compared is this checkout's**, so the image must be built from it.
- **The reconstruction is of `manifest.json`**, compared with the copy inside the image it was captured
  from, so the comparison does not depend on which data files are bundled.
- **The log is read before the restart.** Step 10 ends by uploading a malformed file, which makes the
  application throw, and finds that in the log: the positive control, showing that this build logs what it
  throws.
- **On the detail endpoint the three figures agreeing is the assertion; the value they agree on is data.**

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-db-01-out --create-directory C:\repos\Quotinator\.claude\temp\qt-db-01-out\original
dotnet script scripts/testing/test-env.csx -- create --name qt-db-01 --port 18301 --image quotinator:local
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-01 --pattern "Quotinator ready" --exactly 1
```

**Expected:** the app reports healthy, and the log records exactly one completed start, so the bundled
seed and the capture that is part of it have finished. The completed start is read from the log until
[#554](https://github.com/DutchJaFO/Quotinator/issues/554).

**On failure:** every step below reads this container. Stop rather than running them against an app
that never finished seeding.

### 2. The list carries provenance and a batch count, but no batch ids

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --greater-than totalCount=0 --length-equals-field items=totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:origin=system --where items:homeDirectoryKey=sources --where items:linkedBatchCount --length-equals-field items=totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:linkedBatchIds --length-equals items=0
```

**Expected:** every command exits `0`: captured files are listed, every one bundled (`origin=system`,
`homeDirectoryKey=sources`) and carrying `linkedBatchCount`, and none carrying `linkedBatchIds`, which
belongs to the detail endpoint only.

**The last `0` is evidence because step 4's detail response carries `linkedBatchIds`**, so the field
exists to be found.

### 3. Filter by `origin`, and reject an unknown one

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources?origin=bogus" --expect 422 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources?origin=system&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\system.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\system.json --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json#totalCount --where items:origin=system --length-equals-field items=totalCount
```

**Expected:** `422` for the unknown origin, and the `system` filter returns every captured row, each
`system`: on a fresh container nothing is `user` or `upload` origin.

### 4. The manifest's detail agrees with the seed batches

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources?fileName=manifest.json" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json --length-equals items=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18301/api/v1/import/file-resources/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-db-01-out\detail-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-01-out\detail-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\detail.json
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/batches?type=seed&pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\batches.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\detail.json --length-equals-field linkedBatchIds=linkedBatchCount --equals-json linkedBatchCount=C:\repos\Quotinator\.claude\temp\qt-db-01-out\batches.json#totalCount --greater-than linkedBatchCount=0
```

**Expected:** every command exits `0`: one captured `manifest.json`, whose detail lists as many batch ids
as its `linkedBatchCount`, and that count is the number of seed batches: the manifest drove every one of
them.

### 5. Reject an unknown batch `status`, and find a linked batch

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/batches?status=bogus" --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18301/api/v1/import/batches/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-db-01-out\detail.json#linkedBatchIds.0 --out C:\repos\Quotinator\.claude\temp\qt-db-01-out\batch-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-01-out\batch-url.txt --expect 200 --status
```

**Expected:** `422` for the unknown status, then `200` for a batch id taken from the detail: the id names a
batch the batches endpoint knows.

### 6. Reconstruct a captured file byte-for-byte, and override its line ending

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18301/api/v1/import/file-resources/{id}/download" --value id=C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-db-01-out\download-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-01-out\download-url.txt --no-key --expect 200 --save C:\repos\Quotinator\.claude\temp\qt-db-01-out\downloaded.json
docker cp qt-db-01:/app/data/sources/manifest.json C:\repos\Quotinator\.claude\temp\qt-db-01-out\original\manifest.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-identical-in C:\repos\Quotinator\.claude\temp\qt-db-01-out\downloaded.json C:\repos\Quotinator\.claude\temp\qt-db-01-out\original
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18301/api/v1/import/file-resources/{id}/download?lineEnding=crlf" --value id=C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-db-01-out\crlf-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-01-out\crlf-url.txt --no-key --expect 200 --save C:\repos\Quotinator\.claude\temp\qt-db-01-out\crlf.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-db-01-out\crlf.json "\r\n" --expect-no-text C:\repos\Quotinator\.claude\temp\qt-db-01-out\original\manifest.json "\r\n"
```

**Expected:** every command exits `0`: the download, with no `X-Api-Key`, is byte for byte the file in the
image, and the `crlf` override puts `\r\n` into a file whose original has none.

**Compared by hash, not by eye**, so a single differing byte fails. The original's own lack of `\r\n` is
the control for the override: without it, a `\r\n` in the override could mean the file always had one.

### 7. Reject an unknown file resource and an unknown `lineEnding`

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources/00000000-0000-0000-0000-000000000000/download" --expect 404 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18301/api/v1/import/file-resources/{id}/download?lineEnding=bogus" --value id=C:\repos\Quotinator\.claude\temp\qt-db-01-out\manifest-list.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-db-01-out\bogus-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-db-01-out\bogus-url.txt --expect 422 --status
```

**Expected:** `404` for the unknown id, and `422` for the unknown line ending on a known one.

### 8. Prune: refused without a key or with a malformed count, and nothing to prune after one start

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18301/api/v1/import/file-resources/prune --no-key --expect 401 --status
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18301/api/v1/import/file-resources/prune?keepPerFile=abc" --expect 422 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18301/api/v1/import/file-resources/prune --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\prune.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\prune.json --equals prunedCount=0
```

**Expected:** `401`, `422`, then `prunedCount = 0`: each file has one captured version after a single
start, within the default of five kept.

**Step 10 is this `0`'s positive control**: the same endpoint, told to keep none, removes every captured
row.

### 9. Confirm the captured rows against the manifest

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file data/sources/manifest.json --length-equals-json files=C:\repos\Quotinator\.claude\temp\qt-db-01-out\batches.json#totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:linkedBatchCount=1 --length-equals-json items=C:\repos\Quotinator\.claude\temp\qt-db-01-out\batches.json#totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:linkedBatchCount=0 --length-equals items=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --distinct-length-equals-json items:fileName=C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json#totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file data/sources/manifest.json --where files:converter --length-equals files=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:converter --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:converterOptions --length-equals items=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json --where items:converter --where items:converterOptions --length-equals items=2
```

**Expected:** every command exits `0`:

- the manifest has as many entries as there are seed batches, and as many captured files are linked to
  exactly one batch. Step 4 read the manifest's own link to every batch;
- no captured file is linked to none, and no file is captured twice;
- as many captured files carry a converter as the manifest declares, and the same ones carry its options.

**On failure:** when the first of the converter commands fails, the bundled manifest has changed and the
figure `2` in this step is out of date. When only a later one fails, a converter or its options were not
recorded.

**The `0` is evidence because the command before it finds rows through the same field.**

### 10. Positive control: told to keep none, prune removes every captured row

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-01 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- reenter --name qt-db-01 --port 18301 --image quotinator:local
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18301/api/v1/import/file-resources/prune?keepPerFile=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\prune-all.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\prune-all.json --equals-json prunedCount=C:\repos\Quotinator\.claude\temp\qt-db-01-out\list.json#totalCount
dotnet script scripts/testing/http.csx -- --url "http://localhost:18301/api/v1/import/file-resources?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-db-01-out\list-pruned.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-db-01-out\list-pruned.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-01 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18301/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-db-01 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`: after a restart, a prune keeping none removes as many rows as step 2
listed, the list is then empty, and nothing was thrown, before the restart or after it, until the malformed
upload, which was.

**This is what makes step 8's `0` a reading rather than a prune that never removes anything.**

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step and the cleanup passed.

| Step | Observed |
|---|---|
| 1 | `1` start logged |
| 2 | `6` captured files, all `6` bundled with a batch count, `0` carrying batch ids |
| 3 | `422`; the `system` filter returns all `6` |
| 4 | one `manifest.json`, `5` batch ids, `linkedBatchCount = 5`, `5` seed batches |
| 5 | `422`; the linked batch `200` |
| 6 | the download `2251` bytes, SHA-256 `8ADA33085594C0CF9333BCAEE013F6F4FEADBC2DEBD3C0A5D4D036F427B5C5FA`, identical to the image's copy; the `crlf` form `2331` bytes, `80` line endings each a byte longer, where the original has no `\r\n` |
| 7 | `404`, `422` |
| 8 | `401`, `422`, `prunedCount = 0` |
| 9 | the manifest's `5` entries against `5` batches and `5` files linked to one batch; `0` linked to none; `6` file names, all different; `2` entries declaring a converter against `2` files carrying one, with options |
| 10 | `prunedCount = 6` keeping none, the list then `0`; `0` exceptions before the restart and after it, `1` after the malformed upload |

The capture's own log lines are still not asserted: nothing about the capture depends on them.

## Canary

Build the commit before [#251](https://github.com/DutchJaFO/Quotinator/issues/251)'s first code
change, under a distinct tag, and run steps 1 and 2 against it.

Step 2's listing endpoint must answer `404`: capture and the endpoints that read it are what #251 and
[#252](https://github.com/DutchJaFO/Quotinator/issues/252) added, so that build has no provenance to
report.

Step 6 carries a control of its own that does not need a second build. It reconstructs the file byte for
byte and then overrides the line ending, asserting `\r\n` appears where the original has none. A
reconstruction returning something unrelated to the captured bytes fails one or the other, so neither
reading can pass alone.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-db-01
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-db-01-out
```

**Expected:** the container, its volume and the output directory are gone.
