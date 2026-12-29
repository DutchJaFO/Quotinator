# A seed and a reseed of the bundled files find no stale alias, and say they looked

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #153

## Preconditions

An alias is stale **only** when the Source its own `canonicalTitle`/`canonicalType` deterministically
hashes to (`EntityIdentity.SourceId`, fixed at creation and never recomputed on a later Modify) already
exists **under a different current title**, a genuine rename since the alias was authored. Guiding the
*first-ever* creation of a Source under its correct name is the alias doing its normal job, not staleness.

No shipped alias names a Source that has been renamed, so the bundled files must report none. This document
checks that on both paths, and that the application says it compared the aliases at all.

Beyond the Fresh profile: both a fresh seed and a reseed are checked, because they exercise different
paths. The fresh seed is the profile's own first boot; this test issues the reseed itself.

## Determinism

**The bundled content is this document's subject**, as in [`16`](16-conflict-rule-staleness.md): whether a
shipped alias has gone out of date can only be asked of the shipped files. No count of it is asserted.

**The profile's own readiness poll gates the seed**, the same partial-seed caveat as
[`16`](16-conflict-rule-staleness.md).

**Every existing unit fixture pre-seeded the canonical Source as a real DB row**, which masked both bugs
recorded under *Observed effect*. That is why this check is live: the failing condition only exists when
the canonical Source has *not* yet been created.

**The empty lists are explained by data, never by the audit trail.** Measured 2026-11-13, a count of
`Purged` audit rows proved nothing: the seed writes one for every batch whatever it removed (#348). What
does carry it is the batch itself: a seed batch is marked `applied`, and only then purged, when none of its
actions is pending, blocked or stale. On the reseed, the response reports each file's counts directly.

## Explicitly not covered here

**That an alias whose Source has been renamed is reported stale**:
[`34`](34-an-alias-to-a-renamed-source-stages-stale.md) proves it on files of its own, with two aliases that
still hold beside it. It was this document's step 4 until 2026-12-23, where the failure of step 2 kept it
from ever being run (#503).

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-17-out --create-directory C:\repos\Quotinator\.claude\temp\qt-import-17-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-17 --port 18617 --image quotinator:local
```

**Expected:** the app reports healthy, so the bundled seed has finished.

**On failure:** every step below reads this container. Stop rather than running them against an app that
never became healthy.

### 2. Read the pending and stale lists after the fresh seed, before anything else runs

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18617/api/v1/import/batches?type=seed&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\seed-batches.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\seed-batches.json --greater-than totalCount=0 --sum-greater-than items.*.recordCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\seed-batches.json --where items:status=applied --length-equals-field items=totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-17 --pattern "\[Database - Seed\].*report: " --at-least 1
dotnet script scripts/testing/http.csx -- --url "http://localhost:18617/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\pending-fresh.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\pending-fresh.json --equals totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18617/api/v1/import/actions?status=stale&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\stale-fresh.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\stale-fresh.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-17 --pattern "alias staleness evaluated" --at-least 1
```

**Expected:** at least one seed batch, their record counts adding up to more than `0`, and every one of
them `applied`; at least one report line; an empty pending and an empty stale list; and a log line stating
that source-alias staleness was **evaluated**. The report lines are read from the log until
[#555](https://github.com/DutchJaFO/Quotinator/issues/555), the evaluation line until
[#347](https://github.com/DutchJaFO/Quotinator/issues/347).

**Each reading rules out a different way of producing those empty lists**, the same way
[`16`](16-conflict-rule-staleness.md) sets out for conflict rules:

| Reading | Rules out |
|---|---|
| Report lines present | The seed never planned anything |
| Every seed batch `applied`, with records above `0` | Pending or stale actions were left and then removed, leaving empty lists behind: a batch is marked `applied`, and purged, only when none of its actions is pending, blocked or stale |
| Evaluation line present | The mechanism never compared the aliases at all |

**On failure:** a missing evaluation line fails this step: an empty list is produced equally by a mechanism
that ran and found none and by one that never ran. The application does not yet say whether it ran, which
is [#347](https://github.com/DutchJaFO/Quotinator/issues/347)'s to fix; see the index's *When the expected
situation does not occur*, cause 3. Stop: do not run step 3.

### 3. Reseed and repeat, which is the second of the two paths

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-17 --mark C:\repos\Quotinator\.claude\temp\qt-import-17-out\before-reseed.mark
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18617/api/v1/admin/database/reseed --expect 200 --status --timeout 300 --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\reseed.json --length-equals-json reports=C:\repos\Quotinator\.claude\temp\qt-import-17-out\seed-batches.json#totalCount --sum-equals reports.*.entityTypes.*.pending=0 --sum-equals reports.*.entityTypes.*.stale=0 --sum-equals reports.*.entityTypes.*.modified=0 --sum-equals reports.*.entityTypes.*.blocked=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18617/api/v1/import/actions?status=pending&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\pending-reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\pending-reseed.json --equals totalCount=0
dotnet script scripts/testing/http.csx -- --url "http://localhost:18617/api/v1/import/actions?status=stale&pageSize=0" --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-17-out\stale-reseed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-17-out\stale-reseed.json --equals totalCount=0
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-import-17 --since-mark C:\repos\Quotinator\.claude\temp\qt-import-17-out\before-reseed.mark --pattern "alias staleness evaluated" --at-least 1
```

**Expected:** the reseed answers `200` with one report per batch the first seed created, whose
pending, stale, modified and blocked counts each add up to `0`; both lists stay empty; and the evaluation line appears again, **since the mark**, so it
is the reseed's own line and not the first boot's.

Every real bundled alias's canonical Source either already exists under its exact recorded title, or was
legitimately created for the first time. None has been renamed away, which is why zero is the correct
result here, and why the log line rather than the zero is what proves the mechanism looked.

**On failure:** as in step 2: an unobservable evaluation makes both readings meaningless, and the reseed's
own status code is what separates "nothing was stale" from "the reseed never ran". Stop.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`. Step 2: `5` seed batches, all
`applied`, holding `795` records; `5` report lines; the pending and the stale list both empty. The log held
`0` evaluation lines, so step 2 failed there, the #347 gap, and step 3 was not run. The same reseed counts
were read on this build by [`16`](16-conflict-rule-staleness.md)'s step 3, all `0`.

**Two false-positive bugs were found and fixed live via this exact check, neither catchable by unit
tests alone.**

1. The first version checked only "does a Source with this exact title exist right now", which cannot
   distinguish a genuine rename from the alias's own legitimate job of guiding a first-ever creation.
   It flagged 7 real bundled aliases as stale purely because their canonical Source had not been created
   by an earlier file yet.
2. A same-batch fix, checking `sourceIndex`, the batch's own in-memory Add cache, still needed the
   id-based rewrite to fully clear a `SELECT *`-by-title query being unable to distinguish those same
   two cases when nothing had been indexed yet either.

## Canary

**[`34`](34-an-alias-to-a-renamed-source-stages-stale.md) is the control.** Both steps here read lists that
must be empty; `34` renames the Source an alias resolves to and reads the alias as stale through the same
list.

**Step 2 fails on every build until [#347](https://github.com/DutchJaFO/Quotinator/issues/347)** makes the
evaluation observable, so every build before that fix is this document's canary. The build before
[#153](https://github.com/DutchJaFO/Quotinator/issues/153) shows nothing more: that issue added the check, so
nothing there can be stale. The false positives under *Observed effect* were in #153's own first version.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-17
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-17-out
```

**Expected:** the container, its volume and the output directory are gone.
