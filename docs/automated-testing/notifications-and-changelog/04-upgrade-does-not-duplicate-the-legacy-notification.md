# Upgrading a v1.8.3 database enriches its notification rather than duplicating it

**Smoke:** no
**Environment:** Upgraded
**Deterministic:** yes
**Traces to:** #312, #413

## Preconditions

**Beyond the profile.** The Upgraded prior image is the **published `ghcr.io/dutchjafo/quotinator:1.8.3` tag**: the row
this test is about is one that release shipped, so no other prior image reaches the state. One container name,
`qt-notif-04`, publishing `18504`, over one bind directory: first the released image, then the current build. Both run
with `Quotinator__IncludeDefaultSources=false`, since nothing here is about quotes.

#312 moved a notification's identity out of message text into structured metadata. A row written before that has no
metadata, cannot be identified, and would be announced a second time. A migration backfills v1.8.3's one shipped
notification so the upgrade recognises it.

#413 added the second half: that row kept the 30-day expiry v1.8.3 defaulted to, so a breaking change that still applies
read as **Expired**, and its body was one unbroken paragraph. A migration clears the expiry and restates the body over four
lines, in every language.

## Determinism

- **The announcement is waited for, not assumed.** 1.8.3 writes it during its own startup. A fixed 45-second wait once read
  zero notifications before it was written, and the upgrade then tested nothing. It is the only notification that release
  writes on a healthy start, so its first row is the announcement, and step 1 asserts the text.
- **v1.8.3 has no `title`.** It returns the text as `message`, the current build as `body` beside a `title`. Step 1 reads the
  first, the later steps the second.
- **The row is identified by its `id`**, a GUID the v1.8.3 container generated. A second copy would carry a new one, so an
  unchanged id tells *enriched in place* from *rewritten to look the same*.
- **Only this announcement is counted, never the total.** The running version adds notifications of its own.
- **The four lines are the requirement**, so they are asserted as a number. The text is compared with the translation file
  it comes from, so this document holds no copy of it.

## Steps

### 1. Create the released database and wait for its announcement

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-04-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-04-out --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-04-data --create-directory C:\repos\Quotinator\.claude\temp\qt-notif-04-out
dotnet script scripts/testing/test-env.csx -- create --name qt-notif-04 --port 18504 --image ghcr.io/dutchjafo/quotinator:1.8.3 --bind C:\repos\Quotinator\.claude\temp\qt-notif-04-data --env Quotinator__IncludeDefaultSources=false
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url "http://localhost:18504/api/v1/notifications?pageSize=0" --field items.0.type --in warning --out C:\repos\Quotinator\.claude\temp\qt-notif-04-out\released.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-04-out\released.json --contains "items.0.message=Two REST API operation IDs were renamed" --not-empty items.0.id --not-empty items.0.expiresAt --line-count items.0.message=1
```

**Expected:** every command exits `0`: the announcement exists, with an id, an expiry, and a body of one line.

**On failure:** the database is not in the state this test upgrades from, and upgrading it would test nothing. Stop.

### 2. Upgrade to the current build

```
dotnet script scripts/testing/test-env.csx -- reenter --name qt-notif-04 --port 18504 --image quotinator:local --bind C:\repos\Quotinator\.claude\temp\qt-notif-04-data --env Quotinator__IncludeDefaultSources=false
dotnet script scripts/testing/http.csx -- --url "http://localhost:18504/api/v1/notifications?pageSize=0" --accept-language en-GB --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-en.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-en.json --where items:metadataKind=announcement --length-equals items=1 --equals-json items.0.id=C:\repos\Quotinator\.claude\temp\qt-notif-04-out\released.json#items.0.id --equals-json items.0.title=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameTitle
```

**Expected:** every command exits `0`: still one announcement, the same row, now with a title. The upgrade enriched it rather
than writing a second copy.

**On failure:** two announcements mean the upgraded row was not recognised. One with another id is worse: the original is gone
and a replacement stands in for it.

### 3. Confirm the expiry is cleared and the body laid out

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-en.json --where items:metadataKind=announcement --absent items.0.expiresAt --line-count items.0.body=4 --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.en-GB.json#NotificationOperationIdRenameBody --equals items.0.language=en --equals items.0.isTranslated=false
```

