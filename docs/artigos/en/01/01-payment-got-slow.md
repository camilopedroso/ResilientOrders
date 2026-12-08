# Payment got slow, and Orders got slow right along with it

![Payment got slow, and Orders got slow right along with it: the Client calls Orders, which waits on a Payment service that is slow, down or hung, until the 100-second default timeout](images/01-cover.png)

In the previous article, I built the skeleton of an Orders microservice and promised that the next step would be to provoke the problem. Promise kept: Orders now calls a Payment service with no protection at all, and in this article we'll see what happens when that neighbor has a bad day. Spoiler: it isn't pretty.

## An unstable neighbor, on purpose

First, I needed a Payment service that would fail whenever I told it to. The payment service is a minimal, separate API, with one endpoint to authorize payments and another one, **PUT /api/simulation**, that changes its behavior while the service is running: latency, error rate and a "down" mode.

![The request that makes the Payment service 5 seconds slower. Code: PUT /api/simulation { "latencyMs": 5000 }](../../codigo/01/01-simulacao-latencia.png)

This service taught me something new: the field that holds the current simulation is **volatile**, and I had never used that keyword. Every payment request reads that field, and the PUT replaces it, on different threads and without a lock. **volatile** makes every read actually go to memory, and it guarantees that no thread sees the new reference before the object is fully built. Here it is enough because the simulation is an immutable record, replaced as a whole: there is no "read, modify, write" cycle. For a **counter++**, it wouldn't be enough: you'd need **Interlocked** or a **lock**.

## Orders

Placing an order now works like this:

1. save the order as **Pending**;
2. call Payment;
3. mark the order as **Paid** and save it again.

The call is as simple as it gets: a POST and an **EnsureSuccessStatusCode()**. No timeout of its own, no retry, no error handling. On purpose.

Simple, but not naive: the **HttpClient** comes from **IHttpClientFactory**, which exists to avoid two classic traps. Creating a **new HttpClient()** for every call opens new connections every time, and, under load, you run out of ports (the famous *socket exhaustion*). Using a single **HttpClient** forever solves that, but it never checks DNS again: if the service changes its address, the client keeps hitting the old IP. The factory keeps the connections in a pool and renews the handler every 2 minutes, and that's how it avoids both.

I confess this part hit home. If memory serves, at EVERY company I've worked for, the "client" that called the API created its own **new HttpClient()** inside it. We would have benefited a lot from this.

And there's a bonus: the factory builds a pipeline of handlers, like ASP NET Core middleware. That's where retry and the circuit breaker will come in later, without changing a single line of the call.

## The damage

With everything running in Docker Compose, I changed the simulation and placed orders:

![What POST /api/orders did in each Payment scenario: healthy, 201 with the order Paid; slow (5 s), 201, but in 5.25 s; down, 500, and the order stuck in Pending; hung, 500 after exactly 100 s](images/01-measurements.png)

**Slow:** Orders inherits the whole delay, and whoever called it has no idea the problem is somewhere else.

**Hung:** Orders waited 100 seconds, the **HttpClient** default timeout, and only then gave up:

![The exception in Orders after 100 seconds: TaskCanceledException: The request was canceled due to the configured HttpClient.Timeout of 100 seconds elapsing.](../../codigo/01/01-timeout-100s.png)

A hundred seconds is an eternity. No user waits that long: they hit F5, and every new attempt is one more call stuck waiting on Payment.

**Down:** Payment answered 503 ("unavailable, try again later"), and that information got lost along the way: the client gets a generic 500. In Development it's even worse, because the body carries the whole stack trace. In production, it would come back empty, which doesn't help anyone either.

And the worst damage is the silent one.

![The silent damage: on the first attempt, order A is saved as Pending and, with Payment down, the client gets a 500; on the second, order B is saved and paid; in the database, order A stays Pending forever](images/01-silent-damage.png)

The order was saved as **Pending** before the call, and it stayed that way. If the client tries again once Payment is back, a second order is born, paid, and the first one stays **Pending** forever. I wrote a test that does exactly that and checks the database: **Pending**, then **Paid**. These tests describe today's damage, and each step that fixes part of it will change the matching test together with the decision. If you want to see it with your own eyes, the script is in the repository's **_requests/orders.rest**, section 4.

## The architecture test caught me

This was my favorite moment of the step! When I added the status, the first version put the domain's **OrderStatus** enum in the read DTO. It compiled, and all the behavior tests passed. The architecture test didn't (the project's test messages are in Portuguese):

![The architecture test failure: Api_Should_Not_Use_Domain_Entities_Or_Data_Access [FAIL] Expected result.IsSuccessful to be True because a API trabalha com read models e contratos; as entidades ficam na Application. Violações: ResilientOrders.Api.Common.Mapping.OrderMappings](../../codigo/01/01-teste-arquitetura.png)

In English: "the API works with read models and contracts; the entities stay in the Application. Violations: ...OrderMappings". The API had started to depend on the aggregate through a path nobody would notice in a quick review. I fixed the code, not the test: the status leaves the Application as text. That's exactly what these tests are for.

My first piece of advice on this journey: write architecture tests! I'll never skip them again.

## You may have noticed...

...that the tables only have primary keys, not a single extra index. That's on purpose: every index exists because some query uses it, and today every query looks things up by id. The key of **order_items** is **(order_id, line_number)**. Since it starts with the order, it already works as the index for the foreign key (a classic oversight that doesn't happen here), and it also returns the items in the sequence they were sent.

**customer_id** and **status** have no index because nothing queries them, and an index without a query is just a cost on every write. When one is needed, a partial index (**WHERE status = 'Pending'**, SQL Server's *filtered index*) will do the job cheaply. The first index designed on purpose comes with the outbox, later in the series.

## What's next

The next step is **controlled failure**: standardized error responses, with stable codes, and a global exception handler. Payment's 503 will no longer turn into a silent 500, and the stack trace will leave the response body for good.

## Links

- Repository: https://github.com/camilopedroso/ResilientOrders
- Commit that closes step 1: https://github.com/camilopedroso/ResilientOrders/commit/166434003a5b7fe7b8ae62651688ce9747ab5560

So, **have you ever found a new HttpClient() per call in production?** Or a service waiting 100 seconds for another one? Tell me in the comments.
