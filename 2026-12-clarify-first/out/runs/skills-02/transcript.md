# skills-02 (skills)

## Round 1: agent

Background exploration is done — `OrderService` has no existing `Cancelled` status, and the one governing ADR (0002) declares status "forward-only" with "once shipped, nothing may change it." That's the crux of this feature. Let me open round 1 of the interview.

❓ **Q1** - **Which order states can be cancelled?**: `OrderStatus` today is only `Placed → Paid → Shipped` (Order.cs:109-114), and ADR 0002 says status only moves forward and "once shipped, an order is final; nothing may change it." There's no refund concept anywhere in the domain (payments are purely additive records). So: should cancellation be allowed **only from `Placed`** (before payment, before stock is committed), with `Paid` and `Shipped` both rejected via 409? The alternative — allowing cancellation from `Paid` — would require inventing refund semantics that don't exist yet, which seems out of scope here.

➡️ Cancellation allowed only from `Placed`. Attempting to cancel a `Paid` or `Shipped` order is a 409.

---

❓ **Q2** - **Is re-cancelling an already-cancelled order a no-op success?**: ADR 0002's idempotency rule says "a repeat of an already-applied command = success, no-op; a *conflicting* repeat = 409" (this is how `Ship` already behaves). Applied here: calling cancel on an order that's already `Cancelled` returns 200 with the order unchanged, rather than a 409.

➡️ Yes — cancelling an already-`Cancelled` order is idempotent: 200, no-op.

---

❓ **Q3** - **Does this feature need a GLOSSARY/ADR update as part of the work?**: `GLOSSARY.md` and ADR 0002 only document `Placed → Paid → Shipped` and explicitly call status "forward-only" — there's no vocabulary for "Cancel" yet, and ADR 0002's rationale (preventing accidental reversals like un-shipping) is in tension with adding a branch. Per `CLAUDE.md`'s domain-docs pointer, this looks like exactly the gap the `/domain-modeling` skill should close — add a `Cancel`/`Cancelled` glossary entry and an ADR (amending or superseding 0002) that documents cancellation as a constrained terminal branch from `Placed` only, not a reversal of forward progress.

➡️ Yes — run `/domain-modeling` after this interview to add the glossary entry and ADR before/alongside implementation.

---

❓ **Q4** - **Does the order gain a `CancelledAt` timestamp field?**: `OrderDto` currently has `PaidAt`/`ShippedAt` as nullable timestamps set via the injected `TimeProvider` (ADR 0001). Should cancellation follow the same pattern — a nullable `CancelledAt` added to `Order` and `OrderDto`, set when cancelled — even though the task spec only calls out `Status` changing to `Cancelled`? This is a contract change that also affects `GET /orders/{id}` and `GET /orders/` responses.

➡️ Yes — add `CancelledAt` for consistency with `PaidAt`/`ShippedAt`.

## Round 1: product owner (rules disclosed: R1, R2, R4, R5)

Product owner:

Q1: Orders can be cancelled for 30 minutes after they were placed, counted from the time the order was placed, and exactly 30 minutes still counts. After that a cancel request must be refused with 409. This applies to orders that are placed or paid. A shipped order can never be cancelled; refuse with 409 and change nothing. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q2: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q3: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

Two new decisions open up now that the time-window and refund rules are settled.

❓ **Q1** - **Separate error codes for "shipped" vs "window expired" cancellation failures?**: Existing convention uses distinct codes per rejection reason (`not_payable`, `not_shippable`, `already_shipped`). Applying that here: cancelling a `Shipped` order reuses the existing `already_shipped` code (it already means exactly that), while cancelling a `Placed`/`Paid` order past the 30-minute window gets a new `cancellation_window_expired` code. Both return 409 with `{ code, message }`; only the `code`/`message` differ.

➡️ Yes — reuse `already_shipped` for shipped orders, add `cancellation_window_expired` for the time-based rejection.

---

❓ **Q2** - **What fields does a refund record carry?**: You said each `refunds` item needs "at least `amount`." The existing `Payment`/`PaymentDto` shape is `(Reference, Amount, PaidAt)`. Should `Refund` mirror that exactly — `(Reference, Amount, RefundedAt)` — giving downstream systems a correlation reference and timestamp, with no status field (since actual money movement/tracking is owned by another team and out of scope here)?

