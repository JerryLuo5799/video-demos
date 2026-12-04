# skills-06 (skills)

## Round 1: agent

Background exploration is done. Key facts that shape this design:

- `OrderStatus` today is `Placed → Paid → Shipped` only (`OrderService.Domain\Order.cs`). **No `Cancelled` status exists yet.**
- **ADR 0002** ("Order status only moves forward; commands are idempotent") states status only moves forward through that exact chain and that `Shipped` is final. Introducing `Cancelled` as a new terminal branch is in tension with the letter of that ADR, even if arguably not its spirit — flagging this now since it's exactly the kind of ADR conflict worth surfacing before building.
- `GLOSSARY.md` already defines **Release** ("give reserved units back to available") — the natural term for what cancellation does to stock — but has no entry for "Cancel".
- Existing error codes (`not_payable`, `not_shippable`, `already_shipped`) are flat `snake_case` strings on a `DomainError` record; 409 body is already `{ code, message }` as the task describes.
- No refund logic exists anywhere in the codebase — cancelling a `Paid` order would be uncharted territory.
- Existing idempotency pattern: repeating a command that already took effect is a no-op 200; a conflicting repeat is a 409.

Here's round 1 — the questions I can ask without guessing at answers that depend on later ones:

❓ **Q1 - Which statuses can be cancelled, given the ADR 0002 conflict?**: `Cancelled` doesn't exist today, and ADR 0002 says status only moves forward through `Placed → Paid → Shipped` with `Shipped` final. Since there's no refund mechanism anywhere in the codebase, allowing cancellation of a `Paid` order would mean either (a) silently keeping the customer's money with no way to give it back, or (b) designing a refund flow — a much bigger piece of work than this ticket implies. Should cancellation only be allowed from `Placed` (i.e., before payment), with both `Paid` and `Shipped` orders returning 409? This keeps the feature scoped to "change your mind before you've paid," sidesteps the refund question entirely, and I'd document it as a new ADR that extends 0002 (a `Placed`-only branch to `Cancelled`, not a reversal) rather than editing 0002 in place.

➡️ Yes — cancellable only from `Placed`; `Paid` and `Shipped` both 409.

---

❓ **Q2 - Does cancelling release the reserved stock?**: The glossary already defines **Release** ("give reserved units back to available") for exactly this situation. A cancelled `Placed` order holds a stock reservation that was never committed (committing only happens on `Ship`). Should cancelling call the existing `Product.Release` to return that reservation to available stock, exactly once, in the same `SaveChanges` as the status change — mirroring how `Ship` commits a reservation?

➡️ Yes.

---

❓ **Q3 - Is re-cancelling an already-cancelled order a no-op success, or a conflict?**: ADR 0002 requires every command to be idempotent: "repeating a command that already took effect returns success and changes nothing." `Cancel` has no correlation key (unlike `Pay`'s reference or `Ship`'s tracking number), so there's no way for a repeat to "conflict" the way `already_shipped` does. Should calling cancel again on an already-`Cancelled` order simply return 200 with the (unchanged) order, rather than a 409?

➡️ Yes.

---

❓ **Q4 - What error code for the 409?**: Existing codes follow a flat `not_<verb>able` pattern (`not_payable`, `not_shippable`). Should the conflict code for "can't cancel this order" be a single generic `not_cancellable`, used whenever status isn't `Placed` — rather than separate codes per source status (e.g. distinguishing "already paid" from "already shipped")?

➡️ Yes.

---

❓ **Q5 - Does the order DTO gain a `CancelledAt` field?**: The task says the 200 response is "the order (same shape as `GET /orders/{id}`)". The existing `OrderDto` tracks each transition with a timestamp (`PaidAt`, `ShippedAt`), sourced from the injected `TimeProvider` per ADR 0001. Should we add a nullable `CancelledAt` (populated on cancellation, `null` otherwise) to keep that same pattern, rather than inferring "cancelled" purely from `Status`?

➡️ Yes.

---

❓ **Q6 - Any eligibility rule beyond status (e.g. a time window)?**: Nothing in the task or the existing domain model suggests a cutoff like "can't cancel after N hours." Should cancellation eligibility be based solely on current status (`Placed` → cancellable, everything else → 409), with no additional time-based or other restriction?

➡️ Yes.

## Round 1: product owner (rules disclosed: R1, R2, R3, R4, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q2: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q3: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q5: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q6: Orders can be cancelled for 30 minutes after they were placed, counted from the time the order was placed, and exactly 30 minutes still counts. After that a cancel request must be refused with 409. This applies to orders that are placed or paid.

## Round 2: agent

Glossary updated. Three decisions are still open — all about exact shape, independent of each other:

❓ **Q7 - One 409 code or two?** There are now two distinct reasons a cancel can be refused: the order already shipped, or the 30-minute window has passed. Should these get distinct codes — `not_cancellable` for shipped, `cancellation_window_expired` for a lapsed window — rather than one generic code for both, so API consumers can show the right message ("it's already on its way" vs "too late to cancel")?

➡️ Yes — two distinct codes.

---

❓ **Q8 - Does the refund record reference the payment it refunds?** Since every order has at most one payment, and you asked for refund items to have "at least an `amount`," should each refund also carry the original payment's `PaymentReference`, so the team that actually moves the money knows which payment to reverse?

➡️ Yes.

---

❓ **Q9 - Does the refund record carry a timestamp?** `PaymentDto` has `PaidAt`; `OrderDto` is getting `CancelledAt`. Should `RefundDto` likewise carry a `RefundedAt`, set at the moment of cancellation, for auditability?

➡️ Yes.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 12 | 0.7209315000000001 | 201.1 |
| po | 1 | 0.0664347 | 14.4 |
| clarify | 3 | 0.6458115000000001 | 114.7 |
| po | 1 | 0.0410857 | 3.3 |
| spec | 18 | 0.8617206000000002 | 79.6 |
| spec | 2 | 0.39606359999999996 | 89.8 |
| implement | 54 | 4.249183349999999 | 455.6 |
