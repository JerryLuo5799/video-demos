Add order cancellation to OrderService.

- Endpoint: `POST /orders/{id}/cancel`, no request body.
- When the order is cancelled: 200 with the order (same shape as `GET /orders/{id}`), and its status is `Cancelled`.
- When the order can't be cancelled: 409 with `{ code, message }`, like the other commands.
- Unknown order: 404.
