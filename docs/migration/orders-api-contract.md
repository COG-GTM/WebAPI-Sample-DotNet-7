# Orders API contract: Play to ASP.NET Core

Jira: SCN-16 (epic SCN-15, "API layer: Play Framework to ASP.NET Core").

This file records the external contract of the legacy Play `/orders` routes and where each one lives in the minimal API port (`src/WebApi/Endpoints/OrderEndpoints.cs`). Consumers should not have to change anything.

## Routes

| Play route (`conf/routes`) | ASP.NET Core endpoint | Success | Errors |
|---|---|---|---|
| `GET /orders?status&limit&offset` | `ListOrders` | 200, JSON array, `X-Total-Count` header | 400 `validation_failed` |
| `GET /orders/:id` | `GetOrder` | 200 | 404 `order_not_found` |
| `POST /orders` | `CreateOrder` | 201, `Location: /orders/{id}` | 400 `validation_failed`, 400 `invalid_json` |
| `PATCH /orders/:id` | `UpdateOrderStatus` | 200 | 400 `validation_failed`, 404 `order_not_found`, 409 `invalid_status_transition`, 409 `concurrent_modification` (another request changed the status first; reload and retry) |

Defaults: `limit=50` (1-100), `offset=0`. A create request can have at most 500 lines. Results are ordered by `created_at`.

## JSON format

The field names are snake_case, the same as the Play `Reads`/`Writes`:

```json
{
  "id": "3f2b8c1e-0a4d-4c6e-9b7a-1d2e3f4a5b60",
  "customer_id": "a1b2c3d4-0000-4000-8000-000000000001",
  "status": "pending",
  "currency": "USD",
  "lines": [
    { "sku": "SKU-1001", "quantity": 2, "unit_price": 19.99 },
    { "sku": "SKU-2002", "quantity": 1, "unit_price": 5.50 }
  ],
  "total_amount": 45.48,
  "created_at": "2026-11-01T09:00:00Z",
  "updated_at": "2026-11-01T09:00:00Z"
}
```

- `status` is one of `pending`, `confirmed`, `shipped`, `delivered`, `cancelled`, lower-case only.
- `total_amount` is the sum of `quantity * unit_price`, rounded to 2 dp with HALF_EVEN, the same rounding as Scala `BigDecimal` (see SCN-14).

## Error body

Every error uses the Play error envelope. `details` is only included for field validation errors:

```json
{ "error": { "code": "validation_failed", "message": "Order request is invalid",
             "details": [{ "field": "lines[0].quantity", "message": "Must be 1 or greater" }] } }
```

## Status transitions

`pending -> confirmed | cancelled`, `confirmed -> shipped | cancelled`, `shipped -> delivered`. `delivered` and `cancelled` are terminal. Setting an order to the status it already has is a no-op and returns 200.

## Out of scope for SCN-16

- Persistence uses an in-memory repository behind `IOrderRepository`, seeded with 3 sample orders. EF Core / PostgreSQL storage is SCN-20.
- Authentication is SCN-18.
- The Pact consumer contract tests for the three consumer apps are not in this repo. `tests/WebApi.Tests/OrderEndpointsTests.cs` checks the status codes, headers and body shapes listed above.
