# ask-02 (ask)

## Round 1: agent

Based on the investigation: orders have a forward-only lifecycle (`Placed → Paid → Shipped`, ADR 0002), with no `Cancelled` status yet, and existing commands (`Pay`, `Ship`) follow a `(OrderDto?, DomainError?)` tuple pattern with transition guards on the `Order` entity plus stock reservation bookkeeping in `OrderHandlers`. A few things need product decisions before I design `Cancel` the same way:

1. Which statuses can be cancelled from — `Placed` only, or also `Paid`? (ADR 0002 treats `Shipped` as final, so I'll assume cancelling a `Shipped` order is always a 409 unless told otherwise.)
2. If an order is already `Cancelled`, should re-cancelling be a no-op 200 (idempotent, consistent with how repeat `Ship` works) or a 409?
3. If a `Paid` order is cancelled, is there any refund/payment-reversal concern, or should `Payments` just stay recorded as-is with no refund logic (no payment gateway exists in this codebase)?
4. Should cancelling release the product stock reservation (via the existing `Product.Release`), the same way `Ship` commits it?
5. Should the domain model get a `CancelledAt` timestamp (mirroring `PaidAt`/`ShippedAt`) and should that be exposed on `OrderDto`?
6. What exact `code`/`message` should the 409 use for a non-cancellable order (e.g. `"not_cancellable"` / `"Only placed or paid orders can be cancelled."`) — any preferred wording, or is this my call to make consistent with existing errors?
7. Should I update `README.md`'s endpoint table, `GLOSSARY.md`, and add/amend an ADR to reconcile "forward-only" with the new `Cancelled` status, or keep this change code-only for now?

## Round 1: product owner (rules disclosed: R1, R2, R3, R4, R5)

Product owner:

Q1: Orders can be cancelled for 30 minutes after they were placed, counted from the time the order was placed, and exactly 30 minutes still counts. After that a cancel request must be refused with 409. This applies to orders that are placed or paid. A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q3: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q4: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q7: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

This confirms the mechanics I need (comment on line 4-5 of Product.cs explicitly mentions "releasing gives reserved stock back when an order no longer needs it" — exactly the cancel case). This matches my plan cleanly, and since each order has at most one payment (`Pay` rejects once `Status != Placed`), "full amount paid" is unambiguous (`order.Total`).

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 2 | 0.5291597 | 93.6 |
| po | 1 | 0.04734769999999999 | 5.9 |
| clarify | 3 | 0.3163929 | 23.3 |
| implement | 37 | 1.1681504999999999 | 210.1 |