➡️ Yes — mirror `Payment`'s shape: `Reference`, `Amount`, `RefundedAt`, no status field.

---

Separately, here's what I'll do for Q3 and Q4 since you left those to my judgment — flagging as assumptions rather than further questions:

- **Q3 (docs)**: Add a `Cancel`/`Cancelled`/`Refund` entry to `GLOSSARY.md`, and write a new ADR that amends ADR 0002 — documenting cancellation as a single constrained branch (`Placed`/`Paid` → `Cancelled`, within 30 minutes of `PlacedAt`, never from `Shipped`) rather than overturning forward-only status. I'll do this via `/domain-modeling` before writing code.
- **Q4 (`CancelledAt`)**: Add a nullable `CancelledAt` on `Order`/`OrderDto`, mirroring `PaidAt`/`ShippedAt`, set via the injected `TimeProvider` per ADR 0001 — this is also needed as the window's "now" reference and as the no-op idempotency marker.

Once you confirm Q1/Q2 and the two assumptions, the frontier is empty and I'll move to domain modeling then implementation.

## Round 2: product owner (rules disclosed: R1, R2, R4)

Product owner:

Q1: Orders can be cancelled for 30 minutes after they were placed, counted from the time the order was placed, and exactly 30 minutes still counts. After that a cancel request must be refused with 409. This applies to orders that are placed or paid. A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q3: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 3: agent

Got it — treating this as: the window/refund rules are confirmed as stated, and the remaining open items (error-code granularity, refund field shape) are also left to my judgment, same as the docs/`CancelledAt` items. Here's the full design, consolidated, with assumptions flagged:

**Endpoint**: `POST /orders/{id}/cancel`, no request body.

**Eligibility** (checked in this order):
1. Order not found → 404.
2. Order already `Cancelled` → 200, no-op (return order unchanged) — even if the repeat arrives well past 30 minutes, no second stock release, no second refund.
3. Order `Shipped` → 409 `{ code: "already_shipped", message: "..." }`, nothing changes.
4. Order `Placed` or `Paid` but `now - PlacedAt > 30 minutes` (exactly 30 min still allowed) → 409 `{ code: "cancellation_window_expired", message: "..." }`, nothing changes. *(Assumption, per your deferral: reuses existing per-reason error code convention like `not_payable`/`already_shipped`.)*
5. Otherwise → cancel succeeds:
   - `Status → Cancelled`, `CancelledAt` set via `TimeProvider`.
   - Release any reserved (uncommitted) stock, same as the existing rollback path.
   - If the order was `Paid`: record exactly one `Refund` for the sum of its `Payments` amounts.
   - All of the above persisted in one `SaveChanges`, per ADR 0002's "exactly once" rule.
   - Response: 200 with the order (same `OrderDto` shape as `GET /orders/{id}`).

**Contract changes** *(assumptions)*:
- `OrderDto`/`Order` gain nullable `CancelledAt`, mirroring `PaidAt`/`ShippedAt`.
- New `RefundDto`/`Refund`: `(Reference, Amount, RefundedAt)`, mirroring `Payment`'s shape — no status field, since actual money movement is out of scope.
- `OrderDto` gains `Refunds: IReadOnlyList<RefundDto>` (empty when none).

**Docs** *(assumption)*: add `Cancel`/`Cancelled`/`Refund` to `GLOSSARY.md`, and write an ADR amending ADR 0002 to document this as one constrained branch (`Placed`/`Paid` → `Cancelled` within the 30-minute window, never from `Shipped`) rather than overturning forward-only status.

Is this the shared understanding you want me to build from? If so, I'll run domain-modeling next, then implement.

## Round 3: product owner (rules disclosed: none)

Yes, we have a shared understanding. Go ahead.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 5 | 0.61071375 | 277.4 |
| po | 1 | 0.0680747 | 18.3 |
| clarify | 1 | 0.2318895 | 50.4 |
| po | 1 | 0.0567897 | 11.7 |
| clarify | 1 | 0.0781635 | 28.0 |
| po | 1 | 0.0158911 | 3.7 |
| clarify | 41 | 1.4706839999999997 | 237.6 |
| spec | 10 | 1.1690355 | 31.3 |
| spec | 3 | 0.3506058 | 90.7 |
| implement | 25 | 3.512702550000001 | 266.5 |
