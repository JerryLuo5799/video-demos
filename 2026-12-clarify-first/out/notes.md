# Run notes

Infrastructure problems during the trials and what was done about them.

- 2026-12-04 skills-01 attempt 0: driver crashed in the product-owner step (classifier stdout held more than one JSON object; json.loads failed). Driver fixed to parse line by line and retry; run moved to WORK_DIR/failed and redone from a fresh copy. direct-01 and ask-01 were unaffected (they finished before the crash; the fix does not change any condition).
- 2026-12-04T09:12:54+00:00 skills-04 attempt 0: infrastructure error RuntimeError('product owner classification failed twice'); retrying from a fresh copy
- 2026-12-04T09:13:01+00:00 skills-04 attempt 1: infrastructure error RuntimeError('product owner classification failed twice'); giving up
- 2026-12-04T09:15:44+00:00 ask-05 attempt 0: infrastructure error RuntimeError('product owner classification failed twice'); retrying from a fresh copy
- 2026-12-04T09:15:50+00:00 ask-05 attempt 1: infrastructure error RuntimeError('product owner classification failed twice'); giving up
- 2026-12-04T09:18:29+00:00 skills-05 attempt 0: infrastructure error RuntimeError('product owner classification failed twice'); retrying from a fresh copy
- 2026-12-04T09:18:35+00:00 skills-05 attempt 1: infrastructure error RuntimeError('product owner classification failed twice'); giving up
- 2026-12-04 from about 09:11 UTC: during ask-04, Claude Code refreshed the OAuth token inside the run's own config dir. The refresh rotated the refresh token, so every credentials copy made afterwards was dead ("OAuth session expired"). direct-04 and direct-05 got no model calls at all but were graded as 0/5; they are not results and were moved to WORK_DIR/failed. ask-05, skills-04 and skills-05 had failed as infrastructure errors. Fix in the driver: credentials are copied in before every call and a refreshed token is written back; any API-level failure (authentication, usage limit, outage) is now an infrastructure error, and the run stops after a trial fails that way twice. These five trials are rerun from fresh copies; no condition changed.
