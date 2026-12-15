# The health check that would take everything down

![Cover: building in public, step 4, health checks. The health check that would take everything down: Payment goes down, and the three Orders instances go down with it, because their ready check depended on it](images/04-cover.png)

So far, the series has looked inside a request: Payment getting slow, the error that becomes a 503, the log that tells what happened. This step looks at the service from the outside.

In production, a service rarely runs alone. Several copies of it stay up, the **instances** (or replicas), and in front of them there is someone who distributes the requests: a **load balancer** (which spreads the traffic across the copies) or an **orchestrator** such as **Kubernetes** (the platform that starts the containers, watches each one and restarts whatever got stuck). That someone has to answer one question all the time: **which instance do I send this request to?**

If it sends the request to an instance that lost its database, the request fails. If it doesn't notice that a process got stuck, the process stays there, taking up space and serving no one. The **health check** is how the instance answers: an address it exposes itself, telling how it's doing.

And here lies the trap that gives this post its name: a poorly thought-out health check can take every instance down at once, because of a service that isn't even theirs.

## Two questions, two addresses

The orchestrator actually asks two different questions, and each one got its own address in the API:

![Table: the two questions of the health check. /health/live asks whether the process is alive; here, it checks nothing; if it fails, the orchestrator restarts the process. /health/ready asks whether it can send traffic; here, it checks the database; if it fails, the orchestrator takes the instance out of load balancing, without restarting it, and sends traffic again once it answers. Payment is in neither of them.](images/04-two-questions.png)

- **/health/live**, the question "is the process alive?". If the answer is no, the way out is to restart it.
- **/health/ready**, the question "can I send traffic to this instance?". If it's no, the instance leaves load balancing for a while, without being restarted, and comes back when it answers yes.

The answer is as simple as it gets: status 200 with the text **Healthy**, or 503 (the "I can't handle this right now" from post 02) with **Unhealthy**. With the database up and with it stopped (only the headers that matter here):

