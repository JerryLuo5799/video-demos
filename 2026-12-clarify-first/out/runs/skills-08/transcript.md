# skills-08 (skills)

## Round 1: agent

The sub-agent came back with a critical fact: **`OrderStatus` currently only has `Placed → Paid → Shipped`, there is no `Cancelled` value anywhere in the code, and ADR 0002 explicitly documents the invariant *"status only moves forward... once shipped, an order is final; nothing may change it."*** Adding cancellation means introducing a branch that doesn't fit the documented forward-only chain — this is a real domain-model change, not just a new endpoint. That also changes my read on one question I already asked, and opens several new ones.

I haven't gotten your answers to Q1–Q3 yet — treat this as a continuation of the same round, with Q1 corrected in light of the new facts.

---

**Correction to Q1** - I recommended 409 for re-cancelling an already-`Cancelled` order. That contradicts the codebase's established convention: ADR 0002 says *"every command is idempotent: repeating a command that already took effect succeeds without changing anything"* — exactly what `Pay` and `Ship` do (e.g. paying twice with the same reference is a 200 no-op). Withdrawing my earlier recommendation.

➡️ Revised recommendation: re-cancelling an already-`Cancelled` order is a **200 no-op** (same as repeat-`Pay`/repeat-`Ship`), not a 409 — consistent with the rest of the codebase.

---

❓ **Q4** - **Which statuses can be cancelled**: `Shipped` is explicitly final per ADR 0002, so it's off the table. Can both `Placed` *and* `Paid` orders be cancelled, or only `Placed` orders (i.e. once paid, the only forward path is to ship)?

➡️ Allow cancelling from both `Placed` and `Paid` — a customer should be able to cancel after paying but before it ships, not just before paying.

---

❓ **Q5** - **Stock reservation on cancelling a Paid order**: `Place` reserves stock per line, and `Ship` commits that reservation (`Product.CommitReservation`). If a `Paid` order is cancelled before shipping, its stock is still sitting reserved. This looks like in-aggregate bookkeeping symmetric with `Ship`'s commit step, not an "external side effect" — so I'm narrowing my earlier Q3 answer specifically for stock. Should cancelling release the reserved stock (mirroring how `Ship` commits it), so stock doesn't stay stuck reserved forever?

➡️ Yes — release the reservation on cancel, in the same transaction, the same way `Ship` commits it.

---

❓ **Q6** - **Payment on cancelling a Paid order**: There's no payment-gateway integration in this codebase — `Payment` is just an internal record (reference/amount/timestamp). Should cancelling a `Paid` order leave its `Payments` record untouched (refund/void is a genuinely external concern, out of scope), or does the order need some in-model marker that it was paid-then-cancelled?

➡️ Leave `Payments` untouched — refunding is an external system's job; the order's `Status = Cancelled` plus the existing payment history is enough of a record.

---

❓ **Q7** - **`CancelledAt` timestamp**: `Order` tracks `PaidAt`/`ShippedAt` alongside each transition. Should cancellation add a `CancelledAt` (and surface it on `OrderDto`), matching that pattern?

➡️ Yes, add `CancelledAt`/`CancelledAtDto` for consistency with the existing fields.

---

❓ **Q8** - **409 error code granularity**: Existing codes are one-per-failure-reason (`not_payable`, `not_shippable`, `already_shipped`). For "can't cancel," should there be a single generic code (e.g. `not_cancellable`) covering *any* order already `Shipped`, or do we need the reason to vary by which terminal state blocked it — though today `Shipped` is the only blocking state, since both `Placed` and `Paid` are cancellable per Q4?

➡️ Single `not_cancellable` code is sufficient — with Q4's answer, the only block is "already `Shipped`," so one code covers it; no need to over-fit for reasons that don't exist yet.

---

❓ **Q9** - **ADR 0002 amendment**: This changes a committed architectural rule ("status only moves forward," "shipped is final — nothing may change it"). Should I treat this as requiring an explicit ADR update (new ADR or amendment to 0002) plus a `GLOSSARY.md` update to document `Cancelled` and the new transition rules — work for the upcoming `domain-modeling` skill pass — rather than silently patching the enum and letting the docs go stale?

