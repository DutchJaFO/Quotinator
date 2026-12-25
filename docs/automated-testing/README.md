# Automated Testing: the T2 suite

These are the project's automated integration tests: everything that needs a real container, a real
SQLite file, a real volume, or the real bundled dataset to mean anything. Unit tests cover what can be
proven in-process; a test earns a place here by exercising something they cannot reach.

Run against a locally built Docker image. See [`docs/release-verification.md`](../release-verification.md)
for the tier definitions and [`CLAUDE.md`](../../CLAUDE.md)'s Pre-Push Checklist for when a pass is
required.

---

## When to run what

Three scopes, and they are not interchangeable.

| Scope | What runs |
|---|---|
| **End of an issue (T2)** | The designated smoke set below, plus whatever tests are relevant to that issue, plus every document the issue changed and every document whose environment it changed, each executed after its last change. Not everything |
| **End of a milestone** | Every test here. No exceptions |
| **Release** | Every test here: a release follows a milestone close |

An issue's "relevant tests" are the ones covering what it touched. Deciding that is the issue's own
job, recorded in its plan doc; the smoke set is the floor underneath it, never a substitute for it.

**Issues whose branches hold the same code share one T2 run.** The run covers the smoke set and every
document any of those issues needs. Its full record goes in the plan of the issue that ran it, with the
commit the image was built from. Every other issue's plan cites that record and lists the results of the
documents in its own scope. The code is the same when `git diff --stat` between the two commits shows only
documentation, and no test document in scope. Any other difference means the affected documents run again,
or the developer accepts the earlier run explicitly, and the plan records that.

---

## The designated smoke set

Twenty-one tests. The question this set answers is *does this container fundamentally work*, and a test
is in it for one of two reasons.

**Its failure would invalidate most other results.** That is the reason for the ten outside
`startup-and-degradation/`'s degraded scenarios, and it is not a measure of importance in its own right.

**It proves a degraded startup does not crash** (developer direction, 2026-10-22). The application must
never crash, and a startup problem that takes the process down is a failure no run may let through,
however rare the problem. Every degraded startup path the application has gets a document, and every one
of those documents is in this set: a broken schema, an unwritable data directory, a file that is not a
database, a truncated one, a data directory or `keys/` directory that cannot be created, a `keys/`
directory that exists but cannot be written, a migration refused for want of a backup, a schema
version ahead of the build, a schema that does not match its version, and an index that disagrees with its
table. Each asserts the same contract:
the process stays up, `/health` reports `unhealthy` with a reason, the OpenAPI surface answers and the
database reads are gated, and each ends by removing its own sabotage and reading `200`. Whether the
reason names the right cause and whether a recovery route succeeds are recorded, not asserted. Where a
document reads the pages, it asserts that they render and show the reason: the contract is that the application says it is degraded instead of crashing.

| Test | Category |
|---|---|
| [Baseline: health/version/random/search](api-surface/01-baseline.md) | `api-surface/` |
| [Pagination contract](api-surface/02-pagination-contract.md) | `api-surface/` |
| [Import and staged-action review workflow](import-and-staged-actions/01-staged-action-review-workflow.md) | `import-and-staged-actions/` |
| [Fresh seed produces zero pending actions](import-and-staged-actions/14-fresh-seed-produces-zero-pending-actions.md) | `import-and-staged-actions/` |
| [Per-file, per-entity-type import/seed report](import-and-staged-actions/19-per-file-import-report.md) | `import-and-staged-actions/` |
| [A first-boot seed reports what it loaded](import-and-staged-actions/32-a-first-boot-seed-reports-what-it-loaded.md) | `import-and-staged-actions/` |
| [Reset is a full wipe with no reseed](database-lifecycle/03-reset-is-a-full-wipe.md) | `database-lifecycle/` |
| [From container start, /health answers without refusing once it has answered, reaches ready, and every endpoint then answers](startup-and-degradation/03-startup-wait-page.md) | `startup-and-degradation/` |
| [Only a risky start takes a backup, a broken schema degrades, and Reset recovers](startup-and-degradation/01-seeding-backup-degraded-startup-and-reset-recovery.md) | `startup-and-degradation/` |
| [Degraded-state pages survive an unwritable data directory with a migration pending](startup-and-degradation/05-degraded-pages-survive-a-migration-failure.md) | `startup-and-degradation/` |
| [A recorded schema version ahead of the build degrades and says why](startup-and-degradation/06-schema-version-ahead-of-the-application.md) | `startup-and-degradation/` |
| [A database that is not a database degrades instead of crashing](startup-and-degradation/08-a-database-that-is-not-a-database-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A truncated database degrades instead of crashing](startup-and-degradation/09-a-truncated-database-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A data directory that cannot be created degrades instead of crashing](startup-and-degradation/10-a-data-directory-that-cannot-be-created-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A keys directory that cannot be created degrades instead of crashing](startup-and-degradation/11-a-keys-directory-that-cannot-be-created-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A migration refused for want of a backup degrades instead of crashing](startup-and-degradation/12-a-migration-refused-for-want-of-a-backup-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A keys directory that cannot be written degrades instead of crashing](startup-and-degradation/13-a-keys-directory-that-cannot-be-written-degrades-instead-of-crashing.md) | `startup-and-degradation/` |
| [A schema that does not match its version degrades and names what is wrong](startup-and-degradation/14-a-schema-that-does-not-match-its-version-degrades-and-names-it.md) | `startup-and-degradation/` |
| [A database whose index disagrees with its table degrades, and a Reset recovers](startup-and-degradation/15-a-database-with-a-broken-index-degrades-and-a-reset-recovers.md) | `startup-and-degradation/` |
| [Startup notification system](notifications-and-changelog/01-notification-system.md) | `notifications-and-changelog/` |
| [Changelog lives in its own on-disk database and survives a restart](notifications-and-changelog/07-changelog-served-from-its-own-database.md) | `notifications-and-changelog/` |

Every test document states its own membership in its `Smoke` field. This table is the index of that
field, not a second source of truth: if the two disagree, the document is right and this table needs
fixing. `RepositoryStructureTests.SmokeSetInTheIndex_MatchesTheDocumentsMarkedSmoke` enforces that they
never do, which is why each row links its document rather than naming it.

---

## Rules every test here follows

**A document exists here because a unit test cannot establish the behaviour.** The coverage a feature
owes, both outcomes, both extremes of every limit, and a canary proving the tests could have failed,
is stated once in [`testing-policy.md`](../testing-policy.md)'s *A feature is covered when both
outcomes, both extremes, and a canary exist*, and it is not satisfied differently here. What differs
is only placement: a behaviour a unit test can reach is proven there, and a behaviour needing a real
container, database, process boundary or HTTP round trip is proven in a document here.

**A test must reproduce its condition reliably. An intermittent result is not a result.** If a test
passes or fails depending on something it does not pin, it is not testing what it claims to. This is
what the `Determinism` field exists for: name every variable the outcome depends on, and pin it.

Two measured cases are why this is a rule rather than advice. #326 found that WAL sidecar state, not
a pending migration, decides whether a read-only mount degrades, so a test that does not pin how the
seeding container was stopped passes or fails by luck. The source-download path has produced both
outright failures and ~300 ms successes minutes apart. A condition that cannot be pinned is reported
as such, not left in the suite as a coin flip.

**When the expected situation does not occur, there are three causes: decide which before changing
anything** (developer direction, 2026-08-23):

1. **The feature is broken.** Fix the code.
2. **The expectation was wrong.** Fix the test.
3. **It could not be observed at all.** Add the observability, a log line, a notification, a
   read-back, and only then decide between 1 and 2.

**The instinct is to assume cause 2, and that is what turns causes 1 and 3 into a passing test.** An
expectation edited to match whatever happened is no longer an expectation; the number gets adjusted,
the assertion gets loosened, and the suite reports coverage it stopped providing. Every "fixed by
editing the digit" warning elsewhere in this file is a specific instance of this general mistake.

All three have been found here, which is why it is written down:

- **Cause 2**: `import-and-staged-actions/10` told the reader to expect `NULL` dates for two films for
  three weeks after the underlying gap was fixed. The expectation was stale and nothing re-checked it,
  because it was prose rather than a command.
- **Cause 3, instrument broken**: `notifications-and-changelog/04` counted duplicate announcements with
  `grep -c`, which counts *lines*, against single-line JSON. A genuine duplicate still reported `1`. The
  feature was fine and the expectation was right; the observation could not distinguish them.
- **Cause 3, nothing observed at all**: four commands across the suite had no stated expectation of any
  kind, and two of those asked a human to read a log tail and judge whether it "looked finished".
- **Cause 3, the observation exists but cannot carry the weight**: `16` and `17` conclude from an
  empty list. The seed *does* log a per-file report rendering `stale=0`, so "the reseed ran" is
  observable; what is not is whether the staleness evaluation itself ran, since `stale=0` is produced
  identically by *compared the rules, none drifted* and by *never compared anything*. A count of zero
  is not evidence that something looked.

**Before concluding that something is unobservable, check every channel, and know which of them is
proof.** This application exposes what it did through **API responses**, the **data** in the database,
**notifications**, **logs** and the **audit trail** (`Audit_Entry` / `GET /admin/audit`). Searching the
log-message definitions alone and finding nothing is not evidence that a decision is invisible, found
twice in a row during #339: staleness counts turned out to be rendered inside an existing report line
rather than a message of their own, and the auto-purge turned out to write an `Audit_Entry` with
`Operation = Purge` rather than log anything. Both were called unobservable on a keyword search that only
covered logging.

