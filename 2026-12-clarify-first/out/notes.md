# Run notes

Infrastructure problems during the trials and what was done about them.

- 2026-12-04 skills-01 attempt 0: driver crashed in the product-owner step (classifier stdout held more than one JSON object; json.loads failed). Driver fixed to parse line by line and retry; run moved to WORK_DIR/failed and redone from a fresh copy. direct-01 and ask-01 were unaffected (they finished before the crash; the fix does not change any condition).
