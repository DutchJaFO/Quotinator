# A notification's title and body resolve to the requested language

**Smoke:** no
**Environment:** Fresh
**Deterministic:** yes
**Traces to:** #319

## Preconditions

Beyond the profile: one container, `qt-notif-08`, publishing `18508`, started with `Quotinator__IncludeDefaultSources=false`,
since nothing here is about quotes. The operation-id-rename announcement is written by a startup producer on every healthy
boot and carries translations of its own, so the subject exists without an import.

## Determinism

- **The subject is one notification identified by a known cause**: the announcement, selected by
  `metadataKind = announcement` and asserted to be the only one. No total is asserted: how many notifications exist depends on
  which producers exist.
- **Presence is asserted per language.** The failure this guards is a join that excludes rows rather than falling back, which
  makes a notification vanish for a reader in an untranslated language.
- **`pageSize=0` on every listing**, so the selection searches the whole set rather than the first page.
- **Every request names a language**, through `?lang=`, `Accept-Language` or both. One naming neither resolves against the
  container's own culture.
- **The text itself is compared with the translation file it comes from**, and in step 4 it must also differ from the English
  one. `language` and `isTranslated` can read correctly while the text fell through to the original.

## Steps

### 1. Start a fresh container

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-08-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-08-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-08 --port 18508 --image quotinator:local --env Quotinator__IncludeDefaultSources=false
```

**Expected:** both commands exit `0`: the container reports healthy.

**On failure:** the producers have not run, so the subject does not exist. Stop.

### 2. The announcement resolves in its original language

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0&lang=en" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\en.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\en.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=en --equals items.0.originalLanguage=en --equals items.0.isTranslated=false --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody
```

**Expected:** both commands exit `0`: one announcement, in English, untranslated.

**On failure:** no announcement means the join dropped the notification the producer wrote. No `originalLanguage` means the
language column was never populated and every fallback below resolves to nothing. Stop either way.

### 3. An untranslated language falls back rather than disappearing

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0&lang=fr" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\fr.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\fr.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=en --equals items.0.isTranslated=false --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody
```

**Expected:** both commands exit `0`: French, which no notification is translated into, returns the English text and says it
is English. It is also the control for step 4, which sends one language in both casings: a comparison that matched any code would
return a translation here.

**On failure:** no announcement means a reader in an untranslated language sees no notification at all: the join is excluding
rows instead of falling back, which is a harder failure than a missing translation.

### 4. A translated language returns different text, in either casing

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0&lang=nl" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=nl --equals items.0.originalLanguage=en --equals items.0.isTranslated=true --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameTitle --not-equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameBody --not-equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0&lang=NL" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl-upper.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl-upper.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=nl --equals items.0.isTranslated=true --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameBody
```

**Expected:** every command exits `0`: `nl` and `NL` both return the Dutch text, which is not the English one.

**On failure:** `isTranslated=false` means no translation row was written. English text with `isTranslated=true` means the
response states a language its text is not in; see *Determinism*. A failure for `NL` alone means the comparison is case-sensitive.

### 5. `?lang=` outranks `Accept-Language`

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0&lang=nl" --accept-language de --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\lang-and-header.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\lang-and-header.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=nl
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0" --accept-language de --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\header-de.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\header-de.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=de --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.de.json#NotificationOperationIdRenameBody
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?pageSize=0" --accept-language nl --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\header-nl.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\header-nl.json --where items:metadataKind=announcement --length-equals items=1 --equals items.0.language=nl
```

**Expected:** every command exits `0`: the parameter wins where both are sent, and the header decides where it is alone. Two
header values with two different answers show that the header is read, and not a default.

### 6. A malformed language is rejected

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18508/api/v1/notifications?lang=not-a-language" --expect 400 --status
```

**Expected:** it exits `0`, on a `400`.

**On failure:** a `200` means the value reached the SQL comparison unvalidated; a `500` means it reached it and threw.

### 7. The dismiss endpoint resolves the same way

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18508/api/v1/notifications/{id}/dismiss?lang=nl" --value id=C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismiss-nl-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismiss-nl-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismissed-nl.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismissed-nl.json --equals isDismissed=true --equals language=nl --equals isTranslated=true --equals-json title=C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json#items.0.title --equals-json body=C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json#items.0.body
dotnet run --project tools/Quotinator.Tools.TestProbe -- url --template "http://localhost:18508/api/v1/notifications/{id}/dismiss?lang=en" --value id=C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json#items.0.id --out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismiss-en-url.txt
dotnet script scripts/testing/http.csx -- --method POST --url-file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismiss-en-url.txt --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismissed-en.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-08-out\dismissed-en.json --equals language=en --equals isTranslated=false --not-equals-json body=C:\repos\Quotinator\.claude\temp\qt-notif-08-out\nl.json#items.0.body
```

**Expected:** every command exits `0`: the response to a dismissal carries the text the list returned in that language, and
the same row in English carries another.

**Any notification serves here**, so it dismisses the first one step 4 listed: every one a fresh start writes is translated.

### 8. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-08 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18508/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-08 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Explicitly not covered here

**That a page shows the text in the reader's language.** The pages ask for it in the interface's own language; every reading
here is of the API.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. The one announcement, per request:

| Request | `language` | `isTranslated` | Title |
|---|---|---|---|
| `lang=en` | `en` | `false` | *Two API operation IDs were renamed* |
| `lang=fr` | `en` | `false` | *Two API operation IDs were renamed* |
| `lang=nl` and `lang=NL` | `nl` | `true` | *Twee API-bewerkings-ID's zijn hernoemd* |

With `Accept-Language: de`, `lang=nl` still returned `nl`, and without `lang` the header returned `de`; `Accept-Language: nl`
returned `nl`. The malformed language returned `400`. The dismissal returned `nl` and then `en` for the same row. No exception
was logged until the malformed upload logged its `JsonReaderException`.

## Canary

Build `0ac256f6`, the commit before [#319](https://github.com/DutchJaFO/Quotinator/issues/319)'s first code change, under a
distinct tag, and run steps 1 to 7 with that image in place of `quotinator:local`, going on after a failure.

Steps 2 to 5 and 7 must fail, each because `language` is absent: that build stores one language and does not say which. The
body fails as well, but in steps 2 and 3 only because it was reworded later. Step 6 may pass or fail: it is about input
validation, not translation.

That build does return the announcement for `lang=fr`, so the canary does not show step 3 catching a dropped row.

Remove the container, image and worktree afterwards.

**Where the canary has been run, 2026-12-25.** Step 1 passed. Steps 2 to 5 and 7 failed: `language` and `isTranslated` were
absent, and every request returned the same English text. Step 6 failed too: the malformed language returned `200`.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-08
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-08-out
```

**Expected:** the container, its volume and the directory are gone.
