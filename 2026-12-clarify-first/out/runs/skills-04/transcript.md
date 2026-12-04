# skills-04 (skills)

## Round 1: agent

Research is back. Key findings that reshape the tree:

- **OrderStatus today is only `Placed → Paid → Shipped`** (forward-only, per `docs/adr/0002`, which also declares *"once shipped, an order is final; nothing may change it"*) — there's no `Cancelled` value yet, and this ADR is in direct tension with adding one.
- Existing commands (`Pay`, `Ship`) put all validation in the **domain** layer, returning a `DomainResult` with codes like `"not_payable"`, `"not_shippable"`, `"already_shipped"` — error payload is `{code, message}` via a central `ApiErrors.ToResult` dispatcher that maps `(dto,null)→200`, `(null,error)→409`, `(null,null)→404`.
- `Place` reserves stock; `Ship` commits it (permanently deducts); there's a `Product.Release` already used to roll back reservations.
- **No auth anywhere in the service.** No events/notifications. No payment-gateway integration (Pay just records a `Payment` value object, no real money moves).
- `GLOSSARY.md` has no "Cancel" entry yet.

Here's round 2 of the frontier:

❓ **Q2** - **Which statuses can be cancelled?**: Today only `Placed` and `Paid` precede `Shipped`, which ADR 0002 calls final. Should cancellation be allowed from `Placed` or `Paid` only, with an attempt to cancel a `Shipped` order returning 409 with a new error code (e.g. `not_cancellable`, following the existing `not_payable`/`not_shippable` naming convention)?

➡ Yes — cancellable from `Placed` or `Paid`; `Shipped` orders can't be cancelled, returning `{ "code": "not_cancellable", "message": "Only placed or paid orders can be cancelled." }`.

---

❓ **Q3** - **Releasing reserved stock on cancel**: `Placed` and `Paid` orders both hold a *reservation* on stock (not yet committed — that only happens at `Ship`). Should cancelling call `Product.Release` for each line's quantity, mirroring the rollback logic already used in `PlaceAsync`, so cancelled stock becomes available again?

➡ Yes — release the reservation for every line when a `Placed` or `Paid` order is cancelled.

---

❓ **Q4** - **Recording when cancellation happened**: Every other transition stores its own timestamp (`PaidAt`, `ShippedAt`). Should `Order`/`OrderDto` gain a `CancelledAt` field for the same reason?

➡ Yes, add a nullable `CancelledAt` timestamp, set when the order is cancelled, returned in the DTO like the others.

---

❓ **Q5** - **Payment records on a cancelled order**: This service has no payment-gateway integration, so `Pay` never actually moves money — it just records a `Payment` value object. Since cancelling can't trigger a real refund, should existing `Payment` records simply stay on a cancelled order as a historical record (actual refund handling being some other system's job), rather than this service trying to represent "refunded" state?

➡ Yes — leave `Payment` records untouched; refund execution is out of scope for this service.

---

❓ **Q6** - **Authorization on the new endpoint**: No order command has any auth today. Should `cancel` stay consistent with that (fully open), rather than introducing auth unilaterally on just this one endpoint?

➡ Yes — no auth, consistent with every other endpoint in the service.

## Round 1: product owner (rules disclosed: R2, R3, R4)

Product owner:

Q2: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q3: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q5: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q6: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

No open branches left — the design tree is fully settled. Here's the complete shared understanding, with your two "do what's reasonable" items called out as assumptions:

**Endpoint**: `POST /orders/{id}/cancel`, no request body, following the existing `Pay`/`Ship` handler shape and the same `(dto,null)→200 / (null,error)→409 / (null,null)→404` dispatch via `ApiErrors.ToResult`.

**State transitions**
- From `Placed` or `Paid` → `Cancelled`. Stock reservation released (`Product.Release`; `OnHand` untouched, only `Reserved` decreases).
- From `Shipped` → 409 `{ "code": "not_cancellable", "message": "Only placed or paid orders can be cancelled." }`, nothing changes.
- Already `Cancelled` → 200, idempotent no-op (no duplicate stock release, no duplicate refund).

**Refunds** (new concept)
- Cancelling a `Paid` order records exactly one refund for the full amount paid. Cancelling a `Placed` order records none.
- `Order` gains a `Refunds` collection, mirroring `Payments`. `OrderDto` gains `IReadOnlyList<RefundDto> Refunds` (empty array when none).
- *Assumption*: `RefundDto(decimal Amount, DateTimeOffset RefundedAt)` — mirroring `PaymentDto`'s `Amount`/`PaidAt` pair, since you only required "at least an amount." No `Reference`, since nothing external generates one (actual money movement is another team's system).
- This service only records the refund — no call to any payment provider.

**Timestamp**: *Assumption* — add nullable `CancelledAt` on `Order`/`OrderDto`, set on cancellation, mirroring `PaidAt`/`ShippedAt` for consistency.

**Auth**: *Assumption* — no authorization check, consistent with every other endpoint in the service currently being open.

**Docs impact** (for the domain-modeling pass next): `docs/adr/0002` currently says `Shipped` is the sole final state and status only moves forward `Placed→Paid→Shipped`; it'll need updating to describe `Cancelled` as a second terminal state reachable only from `Placed`/`Paid`. `GLOSSARY.md` needs new entries for **Cancel** and **Refund**.

Does this match your intent? If you confirm, I'll move to the domain-modeling skill to update the glossary/ADR, then implement.

## Round 2: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

confirm: A shipped order can never be cancelled; refuse with 409 and change nothing. Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund. Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

## Round 3: agent

Both docs are updated:

- **`GLOSSARY.md`**: added **Cancel** and **Refund** entries, and updated **Status** to describe the branch (`Placed`/`Paid` → `Cancelled`, alongside the existing `Placed` → `Paid` → `Shipped`).
- **`docs/adr/0003-cancellation-is-a-second-terminal-status.md`** (new): records cancellation as a second terminal status, reachable only from `Placed`/`Paid`, with the stock-release and single-refund rules, and why we rejected a separate `IsCancelled` flag and partial refunds. ADR 0002 is left untouched since its forward-only/idempotency rules still hold and now explicitly extend to cancellation.

Design and docs are settled. Ready to implement the `CancelAsync` handler, domain `Order.Cancel` method, `Refund`/`RefundDto`, EF Core mapping, and the `POST /orders/{id}/cancel` route — let me know if you'd like me to proceed (and whether via the `tdd` skill, given this repo's existing test style).

## Round 3: product owner (rules disclosed: none)

Yes, we have a shared understanding. Go ahead.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 6 | 0.93312915 | 214.3 |
| po | 1 | 0.061593699999999994 | 15.0 |
| clarify | 2 | 0.49610909999999997 | 53.8 |
| po | 1 | 0.044987700000000005 | 4.4 |
| clarify | 10 | 0.33032760000000005 | 67.8 |
| po | 1 | 0.013621099999999999 | 4.6 |
| clarify | 25 | 1.4574363 | 152.3 |
| spec | 4 | 1.1377947 | 16.2 |
| implement | 18 | 1.35555165 | 179.4 |
| fix | 14 | 2.208348 | 151.2 |
