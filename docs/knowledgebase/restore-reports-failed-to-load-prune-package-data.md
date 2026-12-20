# A restore or build reports "Failed to load prune package data"

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** building the repository with a .NET 11 SDK for a `net11.0` target (seen on SDK 11.0.101), not the application
**GitHub issue:** —

## Symptom

During `dotnet restore`, or the restore that `dotnet build`/`dotnet test` run first, at `normal` verbosity or
higher, once per project and shared framework:

```
Loading prune package data from PrunePackageData folder
Failed to load prune package data from PrunePackageData folder, loading from targeting packs instead
```

At `detailed` verbosity it is followed by the pack it fell back to, for example:

```
Found package overrides file C:\Program Files\dotnet\packs\Microsoft.NETCore.App.Ref\11.0.1\data\PackageOverrides.txt
```

It comes from the `GetPackagesToPrune` task in the SDK's `AddPrunePackageReferences` target. It carries no
warning or error code, and the build still reports `0 Warning(s)  0 Error(s)`.

## Does it prevent the app or API from functioning?

**No.** Nothing is wrong, and the packages pruned are the ones the SDK intends to prune. No build, test or
image is affected.

## Cause

This is how the .NET SDK is built, on Windows and Linux alike. The SDK keeps pruning data in its
`sdk\<version>\PrunePackageData\` folder only for .NET versions *older* than itself. SDK 11.0.101 carries
`10.0` there and no `11.0`. For a target that matches the SDK's own version, the `GetPackagesToPrune` task looks
in that folder first, finds nothing, logs this line, and then reads the same `PackageOverrides.txt` from the
targeting pack installed with the SDK.

The two routes read the same data. The SDK's build fills the `PrunePackageData` folder by copying each
targeting pack's own `data\PackageOverrides.txt`. The dotnet/sdk source says so directly:

- [`GetPackagesToPrune.cs`](https://github.com/dotnet/sdk/blob/72d5073152a5b0fa50abd29cdc24aca87ad3dc79/src/Tasks/Microsoft.NET.Build.Tasks/GetPackagesToPrune.cs#L328-L334):
  *"For the version of the runtime that matches the current SDK version, we don't include the prune package
  data in the PrunePackageData folder. Rather, we can load it from the targeting packs that are packaged with
  the SDK."*
- [`GeneratePackagePruneData.targets`](https://github.com/dotnet/sdk/blob/72d5073152a5b0fa50abd29cdc24aca87ad3dc79/src/Layout/redist/targets/GeneratePackagePruneData.targets)
  builds the folder from targeting-pack data, and leaves out the SDK's own major version.

Projects that target `net10.0` on the same SDK do not show the line, because the folder holds `10.0`.

## Remedy

Nothing — this costs nothing, and there is nothing to fix.

Not remedies, so don't apply them:

- Repairing or reinstalling the SDK. The folder is already complete as shipped.
- Setting `RestoreEnablePackagePruning` to `false`. That turns pruning off and changes what restore produces.
- Setting `LoadPrunePackageDataFromNearestFramework`. It only matters when no data is found at all, which is
  not the case here.

Run at `minimal` verbosity if the line is in the way. Microsoft Learn's pruning documentation does not
describe the message itself; the sdk source above is the authority.

## Notes

First observed on 2026-12-20 by the #469 session, in a full `dotnet test --verbosity normal -m:1` run on
Windows on the .NET 11 branch (#534). It was then reproduced on Windows and in the
`mcr.microsoft.com/dotnet/sdk:11.0` image that `docker/Dockerfile.tests` builds on, with identical output.

A later SDK major version should carry `11.0` in its `PrunePackageData` folder, and a `net11.0` project built
with it would stop showing the line. That is an inference from the redist targets, not something a
.NET 12 SDK has shown yet.

The line is worth a second look only if it is followed by `Prune package data not found`, or by a restore error
instead of a `Found package overrides file` line. That would mean the targeting pack itself is missing, which
is a different condition (see [dotnet/sdk#56057](https://github.com/dotnet/sdk/issues/56057)).
