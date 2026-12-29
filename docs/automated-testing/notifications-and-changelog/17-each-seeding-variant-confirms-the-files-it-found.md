# A reseed confirms the files its configuration gives it, in each of the four seeding variants

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #302

## Preconditions

Beyond the profile: one container, `qt-notif-17`, publishing `18517`, started four times, each time on a new bind directory of
its own. Which files a seed finds is decided at startup by `Quotinator__IncludeDefaultSources` and by what is in
`{dataDir}/imports/`:

| Variant | Bundled files | A user file in `imports/` |
|---|---|---|
| A | no | no |
| B | yes | no |
| C | no | yes |
| D | yes | yes |

The user file is a copy of the bundled `quotinator-curated.json`, with the bundled manifest: copying a bundled file is the
ordinary way to customise one, and it puts the same file name in both places.

A unit test hands the initializer its list of files directly, so it cannot show that the setting produces an empty list, nor
that a file in `imports/` becomes the user's own. What a confirmation says about a file is
[`11`](11-clean-reseed-confirmation.md)'s subject.

**This document loads the bundled files, twice each in B and D, and so takes longer than a minute.** They are what the setting
includes or leaves out, so no file of the document's own can stand in for them.

## Determinism

- **No number of bundled files is written down.** B says how many there are, as long as it is more than none, and D is
  compared with B.
- **Every variant has a bind directory of its own.** `destroy` leaves a bind directory in place, so two variants on one
  directory would share a database, and the second would start with the first's notifications.
- **Every variant dismisses what the cold start wrote before it reseeds.** A cold start reports a file's rows as added and a
  reseed reports the same rows as already stored, so each is a confirmation of its own and the two would be counted together.
- **Origin is read from the payload, not inferred from a count.** Two files of one name were once told apart only by their
  counts happening to differ, and the second was suppressed as a duplicate when they did not. This document found that.
- **Two readings go through a committed page script**, which counts per origin. It reads the API from an address that has no
  page behind it, so no page is under test.
- **The log is read before each stop.** Stopping the application logs exceptions of its own.

## Steps

**Variant A, steps 1 and 2: no files.**

### 1. Start with no files, and reseed

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-17-out --delete C:\repos\Quotinator\.claude\temp\qt-notif-17a-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17b-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17c-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17d-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-17-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-17a-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-17b-data
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-17 --port 18517 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-17a-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18517/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18517/api/v1/admin/database/reseed --expect 200 --status
```

**Expected:** every command exits `0`: a reseed with nothing configured answers `200`, not an error.

### 2. It confirms nothing, and stays healthy

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18517/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-17-out\a.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-17-out\a.json --greater-than totalCount=0 --where items:metadataKind=reseedfileapplied --length-equals items=0
dotnet script scripts/testing/http.csx -- --url http://localhost:18517/api/v1/health --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-17 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-17 --bind C:\repos\Quotinator\.claude\temp\qt-notif-17a-data
```

**Expected:** every command exits `0`: other notifications exist, no confirmation does, from the cold start or from the reseed,
and the application is healthy. It does not confirm that nothing happened.

**Variant B, steps 3 and 4: the bundled files alone.**

### 3. Start with the bundled files, and reseed

```
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-17 --port 18517 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-17b-data
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18517/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18517/api/v1/admin/database/reseed --expect 200 --status
```

**Expected:** every command exits `0`.

### 4. It confirms bundled files, and only those

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --url "http://localhost:18517/api/v1/health#quotinator-curated.json" --wait-ms 500 --script-file scripts/testing/page-scripts/reseed-confirmations-by-origin.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-17-out\b.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-17-out\b.json --greater-than system=0 --equals-field total=system --equals user=0 --equals systemNamed=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-17 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-17 --bind C:\repos\Quotinator\.claude\temp\qt-notif-17b-data
```

**Expected:** every command exits `0`: more than none, all of bundled origin (`System`), the curated file once among them.

**Variant C, steps 5 and 6: the user's file alone.**

### 5. Start with one user file, and reseed

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\data\sources\quotinator-curated.json C:\repos\Quotinator\.claude\temp\qt-notif-17c-data\imports\quotinator-curated.json --copy C:\repos\Quotinator\data\sources\manifest.json C:\repos\Quotinator\.claude\temp\qt-notif-17c-data\imports\manifest.json
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-17 --port 18517 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-17c-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18517/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18517/api/v1/admin/database/reseed --expect 200 --status
```

