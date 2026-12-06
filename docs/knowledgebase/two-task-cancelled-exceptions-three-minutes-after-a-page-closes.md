# Two "A task was canceled" errors appear about three minutes after a page was closed

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha, the only version measured
**GitHub issue:** none

## Symptom

Two `Error` lines with different ids, at the same second, with no request failing at that moment:

```
[Runtime - Exception] 1b4f9e9a thrown: TaskCanceledException
System.Threading.Tasks.TaskCanceledException: A task was canceled.
   at System.Runtime.CompilerServices.TaskAwaiter.ThrowForNonSuccess(Task task)
```

They come about three minutes after a browser page of the application was closed.

## Does it prevent the app or API from functioning?

**No.** The page they belong to is already gone, and every other page and request is unaffected.

## Cause

Each open page holds a connection to the server. When the page is closed, the server keeps that
connection's state for three minutes, Blazor's default, in case the page reconnects. When the three
minutes pass it discards the state, and that logs the two lines.

Measured 2026-12-06 with the automated test suite's headless browser: a test that closed its browser
after reading a page logged the pair twice, each time about three minutes after the page closed. The
same test, keeping the page open until its last log read, logged nothing.

## Remedy

None is needed. In the automated tests, a test that reads a page keeps one browser session open until
its cleanup, so the pair never lands inside a window the test counts; see the automated-testing index's
*A test that reads a page keeps one browser session*.
