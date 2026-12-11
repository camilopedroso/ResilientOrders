# Building a resilient microservice

![Building a resilient microservice: the Orders service connected to the client, the database and the queue, with the Payment service slow or down](images/00-cover.png)

Every distributed system has a bad day. The payment service gets slow, the database takes its time to answer, the queue piles up messages, someone deploys in the middle of the afternoon. The question is not *whether* a dependency will fail, but *what my service does when it fails*: does it wait forever, take its callers down with it, charge the customer twice?

Resilience is the answer to that question. And I want to study it the way that teaches the most: by building.

## The series

Step by step, I'm going to build an **Orders** microservice. It starts with no protection at all. Each step adds one resilience pattern (timeout, retry, circuit breaker, idempotency, outbox...), always in the same cycle:

1. **Show the problem** with a real failure: a test or a request that breaks *before* the change.
2. **Implement the pattern**, with tests that prove the new behavior.
3. **Publish an article** like this one, linking to the commit that closed the step.

All the code lives in a public repository. You can read every change in its commit, run the project on your machine and disagree with my decisions in the comments (please, do disagree).

## The domain

![The domain: the Orders service, PostgreSQL and, in the next steps, the simulated Payment service and messaging on a queue](images/00-domain.png)

The service records orders: a customer, a list of items, the quantity and unit price of each one, and a total computed by the order itself. In the next step, it will start calling a **simulated Payment** service, where I control the latency, the error rate and the outages. That unstable neighbor is what will drive almost everything that comes after.

Two deliberate simplifications, because they teach nothing about resilience:

- **There is no product catalog.** A product is just an identifier, and the price comes in the request. A catalog would be one more CRUD screen, not one more lesson.
- **There is no authentication.** It matters in a real system, but it would pull the series off its focus.

## The architecture

![The architecture: the layers, with dependencies pointing inward, and the path of a command through the decorators](images/00-architecture.png)

Step 0 was building the skeleton, and it already holds more decisions than it seems:

- **Clean Architecture with CQRS, without a mediator.** Commands and queries have their own handlers, and cross-cutting behavior (logging and validation, for now) comes in through *decorators* that wrap the handlers: **LoggingDecorator → ValidationDecorator → handler**. No mediator library: there are only a few interfaces, and you can read the whole chain.
- **Expected failures are values, not exceptions.** The handler returns a **Result<T>**: either the order, or a list of errors with stable codes (**Order.NoItems**, **Order.InvalidUnitPriceDecimalPlaces**). Exceptions are left for what is truly unexpected.
- **ADO NET with PostgreSQL**, instead of Entity Framework with SQL Server. In my tests, ADO NET used less memory, and the PostgreSQL container is much lighter than the SQL Server one. Those savings will pay the bill of the observability step, when Elasticsearch, Kibana and the APM Server join the same Docker Compose. As a bonus, the SQL is explicit, which will help show the outbox transaction and the database retry. Wherever PostgreSQL differs from SQL Server, the code has a comment showing how it would look in T-SQL.
- **Tests against a real database.** The integration tests start a PostgreSQL in a container (Testcontainers), instead of an in-memory database that behaves differently from the real one.

To run it, all you need is Docker: **docker compose up --build** starts PostgreSQL and the API, and the API creates its own tables. The repository has a **.rest** file with a tour of the endpoints, from the happy path to the errors.

## A rule the compiler can't see

The part of step 0 I liked the most was the **architecture tests**. CQRS says a query reads through the read side and never touches the write-side repository. But if someone injects the repository into a query handler, the code compiles just fine.

With NetArchTest, that rule becomes a test. I broke it just to watch the test complain, and this was the result (the project's test messages are in Portuguese):

![The architecture test failure: Queries_Should_Not_Use_The_Write_Side(writeSide: IOrderRepository) [FAIL] Expected result.IsSuccessful to be True because as queries leem pelas projeções I*Queries, nunca pelos agregados nem pela unit of work (CQRS). Violações: ResilientOrders.Application.Orders.Queries.GetOrderById.GetOrderByIdQueryHandler](../../codigo/00/00-teste-arquitetura.png)

In English: "queries read through the I*Queries projections, never through the aggregates or the unit of work (CQRS). Violations: ...GetOrderByIdQueryHandler". The test says which rule was broken, why, and exactly which class to fix. All in all, step 0 ends with 83 tests: domain, application, database integration, API integration and architecture. From here on, new code has to pass them **without changing the tests**. An architecture test only changes together with an architecture decision.

## A project for four hands (two of them, an AI's)

This project started with an interview question. A friend was asked about resilience in microservices, and I kept thinking about how I would answer it. I asked Claude, Anthropic's AI, the same question, and told it what my answer would be. A study plan came out of that conversation and, soon after, the idea of sharing the journey here.

The core decisions are mine, and many of the resilience measures in this series I learned in production, over the course of my career: rate limiting per IP, deduplication, structured errors with stable codes, retries only for transient errors. Here, each one will become a step. Claude brought alternatives, with the cost of each one, and wrote most of the code and the tests, always one step at a time and with my review before every commit.

This is the first time I've used an AI to really write code, and how this partnership works deserves a text of its own: I tell the details in a separate post.

## What's next

The next step is to provoke the problem: Orders will call Payment with no protection at all, and I'll show what happens when Payment gets slow or goes down. After that, one pattern at a time:

- **Controlled failure:** standardized error responses and a global exception handler.
- **Observability:** OpenTelemetry and the Elastic Stack, with structured logs for Kibana dashboards and a latency history, so every following step can show its effect on the traces.
- **Health checks, timeout, retry with backoff and jitter, circuit breaker.**
- **Idempotency**, so a repeated request doesn't charge the customer twice.
- **Outbox, queue, dead letter and saga with compensation.**
- **Rate limiting, graceful shutdown and multiple replicas.**

## Links

- Repository: https://github.com/camilopedroso/ResilientOrders
- Commit that closes step 0: https://github.com/camilopedroso/ResilientOrders/commit/8f4a386a4e18e1e433b5cc4de5f5985a4a61cf4b

A question to get started: **which dependency failure has taken down one of your services?** Was it slowness, an outage, a duplicate message? Tell me in the comments. I want to use real cases in the next articles.