**Expected:** it exits `0`: no expiry, and the English text over four lines.

`language` reads `en` for an `en-GB` request: the field carries the language the content is in, and the announcement's
original language is recorded as `en`.

### 4. Confirm the other languages carry the layout

```
dotnet script scripts/testing/http.csx -- --url "http://localhost:18504/api/v1/notifications?pageSize=0" --accept-language nl --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-nl.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-nl.json --where items:metadataKind=announcement --length-equals items=1 --line-count items.0.body=4 --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.nl.json#NotificationOperationIdRenameBody --equals items.0.language=nl --equals items.0.isTranslated=true
dotnet script scripts/testing/http.csx -- --url "http://localhost:18504/api/v1/notifications?pageSize=0" --accept-language de --expect 200 --body-out C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-de.json
dotnet run --project tools/Quotinator.Tools.TestProbe -- json --file C:\repos\Quotinator\.claude\temp\qt-notif-04-out\upgraded-de.json --where items:metadataKind=announcement --length-equals items=1 --line-count items.0.body=4 --equals-json items.0.body=src/Quotinator.Api/i18ntext/UI.de.json#NotificationOperationIdRenameBody --equals items.0.language=de --equals items.0.isTranslated=true
```

**Expected:** every command exits `0`: Dutch and German each return their own text over four lines. Asserting English alone
would pass while the other two stayed unbroken.

**On failure:** one line, with step 3 passing, means the migration rewrote `System_Notification` but not
`System_NotificationTranslation`.

### 5. Nothing unexpected was thrown

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-04 --pattern "\[Runtime - Exception\]" --exactly 0
dotnet script scripts/testing/http.csx -- --method POST --url http://localhost:18504/api/v1/import --file C:\repos\Quotinator\docs\automated-testing\startup-and-degradation\fixtures\malformed-import.json --duplicate-resolution review --expect 422 --status
dotnet run --project tools/Quotinator.Tools.TestProbe -- log --container qt-notif-04 --pattern "thrown: JsonReaderException" --at-least 1
```

**Expected:** every command exits `0`. The malformed upload is the positive control for the zero count.

## Observed effect

**Measured 2026-12-25** against `quotinator:local` built from `9cabd092`.

| Reading | v1.8.3 | Current build |
|---|---|---|
| Announcements | 1 | 1, with the same id |
| `expiresAt` | 30 days after it was written | absent |
| Lines in the English body | 1 | 4, `language` `en`, not translated |
| Lines in the Dutch and German bodies | none returned | 4 each, `language` `nl` and `de`, translated |
| Exceptions logged | not counted | 0, then 1 `JsonReaderException` from the malformed upload |

## Canary

Two builds, one for each half, each under a distinct tag and run in place of `quotinator:local`:

- `0924b058`, the commit before [#413](https://github.com/DutchJaFO/Quotinator/issues/413)'s code change, steps 1 to 4. Step 2
  passes, since #312 is in that build. Step 3 fails on the expiry and the line count, step 4 on the line count.
- `e94e9c82`, the commit before [#312](https://github.com/DutchJaFO/Quotinator/issues/312)'s first code change, steps 1 and 2.
  Step 2 fails: no row on that build has a `metadataKind`.

Each half starts from a database of its own, made by step 1. Remove the container, images and worktrees afterwards.

**Where the canary has been run, 2026-12-25.** Both failed as described. On `0924b058`, step 3 read an `expiresAt` and a
body of 1 line, and step 4's Dutch check a body of 1 line; the German one was not run. On `e94e9c82`, step 2 found 0
announcements.

## Cleanup

```
dotnet script scripts/testing/test-env.csx -- destroy --name qt-notif-04 --bind C:\repos\Quotinator\.claude\temp\qt-notif-04-data
dotnet run --project tools/Quotinator.Tools.TestProbe -- file --delete C:\repos\Quotinator\.claude\temp\qt-notif-04-data --delete C:\repos\Quotinator\.claude\temp\qt-notif-04-out
```

**Expected:** the container and both directories are gone.
