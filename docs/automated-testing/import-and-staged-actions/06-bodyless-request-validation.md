# A bodyless import request is rejected with an actionable message, not a bare 400

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #154

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`: no content is
needed. No file, no `Content-Type`, no `batchId`: the absence *is* the input.

## Determinism

**This can only be proven live, and that is the reason the test exists.**
`WebApplicationFactory`'s in-memory TestServer handles a bodyless request differently than real Kestrel
does, so the unit suite cannot establish this behaviour at all. A passing unit test here would be
evidence about the TestServer, not about the application.

**The `detail` is never asserted against its exact wording.** The text is localised, so it varies with the
request's `Accept-Language`. What the test is about is that a `detail` exists at all, which a bare `400` does
not carry, and that it names `batchId`, which no language translates.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-06-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-06 --port 18606 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Post an import request with no body at all

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18606/api/v1/import --expect 422 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-06-out\bodyless.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-06-out\bodyless.json --equals status=422 --contains detail=batchId --not-empty traceId
```

**Expected:** both commands exit `0`: `422`, with a `detail` naming the `batchId` that would do instead of a
file, and a `traceId`. **Not** a bare `400` with no `detail` at all.

**On failure:** a bare `400` means the framework's binder answered before the handler; see *Observed effect*.

### 3. Post a bodyless request naming an unknown `batchId`

```
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18606/api/v1/import?batchId=00000000-0000-0000-0000-000000000000" --expect 404 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-06-out\unknown.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-06-out\unknown.json --equals status=404 --not-empty detail --not-empty traceId
```

**Expected:** both commands exit `0`: `404` (unknown batch) even with zero body and no `Content-Type`, so a
missing body does not keep `batchId` mode from looking the batch up, again with its own `detail` and
`traceId`.

**On failure:** a `400` or `422` means the handler wanted a body although a `batchId` was given.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

A bodyless `POST /import` returns an RFC 4918 problem document:

```json
{"type":"https://tools.ietf.org/html/rfc4918#section-11.2","title":"Unprocessable Entity","status":422,
 "detail":"You must provide either a file to import or a batchId to apply an already-staged batch.",
 "traceId":"..."}
```

Naming an unknown `batchId` returns an RFC 9110 one:

```json
{"type":"https://tools.ietf.org/html/rfc9110#section-15.5.5","title":"Not Found","status":404,
 "detail":"No import batch exists with that id.","traceId":"..."}
```

**The `detail` text is what an operator actually sees**, and it is specific to the missing input rather
than generic, which is the whole point of the `422`-over-`400` distinction this test exists for. Both
carry a `traceId`, so a report of either can be tied back to its request in the log.

**If this regresses to a bare `400`**, `POST /import`'s handler is binding `IFormFile`/`[FromForm]`
parameters automatically again instead of reading `HttpRequest` manually; see `ImportEndpoints.cs`'s
`HandleImportFromRequestAsync`.

## Canary

Build a commit from before `2c9dab11`, [#154](https://github.com/DutchJaFO/Quotinator/issues/154)'s fix, under a
distinct tag, and run steps 1 to 3 against it. `44248bc2~1` serves, and is
[`03`](03-batch-id-mode-alias.md)'s canary too. Both must answer the framework
binder's bare `400` with no actionable message, which is the reply this document exists to keep from
returning.

**This document has to be live, and a `WebApplicationFactory` test cannot replace it.** Real Kestrel
and `TestServer` treat a request with no body at all differently, so the in-process form would assert
something the deployed application never does.

Steps 2 and 3 are a pair rather than a repetition: no body at all, and no body while naming an
unknown `batchId`. The second is what distinguishes a handler that validates its input from one that
rejects everything bodyless before looking.

**Where the canary has been run, 2026-12-26.** Against `44248bc2~1`, step 1 passed and steps 2 and 3 failed: both
calls answered `400` with no `detail`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-06
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-06-out
```

**Expected:** the container, its volume and the output directory are gone.