➡️ Yes — ADR/GLOSSARY updates are required here, to be handled in the `domain-modeling` pass right after this.

## Round 1: product owner (rules disclosed: R2, R3, R4)

Product owner:

Q4: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q5: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

Q6: If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

Q7: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q8: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q9: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 2: agent

All branches are now resolved. Before closing this out, two things need your explicit sign-off: the one correction I made that you didn't directly address (re-cancel idempotency), and the concrete choices I'm making on the three items you waved through ("do what's reasonable").

**Final design summary:**

- `POST /orders/{id}/cancel`, no request body.
- Cancellable from `Placed` or `Paid`. From `Shipped` → always `409 { code: "not_cancellable", message }`, nothing changes.
- Re-cancelling an order that's already `Cancelled` → **200 no-op**, returns the order unchanged, no second refund. *(This supersedes my original Q1 recommendation of 409 — matches the codebase's existing idempotent-repeat convention used by `Pay`/`Ship`. Please confirm this is right, since you didn't address it directly.)*
- On cancelling a `Placed` order: release its reserved stock (mirrors `Ship`'s commit step). No refund (nothing was paid). `refunds: []`.
- On cancelling a `Paid` order: release its reserved stock, **and** append exactly one entry to `refunds` for the full amount paid. Actual money movement is another team's concern — we only record it.
- New `Order.CancelledAt` (nullable timestamp) and `OrderDto.CancelledAt`, matching the `PaidAt`/`ShippedAt` pattern. *(Assumption, per your call on Q7.)*
- New `Refund` record with `Amount` and `RefundedAt` (timestamp from the same `TimeProvider`, matching how `Payment` carries `PaidAt`), surfaced as `RefundDto(Amount, RefundedAt)` in the `refunds` array. *(Assumption, per your call on Q6/Q7 — you only required `amount`; I'm adding a timestamp for the same audit-trail consistency `Payment` already has.)*
- Single `409 not_cancellable` code for all cancel failures (only failure case today is "already shipped"). *(Per your call on Q8.)*
- ADR 0002 gets amended (or a new ADR added) to document `Cancelled` as a branch off `Placed`/`Paid`, and `GLOSSARY.md` gets updated — done in the `domain-modeling` pass right after this. *(Per your call on Q9.)*

Confirm this matches your intent and I'll move to domain modeling, then implementation?

## Round 2: product owner (rules disclosed: R4, R5)

Product owner:

Q1: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund.

final: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 3: agent

Docs are done:

- `GLOSSARY.md` — added **Cancel**, **Refund**, and updated **Status** to describe the branch to `Cancelled`.
- `docs/adr/0002-...md` — annotated the superseded "forward-only" clause, pointing to ADR 0003; idempotency clauses untouched since they still hold.
- `docs/adr/0003-order-cancellation-branches-status.md` — new ADR recording the branching status model, stock release, refund-recording-not-refund-execution, and idempotency.

Domain modeling is settled. Ready to implement the `POST /orders/{id}/cancel` endpoint per the agreed design (add `OrderStatus.Cancelled`, `Order.CancelledAt`, `Refund`/`RefundDto`, `Order.Cancel(...)` domain method, `OrderErrors.NotCancellable`, wire up the route) — want me to go ahead and write the code?

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 5 | 0.7038336000000001 | 168.3 |
| po | 1 | 0.0645997 | 13.3 |
| clarify | 1 | 0.2595195 | 56.8 |
| po | 1 | 0.0454137 | 4.3 |
| clarify | 11 | 0.5534454 | 80.3 |
| po | 1 | 0.009614099999999999 | 3.5 |
| spec | 7 | 0.8104779 | 46.6 |
| spec | 2 | 0.24597419999999998 | 52.6 |
| implement | 60 | 3.7458160499999997 | 374.7 |
| fix | 24 | 3.0911232 | 178.8 |