**Expected:** every command exits `0`.

### 6. It confirms that file, as the user's own

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18517/api/v1/notifications?pageSize=0" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-17-out\c.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-17-out\c.json --where items:metadataKind=reseedfileapplied --where items:isDismissed=false --length-equals items=1 --equals items.0.metadata.origin=User --equals items.0.metadata.fileName=quotinator-curated.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-17 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-17 --bind C:\repos\Quotinator\.claude\temp\qt-notif-17c-data
```

**Expected:** every command exits `0`: one confirmation, of origin `User`, naming the file. This shows that a confirmation is
not something only bundled content gets.

**On failure:** with none, check that the file reached `/data/imports` in the container before concluding anything about the
application: a bind directory that did not arrive reads the same from the API.

**Variant D, steps 7 to 9: both.**

### 7. Start with the bundled files and the user's, and reseed

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\data\sources\quotinator-curated.json C:\repos\Quotinator\.claude\temp\qt-notif-17d-data\imports\quotinator-curated.json --copy C:\repos\Quotinator\data\sources\manifest.json C:\repos\Quotinator\.claude\temp\qt-notif-17d-data\imports\manifest.json
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-17 --port 18517 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-17d-data
dotnet script scripts/testing/dismiss-notifications.csx -- --url http://localhost:18517/api/v1
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18517/api/v1/admin/database/reseed --expect 200 --status
```

**Expected:** every command exits `0`.

### 8. It confirms what B did and one more, and tells the two files of one name apart

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --open
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --url "http://localhost:18517/api/v1/health#quotinator-curated.json" --wait-ms 500 --script-file scripts/testing/page-scripts/reseed-confirmations-by-origin.js --result-out C:\repos\Quotinator\.claude\temp\qt-notif-17-out\d.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-17-out\d.json --equals-json system=C:\repos\Quotinator\.claude\temp\qt-notif-17-out\b.json#system --equals user=1 --equals systemNamed=1 --equals userNamed=1 --not-empty userTypes --equals-field userTypes=systemTypes --equals-json systemTypes=C:\repos\Quotinator\.claude\temp\qt-notif-17-out\b.json#systemTypes
```

**Expected:** every command exits `0`: as many of bundled origin as in B, and one of the user's. The curated file is confirmed
twice, once per origin, both listing the same entity types: the user's copy repeats content the bundled one had already applied,
and its types are reported all the same, because the file did carry them.

**On failure:** two of origin `User`, or more of origin `System` than in B, means the bind directory held a database already.

### 9. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-17 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18517/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-17 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the four zero counts.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. Active confirmations after the reseed:

| Variant | Of bundled origin | Of the user's | Of `quotinator-curated.json` |
|---|---|---|---|
| A, no files | 0 | 0 | 0 |
| B, bundled | 5 | 0 | 1, bundled |
| C, one user file | 0 | 1 | 1, the user's |
| D, both | 5 | 1 | 2, one of each |

Both copies of the curated file in D listed the same seven types: characters, conversations, people, quotes, sound cues, sources
and stage directions. No exception was logged in any variant, until the malformed upload logged its `JsonReaderException`.

The run took 197 s, of which 69 s and 72 s were the first starts of B and D, each loading the bundled files.

## Canary

Build `aed54b2d`, the last commit before [#302](https://github.com/DutchJaFO/Quotinator/issues/302)'s first code change, under
a distinct tag, and run steps 1 to 8 with that image in place of `quotinator:local`, going on after a failure.

Steps 4, 6 and 8 must fail: nothing on that build writes a confirmation. Step 2 must pass, because it asserts that there is
none: on its own it says nothing, and the other three are what give it a meaning.

**Where the canary has been run, 2026-12-25.** On `aed54b2d` steps 4, 6 and 8 failed with no confirmation of either origin, and
steps 1, 2, 3, 5 and 7 passed. Every reseed answered `200`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/capture-page.csx -- --session C:\repos\Quotinator\.claude\temp\qt-notif-17-out\browser-session.json --close
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-17 --bind C:\repos\Quotinator\.claude\temp\qt-notif-17d-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-17a-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17b-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17c-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17d-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-17-out
```

**Expected:** the browser session, the container and every directory are gone. After a run that stopped before step 8, the first
command may report that no session is open.
