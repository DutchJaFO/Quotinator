# #534: Move every project and build to .NET 11

**Status:** In progress (T2)
**GitHub issue:** #534
**Tiers required:** T1, T2
**Depends on:** none (decision D). T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Close the issue once the release that ships it is tagged**, per `checklist.md` → "Released". Every step is
done, every verification row is ✅, T1 passed in the developer's Visual Studio run on 2026-12-13 (see *T1*
below), and the branch is merged into `feature/notification-system` (`0b07e3e9`). From step 5 on, a step whose full test run comes out as the plan expects is
done on that result, as the developer decided on 2026-12-13; each commit is still drafted and approved first,
and anything the plan does not settle is asked. No question is open: decision A was answered 2026-12-12, and
B and C are settled by the issue's own scope. The plan is built against `9dcc8b07` (2026-12-12).

---

## Cross-check against the authoritative sources

Done 2026-12-12, per `process.md` → Planning, step 3.

### .NET 11 itself (Microsoft's own pages, read 2026-12-12)

- .NET 11 is generally available: released 2026-11-10, **STS**, supported until 2028-11-14; latest patch
  11.0.1 (2026-12-08), latest SDK 11.0.101 (`dotnet/core` `releases.md`; the .NET support policy page; the
  .NET 11 download page). .NET 10, which this replaces, is LTS; moving to an STS release is the issue's
  decision and is not reopened here.
