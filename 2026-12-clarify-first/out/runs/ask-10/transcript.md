# ask-10 (ask)

## Round 1: agent

Based on exploring the code (`OrderService.Domain/Order.cs`, `OrderHandlers.cs`, `docs/adr/0002-forward-only-status-and-idempotent-commands.md`), I have some questions before implementing:

1. ADR 0002 states order status only moves forward (`Placed → Paid → Shipped`) and once shipped nothing may change. Adding `Cancelled` breaks that invariant. Should I treat this as an explicit, documented exception/amendment to ADR 0002 (and update the ADR), rather than silently violating it?

2. Which statuses can be cancelled? My assumption: `Placed` and `Paid` can be cancelled, `Shipped` cannot (409). Is that correct, or should `Paid` orders be non-cancellable too (since there's no refund mechanism)?

3. For a `Placed` order, stock was reserved on `Place`. Should cancelling release that reservation (`Product.Release`), the same way `Ship` commits it?

4. For a `Paid` order, there's no refund/payment-reversal concept in the domain today. Should cancelling a paid order just change status (leaving the `Payment` record as-is), with no refund logic? (I assume yes, since refunds are out of scope.)

5. Following the idempotency rule in ADR 0002, should cancelling an already-`Cancelled` order return 200 (no-op success) rather than 409?

6. What error code/message should the 409 use when an order can't be cancelled (e.g. it's `Shipped`)? I'd suggest `not_cancellable` / "Only placed or paid orders can be cancelled." — matching the `not_payable`/`not_shippable` naming convention.

7. Should `Order` get a `CancelledAt` timestamp field (mirroring `PaidAt`/`ShippedAt`), exposed in `OrderDto`/`GET /orders/{id}`?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q2: A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q5: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q7: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 10 | 0.4820458999999999 | 61.2 |
| po | 1 | 0.052383700000000005 | 9.9 |
| clarify | 3 | 0.3282021 | 15.3 |
| implement | 31 | 0.9698108999999999 | 162.6 |
| fix | 11 | 1.2152459999999996 | 90.4 |
