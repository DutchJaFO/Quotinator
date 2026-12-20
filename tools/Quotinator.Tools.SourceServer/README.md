# Quotinator.Tools.SourceServer

A source server under this project's control, for automated-testing documents (#462). A document that
tests the source refresh points a manifest's `downloadUrl` at this server instead of an upstream host, so
its result depends only on the project and the state the document sets up, never on whether GitHub answers
(`docs/testing-policy.md`).

Developer-only: never referenced by a `src/` project, never part of the shipped image.

## Building the image

From the repository root:

```powershell
docker build -f tools/Quotinator.Tools.SourceServer/Dockerfile -t quotinator-source-server:local .
```

The image runs as `app`, the non-root user every .NET Linux image includes, and listens on `8080`.
