# ask-01 (ask)

## Round 1: agent

1. Which order statuses can be cancelled — only `Placed`, or also `Paid`? (ADR 0002 says a shipped order is final, so I'm assuming `Shipped` can never be cancelled — please confirm.)

2. Cancelling a `Paid` order: should that also refund/reverse the payment in some way, or is payment handling out of scope for this feature (i.e., cancellation of a paid order is simply disallowed)?

3. For an order in a cancellable status, should cancelling it release any reserved stock (mirroring `Product.Release`, as done on place-failure)?

4. What error code should a 409 use when an order can't be cancelled (e.g. `not_cancellable`)? Does it need to be a single code regardless of why, or different codes for "already shipped" vs "already cancelled"?

5. Should cancelling an already-`Cancelled` order be idempotent (200 success, no-op), consistent with the "forward only + idempotent commands" pattern used by `Pay`/`Ship`? Or should a repeat cancel be a 409?

6. Does `Cancelled` need to be added as a new terminal value in the `OrderStatus` enum (breaking the current `Placed → Paid → Shipped` forward-only model), and should ADR 0002 / GLOSSARY.md be updated to document this as an exception?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q5: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 3 | 0.4856225 | 79.5 |
| po | 1 | 0.0536617 | 11.4 |
| clarify | 2 | 0.2851791 | 20.3 |
| implement | 37 | 1.1149478999999998 | 168.9 |
| fix | 21 | 1.6560864000000002 | 137.0 |
