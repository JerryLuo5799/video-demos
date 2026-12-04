# ask-07 (ask)

## Round 1: agent

Based on the codebase (forward-only lifecycle `Placed → Paid → Shipped` per ADR 0002, idempotent commands, `Product.Release` already available for stock), here are my questions:

1. From which status(es) can an order be cancelled — only `Placed`, or also `Paid`? Can `Shipped` orders ever be cancelled (ADR 0002 treats shipped as final)?
2. If a `Paid` order is cancelled, should reserved stock be released (via `Product.Release`, mirroring how `Place` reserves it)? Is any refund/payment-reversal logic in scope, or explicitly out of scope for this feature?
3. If an order is already `Cancelled` and `POST /cancel` is called again, should that be idempotent (200, no-op) consistent with the other commands, or a 409?
4. What error code should the 409 use for "can't be cancelled" — e.g. `not_cancellable`, following the existing `not_payable`/`not_shippable` convention?
5. Should `Order`/`OrderDto` gain a `CancelledAt` timestamp field (parallel to `PaidAt`/`ShippedAt`)?
6. Adding a `Cancelled` state breaks the strictly-linear forward-only chain described in ADR 0002. Should I record a new ADR documenting/superseding this, or is a quick note sufficient?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 3 | 0.5460114500000001 | 98.6 |
| po | 1 | 0.04534970000000001 | 5.9 |
| clarify | 1 | 0.1352805 | 7.1 |
| implement | 41 | 1.1229333000000004 | 188.9 |
| fix | 21 | 1.5698652 | 127.3 |
