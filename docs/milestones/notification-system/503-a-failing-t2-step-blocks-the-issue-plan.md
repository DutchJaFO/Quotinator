# #503: A failing T2 step blocks the issue: remove the "Fully green after" exception and audit the issues it let through

**Status:** In progress (T2)
**GitHub issue:** #503
**Tiers required:** T1, T2
**Depends on:** #438, #462, #469, #472, #454. Blocks #457, #490. T2 is blocked by #473.

---

## Next action

**Set back by #473 (2026-12-29): wait for #473, then run T2 again.** Every T2 document,
the smoke set included, states at least one thing that none of its commands checks, which ADR 029 counts as a
failing step. This issue's T2 scope includes the smoke set, so its T2 record stays as the record of that run, not
as a pass. No fault in the application was found.

**Written at *Waiting for release*, before the set-back:**

**Wait for the release, then `checklist.md` → *Released*.** Every step is done and every Verification row is ✅.
T2 passes, with the failures decision I excepts (step 12), and T1 is step 14's. No question is open.

The *Waiting for release* checklist was completed on 2026-12-24:

- **Dependencies:** #438, #454, #462, #469 and #472 are all at *Waiting for release*.
- **The issue:** a comment records decision I's exceptions, and its Definition of done is ticked except the
  closing comment.
- **Boyscout:** step 11's pass; no code file outside its list has been touched since.
- **Process gaps:** three, each settled by the developer. The T2 README did not say which paths a run in another
  checkout uses (`795931e5`), nor when issues share one T2 run (`95320f64`), and `checklist.md` and `release.md`
  asked more of T1 than `release-verification.md` does (`35905b54`).

---

## Scope changes

**Six failing T2 steps, owned by issues outside this milestone, block no issue in *Notification system*.** The
issue says a known failure in an issue's T2 scope blocks that issue. Decision I excepts these six, for this
milestone only, by the developer's explicit permission. The issue's comment of 2026-12-24 says the same.
Its requirements are otherwise unchanged.

---

## What this changes

The issue body covers the motivation. In short: the T2 suite has three ways to report a pass while a step
is red. A `**Fully green after:** #NNN` header excuses named steps until another issue lands; an
*On failure* note tells the reader to record a known failure and carry on; and a step can print a value
without asserting it, or run nothing at all. #490 reached *Waiting for release* with `T2 ✅` through the
first two. The developer rule of 2026-11-19 removes all three: a T2 result is reported as it read, and a red
step in an issue's T2 scope blocks that issue until the issue owning the step is fixed.

---

## Cross-check against the authoritative sources

Done 2026-11-21, per `process.md` → Planning, step 3.

### ADRs

No ADR governs T2 reporting today; the exception is defined only in `docs/automated-testing/README.md`
(*A document may need more than one issue before it can be fully green*, and the template's
`Fully green after` line). The ADR README's rule *a rule is defined in exactly one place* means the new rule
gets an ADR, and the README, `testing-policy.md`, `release-verification.md`, `process.md` and `checklist.md`
point to it rather than restating it. The next free number is **029**. `EveryAdrIsIndexed`
(`RepositoryStructureTests.ResetDocumentation.cs`) holds the index to the folder.

### The documents: more than the issue names

The issue names four documents carrying the header. The suite holds seven, and two more documents carry a
known failure without one:

| Document | Smoke | Allowance | Owning issue | Owner's milestone | Allowance since |
|---|---|---|---|---|---|
| `database-lifecycle/03` step 8 | yes | header + *Record it and carry on* | #468 | v1.9.0 | 2026-10-31 |
| `notifications-and-changelog/01` step 9 | yes | header + *Record it and carry on* | #472 | v1.9.0 | 2026-11-01 |
| `import-and-staged-actions/14` step 5 | yes | header; step runs nothing | #400 | v1.9.0 | 2026-09-18 |
| `startup-and-degradation/06` step 6 | yes | header; passes or fails by timing | #445 | Startup and degraded experience | 2026-10-27 |
| `import-and-staged-actions/01` step 8 | yes | status printed, not asserted | #469 | v1.9.0 | 2026-11-01 |
| `import-and-staged-actions/16` step 3 | no | header; reading "inconclusive" | #347 | v1.9.0 | 2026-09-22 |
| `import-and-staged-actions/17` steps 2, 3 | no | header; readings "inconclusive" | #347 | v1.9.0 | 2026-09-22 |
| `startup-and-degradation/07` step 2 | no | header; reads as a failure when GitHub does not answer | #462 | Notification system | 2026-10-31 |
| `database-lifecycle/02` step 7 | no | *fails until #404 lands*, in *Observed effect* | #404 | v1.9.0 | 2026-11-08 |

