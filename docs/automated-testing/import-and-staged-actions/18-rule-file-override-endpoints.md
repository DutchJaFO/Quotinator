# Rule-file override endpoints, and the alias-candidate suggestion endpoint

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #153

## Preconditions

`GET` / `POST /generate` / `DELETE` under `/api/v1/import/rules/conflict`, plus the read-only
`GET /api/v1/import/rules/alias`.

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`. Its content is this
test's own, from [`fixtures/rule-override/`](fixtures/rule-override/stored.json). The first four files are in
`{dataDir}/imports/` when it starts; the last two are posted by the steps:

| File | Holds |
|---|---|
| `manifest.json` | the names of the next three files, and which rules belong to which content |
| `stored.json` | three quotes, loaded at the first start |
| `rules.json` | that file's conflict rules, for the second and third quote |
| `aliases.json` | that file's alias rules: `Xyzzycovered Pier!` is `Xyzzycovered Pier` |
| `conflicting.json` | the first quote with another text, imported in step 3 |
| `near-duplicate-titles.json` | two pairs of titles that differ in punctuation only, imported in step 6. The alias file covers one pair |

The endpoints name a file and where it belongs, `Bundled` or `UserImports`. Both origins go through the same
code; this test uses `UserImports`, so that the files are its own.

## Determinism

- **The rules are read before the override exists.** "The override still holds every rule the file had" can only
  fail against a file that had some, and this one has two.
- **The alias check has one pair that must be suggested and one that must not.** Without the first, an endpoint
  that never finds anything passes; without the second, so does one that ignores the alias file.
- **`near-duplicate-titles.json` is posted, not loaded from the imports folder.** Loaded there, the alias would
  be applied and the covered pair would become one Source.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-18-data --delete C:\repos\Quotinator\.claude\temp\qt-import-18-out --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-override\manifest.json C:\repos\Quotinator\.claude\temp\qt-import-18-data\imports\manifest.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-override\stored.json C:\repos\Quotinator\.claude\temp\qt-import-18-data\imports\stored.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-override\rules.json C:\repos\Quotinator\.claude\temp\qt-import-18-data\imports\rules.json --copy C:\repos\Quotinator\docs\automated-testing\import-and-staged-actions\fixtures\rule-override\aliases.json C:\repos\Quotinator\.claude\temp\qt-import-18-data\imports\aliases.json
dotnet script scripts/testing/test-env.csx -- create --name qt-import-18 --port 18618 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-import-18-data --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up. That it loaded the quotes shows in step 3, where another
text for the first one is a conflict.

**On failure:** every step below calls this container. Stop.

### 2. Confirm no override is active, and read the file's own rules

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/import/rules/conflict?fileName=rules.json&origin=UserImports" --no-key --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-before.json --equals isOverrideActive=false --length-equals rules=2 --equals rules.0.entityId=b1530002-0000-4000-8000-000000000002 --equals rules.1.entityId=b1530003-0000-4000-8000-000000000003
```

**Expected:** both commands exit `0`: without a key, the call answers with the file's own two rules, and no
override is active.

**On failure:** a `404` or no rules means the file was not found, and step 4 would prove nothing. Stop.

### 3. Stage a conflict, and decide it

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18618/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/rule-override/conflicting.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\batch.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18618/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-18-out\batch.json#pendingActionIds.0 --out C:\repos\Quotinator\.claude\temp\qt-import-18-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-18-out\decide-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/decide-keep.json --expect 204 --status
```

**Expected:** every command exits `0`: the first quote's conflict is staged and decided as `keep`.

**On failure:** without a decided action there is nothing to generate a rule from. Stop.

### 4. Generate the override from that batch, and read the rules again

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18618/api/v1/import/rules/conflict/generate?fileName=rules.json&origin=UserImports&batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-18-out\batch.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-18-out\generate-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-18-out\generate-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\generated.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\generated.json --equals isOverrideActive=true --equals rulesAdded=1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/import/rules/conflict?fileName=rules.json&origin=UserImports" --no-key --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-after.json --equals isOverrideActive=true --length-equals rules=3
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-after.json --where rules:entityId=b1530001-0000-4000-8000-000000000001 --length-equals rules=1 --equals rules.0.fields.0.field=quoteText --equals rules.0.fields.0.resolution=Keep
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-after.json --where rules:entityId=b1530002-0000-4000-8000-000000000002 --length-equals rules=1
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-after.json --where rules:entityId=b1530003-0000-4000-8000-000000000003 --length-equals rules=1
```

