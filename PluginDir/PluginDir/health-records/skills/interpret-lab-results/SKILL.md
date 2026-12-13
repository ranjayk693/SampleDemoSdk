---
name: interpret-lab-results
description: Present lab results from a health record as a table and flag values outside the reference range printed in the record.
---

# Interpret lab results

Build this table from the record:

| Test | Value | Unit | Reference range | Status |
|---|---|---|---|---|

Status is `Normal`, `Low` or `High`, compared with the reference range printed in the record.

Below the table, list only the flagged tests with a one-line plain-language note.
End with: "_Informational only - requires review by the treating clinician._"
