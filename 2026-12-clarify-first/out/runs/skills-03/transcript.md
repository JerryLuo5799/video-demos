# skills-03 (skills)

## Round 1: agent

Background exploration finished — a few facts that bear directly on the open questions:

- **No `Cancelled` status exists yet.** `OrderStatus` is currently just `Placed → Paid → Shipped` (`OrderService.Domain/Order.cs`), and **ADR 0002** ("forward-only status, every command idempotent") explicitly says *"once shipped, nothing may change it"* and status only moves forward. Adding `Cancelled` means either extending that ADR or writing a new one to reconcile cancellation with "forward-only" — that's domain-modeling territory, not just an endpoint.
- Existing 409 shape is `{ code, message }` via `ErrorResponse(string Code, string Message)`, with domain error codes as snake_case string constants (`"not_payable"`, `"already_shipped"`, etc.) in `OrderErrors`, mapped through `ApiErrors.ToResult`. So Q4 (reason-specific codes) is already the established convention — not a new choice.
- `OrderDto` (the GET shape) has `PaidAt`/`ShippedAt` nullable timestamps but **no `CancelledAt`** field today — if cancellation should expose *when* it happened the same way, that's a new field, which cuts against "same shape as GET" being a trivial no-op.
- No event/outbox/message-bus mechanism exists anywhere in the repo — side effects (e.g. stock release) happen as direct synchronous calls in the same handler/transaction, not via events. So Q3 (no new side effects) has no existing event infrastructure to lean on either way.
- No concurrency tokens anywhere — idempotency is handled by checking business state (e.g. "already shipped with same tracking number" = no-op), not optimistic locking. A cancel command would follow the same pattern.

These don't answer Q1–Q5 for you — still waiting on your calls there. But Q2 in particular now has sharper stakes than I implied: it's not just "should shipped orders be blocked from cancelling," it's "introducing `Cancelled` at all requires deciding how it coexists with a documented forward-only, nothing-changes-after-shipped rule." Worth keeping in mind as you answer.

## Round 1: product owner (rules disclosed: R2, R3)

Product owner:

Q2: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

Good news on the implementation side — `Product.Release(quantity)` already exists in the domain (used today for partial-reservation rollback in `Place`) and does exactly "give reserved stock back without touching `OnHand`." Stock release for cancellation won't require new domain methods, just a new caller of `Release`, following the same single-`SaveChangesAsync` pattern as `Place`/`Ship`. This doesn't change any of the open questions — still waiting on your answers to Q1, Q5, Q6, Q7, Q8 above.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 6 | 0.59841375 | 101.8 |
| po | 1 | 0.1474667 | 80.2 |
| clarify | 3 | 0.66031335 | 115.5 |
| po | 1 | 0.057537700000000004 | 17.2 |
| spec | 13 | 0.40027859999999993 | 81.1 |
| spec | 9 | 0.4286301 | 76.2 |
| implement | 47 | 3.102953700000001 | 311.5 |
| fix | 28 | 3.077289600000001 | 231.3 |
