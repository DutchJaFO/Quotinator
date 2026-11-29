# An expanded file breakdown in the startup popup is cut off on the right

**Kind:** diagnostic
**Entry code:** —
**Affected versions:** 1.9.0-alpha, the only version measured
**GitHub issue:** [#519](https://github.com/DutchJaFO/Quotinator/issues/519)

## Symptom

In the startup popup, expanding a *reseeded cleanly* notification shows a breakdown table whose right edge
is cut off, the status badge included, with the page behind the popup showing through.

## Does it prevent the app or API from functioning?

**No.** Only the popup's view of the breakdown is affected. The same notification on the notifications
page opens a dialog that shows every column.

## Cause

The expanded row grows wider than the popup's row instead of scrolling within it.

## Remedy

Open the notification on the notifications page and use its Details dialog.
