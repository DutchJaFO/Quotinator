# An alias whose Source has been renamed stages Stale, and an alias that still holds is applied

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #153, #503

## Preconditions

**Beyond the profile.** The container runs with `Quotinator__IncludeDefaultSources=false` and starts on an
empty database with this test's own files in `{dataDir}/imports/`, from
[`fixtures/alias-staleness/`](fixtures/alias-staleness/), read in the manifest's order:

| File | Holds |
|---|---|
| `original.json` | two quotes, creating the Sources *Xyzzyalias Renamed Film* and *Xyzzyalias Unchanged Film* |
| `renamed-source.json` | a correction, by id, giving the first of them the title *Xyzzyalias Film Under Its New Title*, under `newest-wins` so it applies at once |
| `outdated-alias.json` | a quote whose alias still names *Xyzzyalias Renamed Film* |
| `current-aliases.json` | two quotes: one whose alias names *Xyzzyalias Unchanged Film*, which exists, and one whose alias names *Xyzzyalias First Seen Film*, which nothing has loaded yet |

An alias is stale when the Source it names as canonical exists **under a different current title**. A
canonical title nothing has loaded yet is not that: the alias is there to guide the Source's first creation.

## Determinism

- **The fixture decides every reading.**
- **The correction carries the Source's own id**, which is what a correction entry is for. A Source's id is
  derived from the title and type it was created with and never changes afterwards, so it is known in
  advance: `deeeeab8-e86f-8444-b7d4-f909ea2fe914` is `EntityIdentity.SourceId("Xyzzyalias Renamed Film",
  "movie")`. Step 2 confirms the correction reached that Source.
- **Each outcome is a file of its own.** A stale action holds its whole batch, so a stale quote beside a good
  one would hold that one back as well.
- **A first-boot seed reports through notifications**, one per file, as in
  [`33`](33-an-out-of-date-conflict-rule-stages-stale.md).

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-34-data --delete C:\repos\Quotinator\.claude\temp\qt-import-34-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\original.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\original.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\renamed-source.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\renamed-source.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\outdated-alias.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\outdated-alias.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\outdated-alias-aliases.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\outdated-alias-aliases.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\current-aliases.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\current-aliases.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\current-aliases-aliases.json C:\repos\Quotinator\.claude\temp\qt-import-34-data\imports\current-aliases-aliases.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-34 --port 18634 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-34-data --env Quotinator__IncludeDefaultSources=false
```

**Expected:** the app reports healthy, so the seed has finished.

**On failure:** every step below reads this container. Stop rather than running them against an app that
never became healthy.

### 2. Confirm the Source was renamed

```
dotnet script scripts/testing/http.csx -- --url http://localhost:18634/api/v1/masterdata/sources/deeeeab8-e86f-8444-b7d4-f909ea2fe914 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\renamed-source.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\renamed-source.json --equals-json title=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\renamed-source.json#sources.0.title
dotnet script scripts/testing/http.csx -- --url http://localhost:18634/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a340001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-renamed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-renamed.json --equals-json source=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\alias-staleness\renamed-source.json#sources.0.title
```

**Expected:** the Source carries its new title, and the quote that created it under the old one is served
with the new one, so this is a rename of that Source and not a second Source beside it.

**On failure:** nothing was renamed, so no alias can be stale. A setup failure, not a staleness result: stop.

### 3. Confirm the aliases that still hold were applied

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18634/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\notifications.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\notifications.json --where items:metadataKind=reseedfileapplied --where items:metadata.fileName=current-aliases.json --length-equals items=1
dotnet script scripts/testing/http.csx -- --url http://localhost:18634/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a340005 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-existing.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-existing.json --equals "source=Xyzzyalias Unchanged Film"
dotnet script scripts/testing/http.csx -- --url http://localhost:18634/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a340006 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-first-seen.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\quote-first-seen.json --equals "source=Xyzzyalias First Seen Film"
```

**Expected:** one confirmation for `current-aliases.json`; its first quote is served under the existing
Source its alias names, and its second under the Source its alias created. Neither is stale.

**On failure:** a quote served under its raw spelling, or not at all, means a good alias was not applied. The
second one missing is the defect #153 found twice: a first creation reported as staleness. Stop.

### 4. Confirm the out-of-date alias was refused, and that the user is told

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\notifications.json --where items:metadataKind=importreviewpending --length-equals items=1 --equals items.0.metadata.fileName=outdated-alias.json --length-equals items.0.metadata.counts=1 --equals items.0.metadata.counts.0.status=Stale --equals items.0.metadata.counts.0.count=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18634/api/v1/import/actions?status=stale&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-34-out\stale.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-34-out\stale.json --equals totalCount=1 --equals items.0.entityType=Quote --equals items.0.actionType=Add --equals items.0.status=Stale --equals items.0.entityId=3a7c5e10-6b2d-4f81-9c3e-5d1f0a340004
dotnet script scripts/testing/http.csx -- --url http://localhost:18634/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a340004 --expect 404 --status
```

**Expected:** one review alert, for `outdated-alias.json`, counting `1` as `Stale`; the stale list holds that
one `Add`; and the quote is not served, since it waits for a decision.

**On failure:** an empty stale list with the quote served means the alias was followed to a Source that no
longer carries the title it names, the defect this document exists to catch. Stop.

## Observed effect

**Measured 2026-12-23** against `quotinator:local`, a `4d2f0471` build. The Source and the quote that created
it both read *Xyzzyalias Film Under Its New Title*. `current-aliases.json` was confirmed, its quotes served
under *Xyzzyalias Unchanged Film* and *Xyzzyalias First Seen Film*. `outdated-alias.json` raised the only
review alert, `Stale: 1`; the stale list held one `Add`, and that quote answered `404`.

## Canary

**Step 3 is the control in every run**: two aliases that still hold are applied, one to an existing Source
and one creating its Source, so the refusal in step 4 is about the rename.

For the pre-fix form, build the commit before [#153](https://github.com/DutchJaFO/Quotinator/issues/153)'s
first code change, under a distinct tag, and run these steps against it: nothing there compares an alias with
the Source it names, so step 4 finds no stale action. Not yet run.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-34 --bind C:\repos\Quotinator\.claude\temp\qt-import-34-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-34-data --delete C:\repos\Quotinator\.claude\temp\qt-import-34-out
```

**Expected:** the container and both directories are gone.
