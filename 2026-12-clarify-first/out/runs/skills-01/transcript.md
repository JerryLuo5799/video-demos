# skills-01 (skills)

## Round 1: agent

The stock-mechanics check finished: `Place` only *reserves* stock (increments `Reserved`, `OnHand` untouched) — the permanent decrement (`OnHand -= quantity`) happens at `Ship`. So any order in `Placed` or `Paid` still holds a stock reservation that was never committed. That surfaces one more question for the current round, independent of how Q1 gets answered:

❓ **Q5** - **Should cancelling release the reserved stock?**: Since cancellable orders (`Placed`/`Paid`) still hold a stock reservation that hasn't been committed yet (`Reserved` incremented, `OnHand` untouched), should cancelling call `Product.Release` for each order line — mirroring the existing release-on-partial-failure logic in `PlaceAsync` — so the stock becomes available again?

➡️ Yes — cancelling releases the reserved stock for every line, same mechanism as the existing partial-failure rollback in `PlaceAsync`.

---

That's the full frontier I can ask without guessing at your answers to Q1–Q4. Let me know your calls on Q1–Q5 and I'll open the next round.

## Round 1: product owner (rules disclosed: R3)

Product owner:

Q5: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change.

## Round 2: agent

Got it — Q5 confirmed, matching the recommendation. I still need your answers on Q1–Q4 before I can open round 2 (they decide which statuses are cancellable, idempotency, terminality, and the timestamp field — all of which shape the remaining questions about error codes and ADR updates).

As a reminder:

❓ **Q1** - **Which statuses can be cancelled?**: `Placed` only, or also `Paid` (never `Shipped`)?
➡️ Allow cancellation from `Placed` or `Paid`; `Shipped` can never be cancelled.

❓ **Q2** - **Is repeat-cancel idempotent?**: Calling cancel again on an already-`Cancelled` order — 200 no-op, or 409?
➡️ 200 no-op, matching `Pay`/`Ship`.

❓ **Q3** - **Is `Cancelled` terminal?**: Once cancelled, can no other command ever succeed on the order again?
➡️ Yes, terminal like `Shipped`.

❓ **Q4** - **Add a `CancelledAt` timestamp?**: Matching `PaidAt`/`ShippedAt`.
➡️ Yes.

## Round 2: product owner (rules disclosed: R2, R5)

Product owner:

Q1: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q2: Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

Q3: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

Q4: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 3: agent

Two of your answers unlock new ground, and one needs a quick clarification before I lock it in.

❓ **Q6** - **Confirming Paid is still cancellable**: Your Q1 answer only mentioned shipped orders being refused — it didn't explicitly address `Paid` orders. To remove ambiguity: can both `Placed` *and* `Paid` orders be cancelled (only `Shipped` is refused with 409), or did you mean to restrict cancellation to `Placed` only?

➡️ Both `Placed` and `Paid` are cancellable; only `Shipped` is refused.

---

❓ **Q7** - **Is an actual refund action in scope?**: Your Q2 answer mentioned "no second refund," but there's no refund/payment-reversal mechanism anywhere in this codebase today — `Payments` is just an append-only record of what was paid. Should cancelling a `Paid` order perform any refund-related action inside `OrderService` itself (e.g. marking the payment refunded, emitting an event), or is "refund" entirely out of scope here — this feature only sets `Status = Cancelled`, stamps `CancelledAt`, and releases the stock reservation, with any actual money movement happening in a separate system/ticket?

