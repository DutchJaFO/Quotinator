# A Person can be Modified, blocks overwrites when Complete, and is reversed whatever the casing of its id

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #173

## Preconditions

**Beyond the Fresh profile.** The container runs with `Quotinator__IncludeDefaultSources=false`, so its only
people are this test's own, from the files in [`fixtures/person/`](fixtures/person/stored.json).

Person was Add-only before this issue and never had a write path for `dateOfBirth`/`dateOfDeath`. This
proves a `Complete` Person blocks a silent overwrite, that a correctable Person can be Modified and
decided end to end, and that the import of a Person whose file writes its id in uppercase can be reversed.

**Each file carries one quote**: `POST /import` rejects a file with none.

## Determinism

**Two separate Persons are required.** `CompletenessGuard.ShouldBlock` (`ImportActionPlanner.cs`, #168) is
evaluated against the value a policy would actually *write*, not the raw incoming value. Once a row is
`Complete`, every policy except `skip` blocks a genuine field change, `newest-wins` included. And **reversing a
`Modify` never removes a row**: only reversing the row's own `Add` does. So the reversal half needs a fresh
Person that was never marked `Complete`.

- **The second Person's id is deliberately uppercase in its file (`F0000007-…`), and that is the reproduction
  shape.** A `Guid`-typed repository call used to force uppercase before comparing, which matched no row
  against the lowercase stored id, so the row stayed visibly present while the endpoint reported success.
  Lowercasing it in the fixture removes the entire point of the test. The first Person's id is lowercase.
- **The second Person is read before the reversal and after it**, so a `404` afterwards is the reversal's doing
  and not an add that never landed.
- **The quote stages nothing to decide**: it is the same in the first Person's three files, and content already stored stages as an
  `Unchanged` no-op (#373). Step 3 confirms that only the Person is pending.

## Steps

### 1. Create this test's own environment

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-08-out
dotnet script scripts/testing/test-env.csx -- create --name qt-import-08 --port 18608 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container is up.

**On failure:** every step below calls this container. Stop.

### 2. Import the first Person

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18608/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/person/stored.json --duplicate-resolution newest-wins --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000005-0000-4000-8000-000000000005 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-stored.json --equals dateOfBirth=1950-01-01 --equals completenessStatus=NeedsReview
```

**Expected:** every command exits `0`: the Person is stored with its first date of birth, and is not `Complete`.

**On failure:** without this row there is nothing for the imports below to Modify, and every later
step would be staging a fresh add instead. Stop.

### 3. Import the same Person with another date of birth, under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18608/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/person/changed.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\changed.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions?status=pending&batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\pending-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\pending-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\pending.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\pending.json --length-equals items=1 --equals items.0.entityType=Person --equals items.0.actionType=Modify --length-equals items.0.ambiguousFields=1 --equals items.0.ambiguousFields.0=dateOfBirth
```

**Expected:** every command exits `0`: the import answers `202`, and exactly one action is pending, a `Modify`
of the Person asking about its `dateOfBirth`.

**On failure:** nothing pending means the changed date was ignored, so there is nothing to decide below. Stop.

### 4. Decide the action and apply the batch

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions/{id}/decide" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\pending.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\decide-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\decide-url.txt --json-file docs/automated-testing/import-and-staged-actions/fixtures/person/decide-date-of-birth.json --expect 204 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions/apply?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\changed.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\apply-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\apply-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000005-0000-4000-8000-000000000005 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-applied.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-applied.json --equals dateOfBirth=1951-02-02 --equals completenessStatus=Complete
```

**Expected:** every command exits `0`: the decision is accepted, the batch applies, and the Person has the changed
date and is `Complete`.

**On failure:** a `422` from the apply means an action is still undecided. The first date means the decision was
accepted and not written. Stop: step 5 needs a row that is `Complete`.

### 5. Import a third date of birth, still under `review`

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18608/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/person/changed-again.json --duplicate-resolution review --expect 202 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\again.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\again.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\again-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\again-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\again-actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\again-actions.json --where items:entityType=Person --length-equals items=1 --equals items.0.status=Blocked
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000005-0000-4000-8000-000000000005 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-blocked.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\person-blocked.json --equals dateOfBirth=1951-02-02
```

**Expected:** every command exits `0`: the action is **`Blocked`, not `Pending`**, and the date of birth is still
the one from step 4.

**On failure:** `Pending` means the `Complete` mark is not looked at; the third date means it was ignored.

### 6. Import a second Person, whose id the file writes in uppercase

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18608/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/person/uppercase-id.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\second.json
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000007-0000-4000-8000-000000000007 --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\second-stored.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\second-stored.json --equals id=f0000007-0000-4000-8000-000000000007 --equals dateOfBirth=1985-05-05
```

**Expected:** every command exits `0`: the Person is stored, and its id reads in lowercase.

**On failure:** without this Person there is nothing to reverse, and step 7's `404` would mean nothing. Stop.

### 7. Reverse that import, preview first

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions/reverse?batchId={id}&preview=true" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\second.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\preview-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\preview-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000007-0000-4000-8000-000000000007 --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions/reverse?batchId={id}" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\second.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\reverse-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\reverse-url.txt --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000007-0000-4000-8000-000000000007 --expect 404 --status
```

**Expected:** every command exits `0`: the preview answers `200` and leaves the Person; the reversal answers
`200` and the Person is `404`.

**On failure:** **a `200` on the last read is the defect this test exists to catch.** The reversal reported
success in the failing case too, and left the Person visibly present.

### 8. Import the second Person again, unchanged

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18608/api/v1/import --file docs/automated-testing/import-and-staged-actions/fixtures/person/uppercase-id.json --duplicate-resolution newest-wins --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\third.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18608/api/v1/import/actions?batchId={id}&pageSize=0" --value id=C:\repos\Quotinator\.claude\temp\qt-import-08-out\third.json#batchId --out C:\repos\Quotinator\.claude\temp\qt-import-08-out\third-url.txt
dotnet script scripts/testing/http.csx -- --url-file C:\repos\Quotinator\.claude\temp\qt-import-08-out\third-url.txt --expect 200 --status --body-out C:\repos\Quotinator\.claude\temp\qt-import-08-out\third-actions.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-import-08-out\third-actions.json --where items:entityType=Person --length-equals items=1 --equals items.0.actionType=Add
dotnet script scripts/testing/http.csx -- --url http://localhost:18608/api/v1/masterdata/people/f0000007-0000-4000-8000-000000000007 --expect 200 --status
```

**Expected:** every command exits `0`: the Person is an **`Add`, not a `Modify`** or an unchanged row, and it can
be read again.

**On failure:** any other action type means the importer still found the Person, so the reversal had not removed
it.

## Observed effect

**Measured 2026-12-26** against `quotinator:local` built from `9cabd092`: every step passed, with the readings
below.

| Import | Staged for the Person | Read back |
|---|---|---|
| First date, `newest-wins` | not read | `1950-01-01`, `NeedsReview` |
| Second date, `review`, decided and applied | `Modify`, `Pending` | `1951-02-02`, `Complete` |
| Third date, `review` | `Blocked` | `1951-02-02` |
| Second Person, uppercase id | not read | `200` under the lowercase id |
| The same, after its reversal | none | `404` |
| The same file again | `Add` | `200` |

## Canary

Build `8756b370~1`, the commit before [#173](https://github.com/DutchJaFO/Quotinator/issues/173), under a
distinct tag, and run steps 1 to 5 against it. A Person whose `dateOfBirth` changed could not be Modified
there, so step 3 finds no pending action for the Person, and step 5 no blocked one.

**What fails there for another reason.** That build has no `/masterdata/people` endpoint, so every read of a Person
answers `404`, from step 2 on. It also stores no date for a quote, so the unchanged quote is staged as a
`Modify` of its own: step 3's import still answers `202`, and the entity type of the pending action is what tells
the two apart. Steps 6 to 8 cannot be judged there, since they read the Person back through that endpoint.

**Where the canary has been run, 2026-12-26.** On `8756b370~1`: step 3's only pending action and step 5's only
action were the quote's, none was the Person's, and every read of the Person answered `404`.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-import-08
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-import-08-out
```

**Expected:** the container, its volume and the output directory are gone.