![/health/ready with the database up and with it stopped: $ curl -i http://localhost:5139/health/ready HTTP/1.1 200 OK Content-Type: text/plain Healthy $ docker compose stop db $ curl -i http://localhost:5139/health/ready HTTP/1.1 503 Service Unavailable Content-Type: text/plain Unhealthy](../../codigo/04/04-codigo-curl-ready.png)

With the database stopped, **/health/live** keeps answering 200. And that's no oversight: if the live check looked at the database, a database outage would make the orchestrator restart every instance. But restarting doesn't fix the database. The instances would come back, the database would still be down, the live check would fail again, and the orchestrator would restart them once more, in an endless loop. Worse: here, the API applies the database scripts on startup, and without a database it doesn't even start. **The live check should only fail when a restart fixes the problem.**

## The trap: Payment left out of ready

The plan for this step said, from day one: "**/health/ready** with the database and Payment". It seemed obvious. Orders needs Payment to complete an order, so the ready check should confirm that Payment answers, right?

In the proposal for this step, the AI pointed out the problem, and I agreed right away. Picture three Orders instances and Payment going down:

![Diagram of the cascading failure. With Payment in the ready check, Payment goes down, the ready check of all three Orders instances fails at the same time, and the orchestrator takes all three out of load balancing: even the GET of an order, which doesn't need Payment, starts to fail. With only the database in the ready check, Payment goes down, the three instances stay up, the GET works and the POST answers 503 Payment.Unavailable, a clear error.](images/04-cascade.png)

1. Payment goes down.
2. The ready check of all three instances starts answering 503, all at the same time, because they all check the same Payment.
3. The orchestrator does exactly what it should: it takes every instance that isn't ready out of load balancing. All three.
4. No one is left to serve. The **GET** of an order, which only reads the database and doesn't even talk to Payment, starts failing too.

That's a **cascading failure**, the very problem this whole series tries to avoid, caused by the tool that was supposed to protect the service. And there's a detail that hurts: since post 02, Orders has known how to answer a Payment outage with a 503 **Payment.Unavailable**, a clear error with a stable code. With Payment in the ready check, whoever called the API wouldn't even get that, because there would be no instance left to answer.

The rule that stuck: **the ready check only looks at what belongs to the instance itself and without which it's useless**. The database is in: without it, Orders can't write or read a single order. Payment is out: its outage is handled on each call, with the 503, and later on with timeout, retry and circuit breaker.

And outside the demo, the argument gets even stronger. Here, Payment is a simulated service, but in real life a payment service is usually a middleman (a proxy): it forwards the charge to an external provider, such as a payment gateway or the card acquirer, and records each transaction in a database. When it fails, the problem may be in the provider's server, in the database that records the payments or in the network between them: far from Orders, and sometimes even outside the company. Restarting the Orders instances, or taking them out of traffic, fixes none of that. **A health check should only lead to an action that solves the problem it found.**

And the question that comes next: "so nobody finds out that Payment went down?". We do find out, through another path: every call that fails leaves a Warning with **Payment.Unavailable** in the log, and the technical dashboard from post 03.4 shows the error rate going up right away. The health check answers a single question, "do I send traffic here?", and it isn't a tool for monitoring dependencies.

(If someday it's worth showing Payment in the health check, there's a middle ground: the **Degraded** status, which still answers 200 and doesn't take the instance down. For now, no need.)

## What we did

### The database check

In .NET, a check is a class that implements the **IHealthCheck** interface: a single method, **CheckHealthAsync**, which returns a **HealthCheckResult** with one of three statuses: **Healthy**, **Degraded** or **Unhealthy**. For each status there's a method that creates the result: **HealthCheckResult.Healthy()**, **.Degraded()** and **.Unhealthy()**. Our check runs a **SELECT 1** and only uses the first one, because the failure arrives by another path (I'll get to which one in a moment):

![The database check, a SELECT 1. Code: internal sealed class DatabaseHealthCheck(NpgsqlDataSource dataSource) : IHealthCheck { private const string Sql = "SELECT 1"; public async Task<HealthCheckResult> CheckHealthAsync( HealthCheckContext context, CancellationToken cancellationToken = default) { await using NpgsqlCommand command = dataSource.CreateCommand(Sql); await command.ExecuteScalarAsync(cancellationToken); HealthCheckResult healthy = HealthCheckResult.Healthy(); return healthy; } }](../../codigo/04/04-codigo-health-check.png)

Three choices behind these lines:

- **The same path as the requests.** The **NpgsqlDataSource** is the same one the rest of the application uses, with the same connection pool and the same connection string. If the check can talk to the database, a request can too.
- **Cheap, because it runs all the time.** The check runs every few seconds, on every instance. A heavy query in the health check turns into constant load on the database; **SELECT 1** only asks "are you there?".
- **No try/catch.** If the database is down, the command throws an exception, and the .NET health check service catches it, marks the check as **Unhealthy** and keeps the exception with it. Handling it here would repeat what the framework already does.

There's a ready-made package for this (**AspNetCore.HealthChecks.NpgSql**). The difference lies in what we gain: with 15 lines of our own, the project gets no new dependency, and whoever reads it sees what happens inside.

(In the next post, this class gets one more line, and it comes with a good story.)

### The registration

The check is registered along with the rest of the infrastructure layer:

![The registration of the check, with the ready label and the timeout. Code: services.AddHealthChecks() .AddCheck<DatabaseHealthCheck>( "database", tags: [ReadinessTag], timeout: DatabaseCheckTimeout);](../../codigo/04/04-codigo-registro.png)

- **"database"** is the name of the check, which shows up in the result.
- **tags** is a label, **"ready"**: it's what the readiness endpoint uses to choose what to run.
- **timeout** is 5 seconds. Without it, a stuck database would hold the check for the 15 seconds of the connection timeout in Npgsql (the PostgreSQL driver for .NET); with it, the answer comes sooner: **Unhealthy**.

### The two endpoints

The addresses are mapped with **MapHealthChecks**, from ASP.NET Core itself (simplified excerpt):

![The two endpoints, each with its own Predicate. Code: HealthCheckOptions liveOptions = new() { Predicate = _ => false }; HealthCheckOptions readyOptions = new() { Predicate = IsReadinessCheck }; endpoints.MapHealthChecks("/health/live", liveOptions); endpoints.MapHealthChecks("/health/ready", readyOptions);](../../codigo/04/04-codigo-endpoints.png)

The **Predicate** is a function that chooses which checks run at each address. In the live one, **_ => false** rejects them all: the address answers 200 without checking anything, because if the API can answer, the process is alive. In the ready one, **IsReadinessCheck** picks the ones labeled **"ready"** (today, only the database).

### Why not a controller?

If the whole API uses controllers, why were the health checks left out of them? The choice has three reasons:

- **MapHealthChecks already does all the work.** It runs the checks filtered by the **Predicate**, applies each one's timeout, turns an exception into **Unhealthy** and translates the result into 200 or 503. In a controller, all of that would be our own code, to write, maintain and test.
- **It isn't part of the business API.** The controllers are the contract with whoever places orders. **/health** is for the infrastructure (the compose, the load balancer, Kubernetes) and stays outside the controllers' conventions, such as the error format with **errorCodes** from post 02.
- **It's lighter.** The health check request arrives every few seconds. Mapped directly, it doesn't go through the MVC path (choosing the action, reading the body, running the filters).

The two coexist without friction: in **Program.cs**, **MapControllers()** and **MapHealthEndpoints()** come one after the other.

## What if the database changes someday?

**Npgsql** inside the check class raises a question every team faces someday: if the database is replaced by, say, SQL Server, how much of the code changes? Some of it does, but only in one layer:

![Table: what would change in a switch from PostgreSQL to SQL Server. Changes, in the Infrastructure: DependencyInjection (the NpgsqlDataSource), UnitOfWork, OrderQueries and SchemaMigrator (the ADO.NET types and the SQL), the .sql scripts, DatabaseTracing (the span names), the command type in DatabaseHealthCheck and the test database. One line changes in the API: the OpenTelemetry span source. Doesn't change: the Domain, the Application, the controllers, the /health endpoints and what they answer.](images/04-database-swap.png)

Switching databases is a big project in any company, and the nightmare is finding out, halfway through, that the database leaked everywhere: a query written straight into a controller, a driver type inside a business rule. Here, the switch has a known size before it starts: one layer, the **Infrastructure**, and one line of configuration. The Domain and the Application only know interfaces, such as **IUnitOfWork** and **IOrderQueries**, and have no idea which database sits behind them.

And the best part: **this is guaranteed, not just agreed upon**. Since the start of the series, the project has had architecture tests, written with **NetArchTest** (a library that inspects the compiled code and checks dependency rules between the layers). One of them forbids the API from using Npgsql:

![The architecture rule that forbids the API from using Npgsql. Code: Types.InAssembly(Layers.Api) .ShouldNot() .HaveDependencyOnAny("ResilientOrders.Domain.OrderAggregate", "ResilientOrders.Infrastructure.Persistence", "System.Data", "Npgsql") .GetResult() .ShouldPass( "a API trabalha com read models e contratos; as entidades " + "ficam na Application");](../../codigo/04/04-codigo-regra.png)

(The project's messages are in Portuguese. This one says: "the API works with read models and contracts; the entities stay in the Application".)

To see the rule at work, I tried the most tempting shortcut of this step: writing the database check straight in the API, with Npgsql, without going through the Infrastructure. **The code compiled**, because the API sees Npgsql through its reference to the Infrastructure. What stopped it was the test:

![The failure of the architecture test, pointing to the class that broke the rule: Com falha LayerDependencyTests.Api_Should_Not_Use_Domain_Entities_Or_Data_Access Expected result.IsSuccessful to be True because a API trabalha com read models e contratos; as entidades ficam na Application. Violações: ResilientOrders.Api.Common.Health.DatabaseHealthCheck, but found False.](../../codigo/04/04-codigo-falha.png)

("Com falha" means "failed", and "Violações", "violations".) The test points to the exact class that broke the rule. **The compiler let it through; the test didn't.** It's the same test that, back in step 1, caught a domain enum leaking into the API. It costs almost nothing to maintain and watches every commit.

## Limits

- **The health check tells what the instance sees, not what the customer feels.** An API answering in 10 seconds is still **Healthy**. Slowness is a matter for the latency panels and, later on, for the timeout.
- **A 200 isn't a promise.** The ready check says the database answered just now; the next request may still fail. It reduces the traffic sent to instances with problems; it doesn't eliminate failures.
- **The orchestrator is the one who acts.** In this project, the environment is Docker Compose, and the compose alone neither restarts anyone nor takes anyone out of traffic. The next post shows what it does with these answers.

## What's ahead

A health check called every few seconds has a side effect: it floods the logs and the traces. In the next post, the **silent health check**: how to take **/health** out of the log and the APM without losing the record of when the instance was down, the trace that kept showing up on its own every 10 seconds, and the compose checking the containers' health without installing **curl** in the image.

## Links

- Repository: https://github.com/camilopedroso/ResilientOrders
- The health checks: https://github.com/camilopedroso/ResilientOrders/commit/409aa8b80d777c02c05b1698198abc63c3909de9

So, **do the health checks of your services look at external dependencies?** Have you ever seen one take everything down? Tell me in the comments.
