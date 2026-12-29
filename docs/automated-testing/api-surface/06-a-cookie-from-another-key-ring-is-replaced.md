# A cookie from another key ring is replaced on the first page

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** [#411](https://github.com/DutchJaFO/Quotinator/issues/411), [#503](https://github.com/DutchJaFO/Quotinator/issues/503)

## Preconditions

**Beyond the profile.** Three containers of this test's own, one after another on their own ports. Two use
the suite's shared key ring, which `test-env.csx` mounts at `/data/keys` by default; one uses `--own-keys`.
No quote is read, so all three start without any (`Quotinator__IncludeDefaultSources=false`).

An antiforgery cookie protected by a key the application does not have cannot be read, and the application
issues a new cookie in the same response. This is the situation of the Knowledgebase entry *The log reports
that an antiforgery token could not be decrypted*; the log itself is not read here. No browser-driven test
may ever meet it, which is what the shared key ring is for, and what step 3 proves.

**The test brings the cookie it validates** (developer, 2026-11-21: *if it has to validate a cookie then it
needs a cookie to validate*). Every request is made by `http.csx`, which saves the cookies a response sets
(`--cookies-out`) and sends a saved cookie with a later request (`--cookie-file`). No browser is involved,
so nothing is left behind for another test, and no page is closed that the test did not ask to close.

## Determinism

- **Every cookie a request sends is one the test saved itself.** Step 1's request sends none; every later
  request sends a cookie an earlier step of this test was issued. Nothing depends on what a browser held
  before the test began.
- **Only the antiforgery cookie is read.** It is what this document's subject issues and replaces; any
  other cookie a response sets is not counted.

## Steps

### 1. With no cookie, the shared-ring container issues one

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-06-out
dotnet script scripts/testing/test-env.csx -- create --name qt-api-06-a --port 18106 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18106/notifications --no-key --accept text/html --expect 200 --status --cookies-out C:\repos\Quotinator\.claude\temp\qt-api-06-out\a.cookies
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-api-06-out\a.cookies "\.AspNetCore\.Antiforgery\."
```

**Expected:** every command exits `0`: the page answers `200`, and the response sets an antiforgery cookie, as
any first visit does.

**On failure:** no antiforgery cookie means the page did not issue one, so every later step would send an
empty file and prove nothing. Stop: do not run step 2.

### 2. The same container does not replace its own cookie

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18106/notifications --no-key --accept text/html --expect 200 --status --cookie-file C:\repos\Quotinator\.claude\temp\qt-api-06-out\a.cookies --cookies-out C:\repos\Quotinator\.claude\temp\qt-api-06-out\a-again.cookies
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-no-text C:\repos\Quotinator\.claude\temp\qt-api-06-out\a-again.cookies "\.AspNetCore\.Antiforgery\."
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-a
```

**Expected:** every command exits `0`: the container reads the cookie it issued and sets no new one.

**On failure:** a new antiforgery cookie means the container could not read a cookie it issued itself, so
the comparison in steps 3 and 4 would mean nothing. Stop: do not run step 3.

### 3. A new container on the shared ring reads that cookie

```
dotnet script scripts/testing/test-env.csx -- create --name qt-api-06-b --port 18107 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18107/notifications --no-key --accept text/html --expect 200 --status --cookie-file C:\repos\Quotinator\.claude\temp\qt-api-06-out\a.cookies --cookies-out C:\repos\Quotinator\.claude\temp\qt-api-06-out\b.cookies
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-no-text C:\repos\Quotinator\.claude\temp\qt-api-06-out\b.cookies "\.AspNetCore\.Antiforgery\."
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-b
```

**Expected:** every command exits `0`. The container has a new volume and a new database, and still reads the
cookie step 1's container issued, because both read one key ring: no new cookie.

**On failure:** a new antiforgery cookie means the new container had keys of its own: `test-env.csx` did not
mount the shared ring. That is this test's red case: before #411 every test container started with its own
keys. Stop: do not run step 4.

### 4. A container with its own key ring replaces the cookie

```
dotnet script scripts/testing/test-env.csx -- create --name qt-api-06-c --port 18108 --own-keys --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:18108/notifications --no-key --accept text/html --expect 200 --status --cookie-file C:\repos\Quotinator\.claude\temp\qt-api-06-out\a.cookies --cookies-out C:\repos\Quotinator\.claude\temp\qt-api-06-out\c.cookies
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-api-06-out\c.cookies "\.AspNetCore\.Antiforgery\."
```

**Expected:** every command exits `0`: the page still answers `200`, and the response sets a replacement
antiforgery cookie.

**On failure:** no replacement cookie means the application kept a cookie it cannot read. Stop: do not run
step 5.

### 5. The replacement is read

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18108/notifications --no-key --accept text/html --expect 200 --status --cookie-file C:\repos\Quotinator\.claude\temp\qt-api-06-out\c.cookies --cookies-out C:\repos\Quotinator\.claude\temp\qt-api-06-out\c-again.cookies
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-no-text C:\repos\Quotinator\.claude\temp\qt-api-06-out\c-again.cookies "\.AspNetCore\.Antiforgery\."
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-c
```

**Expected:** every command exits `0`: the container reads the cookie it issued in step 4 and sets no new
one. The cookie is replaced on the first page only, which is this document's title.

**On failure:** a new cookie means the replacement was not accepted, so a browser would be issued a new
cookie on every page rather than once. Stop.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step and the cleanup passed.
Every request answered `200`. Step 1's first visit set one cookie, an antiforgery cookie. The revisit in step
2, the shared-ring container in step 3 and the revisit in step 5 each set none. The own-keys container in step
4 set one: the replacement antiforgery cookie.

## Canary

The control is inside the run. Steps 3 and 4 differ only in whether the container shares the key ring, and
send the same cookie: step 3 must read no new cookie, and step 4 must read a replacement. If sharing had no
effect, step 3 would read what step 4 reads, and the document fails.

A build before [#411](https://github.com/DutchJaFO/Quotinator/issues/411) is the pre-fix form, where every
container generated a key ring of its own and step 3 reads a replacement cookie.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-a
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-b
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-06-c
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-api-06-out
```

**Expected:** every command exits `0`. Each step destroys its own container already; these catch a run that
stopped early. The shared key ring, `.claude/temp/qt-keys`, stays: removing it makes the next browser-driven
test be issued a replacement cookie once.