➡️ Out of scope — no refund action is implemented here; cancellation is purely a status change plus stock release. (This also makes the "no second refund on repeat cancel" requirement trivially true, since there's nothing to repeat.)

## Round 3: product owner (rules disclosed: R2, R3, R4, R5)

Product owner:

Q6: A shipped order can never be cancelled; refuse with 409 and change nothing.

Q7: Cancelling must give the order's reserved stock back so other customers can buy it. Stock on hand does not change. If the order was paid, cancelling must record a refund for the full amount that was paid, exactly one refund per cancelled order. Show refunds on the order as a `refunds` array, each item with at least an `amount`; orders without a refund have an empty `refunds` array. Actually sending money back is handled by another team; we only record the refund. Cancelling an order that is already cancelled must succeed (200) and change nothing: no second stock release and no second refund, however much later the repeat request arrives.

## Round 4: agent

All three remaining branches are now answered, with one important new piece — refunds are in scope. Let me lay out the complete settled design so you can catch anything before I move on.

**Statuses & transitions**
- Cancellable from `Placed` or `Paid`.
- `Shipped` → always 409, order unchanged (no stock release, no refund, no `CancelledAt`).
- `Cancelled` is terminal — no other command (`Pay`, `Ship`, or future ones) can ever succeed on a cancelled order. *(your call — I'm treating this as reasonable since you deferred it)*
- Unknown order id → 404, same convention as existing endpoints.

**Idempotency**
- Cancelling an already-`Cancelled` order → 200, no-op: no second stock release, no second refund, no matter how late the repeat arrives.

**Side effects**
- Stock: release the reserved quantity for every order line (`Product.Release`, same mechanism as the existing partial-failure rollback in `PlaceAsync`). `OnHand` is never touched.
- Refund: if the order had been paid, record exactly one refund for the full amount paid (sum of recorded `Payments`, which today is always a single payment equal to `Order.Total`). No external call — this service only records the refund; actually returning money is another team's concern.

**Shape**
- `OrderDto` gains:
  - `CancelledAt (DateTimeOffset?)` — mirrors `PaidAt`/`ShippedAt`. *(assumption — you had no requirement)*
  - `Refunds (IReadOnlyList<RefundDto>)` — empty array if no refund; each item has at least `Amount`. I'll also add a `RefundedAt` timestamp, mirroring `PaymentDto`'s shape, unless you'd rather keep it to just `Amount`. *(assumption)*
- 409 body on a shipped-order cancel attempt: `{ code: "not_cancellable", message: "..." }`, following the existing `not_payable`/`not_shippable` naming convention. *(assumption)*

**Out of scope**
- No actual money movement / payment-gateway integration.
- No new query/list endpoint for refunds — they only appear nested in the order.

Does this match your intent, including the three assumptions I flagged? Once you confirm, I'll move on to writing it up with the domain-modeling skill (new `Cancelled` status, `Refund` concept, and likely a new ADR since this extends ADR 0002's forward-only rule).

## Round 4: product owner (rules disclosed: none)

Product owner:

Q1: I have no requirement on that. Do what you think is reasonable and note it as an assumption.

## Round 5: agent

Docs are in place:

- **`GLOSSARY.md`**: added `Cancel` and `Refund` terms, and updated `Status` to describe cancellation as a final side-branch rather than a forward step.
- **`docs/adr/0003-order-cancellation-is-a-final-side-branch.md`**: records why cancellation is allowed from `Placed`/`Paid` but not `Shipped`, why it's final, idempotent, and only records a refund rather than moving money.

That completes both skill passes (grilling, then domain-modeling). The settled design — status, idempotency, stock release, refund recording, and shape changes — is now captured in docs. No code has been written yet; let me know if you'd like me to implement it next.

## Calls

| stage | turns | cost (USD, est.) | wall s |
|---|---|---|---|
| clarify | 8 | 0.86405985 | 206.4 |
| po | 1 | 0.023021800000000002 | 11.8 |
| clarify | 1 | 0.20704649999999997 | 9.2 |
| po | 1 | 0.027245099999999998 | 14.3 |
| clarify | 1 | 0.1166301 | 78.3 |
| po | 1 | 0.0250261 | 12.5 |
| clarify | 1 | 0.12249840000000001 | 53.5 |
| po | 1 | 0.0367831 | 18.3 |
| clarify | 9 | 0.5958855 | 84.7 |
| po | 1 | 0.0107351 | 3.2 |
| spec | 5 | 0.83733 | 12.7 |
| implement | 66 | 3.558817950000001 | 603.0 |
| fix | 16 | 2.7095325 | 149.5 |
