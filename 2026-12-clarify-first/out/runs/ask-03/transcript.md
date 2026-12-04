# ask-03 (ask)

## Round 1: agent

NO MORE QUESTIONS is not yet warranted — I found a real design conflict I need resolved first.

1. ADR 0002 states order status is "forward-only" (`Placed → Paid → Shipped`, shipped is final). Adding a `Cancelled` status breaks that model. Can I add `Cancelled` as a new terminal status reachable from `Placed`/`Paid`, and should I write a short ADR documenting this exception (keeping "once shipped, final" intact)?
2. From which statuses can an order be cancelled — only `Placed` and `Paid` (i.e. cancelling a `Shipped` order is always a 409), or something else?
3. Idempotency: if an order is already `Cancelled`, should calling cancel again return 200 (no-op success) like `Pay`/`Ship` do, or 409?
4. For a `Paid` order being cancelled, should the stock reservation be released (mirroring `Product.Release`), and is there any refund/payment-reversal concern, or is that out of scope?
5. Should the `OrderDto` gain a `CancelledAt` field (mirroring `ShippedAt`), or is reporting via `Status: Cancelled` alone sufficient?
6. What error code/message do you want for the "not cancellable" case — e.g. `code: "not_cancellable"`, message like "Only placed or paid orders can be cancelled."?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q2: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q3: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q4: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 3 | 0.5093993 | 91.0 |
| po | 1 | 0.047879700000000004 | 7.1 |
| clarify | 1 | 0.1406235 | 9.4 |
| implement | 35 | 0.9750782999999997 | 151.1 |
| fix | 13 | 1.2108114 | 99.9 |
