# 0001. Read the current time from TimeProvider

- Status: accepted
- Date: 2026-10-14

## Context

Several rules depend on time (when an order was placed, paid, shipped). Tests that call `DateTime.UtcNow` were flaky and could not check time-based behaviour.

## Decision

All code reads the current time from the `TimeProvider` registered in DI (`TimeProvider.System` in production). Handlers take it through their constructor and pass `clock.GetUtcNow()` into domain methods; domain methods take `now` as a parameter instead of reading a clock. Tests replace it with `FakeTimeProvider` and move time with `Advance`.

## Consequences

No `DateTime.Now`, `DateTime.UtcNow` or `DateTimeOffset.UtcNow` in production code. Time-based rules can be tested to the second.
