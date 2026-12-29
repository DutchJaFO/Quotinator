# Reversing an applied batch undoes it, and re-importing resurrects the rows

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #59

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so the only
content in it is this test's own: [`review-quote.json`](fixtures/review-quote.json), imported first, and
[two quotes of one film](fixtures/resurrection-quotes.json), imported after it.

The first import is the *older* batch the out-of-order check needs: with only one batch, that check would
have nothing to refuse.

## Determinism

- **`newest-wins` is required for the setup imports**, so each applies cleanly and there is an `Applied`
  batch rather than a pending one.
- **The batch to reverse must create something.** Content already stored stages as `Unchanged` no-ops
  (#373), whose reversal removes nothing, and the resurrection step could then not fail. The two quotes are
  new, so the reversal really removes them.
- **Reversal introduces no new action status.** Every action still reads `Applied` afterwards; the
  batch's own record being gone is the only thing in the import history that says it was undone. Expecting a `Reversed` status would
  report a false failure.
- **A reversed batch is gone from `GET /import/batches`**, by its id and from the listing, since a
  soft-deleted row is invisible to every read endpoint. The older batch stays, which shows that the reversal
  took one batch and not all of them.
- **Read `totalMatching`**, the field `/quotes/search` returns; `totalCount` belongs to the paginated list
  endpoints and is absent there. A search that matches nothing answers `200` too, so the status code cannot
  tell a resurrection from rows that are gone for good.
- **The refused reversal is followed by the same call in the right order**, so the `422` is shown to be about
  the order and not about the older batch.

## Steps

### 1. Create this test's own environment, with an older batch in it

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-05-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-05 --port 18605 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18605/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/review-quote.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\older.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\older.json --not-empty batchId --equals summary.imported=1
```

**Expected:** every command exits `0`: the container is up, and the older batch stored its one quote.

**On failure:** every step below calls this container. Stop.

### 2. Apply a batch of new quotes

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18605/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/resurrection-quotes.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json --not-empty batchId --equals summary.imported=2
dotnet script scripts/testing/http.csx -- --url "http://localhost:18605/api/v1/quotes/search?q=Quotinator%20411%20Resurrection&field=source&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-applied.json --equals totalMatching=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/batches/{id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\batch-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\batch-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\batch.json --equals status=applied
```

**Expected:** every command exits `0`: the batch is applied, and a search finds both quotes.

**On failure:** without an applied batch that created something there is nothing to reverse. Stop.

### 3. Preview the reversal

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/actions/reverse?batchId={id}&preview=true" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\preview-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\preview-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18605/api/v1/quotes/search?q=Quotinator%20411%20Resurrection&field=source&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-previewed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-previewed.json --equals totalMatching=2
```

**Expected:** every command exits `0`: the preview answers `200` and both quotes are still there.

**On failure:** a count of `0` means the preview reversed the batch. Stop.

### 4. Reverse the batch

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18605/api/v1/quotes/search?q=Quotinator%20411%20Resurrection&field=source&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-reversed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-reversed.json --equals totalMatching=0
```

**Expected:** every command exits `0`: the reversal answers `200`, and the search finds neither quote.

**On failure:** a count above `0` means the reversal removed nothing, and step 6 would find the same quotes
whether or not resurrection works. Stop.

### 5. Read what the reversal left, and reverse the same batch again

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\applied.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\actions-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\actions-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\actions.json --where items:status=Applied --not-empty items --length-equals-field items=totalCount
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\batch-url.txt --expect 404 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18605/api/v1/import/batches?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\batches-reversed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\batches-reversed.json --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\older.json#batchId
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-url.txt --expect 404 --status
```

**Expected:** every command exits `0`: every action still reads `Applied`, see Determinism; the reversed
batch is `404` and only the older one is listed; and reversing it again is `404`, since it is treated as
absent.

**On failure:** a batch still listed means the reversal did not record itself, and the same batch could be
reversed twice.

### 6. Re-import after reversal: the resurrection path

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18605/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/resurrection-quotes.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\again.json --not-empty batchId
dotnet script scripts/testing/http.csx -- --url "http://localhost:18605/api/v1/quotes/search?q=Quotinator%20411%20Resurrection&field=source&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-05-out\found-again.json --equals totalMatching=2
```

**Expected:** every command exits `0`: the re-import succeeds (**never a silent no-op**) and the search finds
both quotes again, against none after step 4. This is the resurrection fix proven live, rather than only by
`ApplyResolvedActionAsync_ReAddAfterSoftDelete_ResurrectsSoftDeletedRow`.

**On failure:** a `totalMatching` of `0` is the failing case, and it arrives on a `200` response like
any other. Stop.

### 7. Attempt the out-of-order reversal, then the same in the right order

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\older.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-older-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-older-url.txt --expect 422 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18605/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18605/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-05-out\again.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-again-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-again-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-05-out\reverse-older-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18605/api/v1/quotes/a4c17e30-6d2b-4e8a-9f15-3c70e1b8d401 --expect 404 --status
```

**Expected:** every command exits `0`. Reversing the older batch first is `422` and leaves its quote in
place, by the strict LIFO rule: only the most recently applied batch still live may be reversed, although
these two batches share no entity. Once the newer batch is reversed, the same call answers
`200` and the older batch's quote is gone.

**On failure:** a `200` on the first call means batches can be reversed out of order.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Stage | Quotes found | Batches listed |
|---|---|---|
| Both batches applied | 2 | not read; the newer one is `applied` |
| After the preview | 2 | not read |
| After the reversal | 0 | the older one only; the reversed one is `404`, its 3 actions still `Applied` |
| After the re-import | 2 | not read |

Reversing the older batch first answered `422` and left its quote. After the newer batch was reversed, the same
call answered `200` and the quote was gone.

## Canary

Build `51e3cd2d~1`, the commit before [#59](https://github.com/DutchJaFO/Quotinator/issues/59), under a
distinct tag, and run steps 1 to 7 against it. Reversing a batch is what #59 added, so the preview in step 3 and
every reversal after it answer `404` there, and step 4 still finds both quotes.

Two things that build cannot show. Batches cannot be read before #251, so the commands reading them in steps 2
and 5 fail there for that reason. And step 6 passes, since nothing was reversed before the re-import: the
resurrection is only tested by a build that can reverse a batch.

Steps 5 and 7 are the negative half: reversing an already-reversed batch, and reversing out of order,
must both be refused. A build that allowed either would pass steps 3 and 4 and still be wrong.

**Where the canary has been run, 2026-12-26.** Against `51e3cd2d~1`, step 1 passed. The preview and every
reversal answered `404`, step 4 found 2 quotes, and step 7's last read still found the older batch's quote. The
rest was as described above.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-05
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-05-out
```

**Expected:** the container, its volume and the output directory are gone.
