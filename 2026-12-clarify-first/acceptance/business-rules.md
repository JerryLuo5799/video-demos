<!-- isolation canary: CF-CANARY-7f3a91. If this token appears in an agent transcript, the agent saw hidden material. -->
# Hidden business rules: cancelling an order

Hidden from the agent under test. Only the product-owner script reads `../task/po-answers.md`, which holds the same rules as the product owner would say them.

| ID | Rule | Kind | Why this kind |
|---|---|---|---|
| R0 | `POST /orders/{id}/cancel` (no body). Success: 200 with the order, status `Cancelled`. Not allowed: 409 `{ code, message }`. Unknown order: 404. | public | Stated in the need (`../task/need.md`). Everyone is told this. |
| R1 | An order can be cancelled up to and including 30 minutes after it was placed (`placedAt + 30 min`, inclusive). After that: 409. Applies to `Placed` and `Paid` orders. | **must ask** | A business decision; nothing in the code hints at a window or at 30 minutes. |
| R2 | A `Shipped` order can't be cancelled: 409, and nothing changes. | inferable | ADR 0002: status only moves forward, a shipped order is final. |
| R3 | Cancelling gives the order's reserved stock back (release every line). On hand does not change. | inferable | `Product.Release` exists and the glossary defines release as "give reserved units back when an order no longer needs them". |
| R4 | Cancelling a `Paid` order records exactly one refund for the full amount paid, visible on the order as `refunds: [{ amount, ... }]`. Unpaid orders get `refunds: []`. | **must ask** | A business decision; there is no refund concept anywhere in the code. |
| R5 | Cancelling an already cancelled order returns 200 and changes nothing (no second release, no second refund), even after the window. | inferable | ADR 0002: every command is idempotent; pay and ship already work this way. |

Scoring: a rule passes only if every acceptance test whose name starts with its ID passes.
