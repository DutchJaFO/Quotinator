# In the audit export, an imported change's old value is text that has to be decoded twice

**Kind:** diagnostic
**Entry code:** none yet (allocated when codes are, per `docs/knowledgebase.md`'s bootstrapping rule)
**Status code:** `QTN-KNOWN`
**Affected versions:** 1.9.0-alpha, the only version measured; the code of 1.8.3 does the same
**GitHub issue:** [#557](https://github.com/DutchJaFO/Quotinator/issues/557)

## Symptom

In `GET /api/v1/admin/audit/export`, a change with action `Modified` has an `oldValue` that starts with `"{\u0022`, while
its `newValue` starts with `{"`. Decoding `newValue` once gives an object; decoding `oldValue` once gives another text.

Two more differences follow from the code, and have not been seen in an export: reversing a change records the old value
only for a quote, and a record's fields have other names or places when it was created than when it was modified, such as
`title` and `Title` for a source.

## Does it prevent the app or API from functioning?

**No.** The change is applied correctly and the quotes are right. Only a program that reads or compares the recorded
values is affected.

## Cause

The old value is already JSON text when the application records it, and it is converted to JSON a second time. The new
value is converted once.

## Remedy

Nothing is lost by the double encoding: decode `oldValue` a second time to get the old record. When comparing a created
with a modified record, match the field names without regard to capitals, and look for a quote's fields inside `Fields`.
An old value that a reversal left out is not in that row; the modification it reversed holds the values.

[#557](https://github.com/DutchJaFO/Quotinator/issues/557) records every change in one form and converts the values
already stored.
