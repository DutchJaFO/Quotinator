# The source refresh is off unless it is turned on, and still works when it is

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #424, #462

## Preconditions

**Beyond the profile.** A source server under this test's control, on a Docker network of this test's own,
and two application containers on that network, each on a bind directory holding the fixture manifest and
its local copy, so the host can see whether anything was downloaded:

- `qt-source-07`, the [source server](../../../tools/Quotinator.Tools.SourceServer/README.md), publishing
  `20407` for its control endpoints and serving `fixtures/source-server/remote-quotes.json`, which holds
  quote B. Built from this branch first:
  `docker build -f tools/Quotinator.Tools.SourceServer/Dockerfile -t quotinator-source-server:local .`
- `qt-startup-07`, publishing `18407`, created with `--unset Quotinator__AutoUpdateSources`, so the
  setting is absent and the application's own default decides;
- `qt-startup-07b`, publishing `19407`, created with `--env Quotinator__AutoUpdateSources=true`.

Both application containers run with `Quotinator__IncludeDefaultSources=false`, so the bundled manifest and
its GitHub entries are not loaded, and read `imports/manifest.json`
(`fixtures/source-server-manifest.json`), whose only entry, `remote-quotes.json`, names
`http://qt-source-07:8080/sources/remote-quotes.json` as its `downloadUrl`. The local copy beside it
(`fixtures/source-server-local-quotes.json`) holds quote A, which the served file does not.

Since #424 the refresh is opted into rather than out of. This proves the default is off, that turning it on
reaches the upstream, and that an upstream that is down, answers an error status or serves an unusable body
leaves the application healthy and the cached copy kept.

## Determinism

