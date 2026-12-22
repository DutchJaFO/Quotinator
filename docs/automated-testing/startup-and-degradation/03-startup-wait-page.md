# From container start, /health answers without refusing once it has answered, reaches ready, and every endpoint then answers

**Smoke:** yes
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #280, #419, #438

## Preconditions

**Beyond the profile.** This test starts its own container (`qt-startup-03` / `qt-startup-03-data`) because it
watches `/health` from the moment the container starts, before the profile's readiness poll would return: the
profile hands back an already-healthy app. The volume must be new for the same reason it is new in the
profile, so that startup seeds and there is a startup to watch.

## Determinism

**Nothing depends on how fast the machine seeds.** Callers wait for `/api/v1/health` to answer `200` before
anything else, and no other endpoint is guaranteed to answer during startup (#438). So the watcher checks only
what every reading must hold: attempts may draw no answer until the first answer, while the application binds;
after it, every answer is `503` with `starting` or `200` with `healthy`; and `200` arrives within the limit. A
fast start gives the watcher fewer `503`s, or none; a slow one gives more. Every reading passes or fails by the
same rules.

**The watcher is compiled before the container starts.** `dotnet script` compiles a changed script on first
use. Its first command only prints its usage and exits `1`, so the compile is spent before the container runs.

Step 2 reads only after the watcher's `200`, when the application is ready.

## Explicitly not covered here

**What the application answers during the startup window.** How many requests land in it depends on how fast
the machine seeds, so it cannot be asserted from outside the application without varying between runs
([ADR 029](../../architecture-decisions/029-a-failing-t2-step-blocks-the-issue.md)). It is proven in process
instead, deterministically:

- `StartupWaitMiddlewareTests`: a gated request during startup answers `503` and never reaches its handler,
  with `Retry-After`; the body follows `Accept`, the HTML wait page for a browser and problem details for an API
  client; `/version` is gated (#419); `/health` is exempt.
- `StartupWindowTests`: the application answers while initialisation runs, `/health` with `503` *starting*
  and a gated read with `503`, because the server starts before initialisation (#280). Its red run, with
  initialisation moved ahead of the server's start, is #438's.

**What the database holds once seeding completes.** It depends on the bundled sources, and the documents under
`import-and-staged-actions/` that own the seed check it; step 2 reads only that `/version` carries a
`database` block at all.

## Steps

### 1. Watch /health from container start until it is ready

```
dotnet script scripts/testing/startup-health-watch.csx
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-03-out
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-03 --port 18403 --image quotinator:local --no-wait
dotnet script scripts/testing/startup-health-watch.csx -- --port 18403 --out C:\repos\Quotinator\.claude\temp\qt-startup-03-out\watch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-03-out\watch.json --equals finalStatus=200
```

**Expected:** the first command prints its usage and exits `1`. The watcher exits `0`, and its record's
`finalStatus` is `200`.

**On failure:** a refusal or any other status after the first answer, or a `503` that is not `starting`, means
the application stopped answering or answered something no caller can act on during startup. Reaching the
limit means it never became ready. Stop: do not run step 2.

### 2. Read every endpoint once the application is ready

The page request is a browser's, sending `Accept: text/html`. The quote read and the reset are an API
client's, sending `Accept: application/json`. The reset goes last, since it empties the database.

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18403/api/v1/health --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-03-out\health-ready.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-03-out\health-ready.json --equals status=healthy
dotnet script scripts/testing/http.csx -- --url http://localhost:18403/api/v1/version --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-03-out\version-ready.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-03-out\version-ready.json --equals status=ready --present database
dotnet script scripts/testing/http.csx -- --url http://localhost:18403/ --accept text/html --expect 200 --headers-out C:\repos\Quotinator\.claude\temp\qt-startup-03-out\page-ready.headers.json --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-03-out\page-ready.headers.json --contains Content-Type=text/html
dotnet script scripts/testing/http.csx -- --url http://localhost:18403/api/v1/quotes/random --accept application/json --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18403/api/v1/admin/database/reset?allowNoBackup=true" --method POST --accept application/json --expect 200 --status
```

**Expected:** every command exits `0`. `/health` reads `healthy`; `/version` reads `status=ready` with a
`database` block; the page is HTML; the quote read and the reset each answer `200`.

**On failure:** any of these failing after the watcher's `200` means the application reported itself ready
before it was. `/health`'s `200` is the only readiness signal a caller is given, and everything here relies on
it.

## Observed effect

**Measured 2026-12-20** against `quotinator:local` built from `aa464c93`, three runs, every command as
written: every step and its cleanup passed each time. The watcher's record per run:

| Run | No answer before the first | First status | `503` *starting* | Final status |
|---|---|---|---|---|
| 1 | 0 | `503` | 195 | `200` |
| 2 | 0 | `503` | 150 | `200` |
| 3 | 0 | `503` | 150 | `200` |

The port answered from the watcher's first attempt in every run: by the time `test-env.csx create` returns, the
application is listening and initialisation has not finished. The `503` count is how long seeding took, at the
watcher's pace, and is not asserted. Once ready, `/health` read `healthy`, `/version` `status=ready` with a
`database` block, the page `text/html; charset=utf-8`, and the quote read and the reset `200`.

## Canary

**No pre-fix build applies.** A build from before #280 refuses connections until seeding finishes and then
answers `200`, which passes this document: the watcher waits through attempts that draw no answer before the
first answer. That difference, *no answer* against *an answer that says wait*, is now `StartupWindowTests`'s to
prove, and its red run is recorded in #438's plan. The same goes for #419's refusal of a write during startup,
which `StartupWaitMiddlewareTests` proves.

The positive controls this run produces:

- **The watcher against a port nothing listens on exits `1` at its limit**, so a pass is never the absence of
  an answer:

  ```
  dotnet script scripts/testing/startup-health-watch.csx -- --port 18499 --out C:\repos\Quotinator\.claude\temp\qt-startup-03-nolistener.json --limit 5
  ```

  **Expected:** exit `1`, naming the 5-second limit.
- **Step 2's reads fail on an application that is not ready**, so they are not satisfied by the watcher's pass
  alone.

**Measured 2026-11-01**, before #438, against the document's previous steps, which read the startup window
directly:

| Build | Reading |
|---|---|
| `quotinator:canary-280`, from `c755e5b0` | No `503` is ever read: the port refuses connections until initialisation finishes, and the first answer is `200` |
| `quotinator:canary-419`, from `ea08cac3` | Only `/health` answers `503`; `/version`, the page, the reset and the JSON read answer `200`, the reset and the JSON read with `text/html` |

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-03
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-03-out
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-03-nolistener.json
```

**Expected:** the container, its volume and the output are gone, so the next run seeds from nothing.
