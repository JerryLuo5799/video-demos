# ask-08 (ask)

## Round 1: agent

Based on my exploration of the codebase, here are my questions:

1. **Which order statuses can be cancelled?** Today `OrderStatus` is `Placed → Paid → Shipped`, and ADR 0002 says an order is forward-only and final once `Shipped`. Should cancellation be allowed from `Placed` and `Paid` only, with `Shipped` orders always returning 409? Or is `Paid` excluded too (e.g. because money has already moved)?

2. **Does cancelling a `Paid` order need to reverse/refund the payment?** There's no payment-reversal logic in the codebase today — is that in scope, or is cancelling a paid order out of scope (i.e., only `Placed` orders can be cancelled)?

3. **Is cancel idempotent?** The existing commands (`Pay`, `Ship`) are idempotent no-ops on repeat. Should calling cancel on an already-`Cancelled` order return 200 (no-op success) rather than 409?

4. **Should cancellation release reserved stock?** There's an existing `Product.Release` method used today only in a rollback path. Should cancelling an order call this to free up reserved inventory?

5. **Does the `Order` DTO need a new field**, e.g. `CancelledAt`? (Following the pattern of `PaidAt`/`ShippedAt`.)

6. **Does the cancel endpoint need a reason, even though the spec says "no request body"?** Just confirming there's no cancellation reason to record anywhere.

7. **What HTTP status/error code should be used when a `Shipped` (or otherwise non-cancellable) order is cancelled?** I'll add a new entry to the `OrderErrors` catalog (e.g. `OrderErrors.NotCancellable`) similar to `NotShippable`/`AlreadyShipped` — is there a preferred error `code` string you want used (e.g. `"order_not_cancellable"`), or should I pick one consistent with existing naming?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q2: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q4: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q7: A shipped order can never be cancelled; refuse with 409 and change nothing.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 3 | 0.5444394499999999 | 102.9 |
| po | 1 | 0.0525187 | 8.9 |
| clarify | 6 | 0.3518607 | 21.7 |
| implement | 32 | 0.8284115999999999 | 167.1 |
| fix | 21 | 1.6261200000000002 | 150.7 |
