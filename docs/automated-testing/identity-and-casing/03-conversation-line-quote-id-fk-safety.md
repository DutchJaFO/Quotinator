# A conversation line referencing a quote in the wrong casing does not violate the foreign key

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #210

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Both records under
test arrive in this test's own import, from
[`fixtures/conversation-quote-casing.json`](fixtures/conversation-quote-casing.json).

`Quotinator_ConversationLine` holds a real `FOREIGN KEY` to `Quotinator_Quote(Id)`. A line referencing
a quote by an id whose casing does not match the quote's now-canonical form must still satisfy it:
the same bug class
[`01-canonicalize-explicit-ids-at-capture.md`](01-canonicalize-explicit-ids-at-capture.md) covers for
`StageDirectionId`/`SoundCueId`, now covering `QuoteId`.

## Determinism

- **The casing mismatch is deliberate and load-bearing.** The quote's own `id` is lowercase in the file; the
  conversation line's `quoteId` is the uppercase form of that same id. Making both the same casing
  would produce a passing test that proves nothing.
- Both records arrive in a single import, so the foreign key is evaluated within one transaction rather than
  across two runs.
- **The conversation is read back with its line and the quote in it.** A `200` from the import alone does not
  show that the line was stored and finds its quote.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-03-out
dotnet script scripts/testing/test-env.csx -- create --name qt-id-03 --port 18203 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Import a conversation line whose `quoteId` casing does not match its quote

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18203/api/v1/import --file docs/automated-testing/identity-and-casing/fixtures/conversation-quote-casing.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-03-out\import.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-03-out\import.json --length-equals errors=0
```

**Expected:** both commands exit `0`: the import is accepted, without errors.

**On failure:** a failed import is the defect this test exists to catch: the foreign key found no quote under the
line's own casing. Stop.

### 3. Read the conversation back

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18203/api/v1/conversations/f0abc210-0000-4000-8000-000000000212 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-id-03-out\conversation.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-id-03-out\conversation.json --length-equals lines=1 --equals lines.0.type=quote --equals lines.0.quote.id=f0abc210-0000-4000-8000-000000000211 --equals-json lines.0.quote.quote=docs/automated-testing/identity-and-casing/fixtures/conversation-quote-casing.json#quotes.0.quote
```

**Expected:** both commands exit `0`: the conversation has its one line, and the line holds the quote, under its
lowercase id and with its text.

**On failure:** no line, or a line without its quote, means the reference was stored in a form that matches no quote.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Reading | Value |
|---|---|
| Import | `200`, no errors |
| Lines of the conversation | 1, of type `quote` |
| Id of the quote in that line | `f0abc210-0000-4000-8000-000000000211` |
| Text of the quote in that line | the fixture's own |

## Canary

Build `efe1ffe7~1`, the commit before [#210](https://github.com/DutchJaFO/Quotinator/issues/210)'s first code
change, under a distinct tag, and run steps 1 to 3 against it. The conversation line's `quoteId` is written
in a casing its quote does not use, and until #210 canonicalized ids at capture the foreign key had
nothing to match, so step 2's import must answer `500`, and step 3 finds no conversation.

**Where the canary has been run, 2026-12-29.** On `efe1ffe7~1`: step 2 answered `500` and step 3 `404`. The import,
repeated on that build with its log read, gave `SQLite Error 19: 'FOREIGN KEY constraint failed'`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-id-03
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-id-03-out
```

**Expected:** the container, its volume and the output directory are gone.
