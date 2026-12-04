# ask-09 (ask)

## Round 1: agent

I now have a clear picture: orders are `Placed → Paid → Shipped`, status is forward-only per ADR 0002 (once shipped, final), stock is reserved at placement and committed at shipping, and all commands are idempotent (repeat of an already-applied command succeeds as a no-op; a conflicting repeat is 409). Adding `Cancelled` is a new terminal status that extends this model, so I have some design questions:

1. From which statuses can an order be cancelled — only `Placed`, or also `Paid`? (Shipped should presumably never be cancellable, per ADR 0002's "once shipped, final" rule — please confirm.)
2. If a `Paid` order is cancelled, should anything happen with the payment (e.g. mark it refunded, record a refund timestamp), or is refunding out of scope for this change and payment records are left as-is?
3. Cancelling a `Placed` order has reserved stock against it — should cancellation release that reservation (mirroring how `Place` reserves and `Ship` commits)?
4. Should cancelling be idempotent like the other commands — i.e. calling cancel again on an already-`Cancelled` order returns 200 success (no-op), rather than a 409?
5. What `code` value should the 409 use for "can't be cancelled" (e.g. `NOT_CANCELLABLE`, mirroring `NotPayable`/`NotShippable` naming), and should it apply uniformly regardless of whether the order is `Paid` or `Shipped`, or differ by current status?
6. Does `OrderDto`/the GET response need a new field (e.g. `CancelledAt`), similar to `PaidAt`/`ShippedAt`, or is tracking the cancellation timestamp out of scope?
7. Is an ADR update expected/desired to record this as an amendment to ADR 0002's forward-only model, or should I leave documentation changes out of scope for this task?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q7: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 8 | 0.5028134000000001 | 64.2 |
| po | 1 | 0.0532047 | 9.7 |
| clarify | 1 | 0.1404225 | 6.0 |
| implement | 36 | 1.0603700999999996 | 162.5 |
| fix | 14 | 1.2522354 | 98.5 |
