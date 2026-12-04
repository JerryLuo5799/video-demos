# ask-04 (ask)

## Round 1: agent

NO MORE QUESTIONS — wait, let me ask my questions first based on what the investigation surfaced.

1. ADR 0002 states order status is forward-only (`Placed → Paid → Shipped`) and "once shipped, an order is final." Should cancellation be allowed for `Placed` and `Paid` orders only, with `Shipped` orders returning 409, or does this feature intend to supersede that ADR?
2. Should `Cancelled` be a new terminal value in the `OrderStatus` enum (alongside `Placed`, `Paid`, `Shipped`)?
3. There's currently no refund/payment-reversal mechanism in the code — for a `Paid` order being cancelled, is a refund out of scope for this feature (i.e., cancellation just marks status, no payment reversal), or does it need to be modeled somehow?
4. Should cancelling a `Placed`/`Paid` order release the reserved stock (via the existing but currently-unwired `Product.Release` method)?
5. Following the existing idempotency pattern (e.g. shipping twice is a no-op), should cancelling an already-`Cancelled` order return 200 (no-op) rather than 409?
6. What `code` value should the 409 use for a non-cancellable order (e.g. `not_cancellable` for a shipped order)?
7. Should the `Order`/`OrderDto` get a `CancelledAt` timestamp field, mirroring `PaidAt`/`ShippedAt`?
8. Is a cancellation reason needed at all (even though the endpoint is specified as no request body), or is "no body" final and reason tracking is out of scope?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q3: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q4: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q5: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q7: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q8: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 5 | 0.5960942 | 93.5 |
| po | 1 | 0.05172170000000001 | 9.5 |
| clarify | 1 | 0.1437495 | 15.0 |
| implement | 36 | 1.1449124999999998 | 202.3 |
| fix | 12 | 1.3240386000000002 | 122.8 |
