# The rule lookup reads the file's live content, not a cached decision

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #181

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Its content is this
test's own, from [`fixtures/rule-live-read/`](fixtures/rule-live-read/stored.json), in `{dataDir}/imports/`:

| File | Holds |
|---|---|
| `manifest.json` | the policy `review`, and `rules.json` as the rule file of `conflicting.json` |
| `stored.json` | one quote, with *The line as the first file has it.* |
| `conflicting.json` | the same quote, with *The line as the second file has it.* |
| `no-rules.json`, `keep-rule.json`, `replace-rule.json` | three forms of `rules.json`: no rule, `Keep` and `Replace` for that text |

It also runs with `Quotinator__AutoPurgeUserImportActions=false`. By default the actions of a file that was imported
completely are removed straight away, and steps 2 and 3 read them.

## Determinism

- **One container, never restarted.** Each step puts another rule file in place, empties the database with a Reset, and
  imports the same files again with a Reseed. A lookup that keeps what it read earlier in the same process therefore
  gives the previous step's outcome. Two containers cannot show that: the second has nothing to remember.
- **Three outcomes, each different from the one before.** No rule leaves the conflict pending, `Keep` settles it with the
  first text, `Replace` with the second.
- **The text is compared with the fixture that holds it**, and never with the other one's.

## Steps

### 1. Start without a rule, and find the conflict pending

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-15-data --delete C:\repos\Quotinator\.claude\temp\qt-import-15-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\stored.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\stored.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\conflicting.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\conflicting.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\no-rules.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\rules.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-15 --port 18615 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-15-data --env Quotinator__IncludeDefaultSources=false --env Quotinator__AutoPurgeUserImportActions=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18615/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-15-out\pending-none.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-15-out\pending-none.json --length-equals items=1 --equals items.0.entityType=Quote --equals items.0.actionType=Modify --equals items.0.entityId=b1810001-0000-4000-8000-000000000001 --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=quoteText
```

**Expected:** every command exits `0`: the quote's conflict is pending, on `quoteText` only.

**On failure:** without a conflict there is nothing for a rule to settle, and the steps below prove nothing. Stop.

### 2. Put a `Keep` rule in place, and import again

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\keep-rule.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\rules.json
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18615/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18615/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18615/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-15-out\actions-keep.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-15-out\actions-keep.json --where items:actionType=Unchanged --length-equals items=1 --equals items.0.status=Applied --equals-json items.0.incomingFields.quoteText=docs/automated-testing/import-and-staged-actions/fixtures/rule-live-read/stored.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url http://localhost:18615/api/v1/quotes/b1810001-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-15-out\quote-keep.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-15-out\quote-keep.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/rule-live-read/stored.json#quotes.0.quote
```

**Expected:** every command exits `0`: the second file's quote is recorded as `Unchanged`, because the rule gave it the
text already stored, and the stored quote still has the first file's text.

**On failure:** no `Unchanged` action, but a pending `Modify`, means the rule file was read as it stood in step 1.

### 3. Put a `Replace` rule in place, and import again

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-live-read\replace-rule.json C:\repos\Quotinator\.claude\temp\qt-import-15-data\imports\rules.json
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18615/api/v1/admin/database/reset --expect 200 --status
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18615/api/v1/admin/database/reseed --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18615/api/v1/import/actions?entityType=Quote&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-15-out\actions-replace.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-15-out\actions-replace.json --where items:actionType=Modify --length-equals items=1 --equals items.0.status=Applied --equals-json items.0.mergedFields.quoteText=docs/automated-testing/import-and-staged-actions/fixtures/rule-live-read/conflicting.json#quotes.0.quote
dotnet script scripts/testing/http.csx -- --url http://localhost:18615/api/v1/quotes/b1810001-0000-4000-8000-000000000001 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-15-out\quote-replace.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-15-out\quote-replace.json --equals-json quote=docs/automated-testing/import-and-staged-actions/fixtures/rule-live-read/conflicting.json#quotes.0.quote
```

**Expected:** every command exits `0`: the second file's quote is an applied `Modify`, and its recorded outcome and the
stored quote both have the second file's text.

**On failure:** no `Modify`, and the first file's text, means the `Keep` rule of step 2 is still being used.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Rule | The second file's quote | Stored text |
|---|---|---|
| None | `Modify`, pending on `quoteText` | not read |
| `Keep` | `Unchanged`, applied | the first file's |
| `Replace` | `Modify`, applied | the second file's |

**A rule for a field that belongs to the Source, 2026-07-25.** This document used a rule for `date` on a bundled
quote until #473. Such a rule changes only the action's `mergedFields`, never the date `GET /quotes/{id}` shows: that
one is the Source's own. `quoteText` belongs to the quote, so here the stored quote shows the outcome as well.

## Canary

**The control is inside the run.** Each step's outcome differs from the previous one's, so a lookup that keeps what it
read first passes step 1 and fails step 2, and one that always settles a conflict the same way passes one of steps 2
and 3 at most.

For the form without rule files, build `ef063340~1`, the commit before
[#181](https://github.com/DutchJaFO/Quotinator/issues/181)'s first code change, under a distinct tag, and run steps 1
to 3 against it. That build ignores the manifest's `ruleFile`, so step 1 passes, and the conflict stays pending in
steps 2 and 3: no `Unchanged` in step 2, and in step 3 a pending `Modify` and still the first file's text. Its Reset
keeps the actions recorded earlier and imports the files itself, so step 3 lists five of them.

**Where the canary has been run, 2026-12-29.** On `ef063340~1`: step 1 passed, and steps 2 and 3 failed as described.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-15
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-15-data --delete C:\repos\Quotinator\.claude\temp\qt-import-15-out
```

**Expected:** the container and both directories are gone.
