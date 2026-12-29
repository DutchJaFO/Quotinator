# Upgrading translates the notification a released build already wrote

**Smoke:** no
**Environment:** Upgraded
**Deterministic:** yes
**Traces to:** #319

## Preconditions

Beyond the profile: the prior side is the **published `ghcr.io/dutchjafo/quotinator:1.8.3` tag**, not the milestone base
image. That version wrote the operation-id-rename announcement in English with nowhere to put another language, which is the
state this upgrade has to repair: the base image already has the repair in it and would prove nothing.

One container name, `qt-notif-09`, publishing `18509`, over one bind directory the document creates and removes: first the
released image, then the current build. Both run with `Quotinator__IncludeDefaultSources=false`, since nothing here is about
quotes.

## Determinism

- **The subject is one notification identified by a known cause**: the announcement, selected by
  `metadataKind = announcement`. No total is asserted.
- **The announcement is waited for, not assumed.** 1.8.3 writes it during its own startup, and it is the only notification
  that release writes on a healthy start, so its first row is the announcement. Step 1 asserts the text.
- **The upgrade must be the thing that adds the translations.** Step 1 shows the released build returns the text with no
  language at all, so a pass cannot come from translations that were there all along.
- **The row is identified by its `id`**, a GUID the released build generated. Its English text is not expected to be the text
  that release wrote: later migrations reword it and lay it out over several lines in place. What must hold is that it stays
  the same row and is not announced again.
- **Each title and body is compared with the translation file it comes from**, so the document holds no copy of the text.

## Steps

### 1. Create the released database and wait for its announcement

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-09 --delete C:\repos\Quotinator\.claude\temp\qt-notif-09-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-09 --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-09-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-09 --port 18509 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-09 --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url "http://localhost:18509/api/v1/notifications?pageSize=0" --field items.0.type --in warning --out C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json --contains items.0.message=GetAllImportBatches --not-empty items.0.id --absent items.0.language --absent items.0.isTranslated
```

**Expected:** every command exits `0`: the released build has written the announcement, and returns it with no language.

**On failure:** no announcement means there is nothing for the upgrade to translate. A `language` means the prior image is
not the released tag. Stop either way.

### 2. Upgrade to the current build

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-09 --port 18509 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-09 --env Quotinator__IncludeDefaultSources=false
```

**Expected:** it exits `0`: the current build reports healthy on the released database.

### 3. Confirm the announcement resolves in every language

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18509/api/v1/notifications?pageSize=0&lang=en" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-en.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-en.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json#items.0.id --equals items.0.language=en --equals items.0.isTranslated=false --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody
dotnet script scripts/testing/http.csx -- --url "http://localhost:18509/api/v1/notifications?pageSize=0&lang=nl" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-nl.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-nl.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json#items.0.id --equals items.0.language=nl --equals items.0.isTranslated=true --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameBody
dotnet script scripts/testing/http.csx -- --url "http://localhost:18509/api/v1/notifications?pageSize=0&lang=de" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-de.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-de.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json#items.0.id --equals items.0.language=de --equals items.0.isTranslated=true --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.de.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.de.json#NotificationOperationIdRenameBody
```

**Expected:** every command exits `0`: in each language it is the one row the released build wrote. English is the original,
untranslated; Dutch and German are translated, each title and body exactly that language's own.

**On failure:** English text for `nl` or `de` means no translation row was written and the read fell through to the original:
the backfill did not match the announcement.

### 4. Start again, and confirm nothing was added

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-09 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-09 --port 18509 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-09 --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18509/api/v1/notifications?pageSize=0&lang=en" --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-09-out\restarted-en.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\restarted-en.json --equals-json totalCount=C:\repos\Quotinator\.claude\temp\qt-notif-09-out\notifications-en.json#totalCount
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-09-out\restarted-en.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-09-out\released.json#items.0.id --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody
```

**Expected:** every command exits `0`: the same number of notifications as before the restart, and still the one
announcement, unchanged.

**On failure:** a second announcement means the stored text no longer matches what the producer's content hash covers, so the
dedupe stopped recognising it.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-09 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18509/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-09 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for this zero count and for step 4's,
which read the same build before its container was replaced. The released build is not counted: it predates that log line, so
a zero there would say nothing.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`. The announcement kept the id 1.8.3 gave it in every
reading:

| Build | `lang` | `language` | `isTranslated` | Title |
|---|---|---|---|---|
| 1.8.3 | none | absent | absent | absent |
| Current | `en` | `en` | `false` | *Two API operation IDs were renamed* |
| Current | `nl` | `nl` | `true` | *Twee API-bewerkings-ID's zijn hernoemd* |
| Current | `de` | `de` | `true` | *Zwei API-Operations-IDs wurden umbenannt* |

After the restart there was still 1 announcement, and as many notifications as before it. No exception was logged before the
restart or after it, until the malformed upload logged 1 `JsonReaderException`.

## Canary

Build `0ac256f6`, the commit before [#319](https://github.com/DutchJaFO/Quotinator/issues/319)'s first code change, under a
distinct tag, and run steps 1 to 3 with that image in place of `quotinator:local`. Step 3 must fail: that build has nowhere
to store a second language, so the response carries no `language`.

Step 1 is the control on both builds: a genuine 1.8.3 database holding the announcement.

Remove the container, image and worktree afterwards.

**Where the canary has been run, 2026-12-25.** Step 1 passed. In step 3 the English and Dutch checks failed: `language` and
`isTranslated` were absent, and the Dutch request returned the English title. The German check was not run.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-09 --bind C:\repos\Quotinator\.claude\temp\qt-notif-09
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-09 --delete C:\repos\Quotinator\.claude\temp\qt-notif-09-out
```

**Expected:** the container and both directories are gone.
