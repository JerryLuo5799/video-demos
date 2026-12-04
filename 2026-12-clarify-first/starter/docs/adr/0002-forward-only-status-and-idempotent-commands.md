# 0002. Order status only moves forward; commands are idempotent

- Status: accepted
- Date: 2026-10-21

## Context

Clients (the web shop, the warehouse system) retry requests after timeouts. Early versions recorded a payment twice and moved stock twice when a request was retried. Support also asked us to "un-ship" an order once, which corrupted stock.

## Decision

1. An order's status only moves forward: `Placed` → `Paid` → `Shipped`. Once shipped, an order is final; nothing may change it.
2. Every command is idempotent. Repeating a command that already took effect returns success and changes nothing:
   - paying again with the same payment reference does not add a payment;
   - shipping again with the same tracking number does not commit stock again.
   A conflicting repeat (e.g. shipping again with a different tracking number) is a 409.
3. Side effects on stock (reserve, release, commit) happen exactly once per state change, in the same `SaveChanges` as the state change.

## Consequences

Handlers check whether the command already took effect before touching stock. Any new command must follow the same rules.