**No request leaves the project.** With the bundled sources left out, the only `downloadUrl` the application
holds is the source server's, which this test starts, stops and sets. Every state the steps read is one the
test chose ([#462](https://github.com/DutchJaFO/Quotinator/issues/462)).

**Step 1 needs the setting absent, not `false`.** The Fresh profile pins it to `false`, which would pass
step 1 whatever the default was. `--unset` leaves the pin out, and the step confirms from inside the
container that the variable is not set before it reads anything else.

**Absence is measured at the server, and step 2 is its positive control.** Step 1 reads an empty request
record; step 2 reads the same record, through the same endpoint, holding the download. Quote B is the
same pair in the application: it can only arrive by download, since the local copy holds quote A, so its
`404` in step 1 and `200` in step 2 tell the two apart.

**The request record starts empty on every server start.** Step 4 restarts the server, so its counts are
counted from that restart, and it sets each mode only after the readiness wait, since a restart also
returns the mode to `normal`.

**A refresh never touches the database**, so quote B answering `200` after a failed refresh shows only
that the application still serves what it loaded. What shows the cached copy is kept is the refresh's own
result: a `failed` outcome carries a `lastRefreshedAtUtc` only when it fell back to a valid cached copy,
and none when it fell back to the local file, with the cached file itself still holding quote B.

**The response tells the states apart.** `POST /api/v1/admin/sources/refresh` asks the same updater startup
uses, and names an outcome per source: `uptodate` with the network not allowed, `updated` when it
downloaded, `failed` when it could not. The default itself is also proven in-process by
`SourceRefreshDefaultTests.AutoUpdateSources_KeyAbsent_IsOff`, and the wiring by
`SourceRefreshDefaultTests.Startup_AutoUpdateSourcesExplicitlyTrue_AllowsNetwork`.

## Steps

### 1. With the setting absent, startup fetches nothing, and neither does a refresh

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-07 --delete C:\repos\Quotinator\.claude\temp\qt-startup-07b --delete C:\repos\Quotinator\.claude\temp\qt-startup-07-out --delete C:\repos\Quotinator\.claude\temp\qt-source-07 --copy docs/automated-testing/startup-and-degradation/fixtures/source-server-manifest.json C:\repos\Quotinator\.claude\temp\qt-startup-07\imports\manifest.json --copy docs/automated-testing/startup-and-degradation/fixtures/source-server-local-quotes.json C:\repos\Quotinator\.claude\temp\qt-startup-07\imports\remote-quotes.json --copy docs/automated-testing/startup-and-degradation/fixtures/source-server-manifest.json C:\repos\Quotinator\.claude\temp\qt-startup-07b\imports\manifest.json --copy docs/automated-testing/startup-and-degradation/fixtures/source-server-local-quotes.json C:\repos\Quotinator\.claude\temp\qt-startup-07b\imports\remote-quotes.json --copy docs/automated-testing/startup-and-degradation/fixtures/source-server/remote-quotes.json C:\repos\Quotinator\.claude\temp\qt-source-07\remote-quotes.json
docker network create qt-net-07
docker run -d --name qt-source-07 --network qt-net-07 -p 20407:8080 -v C:\repos\Quotinator\.claude\temp\qt-source-07:/fixtures:ro quotinator-source-server:local --fixtures /fixtures
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:20407/control/mode --field mode --in normal
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-07 --port 18407 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-07 --network qt-net-07 --unset Quotinator__AutoUpdateSources --env Quotinator__IncludeDefaultSources=false
docker inspect -f "{{.Config.Env}}" qt-startup-07
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-off-startup.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-off-startup.json --length-equals requests=0
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:18407/api/v1/admin/sources/refresh?force=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-off.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-off.json --length-equals results=1 --equals results.0.outcome=uptodate
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-off-refresh.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-off-refresh.json --length-equals requests=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-absent C:\repos\Quotinator\.claude\temp\qt-startup-07\imports\download
dotnet script scripts/testing/http.csx -- --url http://localhost:18407/api/v1/quotes/46200000-0000-4000-8000-00000000000a --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18407/api/v1/quotes/46200000-0000-4000-8000-00000000000b --expect 404 --status
```

**Expected:** the server reports `normal`; the environment list printed by `docker inspect` has
`Quotinator__IncludeDefaultSources=false` and no `Quotinator__AutoUpdateSources`; the server's request record
is empty after startup and still empty after a forced refresh that reads `uptodate`; nothing is at
`imports/download`; quote A answers `200` and quote B `404`: the local copy was loaded and nothing was
downloaded, even when asked.

**On failure:** the variable in the list means `--unset` did not remove the profile's pin, and the rest of
the step tests the pin rather than the default. A request in the record, an outcome other than `uptodate`,
or quote B answering `200`, with the setting confirmed absent, means the default is still on. Quote A
answering `404` means the imports manifest was not read, and nothing after it tests the refresh. Stop in
every case.

### 2. With the setting turned on and the server up, startup downloads the file

```
dotnet script scripts/testing/test-env.csx -- create --name qt-startup-07b --port 19407 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-startup-07b --network qt-net-07 --env Quotinator__AutoUpdateSources=true --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-on-startup.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-on-startup.json --length-equals requests=1 --equals requests.0.method=GET --equals requests.0.path=/sources/remote-quotes.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-07b\imports\download\remote-quotes.json 46200000-0000-4000-8000-00000000000b
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:19407/api/v1/admin/sources/refresh?force=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-on.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-on.json --length-equals results=1 --equals results.0.outcome=updated --not-empty results.0.lastRefreshedAtUtc
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-on-refresh.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-on-refresh.json --length-equals requests=2
dotnet script scripts/testing/http.csx -- --url http://localhost:19407/api/v1/quotes/46200000-0000-4000-8000-00000000000b --expect 200 --status
```

**Expected:** the server recorded one `GET /sources/remote-quotes.json`, made by startup itself before
anything asked; `imports/download/remote-quotes.json` holds quote B; the forced refresh reads `updated` with
a `lastRefreshedAtUtc`, and the server then holds two requests; quote B answers `200`, which only the
download can have supplied. This is step 1's positive control: the same record that read none reads one,
and the same quote that answered `404` answers `200`.

**On failure:** an empty record, or `uptodate`, with the setting explicitly on means the setting no longer
reaches the refresh, which `SourceRefreshDefaultTests.Startup_AutoUpdateSourcesExplicitlyTrue_AllowsNetwork`
should have caught first. A request in the record with a `failed` outcome means the application reached the
server but did not accept the file. Stop either way.

### 3. With the server down, a refresh fails and the cached copy is kept

```
docker stop qt-source-07
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:19407/api/v1/admin/sources/refresh?force=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-down.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-down.json --length-equals results=1 --equals results.0.outcome=failed --not-empty results.0.lastRefreshedAtUtc
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-07b\imports\download\remote-quotes.json 46200000-0000-4000-8000-00000000000b
dotnet script scripts/testing/http.csx -- --url http://localhost:19407/api/v1/health --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19407/api/v1/quotes/46200000-0000-4000-8000-00000000000b --expect 200 --status
```

**Expected:** the forced refresh reads `failed` with a `lastRefreshedAtUtc`, so it fell back to the cached
copy; the cached file still holds quote B; health answers `200`; quote B answers `200`.

**On failure:** `failed` with no `lastRefreshedAtUtc` means the refresh fell back to the local file and
dropped the download it had. Health other than `200` means an unreachable upstream degrades the
application. Stop either way.

### 4. With the server answering an error status, then an unusable body, a refresh fails and the cached copy is kept

```
docker start qt-source-07
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:20407/control/mode --field mode --in normal
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:20407/control/mode --json-file docs/automated-testing/startup-and-degradation/fixtures/source-server-mode-status-503.json --expect 200
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:19407/api/v1/admin/sources/refresh?force=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-status.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-status.json --length-equals results=1 --equals results.0.outcome=failed --not-empty results.0.lastRefreshedAtUtc
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-status.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-status.json --length-equals requests=1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:20407/control/mode --json-file docs/automated-testing/startup-and-degradation/fixtures/source-server-mode-unusable.json --expect 200
dotnet script scripts/testing/http.csx -- --method POST --url "http://localhost:19407/api/v1/admin/sources/refresh?force=true" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-unusable.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\refresh-unusable.json --length-equals results=1 --equals results.0.outcome=failed --not-empty results.0.lastRefreshedAtUtc
dotnet script scripts/testing/http.csx -- --url http://localhost:20407/control/requests --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-unusable.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-startup-07-out\requests-unusable.json --length-equals requests=2
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --expect-text C:\repos\Quotinator\.claude\temp\qt-startup-07b\imports\download\remote-quotes.json 46200000-0000-4000-8000-00000000000b
dotnet script scripts/testing/http.csx -- --url http://localhost:19407/api/v1/health --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:19407/api/v1/quotes/46200000-0000-4000-8000-00000000000b --expect 200 --status
```

**Expected:** the server reports `normal` after the restart, and accepts each mode with `200`. With `503`
set, the forced refresh reads `failed` with a `lastRefreshedAtUtc` and the server holds one request since
its restart; with the unusable body set, the same, and the server holds two. The cached file still holds
quote B, health answers `200`, and quote B answers `200`.

**On failure:** `updated` under the error status means a non-success status was accepted as a download;
`updated` under the unusable body means content that is not quote JSON reached the cache. A request count
that did not grow means the refresh never reached the server, and its `failed` says nothing about the mode.
Stop in every case.

### 5. Nothing was thrown that a network call does not explain

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-07b --pattern "thrown: (?!SocketException|TaskCanceledException|OperationCanceledException|HttpRequestException|IOException|JsonReaderException)" --exactly 0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-07b --pattern "thrown: JsonReaderException" --exactly 1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:19407/api/v1/import --file docs/automated-testing/startup-and-degradation/fixtures/malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-07b --pattern "thrown: JsonReaderException" --at-least 2
```

**Expected:** no exception of a type that neither a network call nor step 4's unusable body explains was
thrown; exactly one `JsonReaderException` is logged before the upload, step 4's; the malformed upload answers
`422`, and at least one more `JsonReaderException` is logged. That rising count is the positive control that
makes the zero mean something: the logger records what is thrown.

**A refresh against a stopped server, or a download cut short, can throw the five network types excluded
there**: see the Knowledgebase entry *A cancelled socket or transport connection*. **Step 4's unusable body
throws a `JsonReaderException`** as the refresh validates it: `SourceQuoteFileReader.TryParse` parses the body
and catches the exception, so the body is rejected and the cache kept, and the exception logger records the
throw. Any other type is an issue.

**On failure:** a count other than one before the upload means step 4's body was parsed a different number of
times than once, or something else failed to parse; read the log before going on. Stop.

## Observed effect

**Measured 2026-12-21** against `quotinator:local` and `quotinator-source-server:local`, both built from
`17ea02ef`, every command run as written, one at a time, with `C:\repos\Quotinator` replaced by that worktree,
`C:\repos\Quotinator\.claude\worktrees\issue-469-409f9d`. The readings were those of 2026-12-20, three runs
against `quotinator:local` at `b738bcdb`, the same readings in each. With
the setting absent the server's record held 0 requests after startup and after the forced refresh, which read
`uptodate`, and quote A answered `200`, quote B `404`. Turned on, the record held 1
`GET /sources/remote-quotes.json` from startup, the forced refresh read `updated` and made it 2, and quote B
answered `200`. With the server stopped, then answering `503`, then serving a body that is not JSON, each forced
refresh read `failed` carrying the `lastRefreshedAtUtc` of the last download, the cached file still held quote B,
and health and quote B answered `200`; the record grew by one for each of the last two. One
`JsonReaderException` was logged before the malformed upload and two after, and no other unexplained type.

## Canary

Built from `29b55805`, the commit before #424's first code change, as `quotinator:canary-424`, via
`git worktree add` and `docker build`, and run through step 1 with `--image quotinator:canary-424` on its
`create`. Step 1 must find a request at the server: on that build the refresh is on by default.

**Measured 2026-12-20**: on `quotinator:canary-424`, with the setting confirmed absent, the server recorded
`GET /sources/remote-quotes.json` at startup, and step 1's `--length-equals requests=0` failed with 1. An
earlier version of this document, which downloaded from GitHub, was measured the same way on 2026-11-01.

**A document that is ever run against more than one build names its image in every `create`.** The first
attempt at this canary named none, so `test-env.csx` used its default, `quotinator:local`, and the "canary"
run was the current build twice.

## Cleanup

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-startup-07 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-07 --bind C:\repos\Quotinator\.claude\temp\qt-startup-07
dotnet script scripts/testing/test-env.csx -- destroy --name qt-startup-07b --bind C:\repos\Quotinator\.claude\temp\qt-startup-07b
docker rm -f qt-source-07
docker network rm qt-net-07
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-startup-07 --delete C:\repos\Quotinator\.claude\temp\qt-startup-07b --delete C:\repos\Quotinator\.claude\temp\qt-startup-07-out --delete C:\repos\Quotinator\.claude\temp\qt-source-07
```

**Expected:** the `log` command exits `0`: with the setting absent nothing reaches the network, so nothing
has a reason to throw, which step 5's positive control lets this zero mean. Both application containers,
the server and the network are removed.
