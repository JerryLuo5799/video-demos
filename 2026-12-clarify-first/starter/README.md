# OrderService

A small order service: place orders, pay, ship, and track stock.

- ASP.NET Core minimal API, EF Core with an in-memory SQLite database (each run starts empty, seeded with three products).
- `OrderService.Domain`: entities and business rules. `OrderService.Infrastructure`: EF Core. `OrderService.Api`: endpoints and handlers. `OrderService.Tests`: unit and API tests.
- Domain vocabulary is in [GLOSSARY.md](GLOSSARY.md); past decisions are in [docs/adr/](docs/adr/).

## Commands

```bash
dotnet build OrderService.slnx
dotnet test OrderService.slnx
dotnet run --project OrderService.Api
```

## API

| Method | Path | Body | Result |
|---|---|---|---|
| GET | `/products` | | all products with stock |
| GET | `/products/{sku}` | | one product |
| POST | `/orders` | `{ customerId, lines: [{ sku, quantity }] }` | 201 order; 409 `out_of_stock` / `unknown_product` |
| GET | `/orders?customerId=` | | orders |
| GET | `/orders/{id}` | | order; 404 |
| POST | `/orders/{id}/pay` | `{ paymentReference, amount }` | 200 order; 409 `not_payable` / `amount_mismatch` |
| POST | `/orders/{id}/ship` | `{ trackingNumber }` | 200 order; 409 `not_shippable` / `already_shipped` |

Rule violations return 409 with `{ code, message }`. Order status is serialized as a string: `Placed`, `Paid`, `Shipped`.