Plus the two issues filed on 2026-11-20 for the same class: `notifications-and-changelog/03` (#501) and the
canaries of `backup/03` and `backup/04` (#502). Both are in this milestone and are fixed by their own issues,
not here; this issue's audit counts them.

**Five of the nine are smoke documents.** The smoke set is in every issue's T2 scope, so a red smoke step
blocks every issue whose T2 ran it. `import-and-staged-actions/14` step 5 has run nothing since 2026-09-18:
every issue that recorded a T2 pass after that date ran a smoke set with an empty step in it. That is what
makes decision B decide the size of the audit.

**Seven of the nine owners sit outside this milestone.** Under the rule each becomes a dependency of every
issue it blocks here, so this milestone cannot release before them. That is decision C.

### The guards that already read the template

`AutomatedTestingSuite` parses the README's template block, and `OptionalMarker` (*only when it applies*)
makes an element optional. Removing the `Fully green after` line from the template makes the field
undefined, but no existing guard rejects an undefined **header field**: `SectionsTheTemplateDoesNotDefine`
reads `##` sections only. The issue's first test is therefore not redundant. `AutomatedTestingSuiteTests`
uses `Fully green after` as its sample of an optional field (lines 25, 43, 183, 780); those samples are
synthetic and keep working, but they are moved to `## Explicitly not covered here` alone, so the removed
field does not survive as the suite's own example.

### Elsewhere in the repository

- `docs/milestones/notification-system/423-only-a-new-database-seeds-plan.md` row 20 records *"the two
  pre-existing #438 defects met and recorded, not fixed here"*: the same allowance in a plan doc rather
  than a document. The audit covers it.
- Plan docs of #327, #339, #372, #373, #397, #411 and #420 mention the field. They are records of what was
  done and stay as written, except where the audit sets the issue back.

---

## Decisions

### A. What the second guard matches

The issue's `AutomatedTestDocuments_NeverSayToCarryOnPastAFailure` needs a mechanical definition of "tells the reader to
continue past a failing step". **Recommended:** it reads every `**On failure:**` paragraph and every
`**Expected:**` paragraph, and fails on any of *carry on*, *continue*, *record it*, *known issue*,
*known failure*, *not asserted*, *inconclusive*, *fails until*. The list is short, each phrase is one the
suite has actually used, and a hit means the step is excused. `Expected` is included because
`import-and-staged-actions/01` step 8 excuses itself there, not under *On failure*. The alternative, *On
failure* only as the issue's test name says, would leave that step and `16`/`17`'s *inconclusive* readings
standing.

**Answered 2026-11-21: `Expected` and `On failure`.** The test is renamed
`AutomatedTestDocuments_NeverExcuseAFailingStep` to say what it reads; the issue's *Expected tests* table
is corrected to the new name in step 3, through a drafted and approved `gh issue edit`.

### B. Which issues the audit sets back

**Answered 2026-11-21: red now.** Every issue at *Waiting for release* whose T2 scope includes a step that
is red, empty or unasserted today is set back, whatever its record said when it was written. Through the
smoke set (five of its documents are in the table above) that is every issue at *Waiting for release* with
`T2 ✅`. The audit still reads each issue's record, because the red documents in its scope are what become
its dependencies.

### C. The owners outside this milestone

**Answered 2026-11-21: verify what each one blocks, and move it only if it affects notifications
themselves.** Verified the same day against each issue's body:

| Owner | What it is about | Affects notifications | Result |
|---|---|---|---|
| #469 | Applying a batch that does not exist answers `200` **and dismisses a live notification** | yes | move to *Notification system* |
| #472 | A Reset run from a notification's action **leaves no reseed recommendation** | yes | move to *Notification system* |
| #347 | Staleness evaluation of conflict rules and aliases is invisible | no | stays in v1.9.0 |
| #400 | Import behaviours tested against bundled content | no | stays in v1.9.0 |
| #404 | Reversal, discard and undo throw their refusals | no | stays in v1.9.0 |
| #468 | `/version` counts stale after an API import | no | stays in v1.9.0 |
| #445 | Page reloads log `WebSocketException`s at Error | no | stays in *Startup and degraded experience* |

**Confirmed 2026-11-21, and done the same day:** #469 and #472 are in *Notification system* and listed in
`overview.md`. The five that stay still block issues here, so this milestone cannot release before they
land in theirs.

### D. This issue's own T2

**Answered 2026-11-21: T2 required.** This issue's T2 scope is the smoke set plus every document it
changes, and those stay red until their owners land. #503 therefore depends on all eight owners, and through
it so do #457 and #490, which depend on the same owners already.

**Narrowed 2026-12-19 by decision I:** the four owners outside this milestone no longer block, so #503 depends
on #438, #462, #469 and #472. Every changed document is still in scope.

### E. An intermittent step

**Answered 2026-11-21:** *when there are intermittent results then those tests are not trustworthy and
need to be improved.* A step whose result varies between runs of the same build is a failing step, and the
remedy is to make the test deterministic, never to accept either reading. ADR 029 and the README say so.
Two documents in the table are intermittent: `startup-and-degradation/06` step 6 (timing), and
`startup-and-degradation/07` step 2 (GitHub answering), whose improvement is #462's whole purpose.
`06` also declares `**Deterministic:** yes`, which its step 6 contradicts.

### F. Who improves `startup-and-degradation/06` step 6

**Answered 2026-11-21: #503 fixes the document, and does it without the log.** The first answer was to wait
before counting log lines. It was replaced the same day, once the developer ruled that screenshots, log
reads and audit-trail reads are secondary evidence, removed from the tests, and that a test relying on one
points to a missing feature (filed for the rest of the suite as #505, in v1.9.0). For this document:

- Step 5's and step 6's screenshots go; the page scripts already assert what the pages show.
- Step 6's three log counts go: exceptions since Cancel, the `JsonReaderException` control, and the
  cleanup's count since the control. *If by removing log counts we can no longer validate the test, we
  need to replace that validation with something we can prove* (developer). The Reset's own result
  (`Completed`, a backup taken), the `200`s and the cleared banner already prove the Reset did not fail.
  What only the count caught, an exception thrown and handled without changing any result, is proven
  through a new feature: the application counts the exceptions it logs (every one passes through
  `LogMessages`' *thrown*, *handled* or *not handled* method, ADR 022) and reports the totals through a
  REST endpoint, which the step reads before and after the repair. That feature is its own issue, and a
  dependency of this one.
- **The browser stays open for the whole document** (developer, 2026-11-21: *we should only be closing a
  page or browser if the test calls for it. Any automation that does this when the test doesn't require it
  at best risks adding noise, at worst creates a workflow that does not exist in the real world.*). Today
  every `capture-page.csx` command starts and closes its own browser, and each close makes the application
  log #445's `WebSocketException`s, which is what made step 6's count depend on timing. With one browser
  opened in setup and closed in cleanup, no close falls between step 6's two readings, so the totals
  measure only the repair, and #445 shows only in its own tests. The `capture-page.csx` change belongs to
  #505, so this document waits for #505 as well as #506.

**Amended 2026-11-22.** #503 made the `capture-page.csx` change itself (`c683381c`), so `06` no longer waits for
#505. And the log count stays: *given that we have a fix planned we can accept this as a current work-around*
(developer). #506 replaces it with the exception totals when it lands; until then `06` reads the log, and #503
no longer waits for #506 either.

### G. The two documents declared non-deterministic

`api-surface/06` and `startup-and-degradation/03` declare `**Deterministic:** no`.

**`api-surface/06`, answered 2026-11-21:** *we should test with and without a previous cookie so we trace
both variants. We should not let chance decide if we have 0 or more lines, as that means we may miss
situations where we had more or less than expected.* Step 1's first visit reads `0` lines in a fresh browser
and `2` where the browser already held a cookie from another key ring, and accepts either. Both variants
become deliberate and asserted: one with no prior cookie, expecting `0`, and one with a cookie from another
ring, expecting `2`. **#503 does it, in step 6** (answered 2026-11-21).

**`startup-and-degradation/03`, answered 2026-11-21.** Its pass or fail depends on its requests landing
before seeding finishes. Developer: *an extra delay would compromise the real app. Users and apps are
expected to wait for `/health` to return `200` before they access anything; any attempt to access another
endpoint is never guaranteed to get results.* The block that asks for already exists:
`StartupWaitMiddleware` refuses every path but `/health` with `503` while startup runs (#419), and
`StartupWaitMiddlewareTests` proves it in-process, with no timing involved. The document is rewritten to
check only what is guaranteed: from container start `/health` answers, never refuses the connection, and
reaches `200`, after which every endpoint answers. The window itself goes under *Explicitly not covered
here*, naming those tests. **#438 owns the rewrite**, it already owns this document; added to it by a
comment posted 2026-11-21. The document is in the smoke set, so #438 joins this issue's
dependencies.

**Raised in the same answer, filed as #504** (*Startup and degraded experience*): a `Retry-After` should be
a realistic wait, and the startup responses report stage progress and the time since startup began, ticking
in the browser. Not a dependency of this issue.

### H. A smoke document checks one thing; a check of another feature is its own document

**Decided 2026-11-22, by the developer, after step 1.** *Smoke tests should alert us to problems while being
efficient. The additional tests would be done in a full run.* And: *testing the effect of an import on other
endpoints should be a distinct test, as that allows us to pinpoint problems while keeping smoke tests
efficient. The full test would still indicate problems that the smoke test could have missed.*

Two smoke documents carry a check that belongs to another feature, and each makes its owner block every
issue's T2:

- **`import-and-staged-actions/14` step 5** compares each bundled file with what its converter produces. It is
  its own test, not part of the zero-pending check: no other step uses its result. Bundled files are used in
  tests only to verify that they work; they are a moving target, so no repeatable test rests on them. Doc 14
  exists to warn when upstream content has made the import fail or a rule stale. Step 5 moves to its own
  document, owned by #400. This supersedes #400's ruling of 2026-09-18 that doc 14 keeps its steps.
- **`database-lifecycle/03`'s `/version` reads** test what an import and a Reset do to another endpoint, the
  same mistake. *Reset functioning while version isn't accurately reporting the status is an acceptable
  result of a smoke test, because we know reset works*: Reset's own response and the list endpoints prove it.
  The `/version` reads, step 8 included, move to their own document, owned by #468. This replaces the reason
  step 6 records under *A failing step stops the run* for keeping step 8 in doc 03.
- **`import-and-staged-actions/14` step 2 and `19` step 1** read `/version` to prove the first-boot seed
  loaded content: the same problem, found while carrying out the move. *We use the endpoint results that did
  the action for primary results. Any additional endpoints are secondary sources that validate our primary
  results. Smoke tests only need to validate the primary result; a full test would have to test both*
  (developer, 2026-11-22). And: *these are two different tests: does the first-boot seeding work, and do the
  seed endpoints work as expected.* Doc 14 is the first; doc 19 is the second.
  - **Doc 14, first-boot seeding.** A first-boot seed runs at startup, not through an endpoint, so it has no
    response to read; what it reports as it runs, one `reseedFileApplied` notification per file with counts
    per entity type, is the only result it has. Step 2 reads that in place of `/version`.
  - **Doc 19, the seed endpoints.** Each step reads the response of the endpoint it calls. *We simply need
    the same files and same database state before we start either test* (developer, 2026-11-22), so the
    first-boot test and this one start alike: an empty database, and the same fixture. Doc 14 reads the
    bundled files, a moving target, so the first-boot test on owned data is a new document,
    `import-and-staged-actions/32`: a container starts on an empty database with the fixture in its imports
    folder, and the test reads the seed's own notification. Doc 19's container starts on an empty database
    with no files, the same fixture is copied in afterwards, and its steps call the seed endpoints. Its step 1
    loses the `/version` read, and the first-boot seed with it.
  - The `/version` reads go to the same document as doc 03's.
- **Every smoke document was then searched for the same pattern** (2026-11-22). Four read `/version`'s
  content counts: `database-lifecycle/03`, `import-and-staged-actions/14` and `19`, and
  `startup-and-degradation/06` step 6, whose `database.quotes=0` after the Reset is secondary to the Reset's
  own result notification, which the step already asserts. That read goes too.
- **Status is read from `/health`** (developer, 2026-11-22: *we should be using the health endpoint for
  status*), **and `/version` belongs in a test only where it tells the degraded state from the regular one, or
  where the version itself matters to the test** (developer, 2026-11-22). So `api-surface/01`'s version check
  stays, and so do the `503` while degraded and `200` once recovered in `startup-and-degradation/01`, `05`,
  `06` and `08` to `14`, and `startup-and-degradation/03`'s ready reading. `database-lifecycle/03`'s
  `status=ready` after Reset rode on its count reads and goes with them; that document reads `/health` there
  instead. An earlier reading of this bullet moved every one of those reads to `/health`; it was corrected
  the same day, before any document was changed but `06`, which was restored.

**Raised in the same answer, filed as #512** (*Blazor: Dashboard & Statistics*, 2026-11-22): `/version`
reports content statistics, which is not its primary function; the statistics get their own endpoint. Not a
dependency of this issue.

**What it does not change:** a full run, at the close of a milestone and at release, runs every document, so
the two new documents still hold this milestone's release until #400 and #468 land. They stop blocking each
issue's own T2. **Superseded 2026-12-19 by decision I:** for this milestone, their owned steps no longer hold
its release either.

### I. Known failures owned outside this milestone

**Answered 2026-12-19, by the developer's explicit permission, for *Notification system* only.** The four
owners outside this milestone, #347, #400, #404 and #468, block no issue of it, nor its close or its
release. Each is a known bug with its own open issue, none affects notifications (decision C), and none is
big enough to move into this milestone now. Without this exception the milestone depends on work unrelated
to it and cannot finish.

It covers these steps only, each failing as step 7 recorded:

| Document | Step | Known failure | Owner |
|---|---|---|---|
| `database-lifecycle/02` | 7 | `2` exceptions where `0` is asserted | #404 |
| `database-lifecycle/05` | 5 | every `/version` count `0` after the API import | #468 |
| `import-and-staged-actions/16` | 3 | no evaluation line | #347 |
| `import-and-staged-actions/17` | 2 | no evaluation line | #347 |
| `import-and-staged-actions/31` | 1 | runs no command | #400 |
| `startup-and-degradation/01` | 3 | `4` `thrown: SocketException` lines where exactly `2` are asserted | #548 |

**Extended 2026-12-21, by the developer's explicit permission, for *Notification system* only:** #548
(v1.9.0) joins the outside owners. On the .NET 11 build each stop's two `SocketException`s are each logged
as *thrown* twice; the application's behaviour is unchanged, and the developer ruled it "not related to
notification and is not blocking the notification system". Every rule below applies to it as to the four.

So that no bug is hidden behind it:

- Every scope that includes one of these documents still runs it as written, and records the result as it
  read. An excepted step is recorded red, never as passed.
- A step is excepted only when it fails exactly as the table says. Any other reading at that step, or a
  failure at any earlier step, blocks as ADR 029 says.
- The stop rule still holds, so the steps after an excepted step do not run. They stay unverified until the
  owner lands, and each run's record says so.
- Nothing is added to the documents themselves: no header, no note. ADR 029 rejects both.
- An owner that lands before the milestone closes takes its steps out of the table.
- The exception ends when this milestone is released, and carries to no other milestone.

ADR 029 does not allow this yet. Whether it should, and how without hiding bugs, is #539 (v1.9.0).

---

## Steps

### 1. Confirm decisions A to G

**Status:** ✅ Done: all seven answered on 2026-11-21; #469 and #472 moved, and #504 filed.

### 2. Add the touched test files to the IDE0008/IDE0090 scoped lists

**Status:** ✅ Done

`.editorconfig`: the new partial `tests/Quotinator.Api.Tests/Solution/RepositoryStructureTests.FailingSteps.cs`
added to both lists. `AutomatedTestingSuiteTests.cs` was already in both.

### 3. Write the two guards and confirm them red

**Status:** ✅ Done

**Both halves, answered 2026-11-21.** The suite's convention (`RepositoryStructureTests.LoadSuiteDocuments`'
remarks, #339 step 13) gives every guard a rule half beside its live half, and the first draft of this plan
named only the live half. The rule half: each check is a method on `AutomatedTestingSuite`, proven in
`AutomatedTestingSuiteTests` against supplied documents, one that breaks the rule and one that does not, so a
check that matched nothing could not pass. That proof outlives step 6, when the real documents stop being red.

The live half, in `RepositoryStructureTests.FailingSteps.cs`, reading through `AutomatedTestingSuite`'s
existing loaders:

- `AutomatedTestDocuments_CarryNoFullyGreenAfterHeader`: every `.md` under `docs/automated-testing/`,
  the README included, so the template line is covered. Red today on seven documents and the README.
- `AutomatedTestDocuments_NeverExcuseAFailingStep`: the phrases decision A settles, in every `Expected`
  and `On failure` paragraph. Red today on at
  least `database-lifecycle/03`, `notifications-and-changelog/01` and `import-and-staged-actions/01`.

Each failure message names the document, the step and the matched text.

**Done 2026-11-21.**

- **Rule half:** `AutomatedTestingSuite.MentionsOfFullyGreenAfter` and `.StepsThatExcuseAFailure`, with
  twelve tests in `AutomatedTestingSuiteTests`. A paragraph runs from its `Expected`/`On failure` label to
  the next blank line, heading, fence or label; phrases match as whole words. **Red first:** with both rule
  bodies disabled, the five tests expecting a finding failed and the seven expecting none passed; with the
  bodies restored, all twelve pass.
- **Live half, red on today's documents.** `AutomatedTestDocuments_CarryNoFullyGreenAfterHeader`: 13 lines,
  the README's section and template line and every mention in the seven documents with the header.
  `AutomatedTestDocuments_NeverExcuseAFailingStep`: 14 lines, the expected excuses in
  `database-lifecycle/03` step 8, `notifications-and-changelog/01` step 9, `import-and-staged-actions/01`
  step 8 and `17` step 2, plus six the developer ruled real traps rather than false hits (step 6's further
  findings).
- **#503's own *Expected tests* table** was updated through an approved `gh issue edit`: the second test
  is renamed `AutomatedTestDocuments_NeverExcuseAFailingStep`, and a row names the rule-half tests.

### 4. Write ADR 029

**Status:** ✅ Done

`docs/architecture-decisions/029-a-failing-t2-step-blocks-the-issue.md`, indexed in the ADR README:

- A T2 result is reported as it read. A step is red, or it passed.
- A red step blocks every issue whose T2 scope includes it, until the issue owning the step is fixed, and
  that owner becomes a dependency of the blocked issue, recorded in its plan's `Depends on:` and in
  `overview.md`'s dependency map.
- A failing step is one that fails its *Expected*, runs no command, prints a value its *Expected* states
  without asserting it, or gives different results on runs of the same build (decision E). An intermittent
  test is not trustworthy, and the remedy is to make it deterministic.
- A document that cannot be green until another issue lands stays red. It is never weakened to the current
  build's behaviour, and never excused.

Context: #490's record, and the four documents the issue names. Rejected: the *Fully green after* header
as a transient state, which in practice lasted from 2026-09-02 to now and grew to seven documents.

**Done 2026-11-21.** Written as planned, indexed in the ADR README and added to `Quotinator.slnx`. Its
Rejected section also names recording a known failure and carrying on, and its Consequences name the two
guards and the rule tests. `EveryAdrIsIndexed` passes.

### 5. Rewrite the README and point the workflow documents to the ADR

**Status:** ✅ Done

- `docs/automated-testing/README.md`: remove *A document may need more than one issue before it can be fully
  green* and the template's `Fully green after` line; add a short section naming the failing-step shapes and
  pointing to ADR 029. The `**On failure:**` guidance gains that it never tells the reader to carry on.
- `testing-policy.md`, `release-verification.md`, `process.md`, `checklist.md` and `CLAUDE.md`: grep each for
  T2 reporting; where one states or contradicts the rule, reduce it to a pointer to ADR 029.
- `AutomatedTestingSuiteTests`: the four samples named above drop `Fully green after`.

**Done 2026-11-21.**

- **README:** the exception section is replaced by *A failing step is reported as failing*, which points to
  ADR 029, names the four failing-step shapes, and says a document that cannot be green yet stays red and an
  intermittent step is made deterministic. The template's `Fully green after` line is gone, and the
  `On failure:` guidance says it never names a failure as known and tells the reader to carry on.
- **Workflow documents:** none restated or contradicted the rule; none said where it applies either. One
  pointer each: `release-verification.md` (T2 is recorded ✅ only when every step in scope passed),
  `process.md` Implementation step 3, `checklist.md` *Implementing an issue*, and `CLAUDE.md` Pre-Push
  item 6. `testing-policy.md` names no T2 result rule and is unchanged.
- **Fixtures:** `AutomatedTestingSuiteTests`' fixture index uses a made-up `**Needs network:**` field as its
  optional header, so the template reader's coverage of an optional field survives; the three template tests
  and `TemplateElement`'s doc comment follow it.
- **Result:** every `Solution` test passes except the two live guards, which stay red until step 6.

### 6. Remove every allowance from the documents

**Status:** ✅ Done, 2026-12-13. The edits are done, and every document they changed has been run as written
except `import-and-staged-actions/16` and `17`, which are left as they are (see the end of this step). Its
verification rows pass: 1, 2, 11, 15, and row 16's unit-test half; row 16's run half is step 7's. An earlier
version of this status named the developer's review as the last thing to do; a step is done when its rows
pass, so that gate is gone.

**Done 2026-11-21, except that part.**

- **Headers and carry-on notes removed**, each *On failure* now stating what the failure means and stopping:
  `database-lifecycle/03` step 8 (#468), `notifications-and-changelog/01` step 9 (#472),
  `import-and-staged-actions/14` (#400), `16` and `17` (#347), `startup-and-degradation/06` (#445) and
  `07` (#462).
- **`import-and-staged-actions/01` step 8** asserts `--expect 404` for the batch that does not exist.
- **`import-and-staged-actions/14` step 5** says it runs no command and so fails; its owner is #400.
- **`import-and-staged-actions/16` and `17`**: a missing evaluation line fails the step. `17` gains step 4,
  which renames the Source the `Star Wars` alias resolves to through a `sources[]` correction and requires
  the reseed to report the alias stale; its *Canary* names step 4 as the control.
- **`startup-and-degradation/07`**: *wait and run it again* is gone; step 2's dependence on GitHub makes it
  failing until #462.
- **Three excuses the word list could not see**, found while editing: `database-lifecycle/02` step 7 (*The
  exception count fails today, and is tracked*, with later steps run past it), `startup-and-degradation/03`
  step 1 (*Destroy the container and re-run*), and `startup-and-degradation/06` step 6 (*`/about` reading `1`
  is not a failure*, against a command asserting `0`). Each now states the failure and stops.
- **The guard's further findings**: `startup-and-degradation/03` step 3's scope sentence moved to a new
  *Explicitly not covered here*; `startup-and-degradation/06` step 5's screenshot sentence gone, step 6's
  unasserted *Continue* claim removed and its button readings pointed at the command that asserts them.
- **`startup-and-degradation/06`** now declares `Deterministic: no` and names step 6's log count as what
  varies, until #503 converts it.
- **`api-surface/06` rewritten** to the answered design: five steps over three containers, every request made
  by `http.csx` with a cookie the test saved itself, each asserted on the response's antiforgery cookie, the
  log read only for the pair (#505's exception). `scripts/testing/http.csx` gains `--cookies-out` and
  `--cookie-file`, turning the handler's own cookie store off when either is used, since that store ignores a
  hand-set `Cookie` header.
- **Result:** both guards pass, and every `Solution` test passes (141).
- **Since amended:** `startup-and-degradation/06`'s three log counts, to be replaced by #506's exception totals read
  with one browser kept open (#505), once both land.

**`api-surface/06`, answered 2026-11-21:** decision G's variants were counted from the log, which #505
classes as secondary evidence. Developer: *if it has to validate a cookie then it needs a cookie to
validate.* The document is rewritten so the test brings its own cookies, with no browser:

- It requests a page from a container on the shared key ring and one with its own key ring, saving each
  response's cookie with `http.csx --headers-out`.
- Three cases, each one request with a cookie the test chose, asserted on the response's `Set-Cookie`: no
  cookie issues a new one; the shared-ring cookie is not replaced; the own-ring cookie is replaced.
- The log count stays only for *logged only then*, which is this document's subject and so #505's
  exception: `2` lines in the third case, `0` in the other two.
- `scripts/testing/http.csx` gains `--cookie-file`, sending a cookie saved by an earlier request.
- With no browser, nothing is left behind for another test, so step 4's *Do not continue with the suite*
  goes with it.

For each row of the table above: delete the header, delete the carry-on text, and leave the step asserting
what the correct behaviour is, so it reads red until its owner lands:

- `database-lifecycle/03` step 8, `notifications-and-changelog/01` step 9: *On failure* states what a failure
  means and stops, like every other step.
- `import-and-staged-actions/01` step 8: the unknown-batch apply asserts `--expect 404`, the response #469
  specifies.
- `import-and-staged-actions/14` step 5: no command, so red per ADR 029, with its *Canary* note rewritten.
- `import-and-staged-actions/16` and `17`: the evaluation-line readings are failures until #347, not
  inconclusive.
- `startup-and-degradation/06` steps 5 and 6 and its cleanup: screenshots and log counts replaced per
  decision F, step 6 reading the exception totals endpoint before and after the repair. Red on every run
  until #445. Its `Deterministic:` field then tells the truth.
- `startup-and-degradation/07` step 2: red until #462 makes it deterministic; its header goes.
- **The guard's further findings (developer, 2026-11-21: *the guard is doing its job and highlighting
  problems and potential traps; be more careful and explicit in tests, and prefer scripts when you need to
  test for conditions*).** The eight phrases stay. Every sentence the guard reports is rewritten so the
  condition it describes is asserted by a command, or the sentence leaves the `Expected`/`On failure` text:
  - `api-surface/06` step 4, *Do not continue with the suite until it reads `0`*: a leftover cookie that
    affects later tests is a dependency between tests. The step stops on failure like any other, and the
    document's own cleanup removes the cookie.
  - `startup-and-degradation/03` step 3, *What the database holds is not asserted*: a scope statement,
    moved under *Explicitly not covered here*.
  - `startup-and-degradation/06` step 5, *Both screenshots record it*: the screenshot is not the
    assertion; the sentence goes. Developer, 2026-11-21: *screenshots are the same potential trap that
    reading logs or audit trails is. They are secondary evidence of actions that we likely can trace in
    code during unit tests and in REST endpoints.* Answered 2026-11-21: #505, in v1.9.0, records the
    principle in an ADR and applies it across the suite.
  - `startup-and-degradation/06` step 6, three mentions of the *Continue* button: where the prose restates
    a value a command asserts, it names the command instead; where it states something no command checks
    (*`/rest-api` is where the modal's Continue lands*), a page-script assertion is added or the claim goes.
- `api-surface/06` (decision G): step 1's unasserted first visit becomes two asserted variants, a fresh
  browser expecting `0` lines and a cookie from another key ring expecting `2`. Its `Deterministic:` field
  becomes `yes` and its *Determinism* section loses *What varies*.
- `database-lifecycle/02`: *Observed effect* records step 7 as failing, without the *until #404 lands*
  allowance.

Each document's Knowledgebase links stay; they describe the bug, not an excuse. The two guards turn green
here.

**`import-and-staged-actions/17`'s missing positive step: #503 adds it, answered 2026-11-21.** Its *Canary*
says no step makes an alias genuinely stale, so a correct build and a staleness check that never runs read
the same, and the removed header was what excused that. No open issue owned it (#347 makes the evaluation
observable but adds no such step). A new step 4, modelled on `16`'s step 4, renames the Source an alias
resolves to, reseeds, and requires the alias to be reported stale; the document's *Canary* then names it as
the control. Under the stop rule it runs only once steps 2 and 3 pass, after #347.

**A failing step stops the run, answered 2026-11-21.** With the excuses gone, `database-lifecycle/03`,
`notifications-and-changelog/01`, `import-and-staged-actions/01` and `14` stop at their failing step on every
run until the owner lands. Developer: *steps in a test tend to rely on the outcomes of a previous step, so we
cannot continue such a test past the failing step. If we could continue, those steps can't possibly be relevant
to the test.* The README's stop rule stands, and each rewritten *On failure* says stop. The old *nothing below
reads this step* was wrong where it was checked: `database-lifecycle/03` step 8 proves `/version` counted the
import before the Reset, which is what gives the later `0` after the Reset its meaning. Decision H replaces
this: `/version` is not evidence of the wipe, so its reads leave doc 03.

**Decision H's move, planned 2026-11-22.** Two new documents, each carrying the check it takes over unchanged
and red at that step until its owner lands, and two smoke documents that lose it:

- **New `import-and-staged-actions/31-bundled-files-match-their-converters.md`**, not smoke, *Fresh*, owned by
  #400. It takes doc 14's step 5 as it stands: its text, its *Expected* that no command runs and so the step
  fails, the paragraph saying `Quotinator:AutoUpdateSources` is off by default, and the rule that this is the
  one place allowed to go red because the outside world changed. Its *Determinism* section says what an
  upstream change does to it; its `Deterministic:` field is settled when #400 gives the step a command.
- **`import-and-staged-actions/14`** loses step 5. Steps 6 and 7 become 5 and 6, its *Canary* drops the step 5
  note, and its opening says it reads the bundled files to warn when upstream content makes the import fail or
  a rule stale. Step 2 reads the seed's own `reseedFileApplied` notifications in place of `/version`: every
  bundled file reports itself applied, with content.
- **New `import-and-staged-actions/32-a-first-boot-seed-reports-what-it-loaded.md`**, smoke, *Fresh*: the
  fixture in `{dataDir}/imports/` on an empty database; after health, the fixture's `reseedFileApplied`
  notification, each entity type with the count the fixture gives it. It is in the smoke set because a
  container that cannot seed on first boot does not fundamentally work.
- **`import-and-staged-actions/19`** starts its container on an empty database with no file in its imports
  folder, copies the fixture in after health, and runs its endpoint steps from there. Step 1 loses its
  `/version` read; its *Observed effect* row for `/version` goes with it, and its reseed reading is measured
  again from the empty start.
- **`startup-and-degradation/06`** step 6 loses its `/version` read and `database.quotes=0`; the Reset's result
  notification it already asserts is the primary result.
- **New `database-lifecycle/05-version-counts-follow-the-content.md`**, not smoke, *Fresh*, owned by #468: the
  secondary check of a seed, an import and a Reset. Doc 03's fixture, seeded in one container and imported
  through the API in another, `/version` held to the fixture's counts after each and to `0` after a Reset. It takes step 8's command,
  *Expected*, *On failure* and Knowledgebase link, and doc 03's *Observed effect* record of step 8. It stops at
  the import's `/version` read until #468.
- **`database-lifecycle/03`** loses every `/version` read: in steps 2 and 4 (seeded), step 8 entire, and in step
  10 (imported). Steps 9 to 12 become 8 to 11, with every reference to them. Its *Determinism* drops the bullet holding
  `/version` to the list endpoints; Reset's own response, asserted to `0`, and the list endpoints remain its
  evidence.
- **Guards**, each confirmed red by the document change before it is changed:
  `RepositoryStructureTests.TheResetDocument_CoversEveryContentCategory` stops requiring `/api/v1/version` in
  doc 03 (`ResetDocumentOtherReads`), and
  `SourceRefreshDocuments_SayTheRefreshIsOffByDefault` names doc 31 where it names doc 14. Both files join the
  IDE0008/IDE0090 scoped lists if they are not already in them.
- **Index and solution**: the README's `import-and-staged-actions/` and `database-lifecycle/` tables list the
  two documents; its bundled-content rule names doc 31 beside doc 14; both are added to `Quotinator.slnx`.
- **#400 and #468**: item 6 of #400 and #468's test table point at the new documents. Each edit is drafted,
  pasted in full and approved before `gh issue edit` runs.

The records that name doc 14 step 5 or doc 03 step 8 as a smoke step (`overview.md`, the set-back plans) are
corrected by steps 8 and 10, which have not started.

**One browser for the whole document, done 2026-11-22** (developer: *we fix that tool now*). `06` step 6's
log count varies because every `capture-page.csx` command starts and closes its own browser, and each close
logs #445's errors on either side of the count's mark. Decision F gave the fix to #505; it is made here instead,
so `06` no longer waits for #505:

- `capture-page.csx -- --session <file> --open` starts a headless browser that outlives the command and
  records its port, process and profile in the file. `--session <file> --close` asks it to close, removes its
  profile and the file.
- A capture given `--session <file>` opens a new tab in that browser and leaves it open: no page closes, and
  no page navigates away, until the document's cleanup. A tab that produces no frames is left open and another
  tab is opened, never a new browser.
- `06` opens the session in its setup, passes it to every capture, and closes it in its cleanup.
- Proved by step 7: `06` step 6 reads the same on three runs. #505's issue body records that #503 made the
  change, through an approved edit.
- **Done:** the three options, run against headless Edge: `--open` returned in 2 s; two captures each opened a
  tab and left it open; `--close` ended the browser and removed its profile and the session file; a capture
  without `--session` still starts and closes its own browser. `06` opens the session in step 1, gives it to all
  ten captures, and closes it in the cleanup after the last count. Every `Solution` test passes (140). #503 no
  longer depends on #505; #445 stays until step 7's three runs show its errors no longer reach the count.
- **#445 removed as a dependency, 2026-12-18.** Step 7's three runs of `06` each counted `0` exceptions since
  Cancel, so #445's errors no longer reach step 6's count and `06` is marked deterministic (`f7953c15`). #445
  stays open in *Startup and degraded experience*: page reloads still log its errors.

**A capture without a screenshot, done 2026-11-22** (developer: *we fix that tool now; do verify that the
tests that use the tool keep working*). Decision F removes `06`'s screenshots, since its page scripts assert
what the pages show, but `capture-page.csx` always writes one:

- `--out` becomes optional. Without it the command runs its page script, prints and writes the result, and
  takes no screenshot; with neither `--out` nor a page script it refuses, having nothing to do.
- `06`'s ten captures lose `--out`.
- Every test document that uses the tool and can be run as written is run against a build of this branch, and
  each reads as it did before the change.
- **Done:** `capture-page.csx` takes `--out` as optional, and `06`'s ten captures lose it.
- **Not verified.** Two runs of these documents on 2026-11-22 are withdrawn: both went through a PowerShell
  runner of the assistant's own, which [ADR 010](../../architecture-decisions/010-repository-is-csharp-only.md)
  rules out and the T2 README's *never worked around at run time with a wrapper or a runner of one's own*
  forbids. It also changed every command, by redirecting its stderr, and the first run's logs held none. The
  documents are run again, each command as written: `startup-and-degradation/06`, `01` and `05`,
  `notifications-and-changelog/14` and `01`, and `backup/06`, `07` and `08`. `notifications-and-changelog/15` and
  `16` use the tool but carry PowerShell blocks, so they are not run until #473 converts them.
- **Run again, 2026-11-22**, against `quotinator:local` built from the working tree on `c683381c`, each
  command as written, one at a time, reading each result before the next:
  - `startup-and-degradation/06` passes every step and its cleanup. Its log names one browser, opened in
    step 1, every capture a new tab in it, and its close in the cleanup; no PNG is written.
  - `startup-and-degradation/01` and `05`, `notifications-and-changelog/14` and `backup/06`, `07` and `08`
    pass every step and their cleanups.
  - `notifications-and-changelog/01` fails at step 9's second command, `reseedrecommended` missing, #472's
    failure; step 10 is not run, as the step says, and the cleanup is.
  - **Deviations, so those three runs are withdrawn.** `06`'s step 3 seven reads were sent in one batch, so
    may have run concurrently rather than in order. Two read-only commands were changed by a pipe the
    assistant added (`05`'s step 6 `json --contains`, `backup/08`'s step 5 notifications read). Running the
    changed command again is not enough (developer: *any changes could result in tests that have different
    behaviour than expected, which contaminates results*), so each document is run again in full.
  - **Run again in full, as written, 2026-11-22:** `startup-and-degradation/06` and `05` pass every step and
    their cleanups, with no deviation. `backup/08`, after its renumbering below, passed steps 1 to 10 and was
    stopped after step 11's first command, its cleanup run; that run is incomplete and is not a reading. A
    further start was abandoned after step 2, when two of its commands were sent in one message, so might not
    have run in order. Run again from step 1, 2026-11-22, each command alone: `backup/08` passes every step and
    its cleanup, with no deviation.
  - **Seen, not failures.** `capture-page.csx` started a second browser twice in `14`'s step 2, after the
    first produced no frames, its built-in retry. `notifications-and-changelog/01`'s cleanup passes `--bind`
    with no path, so `destroy` runs `docker volume rm` against a volume that container never had.
    `backup/08` numbers a step `6b`, against the README's template of whole-number steps.
- **`backup/08`'s step 6b, fixed 2026-11-22** (developer: *Yes, under #503*). It came in with `d8ba09da`
  (#348), inserted after step 6 without renumbering. Steps `6b` and `7` to `10` become `7` to `11`, with every
  reference inside the document; the Observed effect table notes the rows were measured under the old numbers.
  The #348 plan's records citing `backup/08` step 9 are left as written. New rule
  `AutomatedTestingSuite.StepsNotNumberedConsecutively`, with seven rule tests, and the live guard
  `EveryAutomatedTestingDocument_NumbersItsStepsConsecutively`, which failed on `backup/08` alone before the
  renumbering and passes after it. Every `Solution` test passes (148).
- **#505's requirement 3** now records that #503 made `--out` optional and that what remains there is
  removing the other documents' screenshots, an approved edit applied 2026-11-22 and read back.
- **`notifications-and-changelog/15` and `16` converted to single commands, 2026-11-22** (developer: *we
  convert now, but we do not tamper with 473*). They use `capture-page.csx`, which this step changed, so this
  step cannot be done until they run; and they could not run while written in PowerShell. Listing #473,
  which converts them, as a dependency would have closed a cycle: #473 depends on #327, #327 on #482 and
  #457, whose T2 #503 blocks. #503 converts these two itself, and #473 is left as it is, since editing it
  would claim part of an issue done before it starts.
  - **Tooling, red first:** TestProbe gains `log --sum-out`, the sum of a number the log reports, and
    `json --distinct-length-equals-json`, a count of distinct values; ten tests failed to compile before
    either existed, and pass after. Two further tests pin `--where <array>:<field>=` matching an empty value,
    behaviour that already existed, so they were green from the start; they are the positive control for
    `16`'s empty-body reading. `notification-rows-by-kind.js` adds `innerHeight` and a per-kind `emptyTitle`,
    fields no earlier reading uses.
  - **Run as written, 2026-11-22:** `15` passes every step and its cleanup. `16`'s first run was abandoned at
    its cleanup, two independent commands having been sent in one message; run again from step 1, each
    command alone, it passes every step and its cleanup. Every `Solution` test (148), every TestProbe test
    (230) and the full `dotnet test --configuration Release -m:1` pass, 0 warnings.
- **Every run above is superseded.** `ed39fcfc` merged main's Dependabot updates into this branch
  (`Microsoft.Extensions.Logging.Abstractions` 11, `Scalar.AspNetCore` 3, `MSTest` 4.5.3) and brought back the two
  security pins this branch had removed; `0d7a826b` removed them again, after the resolved versions were shown
  unchanged without them and the full `dotnet test -m:1` passed (5,319). The image those runs used was gone, so every
  document this step touched was run again from step 1 (developer: *All, from the start*).
- **Run in full, as written, 2026-11-25**, against `quotinator:local` built from `0d7a826b`, each command alone:
  - **Pass every step and the cleanup:** `startup-and-degradation/06`, `01`, `05` and `03`;
    `notifications-and-changelog/14`, `15` and `16`; `backup/06`, `07` and `08`; `database-lifecycle/03`;
    `import-and-staged-actions/32` (its first measurement); and `api-surface/06`.
  - **`startup-and-degradation/07`** read every step as expected, but step 2 depends on GitHub answering, so it
    counts as failing whatever a run reads, until #462.
  - **Fail where their owner says:** `notifications-and-changelog/01` at step 9 (#472);
    `database-lifecycle/02` at step 7, `2` exceptions (#404, #475); `database-lifecycle/05` at step 5, every
    count `0` after the import (#468); `import-and-staged-actions/01` at step 8, applying a batch that does not
    exist answers `200` (#469); `import-and-staged-actions/31`, which runs no command (#400). Each stopped
    there, and its cleanup ran.
  - **Fail on a defect of this step's own making, found by this run:**
    - `import-and-staged-actions/14` step 2: `--length-equals-json items=…preview.json#reports` reads the
      `reports` array, where the option needs a number, so it fails on every build. Written by decision H's
      move (`81423d97`) and never run before.
    - `import-and-staged-actions/19` step 2: the seed preview answers `{"files":[],"reports":[]}`. Decision H
      moved the fixture's copy to after the container is healthy, and the preview does not see it: #513, below.
  - **Doc 14's step 2 rewritten, 2026-11-25** (developer: *we should not simply add options because the test failed*;
    *why does the test need to know how many files were processed?*). The file count was standing in for *every file
    applied cleanly*, and the seed preview it came from is a dry run of a future reseed, not a record of the first
    boot. Step 2 now reads the seed's own record: every seed batch `applied` (`--where items:status=applied
    --length-equals-field items=totalCount`), a `reseedfileapplied` notification present as the positive control, and no
    `importreviewpending` notification. Whether the seed processes every configured file is a distinct test with its
    own content and controls, not this document's. Every `Solution` test passes (149). **Run again in full, as
    written:** every step and the cleanup pass, `5` seed batches all `applied`.
  - **Doc 19's failure was a defect found by accident, 2026-11-25.** The seed batches are built once at startup
    (`Program.cs`, `SeedBatchesBuilder.Build`), so a file copied into `imports/` afterwards is invisible to the seed
    preview and a reseed. Developer: *a reseed should look at the available files at the time of reseeding*, and
    *test 19 discovered it by accident and not by design*. Filed as
    [#513](https://github.com/DutchJaFO/Quotinator/issues/513), owning a T2 document of its own with its own controls,
    with a Knowledgebase entry. Doc 19 puts the fixture in place before the container starts, as it did before
    decision H, and keeps its step order: the reseed's counts are the database's totals afterwards, and the Reset
    after it leaves the import an empty database. Every `Solution` test passes (149). **Run again in full, as
    written:** every step and the cleanup pass.
  - **Not run, and left as they are, 2026-11-25:** `import-and-staged-actions/16` and `17` are PowerShell blocks,
    so they cannot be run as written without breaking ADR 010. Both are in #473's table. Converting them needs a
    new `TestProbe json` option to sum the reseed report's per-type counts. Both documents also fail at an
    earlier step on every build until [#347](https://github.com/DutchJaFO/Quotinator/issues/347) logs that the
    staleness check ran: doc 16 at step 3, doc 17 at step 2. The stop rule then keeps either from reaching its
    positive control. Developer: *if the conversion needs a new command that is likely to be revoked once the
    actual problem is fixed then we leave things as they are and focus on what matters most for the current
    issue.* Their conversion goes with #473, or with #347 once the evaluation is observable. **Superseded
    2026-12-23**, by the developer: *we need to know if they still work; by skipping tests we could be ignoring
    problems.* #503 converts both, and `import-and-staged-actions/20`, below.
  - **Deviation, then a clean run:** `database-lifecycle/03`'s first start was stopped after step 4, and its
    restart deleted the bind folder while that run's container was still up. Its cleanup was then run as
    written, and the document again from step 1; that full run is the reading above.
  - **Seen, not failures:** `capture-page.csx` started a second browser after a page produced no frames, seven
    times across the run, its built-in retry. `notifications-and-changelog/01`'s and
    `import-and-staged-actions/32`'s cleanups run `docker volume rm` on a volume their container never had.
    The image build's restore layer skips `Quotinator.Logging.csproj`, restored by the publish layer.
    `backup/07` leaves `ghcr.io/dutchjafo/quotinator:1.8.3` pulled.
- **`startup-and-degradation/13` removes its anonymous volumes, 2026-12-12** (`06a4319d`). Its three
  `docker rm -f` became `docker rm -f -v`: the image declares `VOLUME ["/app/data"]`, and without `-v` every run
  left two anonymous volumes behind. Run as written before the change, from PowerShell, it passed every step and
  leaked both; run after it, it passed every step and left none. Two earlier runs that day went through Git Bash,
  which rewrote `-e Quotinator__DataDir=/data` to a Windows path, and are withdrawn.
- **`import-and-staged-actions/16`, `17` and `20` converted to single commands, 2026-12-23.** #473 is left as it
  is, as it was for `notifications-and-changelog/15` and `16`.
  - **`16` and `17`** keep the checks of the bundled files, and stop at #347's missing evaluation line as before.
    Their step 4, which made a rule or an alias genuinely stale, sat behind that failing step and so never ran.
    Each is now a document of its own, on its own fixture:
    `33-an-out-of-date-conflict-rule-stages-stale.md` and `34-an-alias-to-a-renamed-source-stages-stale.md`.
    `16` and `17` name them as their control.
  - **`20`** runs on its own fixture instead of a conflict with bundled quotes, and its browser steps use two
    page scripts, `notification-statuses-under-all.js` and `review-take-incoming.js`.
  - **`20` step 9 no longer excuses a failure.** It accepted `500` from `/notifications` and `/import-review` on
    a read-only data directory, as *a known pre-existing defect*, by asserting only that both answered alike.
    It now asserts `200`, so it was red until #454's fix. The guard did not see it: *known pre-existing defect* is
    none of its phrases.
  - **Tooling, with tests:** TestProbe's `json` gains `--sum-equals` and `--sum-greater-than`, and a `*` path
    segment that reads every element of an array.
- **Verified 2026-12-13** on `6884d432`: every `RepositoryStructureTests` and `AutomatedTestingSuiteTests` test
  passes (145), which holds rows 1, 2, 15's two guards and 16's index, smoke set and solution checks; row 15's
  two searches return nothing.

**Decision H's move, done 2026-11-22** (`81423d97`):

- **New documents.** `import-and-staged-actions/31` (not smoke; doc 14's step 5 as it stood, red at its only
  step, #400). `import-and-staged-actions/32` (smoke; the fixture seeded at first boot, step 2 reading the
  `reseedFileApplied` notification's ten counts). `database-lifecycle/05` (not smoke; doc 03's fixture seeded in
  one container and imported in another, `/version` held to the fixture's counts after each and to `0` after a
  Reset; step 5, the imported counts, fails until #468). Doc 05 compares `/version` with the fixture's counts
  rather than reading the list endpoints again: the fixture decides them, and `03` already reads the rows.
- **Doc 14:** step 5 gone, steps renumbered; step 2 holds the seed's `reseedFileApplied` notifications to the
  number of files the seed preview lists, a count of files that moves with the configuration and never with a
  source's size; its opening, *Determinism*, *Canary* and *Observed effect* follow.
- **Doc 19:** the container starts on an empty database with no file; step 1 copies the fixture in after health.
  Its `/version` read and its row in *Observed effect* are gone.
- **Doc 03:** every `/version` read gone, step 8 included; steps 9 to 12 are 8 to 11; after each Reset `/health`
  is read for status; *Determinism*, *Observed effect* and *Canary* follow.
- **Doc 06:** step 6's `/version` count read gone; its degraded and recovered `/version` reads stay, per the
  corrected bullet in decision H.
- **The probe reads a path into text holding JSON**, so doc 32 asserts each count rather than matching text:
  `JsonPathReader` continues into a string holding a JSON object or array. Red first:
  `TryRead_PathIntoAStringHoldingJson_ReturnsTheInnerField` failed before the change, and all 218 probe tests pass
  after it. `--where` cannot narrow an array inside such text, so doc 32 reads the entries by position; the seed
  writes them ordered by type name.
- **Guards**, each red on the document change first: `TheResetDocument_CoversEveryContentCategory` no longer
  requires `/api/v1/version` in doc 03, and `SourceRefreshDocuments_SayTheRefreshIsOffByDefault` names doc 31
  in place of doc 14. Both files were already in the IDE0008/IDE0090 scoped lists, as were the probe's two.
- **Index and solution:** the smoke set is twenty-one, with doc 32; the category tables list docs 05, 31 and 32;
  the bundled-content rule names doc 31; the awaiting-measurement list gains 31 and 32 (37 of 88); all three are
  in `Quotinator.slnx`.
- **Result:** every `Solution` test passes (140).
- **#400 and #468**, edited after approval and read back: #400's ruling that doc 14 keeps its steps is marked superseded for step 5, its item 6 and test row name doc 31; #468's test row names doc 05's step 5.

### 7. Confirm the changed documents read red where they should

**Status:** ✅ Done 2026-12-18: verification rows 6 and 16 pass on the run recorded below, against the .NET 11
build. The six documents decision H changed or added read as expected, and `startup-and-degradation/06` passed
three times with the same reading.

The red-first run of this issue's change (`process.md` → Implementation, step 1): each document from step 6
against a build of this branch, under `test-env.csx`. Recorded per document: the step it fails at, and that
no other step fails. A failure anywhere else is reported in its own right. `06` step 6 runs three times, to
show its reading no longer varies.

This is not this issue's T2. That is step 12, and it cannot pass before the owners land (decision D).

**Run 2026-12-13 to 2026-12-18, for decision H's move,** against `quotinator:local` built from `7bb787f0` on
.NET 11 (`sdk:11.0`/`aspnet:11.0`), after #534 was merged into this branch. Every command was run as written,
one at a time, stopping at the first failing step:

| Document | Expected | Reading | Owner |
|---|---|---|---|
| `import-and-staged-actions/14` | every step passes | every step passes: 5 seed batches applied, `importreviewpending` `0`, Pending `0` with `status` in either case; `seed-sources` 473 sources, 6 titles on more than one row, none flagged; `seed-noops` 25 (24 Quote, 1 Source); `0` exceptions in both containers, and the malformed upload answers `422` and logs one `JsonReaderException` | none |
| `import-and-staged-actions/19` | every step passes | steps 1 to 8 pass: the preview reports `reset-content.json` with all ten entity types; the reseed, the Reset (every count `0`, no reports) and the import (`summary.imported=4`, `Quote.new=4`) read the fixture's counts; the import preview reads `preview=true`; removed fields are absent; `0` exceptions, then the control's one | none |
| `import-and-staged-actions/32` | every step passes | both steps pass: one `reseedfileapplied` notification, counts Character 3, Conversation 2, Person 2, Quote 4, Season 2, Series 2, SoundCue 2, Source 3, StageDirection 2, Universe 2 | none |
| `database-lifecycle/03` | every step passes | every step of both variants passes: after the Reset every count is `0`, the audit holds the Reset alone, import actions `0`, `random` reads `NoResults`, one `reseedrecommended` notification, `/health` `200`; the preserve-schema-version Reset leaves quotes and conversations at `0`; `0` exceptions in each variant, then the control's one | none |
| `import-and-staged-actions/31` | fails at its only step | fails at step 1, which runs no command | #400 |
| `database-lifecycle/05` | fails at the imported container's `/version` read | steps 1 to 4 pass; step 5 fails, every one of the ten `/version` counts `0` after the API import | #468 |
| `startup-and-degradation/06`, run 1 (2026-12-13) | every step passes | every step passes; `0` exceptions since Cancel, `0` since the control | none |
| `startup-and-degradation/06`, run 2 (2026-12-18) | every step passes | every step passes; `0` exceptions since Cancel, `0` since the control | none |
| `startup-and-degradation/06`, run 3 (2026-12-18) | every step passes | every step passes; `0` exceptions since Cancel, `0` since the control | none |

In every run of `06`, `/health` read `unhealthy` with the overshoot reason (`data v30, app v10`), the seven
database reads answered `503`, the integrity endpoint `200` with the main database's Schema layer `passed`, the
six pages, the spec and the backups listing `200`, the modal named the overshoot and both remedies with `0`
notification rows, and the Reset control showed on `/rest-api`, `/notifications`, `/import-review` and `/stats`
and not on `/about`. Cancel read `Reset the database, Continue` / `Confirm, Cancel, Continue` / `Reset the
database, Continue` with `/health` still `503`; Confirm cleared the reason, `/health` and the six reads answered
`200`, and one `success` result recorded the Reset as `Completed` with a backup taken first. The malformed upload
answered `422` and logged one `JsonReaderException` each time. No document failed anywhere but its owned step.

**Run 2 was restarted once.** Its first attempt reached step 3 on 2026-12-13, then the container stopped at
06:03 on 2026-12-14 with exit code `255` and no shutdown line in its log: Docker itself went away under it, not
the application. That is a break in the run rather than a reading, so it was cleaned up (the first cleanup
`log` count was skipped, having no mark to count from) and run 2 was rerun from step 1 on 2026-12-18.

**Run 2026-11-21** against `quotinator:local` built from `4e051906`, every document as written, stopping at its
first failing step:

| Document | Reading | Owner |
|---|---|---|
| `api-surface/06` | every step passes; cleanup leaves no container | none |
| `database-lifecycle/02` | steps 1 to 6 pass; step 7 fails, `2` exceptions where `0` is asserted | #404 |
| `database-lifecycle/03` | steps 1 to 7 pass; step 8 fails, every `/version` count `0` | #468 |
| `import-and-staged-actions/01` | steps 1 to 7 pass; step 8 fails, the unknown batch answers `200` where `404` is asserted | #469 |
| `import-and-staged-actions/14` | steps 1 to 4 pass; step 5 fails, it runs no command | #400 |
| `import-and-staged-actions/16` | steps 1 and 2 pass; step 3 fails, no evaluation line (`reportFiles=5 staged=0`, `stale=0`) | #347 |
| `import-and-staged-actions/17` | step 1 passes; step 2 fails, no evaluation line (`5` report lines, `5` seed batches applied, `795` records, `pending=0`, `stale=0`) | #347 |
| `notifications-and-changelog/01` | steps 1 to 8 pass; step 9's Reset result passes and its reseed recommendation fails | #472 |
| `startup-and-degradation/03` | every step passes on this run: the requests landed inside the window, by chance | #438 |
| `startup-and-degradation/06` | every step passes on this run, including the timing-dependent count | conversion by #503 after #505, #506 |
| `startup-and-degradation/07` | every step passes on this run: GitHub answered | #462 |

`startup-and-degradation/03`, `06` and `07` each passed by chance on this run, and each stays a failing step
under ADR 029 until its owner makes it deterministic. No document failed anywhere but its owned step.

**`import-and-staged-actions/17`'s new step 4, run on its own** (steps 1 then 4, outside the stop rule, to
prove the step itself works): the first draft failed twice, both now fixed in the document. An import with no
quotes is refused (`File contained no quotes`), although the schema allows an empty list, so the fixture
carries one new quote on `Airplane!`. A Source's title is decided as `sourceTitle`, not as the `title` its
`ambiguousFields` names. As written, it then read `canonicalSources=1`, `sourceActions=1 ambiguous=title`, the
renamed title, `reportedStale=6` and `stale=6`, six quote `Modify` actions `Stale`.

**Runner limit, recorded so it is not misread:** the loop that ran the single-command documents runs fenced
commands and checks exit codes. It found nothing to run in `14`'s step 5 and continued; under the stop rule
that step fails and the reading ends there, as the table states. `startup-and-degradation/03`'s first command
is expected to exit `1`, so it was rerun with that exit accepted.

### 8. Audit the issues at *Waiting for release*

**Status:** ✅ Done 2026-12-19: verification row 7 passes on the review recorded at the end of this step. It
could not start before steps 6 and 7 were done (developer, 2026-11-22). The audit was carried out before
then, on 2026-11-21, and its changes stay in place: the 40 plan docs, `overview.md` and 33 GitHub Definitions
of done, recorded below. This step reviewed them against the documents as they read once step 7 was done,
which can change which are red, and found nothing that no longer holds.

For every issue `overview.md` lists at *Waiting for release* with a T2 tier: read its plan's T2 step and
Verification row, and list the documents in its scope (the smoke set, plus its own). Under decision B, every
document in that scope that is red, empty, unasserted or intermittent today, the allowance table plus #501
and #502, sets it back and names its owner as a dependency. One table here: issue, documents in scope, red
steps found, owners, verdict. Decision G's two documents are classified in the same pass.

Every issue set back:

- its plan doc: header `In progress (step N)` naming its T2 step, `Depends on:` gains the owners, its T2
  row goes ❌, and its *Next action* names the wait;
- `overview.md`: status and Tiers column;
- its GitHub Definition of done: the boxes that rested on the record unticked. Each issue edit is drafted,
  pasted in full and approved before `gh issue edit` runs (`CLAUDE.md` → *Draft, review, then act*).

#490 has its plan and overview set back already (`5bfb43f6`); its GitHub Definition of done is still to be
corrected. #423's row 20 (*#438 defects met and recorded*) is assessed the same way.

**Changes already in place, made 2026-11-21 before this step could start.** `overview.md` listed 40 issues at *Waiting for release* with `T2 ✅`, plus #490 already
set back; #313 (no tiers), #83 (`T2 ⬜`) and #383 (T1 only) carry no T2 record and are not in the audit. Every
one of the 41 is set back: its T2 scope includes the smoke set, and six smoke documents fail today
(`database-lifecycle/03` #468, `import-and-staged-actions/01` #469 and `14` #400,
`notifications-and-changelog/01` #472, `startup-and-degradation/03` #438 and `06` #503 after #505 and #506).
Each plan was read for the documents its own T2 ran beyond the smoke set, by path and by title:

| Issues | Red documents in scope beyond the smoke set | Owners added beyond the smoke set's | Verdict |
|---|---|---|---|
| #312, #81, #302, #303, #307, #308, #309, #319, #323, #326, #349, #350, #367, #369, #370, #409, #410, #413, #419, #422, #423, #397, #371, #372, #373, #374, #375, #376, #377, #378, #382, #389 | none | none | set back |
| #304 | `notifications-and-changelog/03`, named in its *Expected tests* | #501 | set back |
| #305 | `database-lifecycle/02`, `notifications-and-changelog/03`, both run | #404, #501 | set back |
| #339 | `import-and-staged-actions/16`, `17`: its step 1 retired the #347 dependency in favour of the header ADR 029 removes | #347 | set back |
| #348 | `import-and-staged-actions/16`, `17` (step 33), `backup/03`, `04` | #347, #502 | set back |
| #411 | every document (steps 14 and 15): `import-and-staged-actions/16`, `17`, `database-lifecycle/02`, `notifications-and-changelog/03`, `backup/03`, `04` | #347, #404, #501, #502 | set back |
| #420 | `import-and-staged-actions/16`; row 17 cites its step 4, which the stop rule never reaches | #347 | set back |
| #424 | `startup-and-degradation/07`, which it wrote | #462 | set back |
| #482 | `backup/03`, `04` | #502 | set back |
| #490 | as recorded in `5bfb43f6`, plus `startup-and-degradation/03` | #438 added today | set back earlier |

What each set-back changed:

- **Plan doc**, all 40: header `In progress (step N)` naming its T2 step, or `In progress (T2)` where the plan
  has none; `Depends on:` names the owners; the T2 step's status reads ❌, keeping the earlier record after it;
  a *Next action* block states the wait, with the earlier text kept under *Written at Waiting for release*.
  A row that claimed the T2 scope passed goes ❌ (#81 row 8, #411 rows 12 and 14, #420 rows 17 and 20, #422
  row 9, #423 row 20); every other plan gains a ❌ row *T2 passes*.
- **`overview.md`**: each row reads `In progress` and `T2 ⬜`; its dependency-map line and its order-of-
  operations row name the owners. #490's and #457's gain #438.
- **GitHub Definition of done**, run 2026-11-21 after approval, each edit checked to differ in exactly the
  expected lines and read back: *No regression in related tests* unticked on 33 issues (#312, #302, #304,
  #307, #308, #309, #305, #319, #323, #326, #339, #348, #349, #350, #369, #370, #409, #410, #411, #413, #419,
  #420, #422, #423, #397, #371, #374, #376, #378, #382, #389, #482, #490), and on #304 also *All expected tests
  pass (green)*, since its *Expected tests* names `notifications-and-changelog/03`. #81, #303, #367, #424,
  #372, #373, #375 and #377 had no ticked box resting on T2. The approved draft headed itself *32 issues*
  while listing 33; the 33 listed were edited.

**Decision G's two documents, classified:** `api-surface/06` is rewritten deterministic and passes (step 7),
so it blocks nothing. `startup-and-degradation/03` stays failing until #438 rewrites it, and #438 is an owner of
every issue above. #423's row 20 is that same allowance, covered by the same owner.

**Review, 2026-12-19, against the documents as step 7 left them.**

- **Every one of the 41 stays set back.** Three smoke documents still fail: `import-and-staged-actions/01`
  step 8 (#469), `notifications-and-changelog/01` step 9 (#472) and `startup-and-degradation/03` (#438). All
  three owners are at *Planning*. The owners beyond the smoke set, #347, #404, #462, #501 and #502, are all
  open (`gh issue list --state closed` lists none of them, nor #400 or #468).
- **What step 7 changed.** `database-lifecycle/03`, `import-and-staged-actions/14` and
  `startup-and-degradation/06` now pass. The steps decision H moved out, `database-lifecycle/05` (#468) and
  `import-and-staged-actions/31` (#400), are not in the smoke set, and the 2026-11-22 sync had already
  taken #400 and #468 out of the 42 plans' T2 blockers.
- **#503 stays a T2 blocker of the 42 plans** (developer, 2026-12-19), although the step it was named for,
  `06` step 6, now passes. Each plan verifies, when it resumes, whether the issues it lists are solved
  (developer, the same day), so a listed issue that no longer blocks costs a check, not a wait.
- **GitHub Definitions of done**, read with `gh issue list --milestone "Notification system" --state all
  --json number,state,body`: all 41 are open; none has *No regression in related tests* ticked, and #304's
  *All expected tests pass* is unticked. #81 has no *No regression* box, as recorded above.
- **Plans and `overview.md`.** All 41 plan headers read `In progress`; `overview.md` lists only #313, #83,
  #383 and #534 at *Waiting for release*, and no row of the 41 reads `T2 ✅`.

### 9. Correct #490's step 8

**Status:** ✅ Done 2026-12-19: verification row 8 passes on the review below. It could not start before steps
6 and 7 were done (developer, 2026-11-22). #490's plan was corrected before then, on 2026-11-21, and the
correction stays in place, recorded below; this step reviewed it and found nothing to change.

Its *Knowledgebase* bullet records adding `the-database-could-not-be-checked.md` and
`KnowledgebaseLinks.TheDatabaseCouldNotBeChecked`. Both were removed in `86eb15fd`; the bullet says so, and
names the commit.

**Change already in place, made 2026-11-21 before this step could start**, while step 7's image built. The bullet was wrong in a second way: it said the entry was
linked from `CheckInconclusive`, which `86eb15fd`'s parent shows carried no link; it was linked from a
`NotEnoughSpace` reason. The bullet now records that this step added the entry, the constant and that reason,
that `86eb15fd` removed all three when the check stopped needing a working copy, and that `CheckInconclusive`
carries no link.

**Review, 2026-12-19.** The bullet sits in #490's step 8 (*Run the check at startup*) and names `86eb15fd`.
Each claim it makes was read from git:

- `git grep` at `86eb15fd^` finds `KnowledgebaseLinks.TheDatabaseCouldNotBeChecked` declared in
  `KnowledgebaseLinks.cs` and used once, at the end of `StartupDegradationReasons.NotEnoughSpace`, the reason
  for a Storage layer that found too little room for a working copy. `CheckInconclusive` in the same file
  carries no link.
- `git grep` at `86eb15fd` finds neither the constant nor `the-database-could-not-be-checked`, in `src` or
  `docs/knowledgebase`, and `git show --stat 86eb15fd` lists the entry's file as deleted.

### 10. Update the dependency map

**Status:** ✅ Done 2026-12-19: verification row 14 passes on the review recorded at the end of this step, after
one row was moved. It could not start before steps 6 and 7 were done (developer, 2026-11-22). Changes were
made to `overview.md` before then, and they stay in place, listed below; this step reviewed them against the
requirement, finished them, and ran verification row 14. This step was to wait for the developer's review as
well; a step is done when its verification rows pass, never on a review gate (developer), so it is done on
row 14. Those early changes were marked done three times without being complete:
in `1ad395cd`, when only the blocked issues' lines named their owners; in `959070dd`, with #457's and #503's
order-of-operations rows naming no blockers; and in `ab29679b`, with no verification row and this design
still describing five outside owners where seven are listed.

`overview.md`'s dependency map and order of operations record every owner from step 8 as a blocker of each
issue it blocks, in both directions: the owner's line lists the issue, and the issue's map line and order
row name the owner. Every row in the order of operations comes after each issue it depends on or is
T2-blocked by; where it cannot, this step records why, since `overview.md` carries status only. The owners outside this milestone, the five decision C
leaves where they are plus #505 and #506 from decision F, are named under the map as blockers from outside,
each with the step it owns and what it blocks. #469 and #472 were moved and listed during planning.

**Changes already in place, made 2026-11-21 and 2026-11-22 before this step could start:**

- **Dependency map, both directions.** Each of the 40 set-back issues' lines names its owners (step 8). Each
  owner in this milestone has a line naming the failing step it owns and every issue it blocks: #438, #469 and
  #472 (smoke steps) and #503 (`startup-and-degradation/06`) list the same 43 issues, the 40 plus #490, #457
  and #503 (#503's own line omits itself); #501, #502 and #462 list theirs. #469 and #472 had no line before.
- **Owners outside this milestone** are named in a table under the map: #400 and #468 (smoke steps), #347,
  #404, #505, #506 (v1.9.0) and #445 (*Startup and degraded experience*).
- **Order of operations.** #503 and the six owners in this milestone (#438, #469, #472, #501, #502, #462) come
  first; #469 and #472 were missing from it. Every blocked row names its blockers, #490's and #457's
  included. #503 stays first although #438, #469, #472 and #462 block its T2, because the rule has to be in
  place before anything else is judged; its row says that it runs first and closes after them.
- **Rows ahead of what they depend on.** Checking the order found three rows that came before an issue they
  depend on, out of order before this issue's first edit: #81 before #309 and #307, #302 before #372, and
  #373 before #372. The developer chose on 2026-11-22 to correct them under this step, so the requirement above
  covers every row, not only the owners. #81 now follows #307, and #377 and #372 come before #302 (#372 needs
  #377). #372 and #373 depend on each other for different steps; #372 comes first, as #373's reproduction
  needs it, and its step 6 waits for #373.
- **Synced 2026-11-22 after decision H, and made status-only** (developer: *keep plan and overview in sync*):
  #400 and #468 no longer own a smoke step, so they leave the T2 blockers of the 42 plans and their map lines and
  remain blockers of #503 alone. The map lines lost their `(#503's audit)` notes and their explanations; the
  outside-owner table keeps only owner, milestone and whose T2 it blocks; every order row's reason is the issue's
  status. The 42 plans' `Depends on:` headers lost their `(set back by #503, 2026-11-21)` parentheticals.

**A check of those changes, 2026-11-22 on `ab29679b`'s `overview.md`, before this step could start:** 14
owners, the seven in this milestone and the seven outside it. (a) and (b): no issue an owner lists lacks
that owner on its map line or in its order row, and no owner a line or row names fails to list that issue.
(c): the order runs against a dependency only at #503 (ahead of #438, #462, #469 and #472) and at #372 (ahead
of #373), and both rows say why. It is not this step's verification: row 14 is run when the step does.

**What changed since the requirement above was written.** The order rows carry status only since the
2026-11-22 sync, so an owner is named on the blocked issue's map line, not in its order row, and the reasons
for the two exceptions are recorded here. The outside owners are four, #347, #400, #404 and #468: #503 waits
for neither #505 nor #506 since 2026-11-22 (*One browser for the whole document*, and the amendment to
decision F), and #445 stopped blocking on 2026-12-18 (step 7). Row 14 is worded to match.

**Review, 2026-12-19, reading `overview.md` at `29e85aec`.** 14 owners were checked: in this milestone #438,
#469, #472, #503, #501, #502 and #462, and outside it #347, #400, #404 and #468.

- **(a) and (b) pass.** #438, #469 and #472 list the same 43 issues and #503 the same less itself; #501 lists
  #304, #305, #411, #490 and #457; #502 lists #348, #411, #482, #490 and #457; #462 lists #424 and #503; the
  outside table lists #339, #348, #411, #420 and #503 for #347, #305, #411 and #503 for #404, and #503 alone for
  #400 and #468. Each of those 43 issues' map lines names exactly the owners that list it, and no line names
  an owner that does not.
- **(c) failed at one row, and the row was moved.** #373's map line and plan say it blocks #372's step 6,
  and #302 behind it, but its row came seventh after #302's. The 2026-11-22 check missed it. #373 needs #372
  and #374, and #374 needs #375, so #375, #374 and #373 now follow #372 and come before #302; nothing else in
  the order moved. #302's own map line does not list #373, since it depends on #373 only through #372.
- **The two exceptions, and why.** #503 comes first although #438, #462, #469 and #472 block its T2: the rule
  has to be in place before anything else is judged, and it closes after them. #372 comes before #373
  although its step 6 waits for #373: #373's reproduction needs #372's change.
- Every other row comes after each issue its map line depends on or is T2-blocked by, and before each issue
  it blocks.

### 11. Full build and test run

**Status:** ✅ Done 2026-12-19: verification row 9 passes on the run below.

`dotnet build --configuration Release` and `dotnet test --configuration Release --verbosity normal -m:1`, 0
warnings, 0 errors. Boyscout pass on the touched C# files only.

**Run 2026-12-19, on `7692392d` (.NET 11).**

- `dotnet build --configuration Release`: 0 warnings, 0 errors. Every project was up to date, so it compiled
  nothing; `--no-incremental` was run as well, so the count covers a full compile: 0 warnings, 0 errors.
- `dotnet test --configuration Release --verbosity normal -m:1`: 12 test projects, every run successful,
  5,359 passed, none failed or skipped; 0 warnings, 0 errors.
- **Boyscout:** #503's commits touched 15 C# files (TestProbe, its tests, and the `Solution` tests). Every one
  is in `.editorconfig`'s IDE0008 and IDE0090 scoped lists, so the 0-warnings build is the check. The four
  `.csx` scripts it touched are not compiled by the build.
- Verification row 10 was read on the same day: `gh issue view 469` and `472` print `Notification system`,
  and the table under `overview.md`'s map names #347, #400, #404 and #468.

### 12. T2

**Status:** ❌ Set back by #473 (2026-12-29); see *Next action*. Recorded before that: ✅ Run 2026-12-21 to 2026-12-23, every document in scope: every step that ran passes or is excepted
by decision I. `import-and-staged-actions/20` step 9 first failed on #454, which decision I does not except.
**Answered 2026-12-23: #503 waits for #454.** `overview.md` records it in both directions, and #454 moved up in
the order of operations, beside #503's other blockers; #503 still comes first, for the reason step 10 gives.
#454's fix was merged the same day, and the document passes on it.

The smoke set plus every document step 6 changed, against a build of the branch once #438, #462, #469, #472
and #454 have landed. Every step passes or is excepted by decision I, or this issue stays `In progress`
(decision D, ADR 029).

**The smoke set, `import-and-staged-actions/11` and `startup-and-degradation/07`: the shared run of
2026-12-21**, recorded in [#469's plan](469-applying-an-unknown-batch-answers-404-plan.md), step 10, and
accepted for this step by the developer on 2026-12-23 instead of a second run. Every document passed except
`startup-and-degradation/01`, whose step 3 failed as decision I lists it (#548); its steps 4 onward were not
run. Between that run's build (`954de28e`) and `4d2f0471` nothing changed under `src/`, `tools/`, `scripts/`
or `docker/`; `Directory.Packages.props` took Scalar.AspNetCore 3.6.0 and JsonSchema.Net 9.7.3. Of the smoke
documents only `startup-and-degradation/06` changed its commands, and it passed in its new form on
2026-12-22 (#472).

**The other changed documents: run 2026-12-22 and 2026-12-23** against `quotinator:local` built from
`4d2f0471`, each command as written, one at a time, stopping at the first failing step:

| Document | Result |
|---|---|
| `api-surface/06` | Pass |
| `backup/06`, `07`, `08` | Pass |
| `notifications-and-changelog/14`, `15`, `16` | Pass |
| `database-lifecycle/02` | Steps 1 to 6 pass. Step 7 fails, **excepted, owned by #404**: `2` exception lines where `0` is asserted. Steps 8 to 10 not run |
| `database-lifecycle/05` | Steps 1 to 4 pass. Step 5 fails, **excepted, owned by #468**: all ten `/version` counts `0` after the API import. Step 6 not run |
| `import-and-staged-actions/31` | Step 1 fails, **excepted, owned by #400**: it runs no command |
| `import-and-staged-actions/16` | Steps 1 and 2 pass. Step 3 fails, **excepted, owned by #347**: every count and the stale list read `0`, and there is no evaluation line |
| `import-and-staged-actions/17` | Step 1 passes. Step 2 fails, **excepted, owned by #347**: nothing pending or stale, and there is no evaluation line. Step 3 not run |
| `import-and-staged-actions/33`, `34` | Pass |
| `import-and-staged-actions/20` | Steps 1 to 8 pass. Step 9 failed, **owned by #454**: on a read-only data directory `/notifications` answered `500` where `200` is asserted. Run again after #454, below: pass |

**`20` was run three times on `4d2f0471`.** The first two stopped on faults in the document, corrected before
the next run from step 1: it filtered the batch list on `seed` where files in `imports/` are `userseed`, and its
page script counted a confirmation naming the same file as a review alert. The table gives the third run.

No other step failed. Each document run on `4d2f0471` that runs a command records its reading in its
*Observed effect*, or its later run's.

**After #454: run 2026-12-23** against `quotinator:local` rebuilt from `121ac942`, which holds #454's fix, each
command as written, one at a time, from step 1:

| Document | Result |
|---|---|
| `import-and-staged-actions/20` | Pass, every step. In step 9 `/api/v1/health` answers `503`, and `/notifications`, `/import-review`, `/about` and `/stats` answer `200` |
| `api-surface/06` | Pass. Run again because it tests the key ring, whose selection at startup #454 changed |

#454's own T2 ran the whole smoke set on its fix the same day ([its plan](454-pages-render-without-the-configured-key-ring-plan.md),
step 10): every document passed except `startup-and-degradation/01` step 3, as decision I lists it (#548). The
other documents in the table above were not run again: #454 changes which key ring is used only when `keys/`
cannot be written, and none of them tests the key ring.

**For issues step 8 set back: run 2026-12-24** against `quotinator:local`, image `0312dd8972ec`, built from
`5a3358af`, and `quotinator-source-server:local` from the same commit, each command as written and in order, one
agent per document:

| Document | Result |
|---|---|
| `notifications-and-changelog/01`, `07`, `14`, `15`, `16` | Pass |
| `backup/05`, `06` | Pass |
| `startup-and-degradation/07` | Pass |

The rest of the smoke set, with `import-and-staged-actions/20` and `notifications-and-changelog/13`, is #454's
run of 2026-12-23, above. Since that run no smoke document changed, and of what the image is built from only the
three changelog files did, which is why `notifications-and-changelog/01` and `07` were run again.

This completes the T2 of #81, #303, #307, #308, #309, #323, #326, #349, #350, #371, #378, #419, #422, #423 and
#424. It does not complete the T2 of the other issues step 8 set back.

### 13. Changelog

**Status:** ✅ Done 2026-12-23. One `changed` entry in `changelog.en.json`, `nl.json` and `de.json`, #503 in
`unreleased.issues`, and `CHANGELOG.md` regenerated.

Internal: `unreleased.changed` in `changelog.en.json`, `nl.json` and `de.json` in lockstep; no highlight.
Written after step 12.

### 14. T1

**Status:** ✅ Done: the developer's start of 2026-12-23, accepted for this issue on 2026-12-24.

The developer started the application in Visual Studio from `feature/notification-system` at `d0c560b4`, and its
log reached *Quotinator ready* with no error
([#454's plan](454-pages-render-without-the-configured-key-ring-plan.md), step 9). That build held all of this
issue's code. Since then nothing has changed under `src/`, `tools/`, `scripts/`, `docker/` or `tests/`, nor any
package version; of the files the application reads, only the three changelog files changed.

This plan declared T2 alone until 2026-12-24, which `release-verification.md` never allows.

---

## Verification

| # | Status | Requirement | Method | Verification |
|---|--------|-------------|--------|--------------|
| 1 | ✅ | No document under `docs/automated-testing/`, the README's template included, carries `Fully green after` | Unit test | `RepositoryStructureTests.AutomatedTestDocuments_CarryNoFullyGreenAfterHeader`, red before step 6 |
| 2 | ✅ | No document excuses a failing step, in its `Expected` or its `On failure` text | Unit test | `RepositoryStructureTests.AutomatedTestDocuments_NeverExcuseAFailingStep`, red before step 6 |
| 3 | ✅ | ADR 029 records the rule, and is indexed | Unit test + Live | `RepositoryStructureTests.EveryAdrIsIndexed` passes; `Select-String -Path docs/architecture-decisions/029-*.md -Pattern 'blocks every issue'` returns a match |
| 4 | ✅ | The README drops the exception and points to ADR 029 | Live | `Select-String -Path docs/automated-testing/README.md -Pattern 'more than one issue before it can be fully green'` returns nothing; `-Pattern '029-a-failing-t2-step-blocks-the-issue'` returns a match |
| 5 | ✅ | The README names every failing-step shape: no command, unasserted, intermittent | Live | `Select-String -Path docs/automated-testing/README.md -Pattern 'runs no command','without asserting','intermittent'` returns all three |
| 6 | ✅ | Each changed document fails at its owned step and nowhere else, and `06` step 6 reads the same on three runs | Live | Step 7's record, one line per document |
| 7 | ✅ | Every issue at *Waiting for release* is audited, and each set back carries the change in its plan, `overview.md` and its GitHub Definition of done | Live | Step 8's table; for each issue set back, `gh issue view <N> --json body -q .body` shows the unticked boxes, and its plan header and overview row agree |
| 8 | ✅ | #490's step 8 records the removal in `86eb15fd` | Live | `Select-String -Path docs/milestones/notification-system/490-layered-database-check-plan.md -Pattern '86eb15fd'` matches inside step 8 |
| 9 | ✅ | No regression | Unit test | Full `dotnet test --configuration Release --verbosity normal -m:1`, 0 warnings, 0 errors |
| 10 | ✅ | #469 and #472 are in *Notification system*; the four owners outside it are excepted by decision I (#445 no longer blocks, 2026-12-18) | Live | `gh issue view 469 --json milestone -q .milestone.title` and the same for 472 print `Notification system`; `overview.md` names #347, #400, #404, #468 as excepted by decision I, and no map line lists them as a T2 blocker |
| 11 | ✅ | `api-surface/06` brings its own cookies and asserts each case on the response's antiforgery cookie: none sent issues one, the same ring's is not replaced, another ring's is replaced and logs the pair once; and it declares itself deterministic | Live | Step 7's record: every step of `api-surface/06` passes; `Select-String -Path docs/automated-testing/api-surface/06-*.md -Pattern '^\*\*Deterministic:\*\* yes'` matches |
| 12 | ❌ | T2 passes: the smoke set and every changed document, every step green or excepted by decision I | Live | Step 12's record. Set back 2026-12-29 (#473); see *Next action* |
| 13 | ✅ | Both rules report a document that breaks them and pass one that does not, independently of today's documents | Unit test | `AutomatedTestingSuiteTests.MentionsOfFullyGreenAfter_*` (4) and `.StepsThatExcuseAFailure_*` (8): 12 pass; red with the rule bodies disabled (step 3) |
| 14 | ✅ | Every owner from step 8 is a blocker in `overview.md` in both directions, and every row of the order of operations comes after what it depends on or is T2-blocked by, or step 10 records why | Live | Reading `overview.md`: (a) for each owner's map line, every issue listed names that owner on its map line; (b) every owner a map line names lists that issue; (c) no order row comes before an issue its map line depends on or is T2-blocked by, nor after one it blocks; the only exceptions are #503 and the #372/#373 pair, and step 10 records why. Order rows carry status only (2026-11-22) |
| 15 | ✅ | No smoke document checks another feature or reads a secondary source: doc 14 compares no bundled file with its converter, and docs 03, 14, 19 and 06 read no `/version` content count | Unit test + Live | `TheResetDocument_CoversEveryContentCategory` and `SourceRefreshDocuments_SayTheRefreshIsOffByDefault` pass, each red before its change; `Select-String -Path docs/automated-testing/database-lifecycle/03-*.md, docs/automated-testing/import-and-staged-actions/14-*.md, docs/automated-testing/import-and-staged-actions/19-*.md, docs/automated-testing/startup-and-degradation/06-*.md -Pattern '^dotnet.*--(equals|greater-than) database\.'` returns nothing, and `Select-String -Path docs/automated-testing/import-and-staged-actions/14-*.md -Pattern 'converter produces'` return nothing |
| 16 | ✅ | `import-and-staged-actions/31` and `database-lifecycle/05` exist, are not smoke, are indexed and in the solution, and each fails only at the step its owner holds; `import-and-staged-actions/32` exists, is smoke, is indexed and in the solution, and passes | Unit test + Live | `RepositoryStructureTests` passes (index, smoke set, solution); step 7's record shows doc 31 failing at its only step (#400) and doc 05 at the imported `/version` read (#468), and docs 14, 19, 32 and 03 passing every step |
| 17 | ✅ | T1: the application starts | Live | Step 14, the developer's own start |