**Expected:** every command exits `0`: one rule was added, for the first quote, saying `Keep`, and **both rules the
file already had are still there**. The override is what a read now returns.

**On failure:** a rule for the second or third quote missing means the override replaced the file's rules instead of
adding to them.

### 5. Remove the override, and remove it again

```
dotnet script scripts/testing/http.csx -- --method DELETE --url "http://localhost:18618/api/v1/import/rules/conflict?fileName=rules.json&origin=UserImports" --expect 204 --status
dotnet script scripts/testing/http.csx -- --method DELETE --url "http://localhost:18618/api/v1/import/rules/conflict?fileName=rules.json&origin=UserImports" --expect 404 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/import/rules/conflict?fileName=rules.json&origin=UserImports" --no-key --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-removed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\rules-removed.json --equals isOverrideActive=false --length-equals rules=2
```

**Expected:** every command exits `0`: the first removal answers `204`, the second `404`, and a read returns the
file's own two rules again.

**On failure:** three rules on the last read mean the removed override is still being used.

### 6. Ask for alias candidates

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/import/rules/alias?fileName=aliases.json&origin=UserImports" --no-key --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\aliases-before.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\aliases-before.json --length-equals candidates=0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18618/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/rule-override/near-duplicate-titles.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/masterdata/sources?pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\sources.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\sources.json --equals totalCount=5
dotnet script scripts/testing/http.csx -- --url "http://localhost:18618/api/v1/import/rules/alias?fileName=aliases.json&origin=UserImports" --no-key --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-18-out\aliases-after.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-18-out\aliases-after.json --length-equals candidates=1 --contains candidates.0.titleA=Xyzzycandidate --contains candidates.0.titleB=Xyzzycandidate
```

**Expected:** every command exits `0`: no candidate before the import; after it five Sources, so all four new titles
are stored apart, and exactly one candidate, the pair the alias file does not cover. Neither call to the alias
endpoint needs a key.

**On failure:** no candidate means near-duplicates are not found; two mean the alias file is not looked at.

## Observed effect

**Measured 2026-12-29** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Read | Override active | Rules |
|---|---|---|
| Before generating | no | 2 |
| The answer to `generate` | yes | `rulesAdded` 1 |
| After generating | yes | 3, the file's own 2 among them |
| After the removal (`204`, then `404`) | no | 2 |

| Alias candidates | Count |
|---|---|
| Before the near-duplicate titles were imported | 0 |
| After | 1: `Xyzzycandidate Lighthouse` and `Xyzzycandidate: Lighthouse!` |

**The alias endpoint against the bundled content, 2026-07-26:** it surfaced 3 genuine near-duplicates the curated
alias file did not cover: `"When Harry Met Sally"` and `"When Harry Met Sally..."`, `"Avengers - Age of Ultron"`
and `"Avengers: Age of Ultron"`, and `"Airplane"` and `"Airplane!"`. All 3 were added to
`nikhilnamal17-source-aliases.json`, after which the bundled content had no candidate left. This document asked the
bundled content until #473, so it passed with an empty list and could not have noticed a detection that finds
nothing.

## Canary

Build `463b9901~1`, the commit before [#153](https://github.com/DutchJaFO/Quotinator/issues/153)'s first code
change, under a distinct tag, and run steps 1 to 6 against it. The override endpoints and the
alias-candidate endpoint are what #153 added, so each answers `404` there: steps 1 and 3 pass, and steps 2, 4, 5
and 6 fail.

**What this does not show.** That build has none of these endpoints, so it cannot show an override that drops the
file's own rules, or a check that ignores the alias file. Steps 4 and 6 hold a reading for each that would fail.

**Where the canary has been run, 2026-12-29.** On `463b9901~1`: every call to an override or alias endpoint answered
`404`; steps 1 and 3 passed.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-18
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-18-data --delete C:\repos\Quotinator\.claude\temp\qt-import-18-out
```

**Expected:** the container and both directories are gone.
