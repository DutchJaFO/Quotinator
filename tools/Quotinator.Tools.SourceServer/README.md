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

## Endpoints

| Endpoint | Answers |
|---|---|
| `GET /sources/{file}` | The served path. In `normal` mode, the file of that name from the fixture directory, or `404` when there is none; in `status` mode, the mode's status; in `unusable` mode, `200` with a body that is not JSON. Every request here is recorded. |
| `GET /control/mode` | The current mode: `{"mode":"normal"}`, or `{"mode":"status","status":503}`. |
| `POST /control/mode` | Sets the mode for every served path until it is changed: `{"mode":"normal"}`, `{"mode":"status","status":503}` or `{"mode":"unusable"}`. Answers the new mode, or `400` for `status` without a status between `100` and `599`. |
| `GET /control/requests` | `{"requests":[...]}`: every request to a served path since start, oldest first, each with its `method`, `path`, `headers` and `receivedAtUtc`. |

Control calls are never recorded, so asking the server what it received does not change the answer.

## Using it from a T2 document

These are the concepts a document relies on. They hold for any dependency a document needs to control, not
only this one, and a later tool of the same kind should keep them.

**Start it with a plain `docker run`, not `test-env.csx`.** That script is the application's recipe: it sets
the application's `Quotinator__*` settings, mounts its data directory and key ring, and waits on
`/api/v1/health`. The server needs none of that. Put it on the document's network so the application
reaches it by container name, publish its port so the document can reach the control endpoints, and mount
the fixture directory read-only:

```powershell
docker run -d --name qt-source-07 --network qt-net-07 -p 20407:8080 -v C:\path\to\fixtures:/fixtures:ro quotinator-source-server:local --fixtures /fixtures
```

Without `--fixtures` the server refuses to start rather than answering `404` to everything.

**Wait for it before using it**, after the first `docker run` and after every `docker start`, on the control
endpoint rather than on a fixed delay:

```powershell
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:20407/control/mode --field mode --in normal
```

**State lives in memory and resets on every start.** The mode returns to `normal` and the request record
empties, so a document sets a mode only after the wait, and reads the record knowing it covers only the
time since the last start.

**Down is the container stopped.** Nothing in the server simulates an unreachable host: `docker stop` makes
it genuinely unreachable, and `docker start` brings it back.

**The request record is the positive control for "nothing was requested".** An assertion that the
application fetched nothing reads `requests` as empty. That only means something alongside a reading of the
same record that finds a request, so a document that asserts the empty record also has a step, against the
same server, in which a request is made and recorded.
