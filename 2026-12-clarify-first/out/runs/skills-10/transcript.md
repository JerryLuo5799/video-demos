# skills-10 (skills)

## Round 1: agent

Facts I need were already covered by the exploration. Here's round 1 of questions — all currently answerable without further lookups.

❓ **Q1** - **Which statuses can be cancelled?**: Should cancellation be allowed only from `Placed`, or also from `Paid`? This matters because `Paid` orders already have a recorded `Payment`, and the codebase has no refund/void mechanism today — if cancellation from `Paid` is allowed, money stays "collected" on a cancelled order with nothing to reverse it. Allowing cancellation only from `Placed` avoids inventing refund semantics and keeps this change minimal; `Shipped` is never cancellable either way (ADR 0002: final once shipped).

➡️ Only from `Placed`. Paid orders are not cancellable (409) until a refund mechanism exists as a separate feature.

---

❓ **Q2** - **Is re-cancelling an already-cancelled order a no-op success, or a conflict?**: ADR 0002 requires every command to be idempotent: "repeat with same identifying data = success no-op." Since cancel has no request body, every repeat call has identical "identifying data" by definition. Calling `POST /orders/{id}/cancel` on an order that's already `Cancelled` should return 200 with the order (no-op), not 409 — matching how `Pay`/`Ship` treat repeats.

➡️ Yes, repeat cancel on an already-`Cancelled` order returns 200 (idempotent no-op), consistent with the rest of OrderService.

---

❓ **Q3** - **Should cancelling release reserved stock?**: `Placed` orders hold `Reserved` stock on their `Product`s (via `Product.Reserve` at placement time), which is only ever cleared by `Product.Release` (rollback) or `Product.CommitReservation` (on ship). If cancel doesn't release reserved stock, that inventory is stuck reserved forever with no order to ship it against. Cancelling a `Placed` order should call `Product.Release` for each line, mirroring the existing Place-failure rollback path, folded into the same `SaveChanges` as the status change (per ADR 0002).

➡️ Yes, cancel releases reserved stock via `Product.Release`, same transaction as the status change.

---

❓ **Q4** - **Should `Order` gain a `CancelledAt` timestamp, mirroring `PaidAt`/`ShippedAt`?**: Every existing transition (`Place`, `Pay`, `Ship`) stamps a corresponding `*At` timestamp that's exposed on `OrderDto`. For consistency, a cancelled order's `OrderDto` should expose `CancelledAt` (null for non-cancelled orders) the same way.

➡️ Yes, add `CancelledAt` to `Order` and `OrderDto`, set when the order is cancelled.

## Round 1: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q2: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

All four areas are now settled, and they collapse the remaining design cleanly — no new branching decisions, just two implementation details I'm filling in under the discretion you already granted. Here's the full shared understanding before I act on it:

**State model**
- `OrderStatus` gains `Cancelled`, a terminal state reachable from `Placed` or `Paid` only. `Shipped` is terminal and immovable (existing ADR 0002 rule, unchanged).

**`POST /orders/{id}/cancel` behavior**
| From | Result |
|---|---|
| `Placed` | Release reserved stock → `Cancelled`, `CancelledAt` set. 200 + order. No refund (nothing was paid). |
| `Paid` | Release reserved stock, record **one** `Refund` for the full paid amount → `Cancelled`, `CancelledAt` set. 200 + order. |
| `Cancelled` (repeat) | No-op: no second stock release, no second refund, no matter how late the retry arrives. 200 + order, unchanged. |
| `Shipped` | 409 `{ code: "not_cancellable", message: "Shipped orders cannot be cancelled." }`. Nothing changes. |
| Unknown id | 404. |

- Stock released is always just the reservation (`Product.Release`) — orders never reach `CommitReservation` until `Ship`, so "stock on hand" is untouched in every case, as you specified.
- Refund amount comes from the order's recorded payment. Since `Order.Pay` already rejects any amount ≠ `Total` and only one payment can ever exist per order (a second `Pay` call fails `NotPayable` once status has moved past `Placed`), "the full amount that was paid" is unambiguous — it's the existing payment's amount.

**Two assumptions I'm making where you gave me latitude** (both are additive/non-breaking, easy to drop if you disagree):
1. `RefundDto` carries `Amount` plus a `RefundedAt` timestamp — matching the existing convention where every transition (`PaidAt`, `ShippedAt`, and now `CancelledAt`) is timestamped. You only required `amount`; I'm adding the timestamp for consistency with the rest of the model.
2. `OrderDto` gains `CancelledAt: DateTimeOffset?` (null unless cancelled) and `Refunds: IReadOnlyList<RefundDto>` (empty when none) — same shape used for both the `GET` and the `cancel` response, as the spec requires.

Does this match your intent? If you confirm, I'll move to domain-modeling to capture this in the glossary/ADR, then implement.

## Round 2: product owner (rules disclosed: none)

Yes, we have a shared understanding. Go ahead.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 6 | 0.57991095 | 158.7 |
| po | 1 | 0.05760270000000001 | 11.7 |
| clarify | 1 | 0.2703495 | 81.6 |
| po | 1 | 0.0449657 | 3.3 |
| clarify | 9 | 0.5099202 | 75.2 |
| spec | 5 | 0.6690818999999999 | 13.0 |
| spec | 5 | 0.60423855 | 146.1 |
| implement | 60 | 3.717661350000001 | 353.0 |
| fix | 24 | 3.068698200000001 | 204.3 |
