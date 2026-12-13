# Security issues

Summary of all CVEs this project has been alerted to. See [`docs/workflow/cve.md`](../workflow/cve.md) for the handling process and [`docs/workflow/cve-template.md`](../workflow/cve-template.md) for the per-project document template — that workflow covers NuGet dependency CVEs only; see "Docker base image (OS packages)" below for the separate category of OS-level findings in the Docker runtime image.

## Active

| CVE | Package | Version range | Status | Projects | Issue |
None.

## Archived

| CVE | Package | Version range | Status | Projects | Issue |
|-----|---------|---------------|--------|----------|-------|
| CVE-2025-6965 | `SQLitePCLRaw.lib.e_sqlite3` | ≤ 2.1.11 | Closed | [Core](../../src/Quotinator.Core/CVE/archived/CVE-2025-6965.md), [Core.Tests](../../tests/Quotinator.Core.Tests/CVE/archived/CVE-2025-6965.md), [Data](../../src/Quotinator.Data/CVE/archived/CVE-2025-6965.md), [Data.Testing](../../src/Quotinator.Data.Testing/CVE/archived/CVE-2025-6965.md), [Data.Tests](../../tests/Quotinator.Data.Tests/CVE/archived/CVE-2025-6965.md), [Data.Testing.Tests](../../tests/Quotinator.Data.Testing.Tests/CVE/archived/CVE-2025-6965.md), [Tools.DbInspector](../../tools/Quotinator.Tools.DbInspector/CVE/archived/CVE-2025-6965.md), [Tools.DbInspector.Tests](../../tests/Quotinator.Tools.DbInspector.Tests/CVE/archived/CVE-2025-6965.md) | #72 |
| CVE-2026-49451 | `Microsoft.OpenApi` | >= 2.0.0-preview11, <= 2.7.4 | Closed | [Api](../../src/Quotinator.Api/CVE/archived/CVE-2026-49451.md) | N/A |
| CVE-2026-128145 | `System.Text.Json` | >= 10.0.0, <= 10.0.15; = 11.0.0 | Closed | [Api](../../src/Quotinator.Api/CVE/archived/CVE-2026-128145.md), [Api.Tests](../../tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-128145.md) | N/A |
| CVE-2026-136570 | `System.Text.Json` | >= 10.0.0, <= 10.0.15; = 11.0.0 | Closed | [Api](../../src/Quotinator.Api/CVE/archived/CVE-2026-136570.md), [Api.Tests](../../tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-136570.md) | N/A |
| CVE-2026-136568 | `Microsoft.Extensions.Validation` | >= 10.0.0, <= 10.0.15 | Closed | [Api.Tests](../../tests/Quotinator.Api.Tests/CVE/archived/CVE-2026-136568.md) | N/A |

## Docker base image (OS packages)

**The image moved to `mcr.microsoft.com/dotnet/aspnet:11.0` (Ubuntu 26.04) with #534.** Every scan and the
table below describe the image before that move, `aspnet:10.0` on Ubuntu 24.04, and are kept as the record of
it. The next T4 scan, at milestone close, replaces them with findings for `aspnet:11.0`.

A separate category from the two tables above: OS package vulnerabilities in the
`mcr.microsoft.com/dotnet/aspnet:11.0` runtime base image, found by [Docker Scout](https://docs.docker.com/scout/)
scanning the built image rather than Dependabot/NVD scanning a NuGet dependency. These don't go
through the per-project `docs/workflow/cve.md` workflow above — there's no NuGet package and no single
owning project, since the vulnerability is in the OS layer every project's Docker image shares (see
#232 for why the two are kept separate). Tracked here as accepted residual risk: every entry below had
no fix available anywhere (Docker Scout: "Fixed version: not fixed") as of the scan date, so nothing
is actionable until Ubuntu/Microsoft ships a patched package — re-checked periodically on rebuild
(#232's own follow-up tracks adding this to the T2 smoke-test checklist).

**Last scanned:** 2026-08-12 (v1.8.3 milestone close), `quotinator:local` built fresh with
`docker build --no-cache --pull`, via
[`docs/release-verification.md`'s T4 tier](../release-verification.md#t4--docker-image-freshness-milestone-close).
10 CVEs — unchanged from the 2026-08-10 scan below. Same `systemd` fix-availability gap as before:
`255.4-1ubuntu8.17` exists in Ubuntu but hasn't reached Microsoft's base image yet — re-confirmed by
pulling `mcr.microsoft.com/dotnet/aspnet:10.0` fresh and re-scanning it directly: still `systemd
255.4-1ubuntu8.16`, same two CVEs. Nothing actionable from Quotinator's side today.

**Process note (found live during this scan):** a `docker build --no-cache` run alone (without `--pull`)
transiently showed 13 vulnerabilities including a High-severity `Microsoft.NETCore.App.Runtime`
CVE-2026-62901 — a phantom finding caused by a stale locally-cached base image that `--no-cache` alone
does not refresh. A fresh `--pull` immediately dropped it back to the real count of 10. This is the
exact same confusion #250's own 2026-08-10 entry (below) already hit and resolved by hand once, but the
fix was never carried back into the T4 gate's own documented command — so it silently reproduced two
milestones later. `docs/release-verification.md`'s T4 section and `docs/workflow/checklist.md`'s
milestone-close item are now both updated to require `--pull` as part of the gate itself.

**Previous scan (2026-08-10, #250):** 10 CVEs, up from 8 on 2026-08-06 — two new `systemd` findings
(CVE-2026-16742, CVE-2026-15059, both Medium). Both report a fixed Ubuntu package version
(`255.4-1ubuntu8.17`), unlike every other entry in this table, but that fix had **not** reached
Microsoft's base image at that time — confirmed by pulling `mcr.microsoft.com/dotnet/aspnet:10.0` fresh
(`docker pull`, not just `--no-cache`) and re-scanning it directly: still `systemd
255.4-1ubuntu8.16`, same two CVEs. All 10 originate in the base image itself, confirmed by scanning
`mcr.microsoft.com/dotnet/aspnet:10.0` directly and getting an identical result — Quotinator's own
application layer contributes none.

| CVE | Package | Severity | Fixable |
|---|---|---|---|
| CVE-2026-16742 | systemd | Medium | Not yet — fixed in Ubuntu, not yet in the Microsoft base image |
| CVE-2026-15059 | systemd | Medium | Not yet — fixed in Ubuntu, not yet in the Microsoft base image |
| CVE-2026-2219 | dpkg | Medium | No |
| CVE-2026-13757 | p11-kit | Medium | No |
| CVE-2026-27456 | util-linux | Medium | No |
| CVE-2026-27171 | zlib | Low (CVSS 5.5) | No |
| CVE-2026-40228 | systemd | Low (CVSS 3.3) | No |
| CVE-2025-5222 | icu | Low | No |
| CVE-2024-2236 | libgcrypt20 | Low | No |
| CVE-2024-56433 | shadow | Low | No |
