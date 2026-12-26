# A reseed of the bundled files finds no stale conflict rule, and says it looked

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #153

## Preconditions

Each field a `ConflictResolutionRule` governs records its own `recordedIncomingValue`: the value that
field's incoming side held when the rule was authored (ADR 023). When that no longer matches the current
staging run's real incoming value, the rule is never silently reapplied: the action stages `Stale`.

The shipped rule files are correct, so a reseed of the bundled files must find none. This document checks
that, and that the application says it compared the rules at all.

Beyond the Fresh profile: **a reseed is required; the profile's own first boot cannot exercise this.**
`POST /admin/database/reseed` re-plans every bundled file against the now-populated database, the same
thing a real redeployment against an already-seeded volume does. This test issues that reseed itself.

## Determinism

**The bundled content is this document's subject**: whether a shipped rule has gone out of date can only be
asked of the shipped files. No count of it is asserted: the number of reports is compared with the number
of batches the first seed created, in the same run.

**The profile's own readiness poll gates the seed.** A `status=stale` check against a container still
working through its files reads a partially-seeded, misleading state.

**The empty list is explained by the reseed's own response, never by the audit trail.** Measured
2026-11-13, a count of `Purged` audit rows proved nothing: the seed writes one for every batch whatever it
removed. The reseed's response says so directly, file by file (#348).

## Explicitly not covered here

**That a rule which has gone out of date stages `Stale`**:
[`33`](33-an-out-of-date-conflict-rule-stages-stale.md) proves it on files of its own, with a rule that
still holds beside it. It was this document's step 4 until 2026-12-23, where the failure of step 3 kept it
from ever being run (#503).

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-16-out --create-directory C:\repos\Quotinator\.claude\temp\qt-import-16-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-16 --port 18616 --image quotinator:local
```

**Expected:** the app reports healthy, so the bundled seed has finished.

**On failure:** every step below reads this container. Stop rather than running them against an app that
never became healthy.

### 2. Confirm the bundled seed produced content

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18616/api/v1/quotes?page=1&pageSize=1" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-16-out\quotes.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-16-out\quotes.json --greater-than totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18616/api/v1/import/batches?type=seed&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-16-out\seed-batches.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-16-out\seed-batches.json --greater-than totalCount=0
```

**Expected:** at least one quote and at least one seed batch, so the reseed re-plans against a populated
database rather than an empty one.

**On failure:** nothing was seeded, and a reseed would stage only additions. Stop.

### 3. Reseed, and confirm no rule is stale and that the rules were compared

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18616/api/v1/admin/database/reseed --expect 200 --status --timeout 300 --body-out C:\repos\Quotinator\.claude\temp\qt-import-16-out\reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-16-out\reseed.json --length-equals-json reports=C:\repos\Quotinator\.claude\temp\qt-import-16-out\seed-batches.json#totalCount --sum-equals reports.*.entityTypes.*.pending=0 --sum-equals reports.*.entityTypes.*.stale=0 --sum-equals reports.*.entityTypes.*.modified=0 --sum-equals reports.*.entityTypes.*.blocked=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18616/api/v1/import/actions?status=stale&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-16-out\stale.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-16-out\stale.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-16 --pattern "rule staleness evaluated" --at-least 1
```

**Expected:** the reseed answers `200` with one report per batch the first seed created, and every
report's `pending`, `stale`, `modified` and `blocked` counts add up to `0`; the stale list is empty; and
the log holds a line stating that rule staleness was **evaluated**.

**Each reading rules out a different way of producing that empty list**, which is why an empty list on
its own establishes nothing:

| Reading | Rules out |
|---|---|
| One report per seeded file in the reseed's response | The reseed never re-planned anything |
| Every count `0` in that response | Stale actions were staged and then removed, leaving an empty list behind: the reseed staged none |
| Evaluation line present | The mechanism never compared the rules at all |

**`stale=0` cannot carry the last one.** It is produced identically by *compared the shipped rules, none
had drifted* and by *never compared anything*.

**On failure:** a different number of reports means the reseed did not re-plan every file, a setup failure
rather than a staleness result. A sum above `0` means the bundled files now conflict with what they
themselves loaded: read which report and entity type carry it. A missing evaluation line fails this step:
nothing then shows that the rules were compared, which is
[#347](https://github.com/DutchJaFO/Quotinator/issues/347)'s to fix; see the index's *When the expected
situation does not occur*, cause 3. In every case, stop.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: `5` seed batches and `795` quotes.
The reseed's response carried `5` file reports, whose pending, stale, modified and blocked counts each added
up to `0` over `21` entity types; the stale list was empty. The log held `0` evaluation lines, so step 3
failed there: the #347 gap.

**Live-verified 2026-07-26 against a genuine, pre-existing data bug this mechanism caught on its first
real run, not a contrived fixture.** `nikhilnamal17-conflict-rules.json`'s Zootopia rule
(`entityId: 10e3fb48-…`, governing `quoteText` with `Keep`) had its snapshot recorded with a straight
apostrophe (`Life's`), while the real bundled `NikhilNamal17_popular-movie-quotes.json` entry uses a curly
one. A genuine drift between the rule's recorded assumption and reality, caught by the mechanism rather
than by review.

## Canary

**[`33`](33-an-out-of-date-conflict-rule-stages-stale.md) is the control.** This document reads an empty
stale list, which a working staleness check, a disabled one and a regressed `status=` filter all produce
alike. `33` makes staleness fire and reads it through the same list.

**Step 3 fails on every build until [#347](https://github.com/DutchJaFO/Quotinator/issues/347)** makes the
evaluation observable, so every build before that fix is this document's canary.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-16
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-16-out
```

**Expected:** the container, its volume and the output directory are gone.
