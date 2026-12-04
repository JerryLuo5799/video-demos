# Glossary

Every term used in code, API and docs. Use these words; don't invent synonyms.

## Orders

- **Order**: a customer's request to buy one or more products. Has exactly one **status** at a time.
- **Order line**: one product (SKU) and a quantity within an order. The unit price is copied from the product when the order is placed and never changes afterwards.
- **Total**: sum of all line totals (quantity × unit price).
- **Place**: create an order. Placing reserves stock for every line; if any line cannot be reserved, nothing is reserved and the order is not created.
- **Pay**: record a **payment** for the full total. Only a `Placed` order can be paid.
- **Payment**: money received for an order, identified by a **payment reference** from the payment provider. Amount always equals the order total.
- **Ship**: hand the goods to the carrier with a **tracking number**. Only a `Paid` order can be shipped. Shipping commits the stock reservation.
- **Status**: `Placed` → `Paid` → `Shipped`. Status only moves forward (ADR 0002).

## Stock

- **On hand**: units physically in the warehouse.
- **Reserved**: units promised to orders that have not shipped yet.
- **Available**: on hand − reserved. New orders can only reserve available units.
- **Reserve**: move units from available to reserved when an order is placed.
- **Release**: give reserved units back to available when an order no longer needs them.
- **Commit (a reservation)**: when goods ship, reserved units leave the warehouse: on hand and reserved both go down.

## Conventions

- **Idempotent command**: repeating a command that already took effect succeeds and changes nothing (ADR 0002).
- **Current time**: always from the injected `TimeProvider`, never `DateTime.Now`/`UtcNow` (ADR 0001).
