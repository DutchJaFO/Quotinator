# A thrown exception is logged where the app actually runs

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** [#397](https://github.com/DutchJaFO/Quotinator/issues/397)

## Preconditions

Beyond the profile: one container, `qt-api-05`, publishing `18105`, started with `Quotinator__IncludeDefaultSources=false`. It
imports one [valid file](fixtures/baseline-quotes.json) and one
[malformed file](../startup-and-degradation/fixtures/malformed-import.json).

## Determinism

- **The log is this document's subject**, so it is read for more than a count of exceptions.
- **The exception provoked is one `System.Text.Json` throws for invalid JSON.** No API reads JSON without throwing, so the throw
  does not depend on a check-then-throw that [#398](https://github.com/DutchJaFO/Quotinator/issues/398) removes. The malformed
  upload provokes such a one too, `QuoteImportValidationException`, which this document therefore does not require.
- **`Quotinator__LogLevel` stays at the profile's default.** These lines are written at `Error`; at `fatal` they are rightly
  absent.
- **The valid import comes first and logs nothing**, so what step 3 finds is what the malformed one caused.

## Steps

### 1. Start, and use the application without provoking anything

```
dotnet script scripts/testing/test-env.csx -- create --name qt-api-05 --port 18105 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18105/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\api-surface\fixtures\baseline-quotes.json --duplicate-resolution review --expect 200 --status
dotnet script scripts/testing/http.csx -- --url http://localhost:18105/api/v1/quotes --expect 200 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-api-05 --pattern "\[Runtime - Exception\]" --exactly 0
```

**Expected:** every command exits `0`: a start, an import and a read that throw nothing log no exception.

**On failure:** each line names the exception's type and where it was thrown. Every one is a defect to resolve, not noise to
tolerate.

### 2. Upload a file that cannot be parsed

```
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18105/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
```

**Expected:** `422`: the file is refused.

### 3. The throw is in the log, as an error with an id

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-api-05 --pattern " ERR: .*\[Runtime - Exception\] [0-9a-f]{8} thrown: JsonReaderException" --at-least 1
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-api-05 --pattern "^(?!.* ERR: .*\[Runtime - Exception\] [0-9a-f]{8} ).*\[Runtime - Exception\]" --exactly 0
```

**Expected:** both exit `0`: the exception is named, and no exception line lacks the `ERR` level or the id of eight hexadecimal
digits.

**On failure:** no line at all means nothing logged the throw. Confirm that the handler for thrown exceptions is attached before
the host is built.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`: every step passed. After the valid import and the read
the log held no exception line. The malformed upload answered `422` and left one `JsonReaderException` line at `ERR` with its id,
and no exception line lacked either.

## Canary

Build `5774f942`, the commit before [#397](https://github.com/DutchJaFO/Quotinator/issues/397)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`, going on after a failure.

Steps 1 and 2 must pass: that build rejected the file as well. Step 3's first command must fail with a count of `0`, which is the
defect: an exception thrown where the application actually runs, and logged nowhere outside a debugger. Its second command passes
there, having nothing to look at.

**Where the canary has been run, 2026-12-25.** On `5774f942` steps 1 and 2 passed. Step 3's first command counted `0` and failed;
its second counted `0` and passed.

Remove the container, image and worktree afterwards.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-api-05
```

**Expected:** the container is gone.
