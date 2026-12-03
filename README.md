## ASP.NETCore Web API Sample

This repository is a sample ASP.NET Core Web API (.NET 7) project.

## Features & Technologies
- ASP.NET Core Web API
- Entity Framework Core
- Clean Architecture
- Unit Of Work Pattern
- Repository Service Pattern
- TDD
- PostgreSQL
- Docker

## Get started

#### 1. Clone the repository

```
git clone https://github.com/SaraRasoulian/WebAPI-Sample-DotNet-7.git
```
#### 2. Start with docker compose

Make sure [docker](https://docs.docker.com/get-docker/) is installed on your machine.

Run the following command in project directory:

```
docker-compose up -d
```

Docker compose in this project includes 3 services: web API application, postgres and pgadmin4.

- Web API application will be running and listening at `http://localhost:5000`

- Postgres database will be listening at `http://localhost:5433`

- PgAdmin4 web interface will be listening at `http://localhost:8080`


To apply your modified code, you can add build option:

```
  docker-compose up -d --build
```

To stop and remove all containers, use the following command:

```
  docker-compose down
```


#### 3. Run the migrations

Open Sample.sln file in visual studio, then in package manager console tab, run:

```
update-database
```

This command will generate the database schema in postgres container.

## Orders API (`/orders`)

Minimal API port of the Play orders routes (`src/WebApi/Orders`). Orders are kept in an in-memory store until the EF Core orders model lands.

| Method | Path | Success | Errors |
|---|---|---|---|
| GET | `/orders?status=pending&customerId=cust-42&offset=0&limit=20` (all parameters optional) | 200, JSON array, `X-Total-Count` header | 400 bad query parameter |
| POST | `/orders` | 201, order body, `Location: /orders/{id}` | 400 invalid JSON/payload, 413 body over 100 KiB, 415 non-JSON body |
| GET | `/orders/{id}` | 200, order body | 400 malformed UUID, 404 unknown id |
| PATCH | `/orders/{id}` (`status` and/or `items`) | 200, updated order | 400, 404, 409 disallowed status transition, items change after `pending` or concurrent update, 413 body over 100 KiB, 415 |

Request bodies are limited to 100 KiB (Play's default JSON parser buffer), at most 100 items and a `unitPrice` of 1,000,000,000. Other methods on these paths return Play's 404 error body. Responses use `Content-Type: application/json`. Errors follow Play's `JsonHttpErrorHandler` shape, with Play `JsError.toJson` output under `details` for validation failures:

```json
{"error":{"requestId":3,"message":"Invalid order payload","details":{"obj.items":[{"msg":["error.minLength"],"args":[1]}]}}}
```

`tests/WebApi.Tests/Pact/pacts` holds hand-written stand-in pacts for `storefront-web`, `ops-backoffice` and `partner-gateway`, derived from the SCN-16 contract and verified against the running endpoints by `dotnet test`. They are not the consumers' published pacts: a green run shows the provider matches these stand-ins, not that the three apps are compatible. Replace them with the real pacts (or a Pact Broker source) before relying on the result.

## Contributions
Contributions are welcomed! If you identify areas for improvement, please feel free to raise an issue or submit a pull request.