**Only a response and the data are proof** (developer direction, 2026-11-12). A notification is the record
of what the user was told; the audit trail is the database's record of its own actions and logging of
them, indirect evidence at best; a log line says what the application believed it did. Each can lead to
the proof, and none stands in for it. Found 2026-11-13 (#348): three documents counted audit rows as
evidence, and the `Purged` row the seed writes turned out to be written whatever the purge removed, so a
rising count had never shown that anything existed to remove. A log line is never evidence: the log is
read only for an unhandled exception. Where nothing but the log exposes a decision, the gap is the
application's to close.

**A test cannot distinguish causes the application does not expose.** Where the answer is cause 3 and
the missing observation is the application's own, the fix belongs in the application: normal logging
should not be swallowing a decision an operator would want to know about.

### A document is reviewed every time it is used, and run before it is converted

**Every time a document in this suite is used, it is read against three rules, and brought into line where it
breaks one** (developer direction, 2026-10-24; the third, 2026-10-31):

1. **Every step is a single command**, per [ADR 010](../architecture-decisions/010-repository-is-csharp-only.md)
   and *Every step is a single command* below. A step carrying PowerShell logic, a pipe, a here-string,
   a variable, a loop or a function, breaks it.
2. **The test supplies its own data.** The only test permitted against bundled content is the one
   confirming zero pending issues after a reseed or import of that set on an empty database
   (developer rule, 2026-09-17, recorded in #400), and the one confirming each bundled file still
   matches what its converter produces, which was that test's step until #503. Bundled files are a
   moving target: they are read only to verify that they still work, never by a test that has to be
   repeatable. A step asserting on what the bundled sources happen
   to contain, a count of seeded quotes included, breaks it: that content changes whenever a source or
   a correction does.
3. **It refers to no outdated result.** A reader compares a run against what the document says, so a
   reading the build has moved past fails a correct build: a false negative. Anything stating what the
   application does, in any section, is either read by this run or removed, and `Observed effect` is
   replaced by this run's reading rather than added to. Two things are not results of this kind and
   stay: a canary reading, which names a commit that does not change, and a past defect described as
   past, for why the document exists. Found live: `startup-and-degradation/05` said a read-only `/data`
   with no migration pending stays healthy, measured two months earlier; a run against the current
   build read `503`.

**A document that breaks one of these rules is run as it stands first, and only then converted** (developer
direction, 2026-12-24; it replaces the rule that such a document is not run until it is fixed). Converting a
document nobody has run risks writing a bug into the test:

1. Run it exactly as written, and record every step's result.
2. Settle the cause of each failure: the document, the application or the environment.
3. Convert it, and run it again. Every difference from the first run is explained by the conversion, or is a
   defect in it.

The first run shows whether the document is viable. It is never the document's T2 result, which only the
converted document gives. Much of this suite predates the first rule and is written in PowerShell; that is a known
deviation, corrected by #473, never worked around at run time with a wrapper or a runner of one's own.

### An endpoint is read before the database is

**A step observes the application through its API, not by reading the database** (developer direction, 2026-12-24).
What happens when no endpoint returns the value depends on whether the test already exists:

- **A new test, or a new step in an existing one, never reads the database.** The endpoint it needs is added or
  changed as part of the same work, and the test is complete only when it reads that endpoint.
- **A database read already in the suite on 2026-12-24 may stay for now**, so that the existing tests can be
  finished without delaying the *Notification system* milestone. It is replaced where an endpoint already returns
  the value. Where none does, an issue for that endpoint is filed in another milestone, and until it lands the step
  asserts what it reads and names the issue.
- **Such a read may stay for good where the database was left by an older build that has no endpoint for the value**
  (developer decision, 2026-12-25), because no endpoint can be added to a build that already exists. The step asserts
  what it reads, like any other, and names that build instead of an issue.

### A document is executed exactly as written

**Every step a run is directed to execute is executed in full and in order, with nothing skipped, reordered, added or
changed** (developer direction, 2026-11-01). Any deviation can produce behaviour the document does not describe, which
makes the result unreliable whichever way it reads. Found live: a first canary pass over #327's documents read only some of
their commands, ran steps out of order and inserted commands of its own, and its readings had to be withdrawn.

**A canary run changes one thing: the image.** Its `Canary` section names the steps. A step's *Stop* does not end a canary
run, since failing is what that run is there to read. A procedure is never rewritten to fit what a run left out.

**A reading is never assumed correct, and a prediction is not a verdict.** A prediction helps interpret a result where no
perfect result is possible. Where the two differ, either could be wrong, so the difference is tested on its own, in its own
environment and outside the run, before either is believed. Found live: `import-and-staged-actions/14` predicted step 4 would
find duplicate Sources, step 4 reported none, and the saved list showed the prediction was right and the check was blind.

### A test that cannot be confirmed has failed

**If a run cannot confirm the behaviour, the test's result is FAIL, not pass, and not "a known
limitation"** (developer direction, 2026-08-23). A test whose observation cannot distinguish working
from broken has not established anything, and recording that as anything other than a failure hands
back confidence the run did not earn.

**A failing test blocks the release.** It is cleared by fixing the problem or by fixing the
observability of the feature under test, never by restating the limitation more clearly, and never by
weakening the expectation until whatever happened counts as a pass.

**The order matters when the observation is the thing missing.** If a test says that doing X must
produce a `Stale` response somewhere, and that response genuinely should exist, and nothing can see it,
then the first work is making it visible, not building a fixture that forces the feature to fire, and
not softening the assertion. Only once the behaviour is observable can a run tell the three causes
apart, and only then does a green result mean anything.

**A document never records its own verdict.** A test states what is verified, how, and what a pass
looks like: instructions, not status. "This test currently fails" belongs to a run, not to the
specification, and writing it into the document creates exactly the staleness this suite keeps finding:
a status line is true on the day it is written and silently wrong afterwards, and nothing re-checks it.
The plan doc or the issue is where a known-failing state is tracked.

**So a document with a missing observation states the observation it needs, and the run fails.** Where
the application does not yet emit what a step must read, the step says what it must read anyway. That is
an ordinary expectation; the run fails against it until the application provides it, which is the
correct signal and the one that cannot go stale. Do not soften it to what is currently observable, and
do not annotate it with the fact that it fails: execute it and see.

**Never assert a specific migration number or schema version.** Not `Data v2 → v11`, not "migration 8
does X". Migration counts change whenever any milestone adds one, and they are consolidated before a
release, so a hardcoded number goes stale on its own and gets "fixed" by editing the number rather
than by anyone checking what actually happened. Assert the *behaviour*: that a `migrationapplied`
notification exists, that the resulting state is healthy, that the test's own content is present and
correct.

**We only observe facts. We never claim to know how many.** A test cannot legitimately assert that an
import produces 799 quotes or 461 sources: that is a prediction about content, and content changes
when a bundled file is updated, a converter changes, or a user import lands. Asserting it means the
test fails for a correct reason, gets "fixed" by editing the digit, and absorbs a real regression the
next time one occurs.

What can be asserted are the facts the operation itself establishes:

- **Zero import failures.** This is the invariant, and it is the same rule as zero errors and zero
  warnings at compile time. Observably: the call succeeded, nothing threw, and the report shows zero in
  the buckets that mean something needs attention: `Pending`, `Blocked`, `Stale`.
- **Non-zero where content must exist.** An import into an empty database must produce at least one
  quote. That is a fact about the operation, not a prediction about the dataset.
- **Relationships that hold whatever the data is.** One seed batch per bundled file; the manifest linked
  to every batch it drove; a count unchanged across a restart; a read reporting the same number the
  write reported. These stay true when the dataset changes, because they are derived in the same run.

### A count is evidence only if the instrument counts the right thing

**A number that cannot be produced is not a failing assertion: it is a broken instrument, and it
fails or passes for reasons that have nothing to do with the application.** Every count a document
asserts must be checked against three questions before it is trusted.

**Does it count the right unit?** A line matcher returns one result per *matching line*, not per
match: `grep -c` and PowerShell's `Select-String` both set this trap. This suite's responses are
single-line JSON, so counting that way returns `1` however many times the string occurs, and `0` only
when it occurs never. `notifications-and-changelog/01` required `3` from exactly this shape and therefore
failed on a correct setup every run.

Two forms that do count the right thing, both C# rather than shell logic (see *Every step is a single
command* below):

- **`TestProbe log`** counts occurrences of a pattern in a container's log, not matching lines.
- **`TestProbe json --file`** asserts on a parsed field of a JSON response, the real answer wherever the
  response is JSON. A value read from a parsed document cannot disagree with the response about what a
  match is. A filtered count a document needs and `json` cannot yet express becomes an option of
  TestProbe, tested, before the document uses it.

**Does it match what the application actually emits?** Two live cases. `import-and-staged-actions/16`
and `17` counted `"operation":"Purge"` while the audit trail records `"operation":"Purged"`, the
trailing quote makes the pattern exclude the only value that exists, so both read `0` where 8 and 4
traces are present. `import-and-staged-actions/05` counts `"totalCount"` in a `/quotes/search`
response, and that endpoint returns `totalMatching`; the count is empty forever, so its resurrection
check silently asserts nothing.

**Does it match case the way the assertion needs?** PowerShell's `Select-String` and `-eq` are
case-**in**sensitive by default. A check for a case-variant duplicate written that way matched the
correctly-cased row and reported a duplicate that did not exist, found during #339's own run, against
`import-and-staged-actions/12`'s `AIRPLANE!` fixture. `TestProbe json --equals` and `TestProbe log` are
both case-sensitive; where casing is the subject, say at the command that the casing is the point.

**Does the browser actually have a viewport?** Any assertion of the form *"this fits on screen"*,
`getBoundingClientRect()` against `window.innerHeight`, a height cap, a visible footer, is measured
against a viewport the pane can report as **zero**. Every element is then off-screen, every cap is
`0px`, and a layout that is perfectly fine reads as broken. Found 2026-09-23 while re-running
`notifications-and-changelog/13` after a component change: the startup popup reported its footer
off-screen and its dialog outside the viewport, with `window.innerHeight: 0`, `max-height: 0px` and a
dialog `0` pixels tall. Re-measured at an explicit `1100x800`, the same popup with all eleven rows
expanded was `744` tall, inside the viewport, its body scrolling and its footer visible.

**So read `window.innerHeight` in the same snippet and assert it is non-zero**, or set an explicit
viewport size first. A fit assertion against a zero viewport is not a failure: it is no measurement at
all.

**Does the selector distinguish the thing from its navigation?** A page's own chrome contains the words
its sections are named after. Checking `document.body.innerText.includes('Notifications')` for whether
the home page still renders a Notifications *section* is satisfied by the sidebar link, and reads `true`
on a page that has correctly dropped the section. Measured 2026-09-29 while re-running
`notifications-and-changelog/01`: the empty-state assertion read as a section still present, on a page
whose notification rows were gone. Count the thing itself, `document.querySelectorAll('.notification-body').length`,
or scope the read to `main` and list its headings. Body text is the widest possible selector, and a
section name is rarely unique within it.

**Does the harness accept the shape the snippet returns?** `capture-page.csx` prints whatever the page
script returns and then inspects that value for `width`/`height`, to crop to an element. A script
returning a bare number, string, boolean or **array** makes that inspection throw
`InvalidOperationException: The node must be of type 'JsonObject'`, after the value has already been
printed correctly: the answer is on stdout, the call exits non-zero, and the stack trace names JSON
rather than the snippet. Measured 2026-09-29, a snippet returning
`document.querySelectorAll('.spinner-border').length`. Return an object, `return { spinners: n }`, until
the harness itself tolerates the other shapes: several snippets written in this suite as browser-console
`js` blocks return arrays and would hit the same throw if run through it.

**And the expected number itself must be derived in the same run, never predicted.** That rule is
stated above; these are about the instrument rather than the expectation, and a document can get
the expectation right while the instrument makes it unreachable.

**Stable resources are the exception, not the default.** A fixture owned by a test, created from
scratch, or captured from a real database at the moment a bug is discovered, exists only where a
specific feature or issue **cannot be tested any other way**. Do not build one because a count looks
fragile: the bundled sources are what actually ships, and a test against them is testing the real
thing.

Two situations meet that bar. A feature whose condition cannot be reached through the application at
all: the state has to be constructed. And a test whose precondition comes from a path that can itself
break, where a fixture is what keeps the test runnable while that path is being fixed (see *Depending
on content is not the same as depending on another test* above).

### Read the log only to check for unhandled exceptions, and before the application stops

**The log is read for one thing: an exception nothing handled** (developer direction, 2026-12-12), the
`[Runtime - Exception] <id> not handled (<where>)` line the application writes from its request
middleware, a background thread, or an unobserved task. Everything else a test proves is expected in the
response of the endpoint it calls; where a response does not carry it, that is the application's gap to
close, not a line for the test to read.

**And only with a positive control in the same run.** A count of `0` reads the same whether nothing went
unhandled or the pattern could never have matched, as on a build that does not write the line at all (see
*A negative assertion needs a positive control in the same run* below). A test with no way to produce an
unhandled exception of its own reads no log. Reading it because a stop is coming up, with nothing the test
proves depending on it, is looking for exceptions at a convenient moment, not testing.

**Until #506 and #525 land, the log reads documents already make stay** (developer direction,
2026-12-12). No endpoint yet reports what they read, so removing them now would lose what they check:

