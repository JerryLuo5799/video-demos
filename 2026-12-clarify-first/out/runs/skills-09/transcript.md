# skills-09 (skills)

## Round 1: agent

Exploration's done. Here's the shared context: `OrderStatus` is currently `Placed → Paid → Shipped` (strictly forward, per ADR 0002, "once shipped, final"), commands follow an idempotency-check-then-state-guard pattern, errors are static `DomainError` members (snake_case code + message), and `Place` reserves stock while `Ship` commits it — there's no refund/payment-reversal concept anywhere yet.

Round 1 — the decisions I can ask without guessing at anything still open:

❓ **Q1** - **Which states can be cancelled**: Should cancellation only be allowed while the order is still `Placed` (i.e., before payment), returning 409 `not_cancellable` for `Paid` or `Shipped` orders? The alternative is allowing cancellation of `Paid` orders too, but that opens a refund/payment-reversal question this codebase has no concept of yet — so I'd rather keep this feature's scope to pre-payment cancellation and leave paid-order cancellation (with refunds) as a separate future feature.

➡️ Yes — cancellation only allowed from `Placed`; `Paid` and `Shipped` both return 409.

---

❓ **Q2** - **Idempotency of repeat cancellation**: Should cancelling an already-`Cancelled` order be a no-op success (200, same as the idempotency pattern used by `Pay` and `Ship`), rather than a 409 conflict?

➡️ Yes — repeat cancellation is idempotent (200 no-op).

---

❓ **Q3** - **Stock release on cancel**: Since `Place` reserves stock for each line, should cancelling a `Placed` order release that reserved stock back to available inventory (mirroring the `Product.Release` call already used for rollback during `Place`)?

➡️ Yes — cancellation releases the reserved stock.

---

❓ **Q4** - **New `CancelledAt` field**: Should `Order` (and `OrderDto`) gain a nullable `CancelledAt` timestamp, mirroring the existing `PaidAt`/`ShippedAt` fields, so the cancellation time is visible via `GET /orders/{id}`?

➡️ Yes — add `CancelledAt` to the domain model and DTO.

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q2: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

Updating the design tree with your answers: cancellation is allowed from both `Placed` and `Paid` (never `Shipped`, which is untouched and 409s), refunds are recorded (not executed) only when the order had been paid, and repeat-cancel is a true no-op at every level.

Before Round 2, two small items you explicitly delegated to my judgment — flagging them as assumptions rather than questions:

- **`CancelledAt`**: adding a nullable `DateTimeOffset? CancelledAt` to `Order`/`OrderDto`, mirroring `PaidAt`/`ShippedAt`.
- **Refund shape**: `Refund(decimal Amount, DateTimeOffset RefundedAt)` — amount plus a timestamp (mirroring `Payment`'s `Amount`/`PaidAt`), no external reference since no refund-processing system exists yet for this to correlate against.

One genuine decision is still open:

❓ **Q5** - **Error messaging for Pay/Ship against a cancelled order**: Right now, `Pay` rejects anything that isn't `Placed` with `not_payable` ("Only placed orders can be paid."), and `Ship` rejects anything that isn't `Paid` with `not_shippable` ("Only paid orders can be shipped."). Since `Cancelled` is simply a new value those existing status checks already exclude, a cancelled order is automatically rejected by both — no code changes needed there. Should we leave those two error codes/messages exactly as they are (slightly generic but still accurate), rather than introducing a more specific "this order was cancelled" error path?

➡️ Yes — leave `not_payable`/`not_shippable` as-is; no new error code for the cancelled case.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 9 | 0.6513138 | 150.1 |
| po | 1 | 0.0498727 | 7.9 |
| clarify | 1 | 0.2946345 | 96.2 |
| po | 1 | 0.0422057 | 3.3 |
| spec | 5 | 0.45824430000000005 | 60.4 |
| implement | 3 | 0.13498559999999998 | 12.5 |
| implement | 48 | 2.51264445 | 462.2 |
| fix | 11 | 1.9845930000000003 | 123.0 |
