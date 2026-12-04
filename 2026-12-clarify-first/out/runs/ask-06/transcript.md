# ask-06 (ask)

## Round 1: agent

I've reviewed `Order.cs`, `DomainResult.cs`, `OrderHandlers.cs`, `Product.cs`, `OrderContracts.cs`, and ADR 0002. A few things need product decisions before I implement:

1. **Which statuses can be cancelled from?** ADR 0002 says status only moves forward and "once shipped, an order is final." Should cancellation be allowed only from `Placed`, or also from `Paid`? (Shipped is presumably never cancellable.)
2. **If a `Paid` order can be cancelled**, do we need to handle the payment/refund in any way, or does cancelling just change status (with refund handled by a separate, out-of-scope process)?
3. **Stock release**: for a `Placed` (and/or `Paid`) order's reserved stock, should cancelling call `Product.Release` to give it back, mirroring how `Place` rolls back partial reservations?
4. **Idempotency**: following ADR 0002's rule that repeated commands succeed without changing anything — should cancelling an already-`Cancelled` order return 200 (no-op success) rather than 409?
5. **Error code** for the 409 case (e.g. cancelling a `Shipped` order) — ok to follow the existing naming convention (`not_payable`, `not_shippable`) and use something like `not_cancellable`?
6. **ADR 0002 impact**: adding a `Cancelled` status is a new terminal state and a change to the documented "forward only" model. Should I update/supersede ADR 0002 to reflect this, or leave the ADR as-is and just note the exception in code comments?

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

NO MORE QUESTIONS

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 8 | 0.5508805999999999 | 86.8 |
| po | 1 | 0.0546807 | 12.0 |
| clarify | 1 | 0.1628265 | 9.3 |
| implement | 38 | 1.2993242999999997 | 178.3 |
| fix | 17 | 1.5318857999999997 | 113.0 |