- Every `[Runtime - Exception]` count stays until [#506](https://github.com/DutchJaFO/Quotinator/issues/506)
  reports the exception totals through an endpoint. #506 needs to know whether there are any to clean up
  at all, and it reviews each document's count: whether it is needed, whether it moves to the totals, or
  whether it needs a dedicated test of its own.
- [`api-surface/05`](api-surface/05-a-thrown-exception-is-logged.md), whose subject is that a thrown
  exception is logged, keeps its reads until #506, which may give it a better form.
- [`notifications-and-changelog/16`](notifications-and-changelog/16-each-applied-migration-says-what-it-did.md)
  keeps its `applying (\d+) pending` sum until [#525](https://github.com/DutchJaFO/Quotinator/issues/525)
  reports the migrations a startup applied.

No new document adds a log read on the strength of this exception.

**Where a test does read the log, it reads it before anything stops or restarts the container,
`docker stop`, `docker restart`, or `test-env.csx destroy`** (developer direction, 2026-09-19). Stopping
the application logs exceptions of its own: a `SocketException (125)` for each port it listens on, on
every stop, and an `OperationCanceledException` for each page still connected. Read afterwards, they are
counted with whatever the test itself produced, and the result no longer says what the test did.

A document that stops or restarts its container partway reads the log before each stop, and counts only
what was logged since its previous read. Measured 2026-09-19: an idle container with no client, stopped
with a 60-second grace period, exited cleanly with code `0` in under a second and still logged two, the
stop causes them, not stopping too soon.

**The one exception is a test about shutdown itself**, which reads the log after the stop because the
shutdown is what it observes. It says so in its `Determinism` section.

**A browser-driven test closes its tab before the stop, too.** A page left open reconnects to whatever
answers on its port next, and the reconnect logs lines of its own, measured 2026-09-19, the same
condition read 5 lines with the old page open and exactly 2 with it closed.

### A test that reads a page keeps one browser session

**Every page a test reads goes through one browser session, opened with `capture-page.csx --session
<file> --open` before the first capture and closed with `--close` in the cleanup, after the last log
read where the test has one** (developer direction, 2026-12-06). The only exception is a test where changing sessions is part
of what it observes, and it says so in its `Determinism` section. A stop or restart after a capture is
not one: the session is closed before the stop, per the rule above, and a new one opened after it.

**Around every stop the order is: read the log where the test reads it, close the session, stop.** The log is read while the page
is still open, so nothing the close causes can land inside a window the test counts, and the page is gone
before the application is, so it never reconnects to the next one. The cleanup follows the same order with
`destroy` as its stop. A session is opened only once the container's start has been waited on (healthy,
or the degraded state the test expects), before its first capture.

**A session belongs to one test.** Every test runs in its own environment, so it opens its own session,
recorded under its own output directory, and never reads through another test's.

A capture without `--session` closes its browser when the command ends. The server keeps that page's
disconnected circuit for three minutes, Blazor's default, then discards it and logs two
`TaskCanceledException`s ([Knowledgebase](../knowledgebase/two-task-cancelled-exceptions-three-minutes-after-a-page-closes.md)). They land wherever the run has reached by then, so a log check reads `0` or
`2` depending on how fast the document was run. Found live in `startup-and-degradation/01`, twice on
2026-12-06: each time about three minutes after its capture, inside the window its cleanup reads. The
documents that passed did so because their last log read came before the three minutes were up.

**A `CryptographicException` / `AntiforgeryValidationException` pair appears only in a test that sets
out to provoke it** (developer direction, 2026-09-19). Every container shares one key ring (see
*Fresh*), so a browser's cookie from any earlier test still decrypts. A test that wants the pair starts
its container with `--own-keys`, and must end by visiting a container on the shared ring: that visit
logs the pair once and replaces the cookie, and the next logs nothing. Skipping it leaves the browser
holding a cookie the shared ring cannot read, and the next browser-driven test reports it as its own.
[*A cookie from another key ring is replaced on the first
page*](api-surface/06-a-cookie-from-another-key-ring-is-replaced.md) is that test.

### A test that needs a defective input must own that input

**Never let a test's ability to fail depend on shipped data happening to be wrong.** Shipped data gets
fixed (that is the point of shipping it), and when it is, the test stops being able to fail without
stopping being green. It keeps reporting coverage it no longer provides, and nothing announces the
change.

This is not hypothetical. Two documents were written against genuine defects found in the bundled
files: a conflict rule whose recorded snapshot used a straight apostrophe where the data had a curly
one, and source aliases flagged as stale. Both defects were then fixed, correctly. Both tests now
assert that a list comes back empty, which is equally true when the mechanism under test is entirely
broken, when the reseed silently failed, when the status filter regressed, and when the rows were
purged. The subject of each test is a *mechanism*; its input was *production data*; and the two have
different lifetimes.

**The tell is an assertion that something is absent, with nothing in the run proving the mechanism was
ever alive.** A test that can only observe "nothing happened" needs a positive control, a case where
something *does* happen, produced by the test itself, in the same run.

Three ways to own the input, best first:

1. **Drive the application into the state through its own mechanisms.** A registered rule-file override,
   an import, a recorded decision. Nothing outside the test changes, and restoring the profile clears
   it. Staleness, for instance, is reachable this way end to end: decide a batch, `generate` a rule
   recording that snapshot, change the underlying value, re-plan, and the snapshot no longer matches.
2. **Generate the defective input at run time**: a fixture the test writes and deletes, as most import
   documents already do.
3. **Keep a captured copy** from the moment the bug was found, stored beside the document. Never in
   `data/sources/`, which ships.

**The anti-pattern: mutating a bundled file and rebuilding the image.** It does reproduce the state,
but it bakes the mutation into a shared image tag, and every sibling test running that tag is then
running data that does not exist in the repository. Found live in `import-and-staged-actions/15`, whose
cleanup now has to rebuild the image to undo it. Prefer option 1, which needs no rebuild at all.

### A removed or added feature needs its own proof, alongside the normal behaviour

**When a change removes something or adds something, the suite proves both that the change happened
and that ordinary behaviour still holds.** Those are two different claims, and a document asserting
only one of them reports coverage it does not have.

**A negative assertion needs a positive control in the same run, using the same instrument.** "The old
name is gone" and "my pattern never matches anything" produce identical output, and only a case where
the same instrument *does* match separates them. `api-surface/04` is the worked example: it checks that
two renamed `operationId`s are present and the two old ones absent, but every pattern in it misses a
space against the pretty-printed spec. The present-check fails loudly, so it would be noticed. The
absent-check passes silently, and would pass just as confidently with both old names still in the
spec, which is the half a breaking rename most needs proven.

`import-and-staged-actions/19` shows the honest shape of a removal check: it counts occurrences of the
three removed field names and requires `0`. What it still lacks is the control: nothing in that run
establishes the pattern could have matched, so a typo in it is indistinguishable from the fields being
gone. `import-and-staged-actions/01` gets it for free, because a `404` from the withdrawn
`/import/conflicts` route is a positive observation of an absence.

**An added feature is proven by exercising it, not by the absence of a complaint.** A startup that logs
no error is not evidence a new producer ran; assert the thing it produces.

**And in both directions, the regular behaviour is still asserted.** A removal test that only proves
the old path is gone says nothing about the path that replaced it. See
`notifications-and-changelog/02`, where proving the old text-matching suppression is dead requires
*also* showing that structural dedupe still suppresses a genuine duplicate. One without the other is
half the feature.

### A document that provokes a fault ends by proving the remedy works

The rule above applies to every document that sabotages something, and it is the one most easily
missed: a document that only ever asserts a refusal **passes against a build that refuses everything**.

So a document ends by removing its own sabotage and confirming success in the same environment. That
step is the positive control *and* the proof that the remedy the failure message names actually resolves
the condition: one step, two jobs. See `backup/01` to `04`, where it is delete the unreadable file, give
the volume room, and remount the directory writable, each followed by a `200`.

Found live in #348: all four of that category's documents were green, and all four would have stayed
green against a build that refused every reset, because not one contained a passing case. The general
form of the rule is in [`docs/testing-policy.md`](../testing-policy.md)'s *Every test proves the
positive result as well as the negative*.
### A degraded application is not expected to answer from its database

**When `/health` reports a problem, no endpoint that reads the database is expected to return sane
results** (developer direction, 2026-10-21). A document that provokes a degraded state asserts that
those endpoints are gated, and never asserts a value read out of one. A `200` carrying zeroes is worse
than a `503`, because the caller cannot tell an empty database from one that failed to open.

The Blazor pages are the deliberate exception, and they are not a counter-example: they answer `200`
because they render a *degraded form that says so*, which is the never-crash contract. The recovery
surface is the other exception, for the same reason: `/openapi/v1.json` and the admin endpoints have to
stay reachable or there is no way out. Asserting that a page renders and that an API refuses are two
halves of one contract, which is why
[`08`](startup-and-degradation/08-a-database-that-is-not-a-database-degrades-instead-of-crashing.md)
and [`09`](startup-and-degradation/09-a-truncated-database-degrades-instead-of-crashing.md) assert both.

**Writing the rule down immediately found two things, which is the argument for having it.**

`GET /api/v1/version` answered `200` with `"status":"ready"` and every count at `0` on a database that
could not be opened. `StartupWaitMiddlewareTests.VersionIsGatedDuringStartup` proves the rule that
broke, from #419: the endpoint is gated *while starting* precisely because a caller could otherwise
reach for it as a readiness endpoint in `/health`'s place, and during startup it does answer `503`. The
gate existed and the degraded state was not behind it. Fixed 2026-10-21: it answers `503` with
`status: degraded`, the version and the environment, and no database block, while still answering `200`
when healthy. It stays exempt from the degraded gate, as `/health` does, because reachable is not the
same as ready.

**Six admin endpoints still answer an unhandled `500` while degraded**, measured the same day:
`GET /api/v1/admin/database/seed/preview`, `GET /api/v1/admin/audit` and its `date-range` and `export`
forms, `POST /api/v1/admin/database/reseed`, and `DELETE /api/v1/admin/audit`. The admin surface is
exempt from the gate so it can be the recovery route, and these six reach their handlers and throw, two
of them being writes. No document asserts them, in either direction, for the reason this rule's own
history shows: asserting the `500` would write a defect in as the contract, and asserting anything else
would fail against the build it was measured on. The same defect class #348 removed from
`POST /admin/database/reset`, and
[#453](https://github.com/DutchJaFO/Quotinator/issues/453) owns the fix: the gate's exemption narrows
to the reset and the backup category, which together are the repair routes, so every other admin path
answers the gate's `503`.

### Import behaviour is proven at every origin, not just the convenient one

Content reaches the database by three routes, and `FileResourceOrigin` names them because they are not
the same code path:

| Origin | Where it comes from | How a test installs a file there |
|---|---|---|
| `System` | The bundled sources folder inside the image | Only by rebuilding the image, or by a registered override |
| `User` | `{dataDir}/imports/`, inside the volume | `docker cp` into the volume, or a bind mount, before the container starts |
| `Upload` | `POST /import` / `POST /import/preview` | One `http.csx --file` call, no file placement at all |

**Only one of the three needs an image step.** A defective user-import file goes into the volume with
no rebuild, and an upload needs nothing but a request. Reach for a rebuild only when the behaviour under
test is genuinely specific to the bundled folder.

**Proving a behaviour at one origin does not prove it at the others**, and the application already says
so: `AutoPurgeBundledImportActions` and `AutoPurgeUserImportActions` are deliberately separate settings.
Where the paths are meant to agree, that agreement is a claim needing its own test; where they are meant
to differ, the difference is intentional and the test states which it is. A parity test that treats every
divergence as a bug is as wrong as no parity test at all.

**Current state, recorded rather than assumed: `User` has no coverage anywhere in this suite.** Every
document reaches the database through `Upload` or through the bundled seed. The `{dataDir}/imports/`
folder, a real, documented, separately-configured path, has never been exercised here. Tracked as
[#346](https://github.com/DutchJaFO/Quotinator/issues/346); it is new test content, not a gap this
restructure could close by moving something. [`database-lifecycle/03`](database-lifecycle/03-reset-is-a-full-wipe.md)
now seeds from that folder as a precondition, which is not coverage of it: it asserts nothing about the route.

**The id-casing guarantees are the sharpest instance.** Every `identity-and-casing/` document proves
capture-time canonicalization and either-casing lookup by `POST /import`, one origin of three. When
adding a test that turns on an id's or a natural key's casing, ask which origin it establishes the
behaviour for, and say so in the document rather than letting a single-origin result read as a
system-wide guarantee.

**Never assert a total count of notifications.** The same failure mode, and it has already produced
two wrong expectations. How many notifications exist depends on which producers exist and what the
bundled changelog flags for the running version, both of which move every milestone. Assert instead
that the notification a **known cause** produces is present, a successful import, a failed import, an
upgrade with notification-flagged highlights, a schema-version overshoot. The subject is the *cause*,
not the notification row as an object. Where a scenario genuinely is about counting, count occurrences
of that specific notification, never the total.

**A test must not depend on which other tests ran, or in what order.** The only order that matters is
the sequence of steps *inside* a test. Anything a test needs, it establishes itself: the rows it pages
through, the batch it applies, the state it corrupts. A test that inherits its preconditions from a
predecessor reports a false result the moment that predecessor is skipped, reordered, fails, or is
deleted, and it cannot be run alone to investigate anything.

This applies to what a test *leaves behind* as much as what it needs. Registered overrides, staged
batches and applied migrations are state the next test did not ask for. Clean up, or scope the test to
its own container and volume.

**Prose like "run the import tests first" or "the tests that follow" is the symptom, not the fix.**
Turning such a sentence into a link makes the dependency official rather than removing it: the fix is
always to give the test its own setup.

### A failing step is reported as failing

[ADR 029](../architecture-decisions/029-a-failing-t2-step-blocks-the-issue.md) defines what a T2 result
is: a step passed or it failed, and a failing step blocks every issue whose T2 scope includes it, until
the issue that owns the step is fixed. It also defines what counts as failing: a result that does not
match the step's *Expected*, a step that runs no command, a step that prints a value its *Expected* states
without asserting it, and a result that varies between runs of the same build.

Two consequences for how a document is written:

- **A document that cannot be green until another issue lands stays red.** Its step asserts the correct
  behaviour, so it fails until the owning issue delivers it. It is never weakened to what the current
  build produces, and it carries nothing that excuses the step.
- **An intermittent step is made deterministic.** A step that can pass or fail on the same build is
  failing, and the document is changed until it reads the same on every run.

`AutomatedTestDocuments_CarryNoFullyGreenAfterHeader` and `AutomatedTestDocuments_NeverExcuseAFailingStep`
hold every document to this.

### Depending on content is not the same as depending on another test

Some tests need a database with content before they mean anything: the pagination contract needs rows
to page through, the masterdata reads need records to read. That is a legitimate precondition, and it
is not what the rule above forbids. What it forbids is *how* the precondition gets satisfied: by
whatever an earlier test happened to leave behind.

A precondition has exactly two honest resolutions, and a document states which one it uses:

1. **Guarantee it.** The test establishes the content itself, its own import, its own fixture, its own
   container. It then runs anywhere, in any order, including alone.
2. **Accept that it can be blocked.** If the content comes from the application's own import path, then
   a broken import blocks this test too, and it cannot run until that is fixed. Say so, and name what
   would block it, so a skipped run reads as a known consequence rather than an unexplained gap.

**Option 2 is why a prepared resource can be worth building.** A test whose precondition depends on a
feature that is currently broken is a test you lose exactly when you most want to run it, the
bundled-import path failing takes the endpoint tests down with it, even though the endpoints may be
perfectly fine. A fixture that does not go through that path keeps them runnable. That is a specific
feature this cannot otherwise be tested around, which is the bar the exception rule below sets.

**Prefer verification that needs no live environment.** A live test costs a container start, a human
to read the output, and a judgement call about whether the output was right. A test that runs in
`dotnet test` costs none of those and runs on every build, so anything provable in-process should be
proven there, leaving the live tier to cover only what genuinely cannot be reached without a real
container, volume or network.

This is not theoretical. Three checks have already made that move, and each got stronger for it:

- A `curl | grep` of the published OpenAPI spec became `OpenApiSpecEndpointTests`, which fetches
  `/openapi/v1.json` through the full pipeline and asserts the type via `JsonDocument`. The original
  command was wrong on its first outing: it assumed single-line JSON and matched nothing.
- A sixteen-minute wait proving the changelog database survived became
  `ChangelogDatabaseWiringTests`, asserting the DI registration is not an in-memory connection string.
  Instant, and it cannot pass for the wrong reason.
- #326's degraded-startup contract became `StartupResilienceTests`, which reaches the same states via
  `WebApplicationFactory` using deterministic sabotage.

**When a live test is written, ask what part of it needs to be live.** Often the answer is a smaller
part than the whole document, and the rest belongs in a unit or integration test that runs
continuously rather than once per release.

**Cover both the happy flow and the unhappy flow.** A test that only proves the good path proves half
a feature. What an operation does when its input is wrong, its precondition is absent, or its
dependency is unavailable is behaviour the application ships, and it is where the defects that reach
users actually live, a bare `400` where a `422` with a reason belongs, a write that silently matches
nothing, a page that 500s instead of degrading.

**A failure must be reproducible, or its consequences cannot be recorded.** This is why the unhappy
flow needs the same `Preconditions` and `Determinism` discipline as the happy one, and often more: an
error state reached by luck tells you nothing about what the application does in it. Pin how the
failure is provoked, then write down what it actually produces.

**The minimum expected consequence of any failure is a stable application.** Whatever else a wrong
input or a broken dependency causes, the process stays up, the surfaces stay reachable, and the
operator is told something they can act on. A test's unhappy flow states that outcome explicitly rather
than stopping at the error code. See the never-crash rule below, which is the same requirement stated
from the other side.

**The application must never crash.** The worst acceptable outcome of any startup problem is a
degraded UX plus an OpenAPI surface that still allows recovery. A test that provokes a startup problem
is therefore testing a *feature*, the degradation path, not merely reproducing a historical
incident. An unhandled exception, a container that exits, or a page returning 500 is a failure of that
feature regardless of what caused it.

**Wait for a condition, never for a duration.** A fixed `sleep` encodes a guess about how long a
machine takes, and it is wrong in both directions: too short and the test fails on a slower machine
for a reason that has nothing to do with what it verifies; too long and every run pays for the worst
case. Poll for the state the test actually depends on.

**`create` and `reenter` already wait**, so most documents never write a wait at all. These are for the
moments they cannot cover: after a `docker restart` or `docker start` a document issues itself.

Three canonical waits, because tests do not all wait for the same thing.

**Until the app is healthy**, the normal case:

```
dotnet script scripts/testing/http.csx -- --url http://localhost:PORT/api/v1/health --wait-for 200 --status
```

**Until a degraded app has settled**, where degrading is the expected outcome. A starting app answers
`503` too, with `status=starting`, so the wait is on the field, not the status code:

```
dotnet run --project tools/Quotinator.Tools.TestProbe -- wait-field --url http://localhost:PORT/api/v1/health --field status --in unhealthy,healthy --out C:\repos\Quotinator\.claude\temp\qt-example-out\health.json
```

**Until a log line appears**, for a container with no published port, where neither HTTP form is
available. No tool offers this yet: a document that needs it adds the option to TestProbe, tested,
before it is converted, rather than writing a shell loop.

**Both forms give up.** `http.csx --wait-timeout` defaults to 300 seconds and `wait-field --timeout` to
180, and a condition that never arrives exits non-zero, so a wrong expectation fails the step instead of
hanging the run.

A wait that is genuinely for elapsed time, a TTL expiring, a refresh interval passing, confirming a
container *stayed* dead rather than became ready, is not a readiness wait and keeps its `sleep`. It
must say so in `Determinism`, naming what the duration is measuring. An unexplained `sleep` is a
guess, and the rule above applies to it.

**This list only grows.** When a pass surfaces a new bug or edge case, add its verification here in
the same commit that fixes it.

**Refer to a test by what it verifies, never by its number.** Numbers are an index within a category
and shift when one is inserted. Cross-references between tests are links, not prose pointing at a
number.

**The same applies inside a document.** An `Expected output` bullet names the endpoint or the command it
describes, never "the first call", "the second one", or "the call above". A `Steps` section is several
code blocks holding many calls, so a positional reference makes the reader count them to
find out what is being claimed, and reads as a contradiction the moment neighbouring bullets state
different status codes for different endpoints. Found exactly that way: `200`, `404` and `202` listed
in consecutive bullets, correct for three separate endpoints, and unreadable as anything but a conflict
until each was named.

### Every test must be able to run unattended

**This folder is `automated-testing`, and a step that stops for a person is a defect in the test, not a
property of what it verifies** (developer direction, 2026-08-23). A run that needs someone watching
cannot be scheduled, cannot be repeated cheaply, and cannot be trusted to have been done the same way
twice.

Three shapes currently break this, and each has an answer:

- **"Visit this page and look at it."** Browser-driven checks are automatable, a driver can load the
  page, read the rendered DOM and capture the screenshot. `api-surface/04`'s Scalar spot-check,
  `notifications-and-changelog/01`'s rendered pages and Action-button flow, and
  `startup-and-degradation/05`'s three Blazor pages are all this shape.
- **"Read the response and see that X is there."** An assertion a human evaluates is one nothing
  records. Count it, match it, diff it, as `19` already does for its removed fields, precisely because
  reading an absence by eye cannot fail.
- **"Take a screenshot."** Worth keeping as evidence, but the *assertion* alongside it has to be
  machine-checkable, or the screenshot is the only record and nothing compares it to anything.
  `scripts/testing/capture-page.csx` is how a document does both in one call: it loads a URL in
  headless Edge, evaluates a committed page script (`--script-file`), writes what that returns
  (`--result-out`), and writes a PNG,
  so the assertion and the picture describe the same moment, and the picture comes from a line
  anyone can run again. A `{x, y, width, height}` return value crops the shot to that element.
  Images belong in `.claude/temp/`, never in a tracked folder.

**A step that genuinely cannot be automated is a finding, not an exemption**, say what blocks it, in
the document, so it reads as known rather than as an oversight.

#### Every step is a single command

**[ADR 010](../architecture-decisions/010-repository-is-csharp-only.md) governs this suite as it governs
the code.** The shell only dispatches commands; any logic beyond a single command invocation is C#. A
document step is therefore one invocation of an installed CLI (`docker`, `dotnet`, `git`) or of one of
this repository's own test tools: a `scripts/testing/*.csx` script or
[`tools/Quotinator.Tools.TestProbe`](../../tools/Quotinator.Tools.TestProbe/README.md). **No pipes,
here-strings, redirects, variables, loops or functions**, and code fences carry no shell tag, because
nothing in them depends on which shell runs them.

**Data passes between steps through files.** A command that reads something writes it out, and the next
command reads that file:

| Reads | Writes with | Asserted by |
|---|---|---|
| an HTTP response, [`http.csx`](../../scripts/testing/http.csx) | `--body-out <path>` | `TestProbe json --file <path>` |
| an HTTP response that is not JSON, such as an HTML page | `--body-out <path>` | `TestProbe file --expect-text <path> <regex>` or `--expect-no-text` |
| HTTP response headers | `--headers-out <path>` | `TestProbe json --file <path>` |
| a page, [`capture-page.csx`](../../scripts/testing/capture-page.csx) | `--result-out <path>` | `TestProbe json --file <path>` |
| a field reaching a value, `TestProbe wait-field` | `--out <path>` | `TestProbe json --file <path>` |

A page script is a committed file under [`scripts/testing/page-scripts/`](../../scripts/testing/page-scripts/),
passed with `capture-page.csx --script-file`, never a here-string. Output files go under `.claude/temp/`,
in a directory the document deletes in its first step and its cleanup.

**Assert on a property, never on matched text.** String-matching a response is where this suite's
instrument bugs came from: `grep -c` counts lines, not matches; a pattern misses a space against a
pretty-printed spec; a check for a case variant matches the correctly-cased row. `TestProbe json`
asserts on a parsed field, and `TestProbe log` counts occurrences, not lines.

**A comparison that ignores case is tested with both casings, and with a value that must not match** (developer
direction, 2026-10-31). Send the value upper-cased and lower-cased with `TestProbe url --upper-value` and
`--lower-value`, and read both answers. **Never assume how a value is stored:** a test reaches the data only through
the REST server, which may correct a value as it is read or filtered, so what a response shows says nothing about what
the database holds. Found live: `import-and-staged-actions/01` sent a lower-cased id because ids "are stored lowercase",
then an upper-cased one for the same reason, each proving one form and resting on an assumption.

**Wait for a condition, never a duration**, and give up rather than hang: `TestProbe wait-field` for a
field's value, `http.csx --wait-for` for a status code.

**Paths are absolute Windows paths, written out in full.** A POSIX-style path depended on Git Bash
rewriting it, and when that misfired a container silently bound a different directory.

**No JSON reaches a native process as an argument.** Windows PowerShell 5.1 dispatches every command,
and it strips the quotes from one on the way: `'{"quoteText":{"choice":"keep"}}'` arrives as
`{quoteText:{choice:keep}}`. SQL containing a double quote goes through
[`execute-sql.csx`](../../scripts/testing/execute-sql.csx)'s `--sql-file`; SQL with every string
single-quoted passes safely through `--sql`.

**Stage from the conflict fixture, never from a bundled file.** A bundled file restates content the seed
already stored, and since #373 that is an `Unchanged` no-op applied at once: `200`, nothing held for
review. Every document that uploaded `quotinator-curated.json` expecting `202` stopped running as written
for that reason (#411).

**A need with no tool option yet gets that option first, tested, in the work that converts the document**,
never a variable or a pipe in its place. Two were met that way:

- **A JSON request body** is a committed fixture, sent with `http.csx --json-file`.
- **A value from one response used in a later command**, an id in a URL, goes through `TestProbe url`, which
  writes the URL to a file for `http.csx --url-file`. A step reading `…/apply?batchId=<batchId>` could not run
  unattended, and capturing the value in a shell variable breaks the rule above.

A value a document genuinely cannot derive, one a *person* chooses, such as which of several rows to
corrupt, stays explicit, and the step says how to choose it.

---

## Environment profiles

**A test declares the environment it needs and establishes it. It never inherits one.**

This section exists because of a measured failure. The single file this folder replaces opened with a
*Baseline* section that started the container, published the port, set the admin key and let the
first boot seed: once, for every section after it. Read top to bottom that worked. Split into one
document per test it did not: 21 of 43 documents were left driving `localhost:8080` with nothing to
answer them, most sending an admin key nothing set.

A named profile a test *invokes* is not the same thing as a predecessor a test *follows*. It is the
first of the two honest resolutions above (guarantee the precondition), written once instead of
forty-three times.

### The three profiles

| Profile | What it establishes |
|---|---|
| **Fresh** | New volume, first boot, bundled seed, nothing else |
| **Constrained** | Fresh, then one deliberate defect: read-only root, dropped table, no writable path |
| **Upgraded** | A prior image ran against this volume first, then the current build |

**Content is a separate axis and stays the test's own responsibility.** A test needing a populated
database is Fresh plus an import step it already owns, not a fourth profile. Shared *setup* is what
these profiles provide; shared *content* is what the independence rule forbids, and the distinction is
the whole reason this is safe.

**Constrained is a layer, not a third base.** It is always applied *on top of* a base, usually Fresh,
sometimes Upgraded, when the defect is only reachable in a database that an older build wrote. A
document whose environment is both writes both, base first:

```markdown
**Environment:** Upgraded + Constrained
```

#### Fresh

**A profile is a recipe, not a shared instance.** Each test creates its own container and its own
volume, named after itself, and destroys both when it is done: two lines, with its own name and port:

```
dotnet script scripts/testing/test-env.csx -- create --name <name> --port <port>
```

```
dotnet script scripts/testing/test-env.csx -- destroy --name <name>
```

**The recipe lives in the script, not in forty-three copies of it.** Spelled out per document, changing
how a test environment is built (one more environment variable, a different readiness condition)
would mean editing every document that has one. The script is the single place that changes, and it
**echoes every `docker` command before running it**, so a reader following a document still sees
exactly what executed without opening it.

Options exist for the cases that genuinely differ, and a document passes only what makes it different:

| Option | For |
|---|---|
| `--env K=V` | An extra setting, repeatable: `--env Quotinator__LogRequests=true` |
| `--image <ref>` | A prior published release, for an Upgraded test |
| `--bind <dir>` | A directory instead of a named volume, where something outside the container must read or edit the database file |
| `--wait-listening` | A degraded scenario where `503` is the expected outcome, so waiting for healthy would hang |
| `--no-wait` | A container that should not be waited on before the next step |
| `--read-only` | A read-only root filesystem, for a test whose subject is what happens when the application cannot write |
| `--read-only-data` | `/data` itself mounted read-only: the case that degrades. On `create` the new volume has no key ring, so the application makes one in memory, and a browser that opens a page there leaves with a cookie the shared ring cannot read, as with `--own-keys`; on `reenter` it keeps the shared ring it was created with, mounted read-only |
| `--tmpfs-data <size>` | `/data` as a tmpfs with a hard ceiling, for provoking a full disk mid-write. Implies `--own-keys` |
| `--own-keys` | The container's own DataProtection key ring instead of the suite's shared one: only for a test whose subject is a cookie the running key ring cannot read |
| `--unset <K>` | Leaves one of the profile's own settings out, so the application's default decides; repeatable. Only for a test whose subject is that default: `--env` can override a pinned value, but only this makes it absent |

**Every container shares one DataProtection key ring by default**, a host folder at
`.claude/temp/qt-keys` mounted at `/data/keys`. The browser pane keeps its cookies from one test to the
next, and does not separate them by port or host name; with a key ring per container, the first page a
browser-driven test opened carried a cookie the new container could not read, and logged a
`CryptographicException` / `AntiforgeryValidationException` pair the test did not cause. See *Read the
log before the application stops* for what a test that wants that pair must do, and never delete the
folder: the next browser-driven test would log the pair once.

**`--port` itself is optional.** A container nothing connects to over HTTP (one waited on by its own
log line) publishes none, and omitting the flag is how a document says so. Requiring one would force
it to invent a number it never uses, which then contradicts its own `Determinism`.

**`create` starts from an empty volume; `reenter` runs the same recipe against data that is already
there.** A second startup, or an upgrade to a different `--image` over a database a prior one wrote,
uses `reenter`: the container is replaced, the data is not:

```
dotnet script scripts/testing/test-env.csx -- reenter --name <name> --port <port> --image quotinator:local
```

They are two commands rather than a flag on one because a step doing the second thing should say so.
That matters most with `--bind`, where the script cannot tell them apart anyway: a bind directory
belongs to the document, and neither command touches it.

**No document writes its own `docker run`.** Nine did, before `reenter` existed, and five of those nine
needed nothing more than `--bind` to begin with. Each carried a `MSYS_NO_PATHCONV=1` that existed only
because the block was bash, and that flag being *absent* once rewrote `-e Quotinator__DataDir=/data`
into `C:/Program Files/Git/data` and produced a false defect report.

**The admin key is `smoketest`**, set by the script. Documents use it literally rather than carrying a
`<your admin key>` placeholder for a reader to resolve.

**A bind directory is the document's to create and remove, and `--bind` is passed to `docker`
verbatim.** Three things resolve `/tmp/x` differently, measured on Docker Desktop for Windows
2026-08-23:

| Resolver | `/tmp/x` becomes |
|---|---|
| Docker Desktop `-v` | `C:\Users\<user>\AppData\Local\Temp\x` |
| .NET `Path.GetFullPath` | `C:\tmp\x`, a different directory, which does not exist |

Resolving the path inside the script would bind `C:\tmp\x`, and the test would then read an empty
database, which looks exactly like a passing check. That is also why a host-side `DbInspector` call
cannot read a bind-mounted database by its `/tmp/…` path: it is not that the path lives inside a VM, it
is that .NET roots it at the current drive.

**An absolute Windows path, written out in full, is the unambiguous form**, and it is what a document
uses: `--bind C:\repos\Quotinator\.claude\temp\qt-example` names one directory on one filesystem, with
nothing translating it on the way. The document creates and deletes it with `TestProbe file`.

**A document's paths name the main checkout, `C:\repos\Quotinator`.** When the run is in another checkout,
such as a git worktree, put that checkout's own root in its place everywhere it appears, and change nothing
else in the command. A run's files belong to the checkout it tests, so two checkouts running the same
document never write to the same folder.

**Building the image is the one genuinely shared step**, because it is the same image for every test
and rebuilding it per test would be absurd:

```
docker build -f docker/Dockerfile -t quotinator:local .
```

**Owning its own container is what makes a test independent, and it is not optional.** A suite sharing
one container is sequential by construction: every test inherits whatever the last one left, and the
only way to keep that honest is a restore step between each pair, which is coupling wearing a cleanup
label. With per-test containers there is nothing to restore, because there is nothing shared.

**In principle every test could then run at the same time.** In practice the machine will not have the
resources for all of them at once, but nothing in the suite's design prevents it, and running several
at a time is what makes an end-of-issue T2 pass quick rather than a serial slog. That is only true
while no two tests can reach each other's state, which is why the rule is a necessity rather than a
preference.

**A test's own port is derived from where the document lives**, so two tests can never collide and no
central allocation table has to be maintained:

```
18 <category ordinal> <test number>
```

| Category | Ports |
|---|---|
| `api-surface/` | `1810x` |
| `identity-and-casing/` | `1820x` |
| `database-lifecycle/` | `1830x` |
| `startup-and-degradation/` | `1840x` |
| `notifications-and-changelog/` | `1850x` |
| `import-and-staged-actions/` | `186xx` |

So `api-surface/02` publishes `18102:8080` and `import-and-staged-actions/14` publishes `18614:8080`.

**A document needing more than one container raises the leading `18` to `19`, then `20`**: never
appends a digit. `api-surface/03` runs two containers on `18103` and `19103`; `database-lifecycle/02`
runs three, on `18302`, `19302` and `20302`. Appending would produce a six-digit number, and **the
maximum TCP port is 65535**, so `181031` is not a port at all: `docker run -p 181031:8080` simply
fails. The highest number this scheme can reach is `20619`.

**The container port stays `8080`**: only the host side varies. A document mapping the ingress port
instead says so and why, as `database-lifecycle/02` does with `8099`.

**Fresh always builds from the working tree, never a published tag**: that is the point of running it
at all, and a published tag would test something already shipped. The milestone base image is the
*prior* side of Upgraded, not a substitute for this build.

**The database lives at `/data/quotinatordata.db` inside the container**, because the profile sets
`Quotinator__DataDir=/data` and mounts the volume there, matching how the Home Assistant add-on runs,
and giving snapshot/restore a volume to work with. A `docker cp` must target `/data/`, not
`/app/data/`, which holds only the image's bundled source files. Copy the `-wal` and `-shm` sidecars
alongside it, from a stopped container.

**Every profile pins `Quotinator__AutoPurgeBundledImportActions` explicitly, and Fresh pins it to the
application's own default, `true`.** Pinned rather than left unset, because it is the variable three
documents silently depend on: with purging on, the bundled batches' `Import_Action` rows are removed
straight after a successful seed, so a test concluding anything from an empty action list cannot tell
its own result apart from the purge.

**A test needing those rows to survive declares `false` as its own delta**: it does not get it from
the profile. A profile's job is to be what a user actually runs; a test needing something else says so
where a reader can see it. `database-lifecycle/02` already works this way, running one container on the
default and a second on `false` precisely to compare them.

**Every profile pins `Quotinator__AutoUpdateSources=false`: a test downloads nothing.** The refresh is
off by default since #424, and the profiles pin it anyway, so each states what it runs instead of relying
on a default that has already changed once. Turned on, every container fetches the upstream sources at
startup: each run then depends on GitHub being reachable, a refresh can overwrite the bundled files the
run is reading, and a cancelled or stalled download logs an exception the test never caused. A document
whose subject *is* source refresh declares `true` as its own delta.

**`--name` is mandatory**, on this and on every `docker run` in the suite. Without it, every later
`docker cp` and `docker logs` is written against a `<container>` placeholder no reader can resolve.

**Never `docker run` in the foreground ahead of later steps.** `docker run --rm` without `-d` holds the
terminal, and every command after it in the block is unreachable: the previous suite's own baseline
had this defect, which is part of why nothing after it could run.

#### Invoking a profile

The `Environment:` field names which recipe a test uses; the test's own first step instantiates it,
with its own container name, volume and port written out. That is deliberately not a link back to this
section: a document has to be runnable on its own, and a step saying "go and read the index" is not a
command.

**What this section prevents is drift in the *shape*, not duplication of the lines.** Every Fresh
container mounts a volume at `/data`, sets `DataDir`, pins the auto-purge default, runs detached with
`--name`, and waits on a readiness poll. A document departing from any of that says why, in
`Preconditions`, as a delta.

**A document needing more than the profile states the difference in `Preconditions`, as a delta**: an
extra environment variable, a second container, a base image other than the default. Two rules follow:

- **State only the difference.** "A running container with an admin key" is the profile's job, and
  repeating it is how a document ends up looking self-sufficient while establishing nothing.
- **A required environment variable is confirmed, not assumed.** A document requiring, say,
  `Quotinator__LogRequests=true` and then reading the log for request lines has no way to tell "the
  behaviour is broken" from "the variable was never set": absence looks identical either way. Assert
  something positive that proves the setting took effect before relying on it.

A document that runs several containers, an upgrade, a with-and-without comparison, names each after
itself and says which is which.

**Cleanup is the other half of owning your environment.** A test removes its own container and its own
volume, always. There is no "restore the profile for the next test", because no next test is looking at
it: that instruction only made sense while one container was shared, and it is the coupling this rule
removes.

#### Constrained

Fresh, then exactly one deliberate defect, named in `Determinism`. Two kinds, and they cost different
amounts:

- **A flag**: `--read-only`, an unwritable mount, a removed env var. Free and exactly reproducible;
  nothing to snapshot.
- **A state**: a dropped table, a corrupted file, a rolled-back version counter. Worth capturing as a
  database backup, because reconstructing it by hand is where irreproducibility creeps in.

#### Upgraded

Run the prior image against a fresh volume, let it finish its own first boot, stop it, then run the
current build against the same volume. Which prior image depends on what the test is about: the
milestone base image for "does this milestone's schema change upgrade cleanly", a published tag for
"does the upgrade our users will actually perform work".

The prior boot must be waited on by **the state the test is about**, never by a duration. A fixed wait
here has already let a defect through: a 45-second check read zero notifications and looked like proof
none were written, when seeding simply had not finished.

### Snapshot and restore

A group of tests sharing a profile should not pay for a rebuild and a reseed each. Capture the
environment once, restore it between tests.

**Image.** Tag the milestone's base image and save it once:

```
docker tag quotinator:local quotinator:m<N>-base
docker save -o .claude/temp/test-environments/quotinator-m<N>-base.tar quotinator:m<N>-base
```

Tests run against the pinned tag. A test that must rebuild, proving a bundled file ships inside the
image, for instance, builds its own throwaway tag and never overwrites the base. This is not
hypothetical tidiness: one document edits a bundled rule file, rebuilds `quotinator:local`, and never
rebuilds after reverting, leaving three sibling tests running a mutated image.

**Database.** Captured from a **stopped** container, with the `-wal` and `-shm` sidecars *if they are
still there*, or via SQLite's own `VACUUM INTO`. A copy taken from a running container can be torn
mid-write, and a torn copy fails as "no rows", indistinguishable from the assertion it was meant to
check.

**A clean `docker stop` usually leaves no sidecars to copy, and that is the healthy case.** SQLite
checkpoints the WAL back into the main file and removes both files when the last connection closes, so
`docker cp …db-wal` then fails with *"Could not find the file"*, which happened on every such copy
during #339's full run. The `.db` is complete precisely because the stop was clean. Two consequences:
the copy must not abort an unattended run, which is why every one of them in this suite ends `|| true`;
and **their absence is not evidence of a missing write**. Where they *do* exist, after a `docker rm
-f`, a crash, or a copy taken while the container runs, they are load-bearing and must be copied,
which is the case this rule was written for.

**`test-env.csx`'s `destroy` is not a clean stop.** It removes the container with `docker rm -f`, a
SIGKILL, so the sidecars survive it. A step that needs the database file complete on its own runs
`docker stop -t 15 <name>` first; `reenter` already does. Measured 2026-11-17 (#490, `backup/07`): the
clean stop exited `0` in under a second and left only the `.db`.

**Check or copy the file before anything else opens it.** A read-only open by DbInspector, after a clean
stop, left an empty `-wal` and a `-shm` behind (measured 2026-11-17; SQLite does not document what a
read-only open leaves). An empty `-wal` holds nothing, but a step that reads the version first and then
asserts no `-wal` is left fails on DbInspector's own file, which is how `backup/07`'s first run failed.
These are SQLite's own files and their life cycle is the engine's: see the Knowledgebase entry
[*Files named quotinatordata.db-wal and quotinatordata.db-shm appear beside the
database*](../knowledgebase/database-wal-and-shm-files-beside-the-database.md).

**Restore is unconditional between tests**, never "if the test dirtied something". The moment it is
conditional, inherited state is back with a better name.

**Ordering within a group is allowed. Ordering across groups is not**, and every group must be able to
start cold. Otherwise "run the Fresh group" quietly becomes the new Baseline section.

Backups live in `.claude/temp/test-environments/`, already gitignored, and deleted once the milestone
is published. Anything longer than a couple of commands becomes a `scripts/testing/` entry per
[ADR 010](../architecture-decisions/010-repository-is-csharp-only.md) rather than growing inside a
document.

### The milestone base image is also the migration fixture

Capture it at milestone start, and the upgrade tests stop depending on a published tag existing: the
base image *is* the version this milestone upgrades from, by definition. That also removes the staleness of
a hardcoded `ghcr.io/dutchjafo/quotinator:1.8.3`, which only ever tests one upgrade, and stops being the
interesting one at the next release.

**State the condition when the snapshot is taken.** It is the users' upgrade path only if the milestone
branched from the released tag. That is normally true here, and it is what makes the base image
legitimate rather than merely convenient.

### Users skip versions, so one prior version is not enough

**A milestone that adds or removes anything with a database dimension must leave behind a way to
produce a database exhibiting that state, so a later milestone can still prove the upgrade from it
works** (developer direction, 2026-08-25). Testing only *previous release to current* never exercises
a longer migration chain, and a user upgrading an add-on that has sat untouched for three releases is
running exactly that chain.

**Those databases are rebuilt from published image tags, not stored** (developer decision,
2026-08-25). The tag for a released version is already durable and already reproduces that version's
database exactly, so nothing is committed and nothing has to be kept in step with the schema by hand.
Committing fixtures was considered and rejected; for the record, a VACUUMed seeded database measures
about 4.0 MB, and about 416 KB with domain content stripped to schema and version rows.

So the Upgraded profile's prior image is chosen by what is being proven, and a document says which:

- **The milestone base image**: does this milestone's own schema change upgrade cleanly.
- **The previous published tag**: does the upgrade our users are about to perform work.
- **An older published tag**: does the chain still work for someone who skipped releases. A document
  covering a migration that transforms existing data needs this one, and names the versions it claims
  to cover rather than implying all of them.

**The boundary of this approach, stated now rather than discovered later.** A published tag can only
reproduce a version that was actually released and whose image is still pullable. **An unreleased
intermediate is reproduced the same way from its commit**: build that commit from its own tree, with its
own `docker/Dockerfile`, as a canary is built, and let it upgrade the database as a real installation's
build would.
[`notifications-and-changelog/03`](notifications-and-changelog/03-upgrade-from-an-intermediate-schema-version.md)
does this. **A database state is never written by hand to stand in for one a build produces**: the copy
claims to be that state, and anything the SQL leaves out makes the test about a database no installation
ever held. **If a tag a test depends on ever stops being pullable, that is the trigger to
revisit this decision, not a reason to quietly drop the test.**

**Downgrade is deliberately not covered yet** (developer direction, 2026-08-25). Migrations are
append-only, and an older build meeting a newer database is a handled degraded state rather than a
crash: `DatabaseInitializer` sets `SchemaVersionOvershootDetected`, and since #350 the application
degrades on it, explains itself through `/health` and a notification, and names the two routes out (a
Reset or a restore). What a rollback should actually guarantee becomes a real question the first time a
milestone removes a feature, and the process gets reviewed then, against that concrete case. Recorded
as a decision so a later reader does not read the absence as an oversight.

### Not adopted: reset-and-reseed as a cheaper restore

`POST /api/v1/admin/database/reset` followed by `POST /api/v1/admin/database/reseed` would avoid a
container restart entirely. It is not used yet, for a reason worth recording rather than rediscovering:
since #156 Reset is a full wipe that deliberately does **not** reseed, and whether the pair reproduces
a fresh first boot is unverified. Quote content should reproduce from deterministic ids, but audit
rows, notification rows, the two schema-version counters and `Import_Action` rows plausibly do not.
Prove that equivalence before the suite rests on it.

---

## Test outcomes feed the Knowledgebase

A test creates a specific circumstance on purpose and shows what it produces. That is exactly what a
Knowledgebase entry needs, with the cause established by construction rather than inferred from a log
line, and the remedy already exercised rather than reasoned about.

The `Observed effect` field is what captures it. #333 sweeps these documents alongside its sweep of
the application's own messages, and writes entries from what they record. No entry is written here.

**The unhappy flow is the richer source.** An entry answers *what happened, does it stop the app
working, and what do I do about it*, which is a description of a failure, not of a success. A test
that provokes a failure deliberately and records what an operator would see has already done the work
an entry needs; a happy-path-only test has nothing to contribute.

---

## Observed effects awaiting measurement

**32 of 92 documents describe their effect without having measured it.** Each row below names the
quantity its next run must read, so the measurement is a specific act rather than a vague intention to
look. A document leaves this list by recording `**Measured <date>**` in its own section, and
`TheAwaitingMeasurementList_MatchesTheUnmeasuredDocuments` fails if it does so while its row is still
here, which is what keeps the list from outliving the gap.

**This is the Knowledgebase's backlog, not a defect list.** Every document here is runnable and
asserts what it should; what is missing is a reading an entry can quote.

| Document | What its next run must measure |
|---|---|
| [api-surface/03-unicode-aware-search-toggle.md](api-surface/03-unicode-aware-search-toggle.md) | The `matching` figure each of the two containers returns for the same accented query |
| [api-surface/05-a-thrown-exception-is-logged.md](api-surface/05-a-thrown-exception-is-logged.md) | The `ERR` line the rejected upload writes, with its exception id |
| [identity-and-casing/01-canonicalize-explicit-ids-at-capture.md](identity-and-casing/01-canonicalize-explicit-ids-at-capture.md) | The id as echoed back, and what the container logs while resolving a file-authored explicit id |
| [identity-and-casing/02-quote-id-case-insensitive-lookup.md](identity-and-casing/02-quote-id-case-insensitive-lookup.md) | What the container logs while resolving either casing |
| [identity-and-casing/03-conversation-line-quote-id-fk-safety.md](identity-and-casing/03-conversation-line-quote-id-fk-safety.md) | The foreign-key violation count either side of the mismatched line |
| [identity-and-casing/04-read-time-presentation-of-string-typed-ids.md](identity-and-casing/04-read-time-presentation-of-string-typed-ids.md) | The `checked` field count each of the three reads inspects |
| [identity-and-casing/05-generic-repository-select-list-wrapping.md](identity-and-casing/05-generic-repository-select-list-wrapping.md) | The `items` and `checked` counts per generic-repository-backed endpoint |
| [import-and-staged-actions/02-two-phase-decide-apply-reversal.md](import-and-staged-actions/02-two-phase-decide-apply-reversal.md) | The preview's own count, and the rows the reversal restores |
| [import-and-staged-actions/03-batch-id-mode-alias.md](import-and-staged-actions/03-batch-id-mode-alias.md) | The staged state before the apply and after it |
| [import-and-staged-actions/04-discard.md](import-and-staged-actions/04-discard.md) | The action states either side of the discard, and the refusal body when it is refused |
| [import-and-staged-actions/05-reverse-and-resurrection.md](import-and-staged-actions/05-reverse-and-resurrection.md) | The `IsDeleted` flag either side of the resurrection |
| [import-and-staged-actions/07-stagedirection-soundcue-modify.md](import-and-staged-actions/07-stagedirection-soundcue-modify.md) | The stored `text` after each of the three imports |
| [import-and-staged-actions/08-person-modify-and-lowercase-id-reversal.md](import-and-staged-actions/08-person-modify-and-lowercase-id-reversal.md) | The stored `dateOfBirth` after each import, and the `IsDeleted` flip |
| [import-and-staged-actions/09-character-source-many-to-many-identity.md](import-and-staged-actions/09-character-source-many-to-many-identity.md) | The baseline link count, and the delta each import produces |
| [import-and-staged-actions/12-character-modify-and-explicit-id-on-add.md](import-and-staged-actions/12-character-modify-and-explicit-id-on-add.md) | The id stored for the explicit-uppercase Add, and the Source matched through a differently-cased title |
| [import-and-staged-actions/13-bulk-decide-via-file-export-import.md](import-and-staged-actions/13-bulk-decide-via-file-export-import.md) | The round trip's own row counts in both wire formats, and the malformed row's report |
| [import-and-staged-actions/21-reseed-preserves-existing-data.md](import-and-staged-actions/21-reseed-preserves-existing-data.md) | The quote count either side of each reseed, and the surviving batch list |
| [import-and-staged-actions/22-season-attached-quote-served-through-the-api.md](import-and-staged-actions/22-season-attached-quote-served-through-the-api.md) | The Season reference as served by the list, by `GET /{id}`, and by search |
| [import-and-staged-actions/23-complete-row-blocks-only-on-a-real-write.md](import-and-staged-actions/23-complete-row-blocks-only-on-a-real-write.md) | The action state and stored text after the reseed that writes nothing |
| [import-and-staged-actions/24-complete-row-still-blocks-a-real-write.md](import-and-staged-actions/24-complete-row-still-blocks-a-real-write.md) | The blocked action count and the stored text after the `Replace` rule |
| [import-and-staged-actions/25-an-already-reported-conflict-does-not-accumulate.md](import-and-staged-actions/25-an-already-reported-conflict-does-not-accumulate.md) | The unresolved count across the three seeds, and the `AlreadyReported` total |
| [import-and-staged-actions/26-a-new-conflict-is-still-staged.md](import-and-staged-actions/26-a-new-conflict-is-still-staged.md) | The outstanding conflict count before the declaration and after it |
| [import-and-staged-actions/27-orphaned-review-row-offers-only-dismiss.md](import-and-staged-actions/27-orphaned-review-row-offers-only-dismiss.md) | The controls the page offers, and the alert's state after the dismiss |
| [import-and-staged-actions/28-review-throws-nothing.md](import-and-staged-actions/28-review-throws-nothing.md) | The exception line count before the reads and after them |
| [import-and-staged-actions/29-a-case-only-change-is-shown-for-review.md](import-and-staged-actions/29-a-case-only-change-is-shown-for-review.md) | The refusal body, and the text stored after taking the incoming value |
| [import-and-staged-actions/30-deciding-an-add-answers-an-outcome.md](import-and-staged-actions/30-deciding-an-add-answers-an-outcome.md) | The held reason each Add reports, and each refusal body |
| [import-and-staged-actions/31-bundled-files-match-their-converters.md](import-and-staged-actions/31-bundled-files-match-their-converters.md) | Each bundled file compared with what its converter produces, once #400 gives the step a command |
| [notifications-and-changelog/02-notification-metadata-and-provenance.md](notifications-and-changelog/02-notification-metadata-and-provenance.md) | The stored payload and its provenance, as read, with the date of the reading |
| [notifications-and-changelog/05-legacy-notification-provenance.md](notifications-and-changelog/05-legacy-notification-provenance.md) | The order of the version-history rows, and the fresh database's absence of a released row |
| [notifications-and-changelog/08-notification-text-resolves-per-language.md](notifications-and-changelog/08-notification-text-resolves-per-language.md) | The text each language returns for the same notification |
| [notifications-and-changelog/11-clean-reseed-confirmation.md](notifications-and-changelog/11-clean-reseed-confirmation.md) | The confirmation count per file, and the breakdown's own totals against its parts |
| [notifications-and-changelog/12-running-action-state.md](notifications-and-changelog/12-running-action-state.md) | The badge text and the control set while the action runs, and the quote count after an interrupted run |---

## Where things live

Test documents sit in a category subfolder, numbered per category with a stable slug,
`api-surface/02-pagination-contract.md`. Numbering restarts in each folder, so a new test appends to
its own category and disturbs nothing else.

Fixture files, seed data, and expected-output samples a test needs go in a subfolder beside its
document. Executable scripts go to `scripts/testing/`, per
[ADR 010](../architecture-decisions/010-repository-is-csharp-only.md), never inline in the document,
never beside it.

The tools this suite runs on:

| Tool | What it is for |
|---|---|
| [`test-env.csx`](../../scripts/testing/test-env.csx) | Create, re-enter and destroy a test's own container and volume |
| [`http.csx`](../../scripts/testing/http.csx) | One HTTP call: upload a file, expect a status, wait for one, write the body (`--body-out`) or the headers (`--headers-out`) to a file |
| [`startup-health-watch.csx`](../../scripts/testing/startup-health-watch.csx) | Watches `/api/v1/health` from container start for [`startup-and-degradation/03`](startup-and-degradation/03-startup-wait-page.md): no answer only before the first, then only `503` *starting* or `200` *healthy*, until `200` within a limit; writes what it saw as a JSON record |
| [`capture-page.csx`](../../scripts/testing/capture-page.csx) | Load a page headless, run a committed page script (`--script-file`), write its result (`--result-out`) and a PNG |
| [`TestProbe`](../../tools/Quotinator.Tools.TestProbe/README.md) | Every assertion and set-up step between commands: wait for a field, assert on JSON from a file, set up and check files, count a container's log, damage a database file through its documented format |
| [`SourceServer`](../../tools/Quotinator.Tools.SourceServer/README.md) | A source server a test controls, so the source refresh is tested without GitHub: up or down by container state, a chosen error status or an unusable body, and a record of what it received. Its README's *Using it from a T2 document* sets out how a document starts it, waits for it and reads it |
| [`execute-sql.csx`](../../scripts/testing/execute-sql.csx) | Run SQL against a database file, to break or repair it from the host side |
| [`sqlite-storage-probe.csx`](../../scripts/testing/sqlite-storage-probe.csx) | Measure what SQLite reports about a file's storage |
| [`corrupt-csv-cell.csx`](../../scripts/testing/corrupt-csv-cell.csx) | Damage one cell of an exported CSV, so a re-import has something to reject |

---

## The tests

### `api-surface/`

| # | Test | Smoke |
|---|---|---|
| 01 | [Baseline: health, version, random and search](api-surface/01-baseline.md) | yes |
| 02 | [The pagination contract holds live on every paginated endpoint](api-surface/02-pagination-contract.md) | yes |
| 03 | [The Unicode-aware search flag reaches the running app](api-surface/03-unicode-aware-search-toggle.md) | no |
| 04 | [Endpoint names and summaries follow the standard](api-surface/04-endpoint-naming-and-operation-ids.md) | no |
| 05 | [A thrown exception is logged where the app actually runs](api-surface/05-a-thrown-exception-is-logged.md) | no |
| 06 | [A cookie from another key ring is replaced on the first page](api-surface/06-a-cookie-from-another-key-ring-is-replaced.md) | no |

### `identity-and-casing/`

| # | Test | Smoke |
|---|---|---|
| 01 | [A file-authored explicit id is canonicalized at capture](identity-and-casing/01-canonicalize-explicit-ids-at-capture.md) | no |
| 02 | [A quote resolves by id in either casing](identity-and-casing/02-quote-id-case-insensitive-lookup.md) | no |
| 03 | [A conversation line in the wrong casing does not violate the foreign key](identity-and-casing/03-conversation-line-quote-id-fk-safety.md) | no |
| 04 | [String-typed id fields render canonically over HTTP](identity-and-casing/04-read-time-presentation-of-string-typed-ids.md) | no |
| 05 | [Generic-repository endpoints return correct data and lowercase ids](identity-and-casing/05-generic-repository-select-list-wrapping.md) | no |

### `database-lifecycle/`

| # | Test | Smoke |
|---|---|---|
| 01 | [Captured source files reconstruct byte-for-byte](database-lifecycle/01-file-resource-capture-and-reconstruction.md) | no |
| 02 | [Audit export, date-range discovery, and conflict-data auto-purge](database-lifecycle/02-audit-export-and-conflict-data-purge.md) | no |
| 03 | [Reset wipes the entire database and does not reseed](database-lifecycle/03-reset-is-a-full-wipe.md) | yes |
| 04 | [A database is complete for its schema version, fresh or upgraded, and an extra object is reported](database-lifecycle/04-a-database-is-complete-for-its-schema-version.md) | no |
| 05 | [`/version`'s content counts follow what a seed, an import and a Reset did](database-lifecycle/05-version-counts-follow-the-content.md) | no |

### `startup-and-degradation/`

| # | Test | Smoke |
|---|---|---|
| 01 | [Backup gating, degraded startup, and Reset recovery](startup-and-degradation/01-seeding-backup-degraded-startup-and-reset-recovery.md) | yes |
| 02 | [Startup backs up only when there is real work](startup-and-degradation/02-startup-backup-gating-and-storage-budget.md) | no |
| 03 | [Kestrel serves a wait page during initialisation](startup-and-degradation/03-startup-wait-page.md) | yes |
| 04 | [Migration replay under restricted write](startup-and-degradation/04-migration-replay-under-restricted-write.md) | no |
| 05 | [Degraded pages survive an unwritable data directory with a migration pending](startup-and-degradation/05-degraded-pages-survive-a-migration-failure.md) | yes |
| 06 | [A recorded schema version ahead of the build degrades and says why](startup-and-degradation/06-schema-version-ahead-of-the-application.md) | yes |
| 07 | [The source refresh is off unless it is turned on, and still works when it is](startup-and-degradation/07-the-source-refresh-is-off-unless-turned-on.md) | no |
| 08 | [A database that is not a database degrades instead of crashing](startup-and-degradation/08-a-database-that-is-not-a-database-degrades-instead-of-crashing.md) | yes |
| 09 | [A truncated database degrades instead of crashing](startup-and-degradation/09-a-truncated-database-degrades-instead-of-crashing.md) | yes |
| 10 | [A data directory that cannot be created degrades instead of crashing](startup-and-degradation/10-a-data-directory-that-cannot-be-created-degrades-instead-of-crashing.md) | yes |
| 11 | [A keys directory that cannot be created degrades instead of crashing](startup-and-degradation/11-a-keys-directory-that-cannot-be-created-degrades-instead-of-crashing.md) | yes |
| 12 | [A migration refused for want of a backup degrades instead of crashing](startup-and-degradation/12-a-migration-refused-for-want-of-a-backup-degrades-instead-of-crashing.md) | yes |
| 13 | [A keys directory that cannot be written degrades instead of crashing](startup-and-degradation/13-a-keys-directory-that-cannot-be-written-degrades-instead-of-crashing.md) | yes |
| 14 | [A schema that does not match its version degrades and names what is wrong](startup-and-degradation/14-a-schema-that-does-not-match-its-version-degrades-and-names-it.md) | yes |
| 15 | [A database whose index disagrees with its table degrades, and a Reset recovers](startup-and-degradation/15-a-database-with-a-broken-index-degrades-and-a-reset-recovers.md) | yes |
| 16 | [With a fast startup check, a broken index starts healthy and is still reported](startup-and-degradation/16-with-a-fast-startup-check-a-broken-index-starts-healthy-and-is-still-reported.md) | no |

### `backup/`

The safety backup every migration, seed and Reset takes first. It has its own category rather than
sitting inside `startup-and-degradation/` because it is a feature in its own right (developer decision,
2026-08-28): startup is one caller among several, and the ways a backup can fail, five of them, with
five different remedies, are the subject here rather than a detail of somebody else's scenario. There
is deliberate overlap at the edges: a read-only data directory appears in both categories, answering a
different question in each.

| # | Test | Smoke |
|---|---|---|
| 01 | [A reset sets aside a database it cannot read, and rebuilds it](backup/01-a-reset-sets-aside-a-database-it-cannot-read.md) | no |
| 02 | [A reset sets aside a truncated database, not only an unrecognisable one](backup/02-a-reset-sets-aside-a-truncated-database.md) | no |
| 03 | [Refuses a reset when its volume has no room for a backup](backup/03-refuses-a-reset-when-the-disk-fills-during-the-backup.md) | no |
| 04 | [Refuses a reset when the backup folder cannot be written](backup/04-refuses-a-reset-when-the-backup-folder-cannot-be-written.md) | no |
| 05 | [A full backups folder is resolvable from inside the application](backup/05-a-full-quota-is-resolvable-from-inside-the-application.md) | no |
| 06 | [A startup that cannot take a backup loads nothing, and offers only the options that can run](backup/06-a-startup-that-cannot-take-a-backup-loads-nothing.md) | no |
| 07 | [A migration that cannot take a backup leaves the database unmigrated, says why, and can be resumed](backup/07-a-migration-that-cannot-take-a-backup-leaves-the-database-unmigrated.md) | no |
| 08 | [Backups continue from the reserve, with a warning, until the ceiling refuses one](backup/08-backups-continue-from-the-reserve-until-the-ceiling-refuses-one.md) | no |
| 09 | [A reset of an unreadable database refuses when the data directory cannot be written](backup/09-a-reset-of-an-unreadable-database-refuses-when-the-data-directory-cannot-be-written.md) | no |
| 10 | [A reset with the override proceeds when no backup can be taken](backup/10-a-reset-with-the-override-proceeds-when-no-backup-can-be-taken.md) | no |

### `notifications-and-changelog/`

| # | Test | Smoke |
|---|---|---|
| 01 | [Notifications list, dismiss, render, and drive their action](notifications-and-changelog/01-notification-system.md) | yes |
| 02 | [Notification metadata, provenance, and the released-database migration path](notifications-and-changelog/02-notification-metadata-and-provenance.md) | no |
| 03 | [Upgrading from an intermediate schema version](notifications-and-changelog/03-upgrade-from-an-intermediate-schema-version.md) | no |
| 04 | [Upgrading enriches the legacy notification rather than duplicating it](notifications-and-changelog/04-upgrade-does-not-duplicate-the-legacy-notification.md) | no |
| 05 | [The legacy notification gains provenance](notifications-and-changelog/05-legacy-notification-provenance.md) | no |
| 06 | [A what's-new row predating release state is backfilled](notifications-and-changelog/06-whats-new-row-predating-release-state.md) | no |
| 07 | [The changelog lives in its own on-disk database and survives a restart](notifications-and-changelog/07-changelog-served-from-its-own-database.md) | yes |
| 08 | [A notification's title and body resolve to the requested language](notifications-and-changelog/08-notification-text-resolves-per-language.md) | no |
| 09 | [Upgrading translates the notification a released build already wrote](notifications-and-changelog/09-upgrade-translates-the-shipped-announcement.md) | no |
| 10 | [A reset recommends a reseed, and running it resolves the condition](notifications-and-changelog/10-reseed-recommendation-and-action.md) | no |
| 11 | [A reseed confirms each file that applied cleanly, once per result](notifications-and-changelog/11-clean-reseed-confirmation.md) | no |
| 12 | [A running notification action says so, and cannot be started twice](notifications-and-changelog/12-running-action-state.md) | no |
| 13 | [A notification renders its title and body as separate things, and keeps its line breaks](notifications-and-changelog/13-notification-layout.md) | no |
| 14 | [Every notification kind is produced by its own trigger and renders what its layout promises](notifications-and-changelog/14-every-kind-renders-what-its-layout-promises.md) | no |
| 15 | [A database created from scratch says so, and a routine restart does not say it again](notifications-and-changelog/15-a-created-database-says-so.md) | no |
| 16 | [Each applied migration says what it did, one notification per migration](notifications-and-changelog/16-each-applied-migration-says-what-it-did.md) | no |

### `import-and-staged-actions/`

| # | Test | Smoke |
|---|---|---|
| 01 | [The staged review → decide → apply workflow](import-and-staged-actions/01-staged-action-review-workflow.md) | yes |
| 02 | [A batch applied through the staged flow can be reversed](import-and-staged-actions/02-two-phase-decide-apply-reversal.md) | no |
| 03 | [`POST /import?batchId=` applies an already-staged batch](import-and-staged-actions/03-batch-id-mode-alias.md) | no |
| 04 | [Discarding a staged batch discards what awaits a decision, keeps its no-ops, and applies nothing](import-and-staged-actions/04-discard.md) | no |
| 05 | [Reversing an applied batch, and re-import resurrection](import-and-staged-actions/05-reverse-and-resurrection.md) | no |
| 06 | [A bodyless import request is rejected with an actionable message](import-and-staged-actions/06-bodyless-request-validation.md) | no |
| 07 | [StageDirection and SoundCue Modify, and Complete blocking](import-and-staged-actions/07-stagedirection-soundcue-modify.md) | no |
| 08 | [Person Modify, Complete blocking, and mixed-case id reversal](import-and-staged-actions/08-person-modify-and-lowercase-id-reversal.md) | no |
| 09 | [Character↔Source links stay per-Source](import-and-staged-actions/09-character-source-many-to-many-identity.md) | no |
| 10 | [A Source discovered from a quote carries that quote's date](import-and-staged-actions/10-source-date-from-resolving-quote.md) | no |
| 11 | [A missing `batchId` is rejected with the right message](import-and-staged-actions/11-batch-id-validation.md) | no |
| 12 | [Character Modify, explicit ids on Add, case-insensitive Source matching](import-and-staged-actions/12-character-modify-and-explicit-id-on-add.md) | no |
| 13 | [Bulk-deciding a batch via file export and re-import](import-and-staged-actions/13-bulk-decide-via-file-export-import.md) | no |
| 14 | [A fresh seed resolves every bundled file with nothing left pending](import-and-staged-actions/14-fresh-seed-produces-zero-pending-actions.md) | yes |
| 15 | [The rule lookup reads the file's live content](import-and-staged-actions/15-rule-file-live-read-proof.md) | no |
| 16 | [A reseed of the bundled files finds no stale conflict rule, and says it looked](import-and-staged-actions/16-conflict-rule-staleness.md) | no |
| 17 | [A seed and a reseed of the bundled files find no stale alias, and say they looked](import-and-staged-actions/17-source-alias-staleness.md) | no |
| 18 | [Rule-file override endpoints and alias candidates](import-and-staged-actions/18-rule-file-override-endpoints.md) | no |
| 19 | [Every seed and import surface reports per-file counts](import-and-staged-actions/19-per-file-import-report.md) | yes |
| 20 | [A file left awaiting review raises an alert, and resolving it retires the alert](import-and-staged-actions/20-pending-review-alert.md) | no |
| 21 | [A reseed imports the designated files and deletes nothing](import-and-staged-actions/21-reseed-preserves-existing-data.md) | no |
| 22 | [A season-attached quote is served correctly through a real container](import-and-staged-actions/22-season-attached-quote-served-through-the-api.md) | no |
| 23 | [A `Complete` row is not blocked when the resolution writes nothing](import-and-staged-actions/23-complete-row-blocks-only-on-a-real-write.md) | no |
| 24 | [A `Complete` row still blocks when a rule resolves to a different value](import-and-staged-actions/24-complete-row-still-blocks-a-real-write.md) | no |
| 25 | [An already-reported conflict does not stage a duplicate on every reseed](import-and-staged-actions/25-an-already-reported-conflict-does-not-accumulate.md) | no |
| 26 | [A conflict seen for the first time is still staged on a later reseed](import-and-staged-actions/26-a-new-conflict-is-still-staged.md) | no |
| 27 | [A review row whose batch is gone offers only dismiss, and its alert says the action is no longer possible](import-and-staged-actions/27-orphaned-review-row-offers-only-dismiss.md) | no |
| 28 | [Reviewing conflicted import actions throws nothing](import-and-staged-actions/28-review-throws-nothing.md) | no |
| 29 | [A case-only change is shown for review, and needs a decision](import-and-staged-actions/29-a-case-only-change-is-shown-for-review.md) | no |
| 30 | [Deciding an import Add answers an outcome, never a server error](import-and-staged-actions/30-deciding-an-add-answers-an-outcome.md) | no |
| 31 | [Each bundled file still matches what its own converter produces](import-and-staged-actions/31-bundled-files-match-their-converters.md) | no |
| 32 | [A first-boot seed reports what it loaded](import-and-staged-actions/32-a-first-boot-seed-reports-what-it-loaded.md) | yes |
| 33 | [A conflict rule whose recorded value is out of date stages Stale, and one that still holds is applied](import-and-staged-actions/33-an-out-of-date-conflict-rule-stages-stale.md) | no |
| 34 | [An alias whose Source has been renamed stages Stale, and an alias that still holds is applied](import-and-staged-actions/34-an-alias-to-a-renamed-source-stages-stale.md) | no |

---

## Where the previous suite's sections went

Until #339 this suite was one file, `docs/smoke-tests.md`, whose tests were numbered `1` to `44`. Plan
docs, issue comments and code comments written before the split refer to those numbers, and this table
is what resolves them. It is a permanent key, not a migration aid: those references are historical
records and are not going to stop existing.

| Old | Now |
|---|---|
| 1 | [api-surface/01-baseline.md](api-surface/01-baseline.md) |
| 2 | [import-and-staged-actions/01-staged-action-review-workflow.md](import-and-staged-actions/01-staged-action-review-workflow.md) |
| 3 | [import-and-staged-actions/02-two-phase-decide-apply-reversal.md](import-and-staged-actions/02-two-phase-decide-apply-reversal.md) |
| 4 | [import-and-staged-actions/03-batch-id-mode-alias.md](import-and-staged-actions/03-batch-id-mode-alias.md) |
| 5 | [import-and-staged-actions/04-discard.md](import-and-staged-actions/04-discard.md) |
| 6 | [import-and-staged-actions/05-reverse-and-resurrection.md](import-and-staged-actions/05-reverse-and-resurrection.md) |
| 7 | [import-and-staged-actions/06-bodyless-request-validation.md](import-and-staged-actions/06-bodyless-request-validation.md) |
| 8 | [import-and-staged-actions/07-stagedirection-soundcue-modify.md](import-and-staged-actions/07-stagedirection-soundcue-modify.md) |
| 9 | [import-and-staged-actions/08-person-modify-and-lowercase-id-reversal.md](import-and-staged-actions/08-person-modify-and-lowercase-id-reversal.md) |
| 10 | [import-and-staged-actions/09-character-source-many-to-many-identity.md](import-and-staged-actions/09-character-source-many-to-many-identity.md) |
| 11 | [import-and-staged-actions/10-source-date-from-resolving-quote.md](import-and-staged-actions/10-source-date-from-resolving-quote.md) |
| 12 | [identity-and-casing/01-canonicalize-explicit-ids-at-capture.md](identity-and-casing/01-canonicalize-explicit-ids-at-capture.md) |
| 13 | [api-surface/02-pagination-contract.md](api-surface/02-pagination-contract.md) |
| 14 | [identity-and-casing/02-quote-id-case-insensitive-lookup.md](identity-and-casing/02-quote-id-case-insensitive-lookup.md) |
| 15 | [identity-and-casing/03-conversation-line-quote-id-fk-safety.md](identity-and-casing/03-conversation-line-quote-id-fk-safety.md) |
| 16 | Folded into [identity-and-casing/02](identity-and-casing/02-quote-id-case-insensitive-lookup.md), since it was an explanatory note, not a test |
| 17 | [identity-and-casing/04-read-time-presentation-of-string-typed-ids.md](identity-and-casing/04-read-time-presentation-of-string-typed-ids.md) |
| 18 | [identity-and-casing/05-generic-repository-select-list-wrapping.md](identity-and-casing/05-generic-repository-select-list-wrapping.md) |
| 19 | [import-and-staged-actions/11-batch-id-validation.md](import-and-staged-actions/11-batch-id-validation.md) |
| 20 | [import-and-staged-actions/12-character-modify-and-explicit-id-on-add.md](import-and-staged-actions/12-character-modify-and-explicit-id-on-add.md) |
| 21 | [import-and-staged-actions/13-bulk-decide-via-file-export-import.md](import-and-staged-actions/13-bulk-decide-via-file-export-import.md) |
| 22 | [import-and-staged-actions/14-fresh-seed-produces-zero-pending-actions.md](import-and-staged-actions/14-fresh-seed-produces-zero-pending-actions.md) |
| 23 | [import-and-staged-actions/15-rule-file-live-read-proof.md](import-and-staged-actions/15-rule-file-live-read-proof.md) |
| 24 | [import-and-staged-actions/16-conflict-rule-staleness.md](import-and-staged-actions/16-conflict-rule-staleness.md) |
| 25 | [import-and-staged-actions/17-source-alias-staleness.md](import-and-staged-actions/17-source-alias-staleness.md) |
| 26 | [import-and-staged-actions/18-rule-file-override-endpoints.md](import-and-staged-actions/18-rule-file-override-endpoints.md) |
| 27 | [import-and-staged-actions/19-per-file-import-report.md](import-and-staged-actions/19-per-file-import-report.md) |
| 28 | [api-surface/03-unicode-aware-search-toggle.md](api-surface/03-unicode-aware-search-toggle.md) |
| 29 | [startup-and-degradation/01-seeding-backup-degraded-startup-and-reset-recovery.md](startup-and-degradation/01-seeding-backup-degraded-startup-and-reset-recovery.md) |
| 30 | [database-lifecycle/01-file-resource-capture-and-reconstruction.md](database-lifecycle/01-file-resource-capture-and-reconstruction.md) |
| 31 | [database-lifecycle/02-audit-export-and-conflict-data-purge.md](database-lifecycle/02-audit-export-and-conflict-data-purge.md) |
| 32 | [database-lifecycle/03-reset-is-a-full-wipe.md](database-lifecycle/03-reset-is-a-full-wipe.md) |
| 33 | [notifications-and-changelog/01-notification-system.md](notifications-and-changelog/01-notification-system.md) |
| 34 | [api-surface/04-endpoint-naming-and-operation-ids.md](api-surface/04-endpoint-naming-and-operation-ids.md) |
| 35 | [startup-and-degradation/02-startup-backup-gating-and-storage-budget.md](startup-and-degradation/02-startup-backup-gating-and-storage-budget.md) |
| 36 | [startup-and-degradation/03-startup-wait-page.md](startup-and-degradation/03-startup-wait-page.md) |
| 37 | [startup-and-degradation/04-migration-replay-under-restricted-write.md](startup-and-degradation/04-migration-replay-under-restricted-write.md) |
| 38 | [startup-and-degradation/05-degraded-pages-survive-a-migration-failure.md](startup-and-degradation/05-degraded-pages-survive-a-migration-failure.md) |
| 39 | [notifications-and-changelog/02-notification-metadata-and-provenance.md](notifications-and-changelog/02-notification-metadata-and-provenance.md) |
| 40 | [notifications-and-changelog/03-upgrade-from-an-intermediate-schema-version.md](notifications-and-changelog/03-upgrade-from-an-intermediate-schema-version.md) |
| 41 | [notifications-and-changelog/04-upgrade-does-not-duplicate-the-legacy-notification.md](notifications-and-changelog/04-upgrade-does-not-duplicate-the-legacy-notification.md) |
| 42 | [notifications-and-changelog/05-legacy-notification-provenance.md](notifications-and-changelog/05-legacy-notification-provenance.md) |
| 43 | [notifications-and-changelog/06-whats-new-row-predating-release-state.md](notifications-and-changelog/06-whats-new-row-predating-release-state.md) |
| 44 | [notifications-and-changelog/07-changelog-served-from-its-own-database.md](notifications-and-changelog/07-changelog-served-from-its-own-database.md) |

**This table does not license numbering a test again.** Refer to a test by what it verifies; the
numbers here exist only to resolve references written before the split.

---

## Document template

Every test document follows this shape.

The sample below is written as a four-backtick block because it carries a fence of its own. Three
backticks would be ended by that inner fence's own closing line, since a closing fence cannot carry a
language, which is both the CommonMark rule and how the block renders here. Do not shorten it.

````markdown
# <What this verifies>

**Smoke:** yes | no
**Environment:** Fresh | Constrained | Upgraded
**Deterministic:** yes | no
**Traces to:** #NNN[, #NNN]

## Preconditions

The exact state the setup must reach before any assertion below means anything, and how that state is
confirmed, not inferred from the recipe having been followed.

The named profile covers the environment. This field states only what is true *beyond* it, the
content this test imports for itself, the defect it introduces, the prior version it upgrades from.
A document that needs nothing beyond its profile says so.

## Determinism

Every variable the outcome depends on, and how each is pinned. A document whose `Deterministic:` field
says `no` states here what varies, and why it cannot be pinned.

## Explicitly not covered here   ← only when it applies

What this document deliberately does not cover, and where that coverage lives instead: a unit test
that already proves it, the issue that owns it, or a path with nothing observable in a running
container.

## Steps

### 1. <what this step does>

```
<one command per line, no shell constructs>
```

**Expected:** <what a pass looks like, precisely enough to check>.
**On failure:** <what a wrong result here means, and stop: do not run step 2>.

### 2. <the next step>

…and so on, the happy flow and the unhappy flow, not one of them.

## Observed effect

What this circumstance actually produces: the log lines, health response, UI state and messages an
operator would see. Distinct from the per-step expectations, which state only what must be true for a
pass.

A measured effect opens with `**Measured YYYY-MM-DD**` and the build it was read against. That one
spelling, not `Captured`, `Live-verified`, `Executed` or `Re-measured`: a guard reads this field, and
seven synonyms are seven things for it to miss. An effect stated without having been measured is
listed under *Observed effects awaiting measurement* below, naming the quantity its next run must
read.

## Canary

How this document is proven able to fail: a build from the commit before the issue in `Traces to`,
run against these same steps, naming which step reads what on that build. Or, where no pre-fix build
applies, the positive control this run produces for itself. Where the canary has been run, the
reading it produced, named against the commit it ran on. Never this document's own pass or fail.

## Cleanup

How to return the machine to a clean state.
````

**Each step carries its own expected result, and a failed step stops the run** (developer direction,
2026-08-23). A single `Expected output` section at the end has three faults this shape removes:

- **Feedback arrives too late.** A run that went wrong at step 2 is discovered at step 9, after seven
  more commands have written state on top of the failure, and the operator now has to work out which
  observations are still meaningful.
- **It invites finishing a test that has already failed.** Naming the consequence at the step is what
  makes stopping the obvious action rather than a judgement call.
- **It forces positional references.** With expectations pooled at the end, they get written as "the
  first call", "the second one", and the reader has to count invocations across several code
  blocks to find out what is being claimed. Found live: `200`, `404` and `202` in consecutive bullets,
  each correct for a different endpoint, unreadable as anything but a contradiction. An expectation
  written beside its command cannot have this problem.

**`On failure:` is not required on every step**: only where a wrong result means something a reader
would otherwise misread: a precondition that did not take effect, a setup that silently did nothing, an
error that looks like the assertion it was meant to test. It says what the failure means and stops; it
never names a failure as known and tells the reader to carry on
([ADR 029](../architecture-decisions/029-a-failing-t2-step-blocks-the-issue.md)).

**Cross-cutting commentary about an expectation's shape belongs in `Determinism`, not beside a step.**
"Never assert a total here", "this count moves with the dataset", "assert the relationship rather than
the figure": these explain what the outcome depends on, which is exactly what `Determinism` is for.
Keep the per-step expectation to what a pass looks like.

**`Preconditions` and `Determinism` are the two fields that exist because of a specific failure.** Two
sections of the file this folder replaces carried identical setup and asserted opposite outcomes, one
that the app stayed healthy, one that it degraded, and neither confirmed it had reached its own
premise. The one asserting degradation could never have passed. It went unnoticed because each section
described its setup in prose, in a single file nobody read end to end.

A test whose `Preconditions` cannot be confirmed, or whose `Determinism` cannot be pinned, is a finding
about the test. Report it rather than writing the document anyway.

**`Canary` is required of every document, and it carries a procedure, plus the reading a canary run
produced where one has been run.**
[`testing-policy.md`](../testing-policy.md)'s *A feature is covered when both outcomes, both extremes,
and a canary exist* requires one of every T2 document, and until this section existed the template had
nowhere to put it: twelve documents improvised one under eleven different headings, five of them
carrying the issue number in the heading itself, and placed variously before and after
`Observed effect`. A field the policy requires and the template omits does not go unwritten, it goes
written eleven ways.

Two forms, and the section says which one applies:

- **A pre-fix build**, where the document traces to a specific fix. The commit before that issue's
  first commit, built under a distinct tag per `testing-policy.md`'s *Red first applies to automated
  tests*, with the reading each relevant step gives against it.
- **A positive control inside the run**, where no pre-fix build applies: a baseline or contract
  document whose subject predates this suite, or one whose pre-fix build the current `test-env.csx`
  cannot run. The control is whatever makes a step that could report nothing report something,
  produced by the test itself.

**A document whose canary has never been run still states the canary it needs.** That is the same rule
this index already applies to a missing observation: the specification says what must be done and what
a pass looks like. Writing "not yet run" here would be a status line, true on the day it is written
and silently wrong afterwards.

**A recorded canary reading is not the verdict this index forbids.** *This test currently fails* is a
claim about the current build and goes stale the moment anything changes, which is why it belongs to a
run and not to a document. The reading a canary produced is a claim about a named commit, and that
commit does not change, so it stays true and is the strongest form this field takes. Twelve documents
carry one already. Name the commit and the image tag, so the reading can be reproduced rather than
taken on trust.

**Where neither form can be stated, that is a finding about the document**, and it is reported rather
than resolved by writing a canary nobody can run.

**`Explicitly not covered here` is optional, and has exactly one spelling.** Three documents reached
for this independently, pointing at a unit test, at test-only fixtures, and at a unit-tier guard, each
under a heading of its own invention. Three authors reaching for the same shape is a missing slot
rather than three mistakes. A document with nothing to exclude omits the section; one that has
something uses this heading in this position.

**A measured effect and a stated one are different claims, and the suite can tell them apart**
(developer direction, 2026-10-17). A section opening with the date it was read and the build it ran
against is evidence. A section describing what the circumstance produces, written from the document's
own steps without a run behind it, is a correct and useful statement that is not evidence, and nothing
in sixty pages of prose makes the difference visible.

So an unmeasured effect is listed under *Observed effects awaiting measurement*, and
`TheAwaitingMeasurementList_MatchesTheUnmeasuredDocuments` holds the two sides together. Adding a
measurement to a document without removing its row fails, so the list can only shrink by someone doing
the measuring, and it is never a note that quietly stops being true.

**Measured 2026-10-17: 27 of 75 sections carried a date and 48 did not**, and the 48 already said so
in prose, across four phrasings (*Not yet established*, *Not yet established as a captured record*,
*Partially established*, *Well established*). Of the 27, seven different words introduced the date and
one of those dates was a developer decision rather than a reading. That is the same improvisation the
canary headings showed, in the field whose whole purpose is to be evidence, which is why the marker is
one spelling and the gap is a list rather than a turn of phrase.

**Each awaiting row names the quantity its next run must read**, because an effect that can be
measured precisely should be, and a prose description of what an operator sees is not a number. *The
queue does not grow* becomes *the unresolved count stays at its first-seed value across three
reseeds*: the same claim, in a form a run can record and a later run can compare against.

**Every document declares whether its results are deterministic.** Determinism is already this
suite's rule and already has a section; the field is the test *saying* which it is, so a reader can
tell a document that pins everything from one whose reading moves. Prefer determinism wherever it can
be had, and where it genuinely cannot, say so in the field and name the variable in `## Determinism`
rather than leaving a reader to discover it from a run that disagrees with the last one.

**This block is the authoritative list of what a document contains.** Guards in
`RepositoryStructureTests` read their expectations from it, parsing it for its headings and its header
fields rather than carrying a list of their own:
`EveryAutomatedTestingDocument_CarriesEverySectionTheTemplateDefines`,
`...OrdersItsSectionsAsTheTemplateDoes`, and
`NoAutomatedTestingDocument_CarriesASectionTheTemplateDoesNotDefine`. A hardcoded list would be a
second source of truth, and the template drifting from its own guard is the defect this template
exists to prevent, one layer down. So a section added here becomes required of every document on the
next test run, and one marked `← only when it applies` becomes permitted rather than required.

**Every element of this template that a guard covered held across 75 documents; every element without
one drifted.** Measured 2026-10-16, which is the reason the guards read from here rather than the
template being a convention to remember: `Observed effect` was missing from 15 documents and `Cleanup`
from 2, while `Smoke`, `Environment`, `Traces to`, `Preconditions`, `Determinism`, `Steps` and every
step's own `Expected` were present in all 75.