- C# 15 is the default language version for `net11.0` on the .NET 11 SDK, and C# 15 adds collection
  expression arguments, a `with(...)` element first in a collection expression (*What's new in C# 15*).
  That is the feature the eight local `IDE0028` warnings suggest, which is why the suggestion does not
  compile under the .NET 10 toolchain.
- `mcr.microsoft.com/dotnet/sdk:11.0` and `aspnet:11.0` both publish `linux/amd64` and `linux/arm64`
  manifests (`docker manifest inspect`, 2026-12-12; both also publish `linux/arm/v7`).
- **The runtime image changes distribution**: `aspnet:11.0` is Ubuntu 26.04 (*resolute*), where `aspnet:10.0`
  is Ubuntu 24.04 (*noble*) (`dotnet/dotnet-docker` `README.aspnet.md`). The Dockerfile installs no OS
  package, so nothing in it names the distribution; the HA add-on's AppArmor profile and `/data` mount are
  what T3 exercises.
- The development machine has SDK 11.0.101 only (`dotnet --list-sdks`).

### Breaking changes that touch this application

From *Breaking changes in .NET 11* and *Breaking changes in ASP.NET Core 11*:

| Change | Type | Where it lands here |
|---|---|---|
| `Microsoft.OpenApi` upgraded to 3.x | Source incompatible | Four transformers and `Program.cs` use `Microsoft.OpenApi` types (`src/Quotinator.Api/OpenApi/`) |
| `OpenApiVersion` defaults to `OpenApi3_2` | Behavioral | `/openapi/v1.json` changes version: decision A |
| OpenAPI includes every `ProducesResponseType` per status code; server URL loses its trailing slash when `PathBase` is empty | Behavioral | `OpenApiSpecEndpointTests`, `api-surface/04` |
| Blazor SSR defers antiforgery validation to middleware | Behavioral | `api-surface/06` reads the antiforgery cookie |
| Kestrel tightens HTTP protocol compliance | Behavioral | Every T2 request |
| Restore no longer takes a higher version from the global packages folder | Source incompatible | Every version in `Directory.Packages.props` must exist on nuget.org; all do |
| `dotnet test` needs a writable VSTest artifacts directory in containers | Behavioral | Not reached: CI runs on the runner, the image runs no tests |

None names WebApplicationFactory, the exception-handler middleware, DataProtection, forwarded headers or
rate limiting.

### Packages (`dotnet package search --exact-match`, 2026-12-12)

| Package | Today | Moves to |
|---|---|---|
| `Microsoft.AspNetCore.Mvc.Testing` | 10.0.16 | 11.0.1 |
| `Microsoft.AspNetCore.OpenApi` | 10.0.16 | 11.0.1 |
| `Microsoft.Data.Sqlite`, `Microsoft.Extensions.Http`, `Microsoft.Extensions.Logging.Abstractions` | 11.0.0 | latest 11.0.x, read in step 4 |
| `Serilog.AspNetCore`, `Serilog.Extensions.Logging` | 11.0.1 | latest 11.0.x, read in step 4 |
| `Microsoft.Extensions.Validation` (security pin) | 10.0.16 | removed, or 11.0.1 if still needed: step 5 |
| `System.Text.Json` (security pin) | 11.0.1 | removed, or latest 11.0.x if still needed: step 5 |

`Dapper`, `Dapper.Contrib`, `JsonSchema.Net`, `Microsoft.CodeAnalysis.CSharp`,
`Microsoft.VisualStudio.Azure.Containers.Tools.Targets`, `MSTest`, `Scalar.AspNetCore`, `Serilog` and
`Toolbelt.Blazor.I18nText` do not track the .NET release line and are not moved.

### ADRs and CVE documents

- **ADR 019**: every version stays in `Directory.Packages.props`; a removed pin removes its
  `<PackageVersion>` and the versionless `<PackageReference>` that applied it.
- **ADR 010**: no change is scripted; the edits are made with the file tools, the commands are single
  `dotnet`, `docker`, `git` invocations.
- **ADR 029**: this issue's T2 scope includes the smoke set, whose red steps belong to #438, #469, #472 and
  #503, so they block this issue's T2 as they block every other issue's here.
- **`docs/workflow/cve.md`**: a pin that 11.x makes unnecessary follows *When upstream patch ships*: status
  Closed, document to `CVE/archived/`, its row to *Archived* in `docs/security/README.md`, `Quotinator.slnx`
  updated. Affected documents: `src/Quotinator.Api/CVE/CVE-2026-128145.md` and `CVE-2026-136570.md`,
  `tests/Quotinator.Api.Tests/CVE/CVE-2026-128145.md`, `CVE-2026-136568.md` and `CVE-2026-136570.md`.
- **Merge from `feature/notification-system` (`6884d432`, merged here as `2037ca98` on 2026-12-12).** `main`
  was merged into the milestone branch, and this branch took that merge before step 5, on the developer's
  word. The only conflict was in `Directory.Packages.props`, and both sides were kept: `JsonSchema.Net` 9.7.2
  from the milestone branch, `Mvc.Testing`/`OpenApi` 11.0.1 from step 4. The merged tree builds with 0 errors
  and step 4's 57 warnings, and 5,321 tests pass, the two failures being steps 7 and 8's guards. Three things
  change here:
  - **The three CVEs are already Closed on `main`.** CVE-2026-128145, CVE-2026-136570 and CVE-2026-136568 have
    their documents under `src/Quotinator.Api/CVE/archived/` and `tests/Quotinator.Api.Tests/CVE/archived/`.
    The non-archived copies are deleted, `docs/security/README.md` lists no Active CVE, and `Quotinator.slnx`
    lists only the archived copies. The `System.Text.Json` 11.0.1 and `Microsoft.Extensions.Validation`
    10.0.16 pins themselves remain, with comments pointing at the archived paths. Step 5 therefore re-checks
    the pins against the archived documents. It does not close and move them again: a pin step 5 removes
    updates its archived document to record the removal, and one still needed has its archived document say
    why.
  - **Step 4's package moves partly arrive with the merge.** The milestone branch also takes
    `Microsoft.Data.Sqlite`, `Microsoft.Extensions.Http` and `Microsoft.Extensions.Logging.Abstractions` at
    11.0.1, the same versions step 4 sets, so those three lines merge without a difference. It also takes
    `JsonSchema.Net` 9.7.2 and `Scalar.AspNetCore` 3.5.0, which this issue does not move. The `Scalar`
    version changes which `@scalar/api-reference` bundle decision A's OpenAPI 3.2 support was checked
    against, so step 12's T2 pass is what confirms it.
  - **Step 10's list** names `tests/Quotinator.Api.Tests/CVE/CVE-2026-136568.md`; after the merge that document
    is at `tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-136568.md`.
- **`src/Quotinator.Api/CVE/archived/CVE-2026-49451.md`** (`Microsoft.OpenApi`) records that the advisory
  also covers a `Microsoft.OpenApi` 3.x range. ASP.NET Core 11 brings 3.x, so step 5 reads which version
  resolves and holds it against that range; a hit reopens the CVE per `cve.md`.

### Where .NET 10 is named

Named as the platform, and changed by step 10: `CLAUDE.md` (Developer Context), `README.md` (stack table,
prerequisites), `CONTRIBUTING.md`, `docs/docker.md`, `docs/ci-cd.md`, `docs/running-locally.md`,
`docs/openapi.md`, `SOURCES.md` (`Microsoft.AspNetCore.OpenApi` row), the `AboutDescription` string in
`UI.en-GB.json`, `UI.de.json` and `UI.nl.json`, `tests/Quotinator.Api.Tests/CVE/CVE-2026-136568.md`, and the
header of `docs/security/README.md`'s Docker base image section (decision C). `.claude/hooks/session-start.sh`
installs the SDK rather than naming it, and step 7 moves it (decision B).

Named as history, and left as written: *since .NET 10 the exception-handler middleware…* in `Program.cs`,
ADR 022, `docs/logging.md` and two test classes (still true; the tests that pin the behaviour run on .NET 11
in step 11), the changelogs, and the dated scan records in `docs/security/README.md`.

### Test files the IDE0028 fixes touch

`tests/Quotinator.Data.Tests/Diagnostics/SqlTextCaseGuardTests.cs`,
`tests/Quotinator.Core.Tests/Database/DatabaseInitializerTests.cs`,
`tests/Quotinator.Core.Tests/Data/SourceDataIntegrityTests.cs`,
`tests/Quotinator.Api.Tests/Components/ImportReviewPageTests.cs`,
`tests/Quotinator.Api.Tests/Solution/AutomatedTestingSuite.cs`. All but `SqlTextCaseGuardTests.cs` are
already in `.editorconfig`'s IDE0008/IDE0090 scoped lists.

---

## Decisions

### A. The OpenAPI document's version

ASP.NET Core 11 publishes `/openapi/v1.json` as OpenAPI 3.2 by default; today it is 3.1. Either accept the
new default, which changes the document every generated client and the Scalar page read, or set
`options.OpenApiVersion` to 3.1 in `AddOpenApi`, which keeps it. **Recommended:** keep 3.1 in this issue, so
the move changes the platform and not the published contract; moving the document to 3.2 is its own issue
if wanted.

**Answered 2026-12-12: accept 3.2.** `AddOpenApi` keeps the framework default; no `OpenApiVersion` is set.
What follows from it:

- The published contract changes, so step 13 gives it a changelog `highlights` entry, in plain words.
- **Scalar renders 3.2, checked 2026-12-12 against Scalar's own changelogs.** `Scalar.AspNetCore` 3.4.3
  bundles `@scalar/api-reference` 1.87.0 (`integrations/dotnet/aspnetcore/CHANGELOG.md`). That package added
  OpenAPI 3.2 features from 1.71.0 to 1.86.2 (*Support OpenAPI 3.2 `in: querystring` parameters*, 1.72.0, and
  others), and `@scalar/openapi-parser` 0.23.0 *adds support for OpenAPI 3.2.0*; no later entry reverts it.
  Scalar keeps its version.
- Microsoft's pages say *OpenAPI 3.2* and `OpenApi3_2` but print no literal `openapi` value, so verification
  row 6 asserts that the field reads `3.2` or `3.2.` followed by a patch number. It is red until step 4 moves
  the package.

### B. `.claude/hooks/session-start.sh`

It installs the .NET 10 SDK in Claude Code cloud sessions. **Not a question** (developer, 2026-12-12: *you
were told to switch the entire project to dotnet 11*): the issue moves every build to .NET 11, and this is one
of them. Step 7 moves it.

### C. `docs/security/README.md`'s Docker base image section

Its table lists OS findings in `aspnet:10.0` on Ubuntu 24.04; the new image is Ubuntu 26.04. Not a question
either, for the same reason: step 10 changes the section's header to `aspnet:11.0` and says the table
describes the image before the move, to be replaced at the next T4 scan, which belongs to milestone close.
The dated records stay as history.

### D. The smoke steps owned by #469, #472 and #503

**Decided 2026-12-13 by the developer: they do not block #534.** Step 12 found three smoke steps red:
`import-and-staged-actions/01` (#469), `notifications-and-changelog/01` step 9 (#472) and
`startup-and-degradation/01` step 3 (#503). Each reads the same on .NET 11 as on .NET 10, so the conversion
neither caused nor changed them, and none stops the application or its API working: #472 leaves a
recommendation unshown while the reseed stays available through the API, and #469 answers `200` instead of
`404` for a batch that does not exist. The steps stay red and are reported as read; they belong to their
own issues, next in the milestone's order of operations. #438 is dropped from the list: no step in this
issue's scope failed on it.

**How this came about, recorded as the developer asked.** The plan named these issues as T2 blockers from
2026-12-12, but the question was never put before step 1, as `process.md`'s planning step 4 requires. The
developer started the conversion without knowing #534's T2 could not go green, and the question was only
raised once step 12 had run.

### E. The add-on under the HA supervisor (T3)

**Removed from this issue 2026-12-13.** The row checking the add-on on the Ubuntu 26.04 image under the HA
supervisor could only run after this branch was merged and a beta published, so this issue could never
execute it: `process.md` refuses such a row ("A verification an issue cannot run is not a verification").
The check belongs to the milestone's beta T3 gate in `docs/release-verification.md`, which installs the beta
add-on and confirms the release there.

---

## Scope changes

Two changes to what this issue verifies, each recorded as a decision above and in a matching comment on the
GitHub issue:

- **Decision D:** the smoke set's row passes with the three steps owned by #469, #472 and #503 still red.
  They fail the same way on .NET 10, so the conversion neither caused nor changed them.
- **Decision E:** the check of the add-on under the HA supervisor (T3) leaves this issue for the milestone's
  beta T3 gate, since this issue could never run it.

---

## Steps

### 1. Add the touched test files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done: accepted by the developer 2026-12-12

`.editorconfig`: the new partial `tests/Quotinator.Api.Tests/Solution/RepositoryStructureTests.DotnetPlatform.cs`
and `tests/Quotinator.Data.Tests/Diagnostics/SqlTextCaseGuardTests.cs` join both lists; each file is
converted as the rule requires.

**Done 2026-12-12, for review.**

- Both paths appended to the IDE0008 list and the IDE0090 list.
- `SqlTextCaseGuardTests.cs`: the escalation reported two `IDE0008`s (lines 113, 127), converted by hand to the
  declared types, `IReadOnlySet<string>` and `List<string>`. The second exposed the expected `IDE0305`, fixed
  with a spread (`[.. ]`, C# 12, valid on .NET 10 and 11). No `IDE0090` arose. Line 15's `IDE0028` is one of
  the eight and stays for step 6.
- `RepositoryStructureTests.DotnetPlatform.cs` does not exist yet; step 2 creates it under the escalation.
- `dotnet build tests/Quotinator.Data.Tests --configuration Release`: only line 15's `IDE0028`.
  `dotnet test tests/Quotinator.Data.Tests --configuration Release`: 1,646 passed, 0 failed.

### 2. Write the four tests and confirm them red

**Status:** ✅ Done: accepted by the developer 2026-12-12

In `RepositoryStructureTests.DotnetPlatform.cs`, reading the files as text through the class's existing
`RepoRoot` and `FindProjectFiles()`:

- `EveryProject_TargetsNet11`: every `.csproj` under `src/`, `tests/` and `tools/` declares
  `<TargetFramework>net11.0</TargetFramework>`, and none declares `TargetFrameworks`. The failure message
  names each project and what it targets. Red today on all 25.
- `Dockerfile_BuildsAndRunsOnDotnet11Images`: `docker/Dockerfile`'s build stage is
  `FROM mcr.microsoft.com/dotnet/sdk:11.0` and its runtime stage `FROM mcr.microsoft.com/dotnet/aspnet:11.0`,
  and no other `FROM` names a `mcr.microsoft.com/dotnet/` image. Red today.
- `Ci_BuildsWithTheDotnet11Sdk`: every `dotnet-version:` in `.github/workflows/*.yml` is `11.x`. Red today on
  `_build-test.yml`.

These prove the files say .NET 11; that the image built from them runs is step 12's.

And in `tests/Quotinator.Api.Tests/OpenApi/OpenApiSpecEndpointTests.cs`:

- `OpenApiDocument_DeclaresOpenApi32`: the real `/openapi/v1.json`'s `openapi` field reads `3.2` or `3.2.`
  followed by a patch number (decision A). Red today, which publishes 3.1.

**Done 2026-12-12, for review.**

- `RepositoryStructureTests.DotnetPlatform.cs` holds the three structure tests. Their paths are computed inside
  each test rather than as static fields, since static initialisers in different files of a partial class have
  no defined order and `RepoRoot` lives in another file. `OpenApiSpecEndpointTests` gains
  `OpenApiDocument_DeclaresOpenApi32` and becomes `partial` for its generated regex.
- `OpenApiSpecEndpointTests.cs` was in the IDE0008 list but not the IDE0090 list; touched here, it joins the
  second. Neither escalation reports anything in the two files.
- **Red**, `dotnet test tests/Quotinator.Api.Tests --configuration Release`, 2026-12-12: 4 failed, 1,524 passed.
  The four, each for the reason it exists:
  - `EveryProject_TargetsNet11`: all 25 projects `targets net10.0`.
  - `Dockerfile_BuildsAndRunsOnDotnet11Images`: `FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build` and
    `FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS runtime`.
  - `Ci_BuildsWithTheDotnet11Sdk`: `_build-test.yml: dotnet-version '10.x'`.
  - `OpenApiDocument_DeclaresOpenApi32`: the document declares `3.1.1`.
- Build: no new warning; the three `IDE0028`s in this project are among step 6's eight.

### 3. Retarget every project to `net11.0`

**Status:** ✅ Done: accepted by the developer 2026-12-12

All 25 `.csproj` files. Build, and record every warning and error before step 4 changes anything else.

**Done 2026-12-12, for review.**

- Every `<TargetFramework>` in `src/` (10), `tests/` (13) and `tools/` (2) now reads `net11.0`; no project file,
  `.props` or `.targets` names `net10.0`.
- `dotnet build --configuration Release`: **0 errors, 57 warnings**, of two kinds:
  - **45 `IDE0028`**, up from the 8 seen on `net10.0`. C# 15 is the default language on `net11.0`, so the analyzer
    now also offers collection-expression arguments (`[with(comparer), …]`) wherever a collection is built with
    a constructor argument and an initializer. The 37 new ones are in `src/` (Changelog, Data, Core, Api) and
    `tools/Quotinator.Tools.TestProbe`, files this issue had not touched; step 6 covers them under its "any
    further warning" clause, and this record is their report.
  - **6 `NU1510`** (each printed twice): *"PackageReference … will not be pruned. This package is automatically
    available and does not need to be referenced explicitly."* For `Microsoft.Extensions.Logging.Abstractions`
    in Core, Data, Logging, Changelog and Core.Tests, and for `System.Text.Json` in Api. The second is the
    security pin step 5 re-checks; the first is a package step 4 moves, and both are steps 4 to 6's to clear.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,320 passed, 3 failed**. The
  three are the guards still waiting for their own steps: `Dockerfile_BuildsAndRunsOnDotnet11Images` (step 8),
  `Ci_BuildsWithTheDotnet11Sdk` (step 7) and `OpenApiDocument_DeclaresOpenApi32` (step 4).
  `EveryProject_TargetsNet11` is green.

### 4. Move the release-line packages to 11.x

**Status:** ✅ Done: accepted by the developer 2026-12-12

`Directory.Packages.props` per the package table, each to the latest 11.0.x `dotnet package search` reports
at the time. Fix what `Microsoft.OpenApi` 3.x breaks in `src/Quotinator.Api/OpenApi/` and `Program.cs`,
checking each change against the 3.x API. Per decision A, the document's version is left at the 3.2 default;
`OpenApiDocument_DeclaresOpenApi32` turns green here.

**Done 2026-12-12, for review.**

- `dotnet package list --project Quotinator.slnx --outdated` gave each package's latest version.
  `Directory.Packages.props` now has `Microsoft.AspNetCore.Mvc.Testing` and `Microsoft.AspNetCore.OpenApi` at
  11.0.1 (from 10.0.16), and `Microsoft.Data.Sqlite`, `Microsoft.Extensions.Http` and
  `Microsoft.Extensions.Logging.Abstractions` at 11.0.1 (from 11.0.0). `Serilog.AspNetCore` and
  `Serilog.Extensions.Logging` are already the latest, at 11.0.1. `Microsoft.Extensions.Validation` is step 5's.
  The same listing showed `Scalar.AspNetCore` 3.5.0, `JsonSchema.Net` 9.7.2 and `Microsoft.CodeAnalysis.CSharp`
  5.12.0, which this issue does not move.
- `Microsoft.OpenApi` now resolves to **3.11.0** in `Quotinator.Api`; step 5 holds it against CVE-2026-49451.
- **`Microsoft.OpenApi` 3.x needed no code change.** `dotnet build --configuration Release`: 0 errors and the
  same 57 warnings as step 3 (`IDE0028` and `NU1510` only); nothing in `src/Quotinator.Api/OpenApi/` or
  `Program.cs` fails to compile against 3.x.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,321 passed, 2 failed**.
  `OpenApiDocument_DeclaresOpenApi32` is green, and every other live-spec test in `OpenApiSpecEndpointTests`
  passes on the 3.2 document. The two failures are step 7's `Ci_BuildsWithTheDotnet11Sdk` and step 8's
  `Dockerfile_BuildsAndRunsOnDotnet11Images`.

### 5. Re-check the two security pins

**Status:** ✅ Done 2026-12-13: tests as expected (the developer has the test results stand as the review)

For each pin in turn: remove the `<PackageVersion>` and its versionless `<PackageReference>`, restore, and
read `dotnet package list --project Quotinator.slnx --include-transitive` for the version that resolves and
`--vulnerable --include-transitive` for a finding. A pin whose package then resolves a patched version, or no
longer resolves as a package at all, stays removed and its CVE documents are closed per `cve.md`. A pin still
needed is restored at its 11.x patched version and its documents updated to say why. The resolved
`Microsoft.OpenApi` is held against CVE-2026-49451's ranges.

**Done 2026-12-13, for review.** The three CVEs were already Closed and archived by the milestone merge, so
each outcome is recorded in the archived documents; none moves, and `docs/security/README.md` is unchanged.

- **`System.Text.Json`: removed.** Without the pin, `dotnet package list --include-transitive` lists no
  `System.Text.Json` package for `Quotinator.Api` at all: on `net11.0` the shared framework supplies it and
  NuGet prunes the package, which is what the pin's `NU1510` said. The `<PackageVersion>` and the versionless
  reference in `Quotinator.Api.csproj` are gone; `src/Quotinator.Api/CVE/archived/CVE-2026-128145.md` and
  `CVE-2026-136570.md` and their `Quotinator.Api.Tests` copies record the removal.
- **`Microsoft.Extensions.Validation`: still needed, raised to 11.0.1.** Without the pin, `Quotinator.Api.Tests`
  resolved 10.0.0 through `Toolbelt.Blazor.I18nText` 14.1.1's `Microsoft.AspNetCore.Components.Web` and
  `.Forms` 10.0.0, and restore raised `NU1903` (GHSA-rqwp-67g9-2w53, affected >= 10.0.0, <= 10.0.15). Restored
  at 11.0.1, outside that range, with its comment saying it is still needed on .NET 11; no `NU1510` for it.
  `tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-136568.md` records it.
- **`Microsoft.OpenApi` 3.11.0** is above CVE-2026-49451's 3.x fix at 3.5.4; recorded in
  `src/Quotinator.Api/CVE/archived/CVE-2026-49451.md`, with the note that 3.x now builds without the `CS0200`
  that held it back on .NET 10.
- `dotnet package list --project Quotinator.slnx --vulnerable --include-transitive`: no vulnerable package in
  any of the 25 projects.
- `dotnet build --configuration Release`: 0 errors, 55 warnings: step 3's 45 `IDE0028`s and the five
  `Microsoft.Extensions.Logging.Abstractions` `NU1510`s (each printed twice), all step 6's; the
  `System.Text.Json` `NU1510` is gone.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,321 passed, 2 failed**,
  the two being step 7's and step 8's guards.

### 6. Clear the analyzer warnings

**Status:** ✅ Done 2026-12-13: tests as expected

The eight `IDE0028`s, with the collection-expression-argument form C# 15 supports on `net11.0`, each read
against the C# 15 documentation rather than taken from the fixer as given; and any further warning steps 3
to 5 surfaced, each reported before it is fixed if it lies outside a file this issue touched.

**Done 2026-12-13.**

- **A planning mistake, recorded as the developer asked.** This step was placed after steps 3 to 5, so from
  step 3 on the branch built with warnings, against CLAUDE.md's rule that the build has 0 warnings at any
  time. The step also counted eight `IDE0028`s, the number the .NET 10 toolchain showed; on `net11.0` there
  were 45, plus the `NU1510`s. Clearing the warnings belonged in the same step as the retarget that raised
  them.
- **Why the warnings were fixed without a separate report.** Every one was raised by this issue's own change,
  C# 15 becoming the language version and package pruning on `net11.0`. None was a pre-existing warning in a
  file this issue had not touched, which is the case the step reserves for a report.
- **45 `IDE0028`s**, in 20 files, converted by `dotnet format style --diagnostics IDE0028`, each change read
  against *What's new in C# 15*, the collection expressions reference and the collection expression arguments
  feature specification:
  - `new(comparer)` → `[with(comparer)]` for `Dictionary`, `HashSet`, and the `??=` in `ImportActionPlanner`.
    A constructor target is bound by overload resolution, so the same constructor is called.
  - `new(capacity)` → `[with(capacity)]` for `List` and `Dictionary`.
  - `new(comparer) { a, b }` → `[with(comparer), a, b]` for `HashSet`, the form *What's new in C# 15* shows.
  - In `SourceDataIntegrityTests`, `new JsonArray(node)` → `[with(node)]`. That calls the same
    `JsonArray(params JsonNode?[])` constructor, so the array still holds the node. The three tests' own
    assertions confirm it: a validation failure on duplicate or case-variant genres needs the quote present.
- **5 `NU1510`s: `Microsoft.Extensions.Logging.Abstractions` removed** from `Quotinator.Changelog`, `.Core`,
  `.Data`, `.Logging` and `Quotinator.Core.Tests`, and its `<PackageVersion>` with them. Per NuGet's *NU1510*
  page, the warning is raised only when the reference can be removed completely, because the SDK provides
  that assembly. The build and tests below confirm the API stays available.
- **Boyscout lists.** `.editorconfig`'s scoped `IDE0008` list gains 4 files this step touched, and its
  `IDE0090` list gains 8. That exposed 7 `var`s in `ChangelogService`; the fixer converted 5 and the 2
  `out var`s and the multi-line `releases` were converted by hand. Its `.ToList()` then raised `IDE0305` and
  became a spread.
- **One test the conversions broke, and its fix.** `WebApplicationFactoryUsageGuardTests.RealProject_Source_CompilesWithoutErrors`
  recompiles `Quotinator.Api.Tests` with `Microsoft.CodeAnalysis.CSharp`. At 5.9.0 that package treats
  collection expression arguments as a preview feature (`CS8652`), so the conversions in
  `ImportReviewPageTests` and `AutomatedTestingSuite` failed it. The .NET 11.0.101 SDK's own compiler is
  Roslyn 5.12.0 (`sdk/11.0.101/Roslyn/bincore/Microsoft.CodeAnalysis.CSharp.dll`, product version
  `5.12.0-1.26569.104`). 5.12.0 is also the latest on NuGet, so the package moves to 5.12.0 and the test
  again compiles the project as the build does.
- `dotnet build --configuration Release`: **0 warnings, 0 errors**.
- `dotnet package list --project Quotinator.slnx --vulnerable --include-transitive`: no vulnerable package
  in any of the 25 projects.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,321 passed, 2 failed**,
  the two being step 7's and step 8's guards.

### 7. Move CI and the cloud-session hook to the .NET 11 SDK

**Status:** ✅ Done 2026-12-13: tests as expected

- `.github/workflows/_build-test.yml`: `dotnet-version: '11.x'`.
- `.claude/hooks/session-start.sh`: installs the .NET 11 SDK. The apt package name is read from Microsoft's
  *Install .NET on Ubuntu* page, not assumed. Today the hook skips the install whenever any `dotnet` is
  present, so an image carrying only a .NET 10 SDK would keep it and fail to build; the check becomes
  whether an 11.x SDK is installed. Its echo lines follow.

**Done 2026-12-13.**

- `_build-test.yml`: `dotnet-version: '10.x'` → `'11.x'`. That is the only `dotnet-version` in `.github/workflows/`.
  CI itself runs only once the branch is pushed, so CI's own result on the .NET 11 SDK is not seen here.
  As the developer pointed out, CI was already building with a .NET 11 SDK before this change:
  `actions/runner-images` maps `ubuntu-latest` to Ubuntu 26.04, whose image (20261129.15.1) preinstalls
  SDK 11.0.100 beside 8, 9 and 10. The repository has no `global.json`, so `dotnet` uses the highest
  installed SDK whatever `setup-dotnet` requested. What `'11.x'` adds is the latest 11.x patch (11.0.101
  today, where the image has 11.0.100), and a pin on that release line that no longer depends on the runner
  image's contents.
- `session-start.sh`: installs `dotnet-sdk-11.0` unless `dotnet --list-sdks` already lists an `11.` SDK.
  *Install .NET on Ubuntu* and its *Ubuntu .NET decision* page name the package, and show something the step
  did not foresee: **.NET 11 is not in Ubuntu's own feed on 22.04, 24.04 or 26.04, only in
  `ppa:dotnet/backports`.** Only 26.10 carries it in its own feed. So the hook checks `apt-cache show
  dotnet-sdk-11.0` first, and only when the release's feed lacks it does it add the PPA, with the commands
  the page gives (`software-properties-common`, `add-apt-repository`).
  - Run for real in a clean `ubuntu:24.04` container as root with `CLAUDE_CODE_REMOTE=true`: it took the PPA
    branch and installed SDK **11.0.101**, then dotnet-script, and the final `dotnet --version` printed
    `11.0.101`; exit 0.
  - Run the same way in `ubuntu:26.10`: it found `dotnet-sdk-11.0` in Ubuntu's own feed, added no PPA, and
    installed SDK **11.0.101** (`11.0.1-0ubuntu1~26.10.1` packages), then dotnet-script; `dotnet --version`
    printed `11.0.101`; exit 0.
  - Not exercised: an image that already has an 11.x SDK, where the hook only echoes and moves on. The page
    advises against mixing packages from several repositories; an image already holding a .NET 10 SDK from
    Ubuntu's feed would get .NET 11 from the PPA beside it, which no run here covers.
- `dotnet build --configuration Release`: 0 warnings, 0 errors.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,322 passed, 1 failed**.
  `Ci_BuildsWithTheDotnet11Sdk` is now green; the one failure is step 8's Dockerfile guard.

### 8. Move the Docker image to the .NET 11 images

**Status:** ✅ Done 2026-12-13: tests as expected

`docker/Dockerfile`: `sdk:11.0` and `aspnet:11.0`. `docker build -f docker/Dockerfile -t quotinator:local .`
reports no warning.

**Done 2026-12-13.**

- `docker/Dockerfile`: `sdk:10.0` → `sdk:11.0` and `aspnet:10.0` → `aspnet:11.0`; nothing else in it names a
  .NET version.
- `docker build -f docker/Dockerfile -t quotinator:local .`: exit 0, no warning and no error in the restore
  or publish output; both stages pulled the .NET 11 images and the image was tagged `quotinator:local`.
  Running the image is step 12's T2 smoke set.
- **linux/arm64, checked 2026-12-13 against the issue's requirement 3** ("for both linux/amd64 and
  linux/arm64"), which the step had not covered: `docker buildx build --platform linux/arm64 -f
  docker/Dockerfile -t quotinator:local-arm64 .` exit 0, no warning and no error; `docker image inspect`
  reads `linux/arm64`. Run under emulation, the image reported healthy and `/api/v1/quotes/random` answered
  `200`. Container and image removed afterwards.
- `dotnet build --configuration Release`: 0 warnings, 0 errors.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,323 passed, none
  failed**. `Dockerfile_BuildsAndRunsOnDotnet11Images` is now green, so all three of step 2's
  `RepositoryStructureTests` pass.

### 9. Run the structure tests green

**Status:** ✅ Done 2026-12-13: tests as expected

The three `RepositoryStructureTests` of step 2.

**Done 2026-12-13.** Run on their own (`dotnet test tests/Quotinator.Api.Tests --filter` on the three
names): `EveryProject_TargetsNet11`, `Dockerfile_BuildsAndRunsOnDotnet11Images` and
`Ci_BuildsWithTheDotnet11Sdk` all pass, 3 of 3. They went green at steps 3, 8 and 7 respectively; step 8's full
run already showed all three passing with the rest of the suite.

### 10. Update the documentation

**Status:** ✅ Done 2026-12-13: tests as expected

Every file under *Where .NET 10 is named*, as decided in B and C. `docs/running-locally.md` names the Visual
Studio release as Microsoft's .NET 11 pages do: *Visual Studio 2026*, with no minimum build, since Microsoft
states none. The three `AboutDescription` strings change together (`TranslationCompletenessTests`).

**Done 2026-12-13.**

- `.NET 10` → `.NET 11` as the platform in `CLAUDE.md` (Developer Context), `README.md` (stack table,
  prerequisites), `CONTRIBUTING.md`, `docs/ci-cd.md` (*Setup .NET 11.x*), `docs/docker.md` (base image
  `aspnet:11.0`), `docs/openapi.md` (both mentions, package line `11.0.x`), and the three `AboutDescription`
  strings.
- `docs/running-locally.md`: *.NET 11 SDK* and *Visual Studio 2026*, with no minimum build.
- `SOURCES.md`: `Microsoft.AspNetCore.OpenApi` at **11.0.1**, the version step 4 set.
- `docs/security/README.md` (decision C): the Docker base image section names `aspnet:11.0` (Ubuntu 26.04),
  and a note above it says the scans and table describe `aspnet:10.0` on Ubuntu 24.04, kept as the record, to
  be replaced at the milestone-close T4 scan.
- `tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-136568.md`: the milestone merge archived it, so its
  account of the `aspnet:10.0` exposure stays as written. The 2026-12-13 paragraph gains one sentence: the
  shipped image now runs `aspnet:11.0`, whose 11.0.1 runtime is outside the advisory's range.
- **Two files the list above missed:** `scripts/testing/stage-import-conflict.csx` and
  `tools/Quotinator.Tools.DbInspector/README.md` give example paths under `bin/Debug/net10.0/`, a folder the
  build no longer produces. Both now read `net11.0`. The step's search was for `.NET 10` only; a search for
  `net10` found them.
- Search for `\.NET 10|net10|sdk:10|aspnet:10` outside `bin`, `obj`, the changelogs, the milestone plans and
  `.claude/temp`: every remaining hit is on the history list (the exception-handler middleware in
  `Program.cs`, ADR 022, `docs/logging.md` and the two test classes; the dated scans in
  `docs/security/README.md`; the archived CVE documents), the hook's own comment, or the step 2 guard's
  account of the move.
- `dotnet build --configuration Release`: 0 warnings, 0 errors.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test runs, **5,323 passed, none failed**,
  `TranslationCompletenessTests` among them.

### 11. Full build, test run and vulnerability check

**Status:** ✅ Done 2026-12-13: tests as expected

`dotnet build --configuration Release`, `dotnet test --configuration Release --verbosity normal -m:1`, and
`dotnet package list --project Quotinator.slnx --vulnerable --include-transitive`.

**Done 2026-12-13**, on `5b461676`:

- `dotnet build --configuration Release`: **0 warnings, 0 errors**.
- `dotnet test --configuration Release --verbosity normal -m:1`, run as written (building, not `--no-build`):
  12 test runs, **5,323 passed, none failed; 0 warnings, 0 errors**.
- `dotnet package list --project Quotinator.slnx --vulnerable --include-transitive`: 25 projects scanned, **no
  vulnerable package in any**.
- Information, not a warning: at normal verbosity the test build printed *Failed to load prune package data
  from PrunePackageData folder, loading from targeting packs instead* three times. It is a message; the
  warning count stays 0. Asked first whether it stops anything working, per CLAUDE.md's triage rule: it does
  not. The SDK takes the pruning data from the targeting packs instead, and pruning works, as step 5
  (`System.Text.Json` pruned) and step 6 (`NU1510`) both showed.

### 12. T2 against the .NET 11 image

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Done 2026-12-13: tests as expected

Scope, per the automated-testing README: the smoke set; `api-surface/04` (operation ids, the OpenAPI
document), and `api-surface/06` (the antiforgery cookie, under the changed Blazor antiforgery validation).
Each document run as written, each command alone, against `quotinator:local` from step 8. Reported as read
(ADR 029): a smoke step owned by #438, #469, #472 or #503 that fails keeps this row ❌.

**Done 2026-12-13**, against `quotinator:local` built from `a76f9275`: all 21 smoke documents, and
`api-surface/04` and `06`. Each document's Observed effect records its reading.

- **Passed:** `api-surface/01`, `02`, `04`, `06`; `import-and-staged-actions/14`, `19`, `32`;
  `database-lifecycle/03`; `startup-and-degradation/03`, `05`, `06`, `08` to `15`;
  `notifications-and-changelog/07`.
- **Failed where an open issue owns it, the readings as on .NET 10:**
  - `import-and-staged-actions/01`, on #469.
  - `notifications-and-changelog/01` step 9, no reseed recommendation after a Reset from a notification,
    on #472; step 10 not run, as the document directs.
  - `startup-and-degradation/01` step 3's count, on #503.
  They do not block this issue: decision D.
- **Found on the way and fixed under #534:** eight tests from #349 and #419 failed on Linux in CI. They now
  assert each platform's own outcome (`48f4466a`), and the suite runs on Linux as a non-root user before a
  push (`efddabda`, `docs/testing-policy.md`'s *A test holds on Windows and on Linux*).
- **One deviation, `api-surface/04`:** its steps 2 to 6 are PowerShell blocks sharing `$operations`, so on
  the developer's instruction they ran as written in one PowerShell session rather than one per command. It
  ran twice, the second time to read the emitted `[Api - GetQuoteById]` line its awaiting-measurement row
  asked for; the row is removed.
- `startup-and-degradation/08`, `09` and `15` were awaiting #457's measurement: each now records the reason
  #457 gave its layer.

### 13. Record the change in the unreleased changelog

**Status:** ✅ Done 2026-12-13: tests as expected

At *Waiting for release*: `changelog.en.json`, `.nl.json` and `.de.json` in lockstep, #534 in
`unreleased.issues`, and the markdown regenerated.

**Done 2026-12-13**, in `5e8335fd`, after reading `schemas/changelog.schema.json`:

- #534 in `unreleased.issues` in all three files.
- One `highlights` entry for the published contract moving to OpenAPI 3.2, as decision A requires, in plain
  words.
- `changed`: the platform and images, the OpenAPI 3.2 document, the `Microsoft.AspNetCore.*` moves, the
  `Microsoft.Extensions.Validation` pin, `Microsoft.CodeAnalysis.CSharp`, CI on every branch, and the Linux
  non-root test run.
- `removed`: the `System.Text.Json` pin and the `Microsoft.Extensions.Logging.Abstractions` references.
- `CHANGELOG.md` regenerated (`--max-releases 3`). `addon/CHANGELOG.md` and `addon-beta/CHANGELOG.md` are not:
  per CLAUDE.md they are regenerated in the PR after the release workflow is green.
- `Quotinator.Changelog.Tests`: 42 of 42 pass. Full suite on Windows: 12 test runs, **5,323 passed, none
  failed; 0 warnings, 0 errors**. The Linux non-root run (`docker/Dockerfile.tests`) exits 0 with 0 warnings,
  0 errors.

### 14. Run CI on a push to any branch

**Status:** ✅ Done 2026-12-13: CI green

Added 2026-12-13 by the developer, in scope because this branch has to be built and tested on CI before
it is merged into `feature/notification-system`. `ci.yml` ran *Build & Test* only on a push to `main` or a
pull request into `main`, so a pushed issue or milestone branch was never built. Its `push` trigger becomes
`branches: ['**']`; the `pull_request` trigger into `main` stays, so the ruleset's required check is
unchanged. `docs/ci-cd.md` says so. Verification row 13 is read from the first push of this branch.

**Done 2026-12-13.** Every push of this branch since the trigger changed has run CI. The last, run
`49142955697` on `5e8335fd`, is green on the `11.x` SDK: *Build & Test* (restore, build, test, publish smoke
test) and *Validate AppArmor profiles* (`addon/` and `addon-beta/`) both pass. The two runs before it,
`49137473123` and `49135400898`, were green too. This is the reading for verification row 13. Its log
reports `0 Warning(s)` and `0 Error(s)` for both the build and the test run, which the issue's requirement 7
asks of CI.

---

## T1

**Passed 2026-12-13, in the developer's Visual Studio run on `9a50f809`**, with the log pasted into the
session. The app started on `net11.0` with both database checks passing (`every layer passed`). It ran a
Reset, then a reseed from the notification's action, which brought back 795 quotes and 473 sources; the
changelog was served throughout. Nothing logged stopped the app or its API.

One line in the log is new on .NET 11: a `SectionOutlet … render mode` warning on every `InteractiveServer`
page load, which ASP.NET Core added in 11.0-rc1 ([dotnet/aspnetcore#67977](https://github.com/dotnet/aspnetcore/pull/67977)).
It is filed as #538 for v1.9.0, since the logs should carry no warnings. The other exceptions logged at
the point they were thrown came from Visual Studio's own tooling: a TLS handshake a client dropped at
startup, and its browser-refresh forwarder being cancelled when a page navigated away.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | Every project targets `net11.0` | Unit test | `RepositoryStructureTests.EveryProject_TargetsNet11`: green from step 3, and in step 13's full run |
| 2 | ✅ | The image builds on `sdk:11.0` and runs on `aspnet:11.0` | Unit test | `RepositoryStructureTests.Dockerfile_BuildsAndRunsOnDotnet11Images`: green from step 8, and in step 13's full run |
| 3 | ✅ | CI builds with the .NET 11 SDK | Unit test | `RepositoryStructureTests.Ci_BuildsWithTheDotnet11Sdk`: green from step 7, and in step 13's full run |
| 4 | ✅ | Every release-line package is on 11.x | Live | Step 4: `Mvc.Testing`, `OpenApi`, `Data.Sqlite`, `Extensions.Http` and both `Serilog.*` packages at 11.0.1; step 5: the `Microsoft.Extensions.Validation` pin at 11.0.1 |
| 5 | ✅ | Each security pin re-checked; an unneeded one removed and its CVE documents archived | Live | Step 5: `System.Text.Json` removed, `Microsoft.Extensions.Validation` still needed at 11.0.1, `Microsoft.OpenApi` 3.11.0 above CVE-2026-49451's fix; each recorded in its archived CVE document. The CVEs were already Closed by the milestone merge, so `docs/security/README.md` needed no change |
| 6 | ✅ | The OpenAPI document's version is as decision A answers | Unit test | `OpenApiSpecEndpointTests.OpenApiDocument_DeclaresOpenApi32`: green from step 4, and in step 13's full run |
| 7 | ✅ | Documentation names .NET 11 as the platform | Live | Step 10's search for `\.NET 10\|net10\|sdk:10\|aspnet:10`: every remaining hit is on the history list |
| 8 | ✅ | Local build is clean | Live | Step 11 and step 13: `0 Warning(s)`, `0 Error(s)` |
| 9 | ✅ | Tests pass with no warning | Live | Step 13: 12 test runs, 5,323 passed, none failed, `0 Warning(s)`, `0 Error(s)`; the Linux non-root run exits 0 |
| 10 | ✅ | Docker build is clean, for linux/amd64 and linux/arm64 | Live | Step 8: `docker build -f docker/Dockerfile -t quotinator:local .` exit 0, no warning; `docker buildx build --platform linux/arm64 …` exit 0, no warning, and the arm64 image starts healthy |
| 11 | ✅ | No vulnerable package | Live | Step 11: 25 projects scanned, no vulnerable package |
| 12 | ❌ | The .NET 11 image starts, reports healthy and serves the smoke set | T2 | Step 12: every document run, every step passing except the three owned by #469, #472 and #503, which read as on .NET 10 and stay red in their own issues (decision D). Set back 2026-12-29 (#473); see *Next action* |
| 13 | ✅ | CI builds and tests on .NET 11 | Live | Step 14: run `49142955697` on `5e8335fd`, *Build & Test* and *Validate AppArmor profiles* green on `11.x`, `0 Warning(s)`, `0 Error(s)` |
