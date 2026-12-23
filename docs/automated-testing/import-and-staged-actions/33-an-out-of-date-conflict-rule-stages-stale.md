# A conflict rule whose recorded value is out of date stages Stale, and one that still holds is applied

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #153, #503

## Preconditions

**Beyond the profile.** The container runs with `Quotinator__IncludeDefaultSources=false` and starts on an
empty database with this test's own files in `{dataDir}/imports/`, from
[`fixtures/rule-staleness/`](fixtures/rule-staleness/), read in the manifest's order under `review`:

| File | Holds |
|---|---|
| `original.json` | two quotes, loaded first, so the next two files have something to disagree with |
| `outdated-rule.json` | the first quote with another text. Its rule file says *take the incoming value*, but records an incoming text the file no longer has |
| `current-rule.json` | the second quote with another text. Its rule file says the same, and records exactly the text the file has |

A rule records, per field, the incoming value it was written for (`recordedIncomingValue`, ADR 023). When the
file no longer offers that value, the rule was written for a different situation: it is never silently
reapplied, and the action stages `Stale`.

## Determinism

- **The fixture decides every reading.** The two rules differ in one thing only, whether the recorded value
  still matches, so a different outcome for the two can come from nothing else.
- **Each case is a file of its own.** A stale action holds its whole batch, so a stale quote beside a good
  one would hold that one back as well.
- **A first-boot seed reports through notifications**, one per file, not through a response. An alert names
  a file left with something to review, and what; a confirmation names a file that applied in full.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-33-data --delete C:\repos\Quotinator\.claude\temp\qt-import-33-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\original.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\original.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\outdated-rule.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\outdated-rule.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\outdated-rule-rules.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\outdated-rule-rules.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\current-rule.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\current-rule.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\current-rule-rules.json C:\repos\Quotinator\.claude\temp\qt-import-33-data\imports\current-rule-rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-33 --port 18633 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-33-data --env Quotinator__IncludeDefaultSources=false
```

**Expected:** the app reports healthy, so the seed has finished.

**On failure:** every step below reads this container. Stop rather than running them against an app that
never became healthy.

### 2. Confirm the rule that still holds was applied

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18633/api/v1/notifications?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-33-out\notifications.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-33-out\notifications.json --where items:metadataKind=reseedfileapplied --where items:metadata.fileName=current-rule.json --length-equals items=1 --sum-equals items.*.metadata.counts.*.modified=1
dotnet script scripts/testing/http.csx -- --url http://localhost:18633/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a330002 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-33-out\quote-current.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-33-out\quote-current.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\current-rule.json#quotes.0.quote
```

**Expected:** one confirmation for `current-rule.json`, reporting `1` modified, and the second quote now
reads that file's text: the rule was read, matched and applied.

**On failure:** the rule file was not read or not applied, so nothing in step 3 would say anything about
staleness. Stop.

### 3. Confirm the out-of-date rule was refused, and that the user is told

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-33-out\notifications.json --where items:metadataKind=importreviewpending --length-equals items=1 --equals items.0.metadata.fileName=outdated-rule.json --length-equals items.0.metadata.counts=1 --equals items.0.metadata.counts.0.status=Stale --equals items.0.metadata.counts.0.count=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18633/api/v1/import/actions?status=stale&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-33-out\stale.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-33-out\stale.json --equals totalCount=1 --equals items.0.entityType=Quote --equals items.0.actionType=Modify --equals items.0.status=Stale --equals items.0.entityId=3a7c5e10-6b2d-4f81-9c3e-5d1f0a330001
dotnet script scripts/testing/http.csx -- --url http://localhost:18633/api/v1/quotes/3a7c5e10-6b2d-4f81-9c3e-5d1f0a330001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-33-out\quote-outdated.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-33-out\quote-outdated.json --equals-json quote=C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-staleness\original.json#quotes.0.quote
```

**Expected:** one review alert, for `outdated-rule.json`, counting `1` as `Stale`; the stale list holds that
one `Modify` on the first quote; and the first quote still reads its original text.

**On failure:** an empty stale list with the first quote still on its original text means the conflict was
held for another reason: read its status. The first quote reading `outdated-rule.json`'s text means the rule
was reapplied although it was written for a different value, the defect this document exists to catch. Stop.

## Observed effect

**Measured 2026-12-23** against `quotinator:local`, a `4d2f0471` build. `current-rule.json` was confirmed
with `1` modified, and its quote reads the file's text. `outdated-rule.json` raised the only review alert,
`Stale: 1`; the stale list held one `Modify`, on the first quote, whose text was unchanged. The alert tells
the user: *Your imported file outdated-rule.json was reseeded, but 1 changes need your decision before they
can be applied.*

## Canary

**Step 2 is the control in every run**: a rule identical but for its recorded value is applied, so the
refusal in step 3 is about that value and not about rules never being read.

For the pre-fix form, build the commit before [#153](https://github.com/DutchJaFO/Quotinator/issues/153)'s
first code change, under a distinct tag, and run these steps against it: a rule whose recorded value no
longer matches is applied there rather than staged `Stale`, so step 3 fails. Not yet run.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-33 --bind C:\repos\Quotinator\.claude\temp\qt-import-33-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-33-data --delete C:\repos\Quotinator\.claude\temp\qt-import-33-out
```

**Expected:** the container and both directories are gone.
