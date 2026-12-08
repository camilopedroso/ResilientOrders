# "The client did A, and the platform responded B"

![The client did A, and the platform responded B: one order, seven log entries, all tied together by the same trace id](images/03-cover.png)

Anyone who has ever supported an API knows the conversation. A ticket comes in: "the client sent a perfectly good order, and the platform responded wrong". On the other side, someone swears the order came in broken. Without the request and the response stored somewhere, the discussion becomes one person's word against another's, and whoever talks loudest wins.

Step 3 of the series is **observability**: the ability to understand what a service is doing just by looking at what it leaves behind. The topic is too big for a single post, so it comes in several. This is the first one, and it covers the foundation of everything: **logs**. The next ones cover setting up the Elastic Stack, traces, a problem with money that turned into text, and the Kibana dashboards.

## First things first: what a structured log is

A log is the service's logbook: each line records something that happened. The most common way to write one is a sentence (the project's messages are in Portuguese; this one says "Customer 94fc4a60... placed order 01a250cd... of 21.0 with 2 items"):

![A log written as a sentence: Cliente 94fc4a60... fez o pedido 01a250cd... de 21.0 com 2 itens](../../codigo/03/03-log-frase.png)

For a person reading it, it's great. Now try to answer "did activity drop in the last hour?" with thousands of sentences like that. You'd have to cut the value out of the middle of each sentence, hoping nobody changed the wording.

A **structured** log keeps the sentence **and** each value in a field with its own name. This is what reaches Elasticsearch, the database where the logs are stored (trimmed):

![The same log, structured, as it reaches Elasticsearch. Code: { "event_name": "OrderPlaced", "message": "Cliente 94fc4a60... fez o pedido 01a250cd... de 21.0 com 2 itens, em Pending", "attributes.CustomerId": "94fc4a60-1f01-4046-b0b4-733fd6dfcd75", "attributes.OrderId": "01a250cd-a4d5-798f-95dc-bb239133cc4d", "attributes.Total": 21.0, "attributes.ItemCount": 2, "attributes.Status": "Pending", "trace_id": "12b5ec520cc2e970ad0332a16f830b4d" }](../../codigo/03/03-log-estruturado.png)

Now "did activity drop?" is a count of **OrderPlaced** entries per hour, and the approximate amount is a sum of the **Total** field. "What has this customer been up to?" is a filter on **CustomerId**. Nobody has to cut text apart. That's the idea that runs through this whole post: **every piece of information someone will want to sum, filter or group gets a field of its own**.

You may be thinking: "sales numbers come from the database, not from the logs". And you're right. **The database is the source of truth**: financial reports, month-end closing and reconciliation come from it. A log entry can be lost (the process died at the wrong moment, the collector was down), and logs disappear when retention deletes old data. What logs give you is the **operational view**: how things are right now, almost in real time, without putting load on the production database, and with things the database doesn't keep (how long something took, what the client sent, how many times Payment failed). Dashboards built from logs are **highlights**, a summary for following the activity: they help you notice that something is wrong at 2 p.m., not close the books.

And the **trace_id** at the end? Keep that name in mind: it's the thread that stitches everything together, and it's coming back very soon.

## 1. At the edge: the request and the response, in a single entry

The first piece is the most direct one: store **every** request that reaches the API and **every** response that leaves it, with the bodies. ASP NET Core already has this built in (HTTP logging); the work was configuring it:

![The HTTP logging configuration. Code: services.AddHttpLogging(options => { // Method, path, query, headers, both bodies, // the status code and the duration. options.LoggingFields = HttpLoggingFields.All; // A single entry per request, written at the end. options.CombineLogs = true; // Bodies are cut at 32 KB. options.RequestBodyLogLimit = 32 * 1024; options.ResponseBodyLogLimit = 32 * 1024; });](../../codigo/03/03-http-logging-en.png)

The line that matters most is **CombineLogs**. Without it, ASP NET Core writes one entry for the request and another for the response, and whoever is investigating has to find both and match them up. With it, the "A" and the "B" from the title end up **in the same entry**: one search, and the whole conversation shows up.

What if the response fails? The request is still there. Since HTTP logging is the first stage, it sees even the 500 of an unexpected exception and the 499 of a client that gave up, always with the body of the request that came in. The request is only lost if the process dies in the middle of the request: since the combined entry is only written at the end, it goes down with the process. That's the price of having "A" and "B" in a single entry.

The order matters too. HTTP logging is the **first** stage of the pipeline (the sequence of stages, the middlewares, that every request goes through on the way in and on the way out):

![HTTP logging as the first stage of the pipeline. Code: // First in the pipeline: in front of everything, it sees the final // response, including the exception handler's 500 and the // cancellation's 499. app.UseHttpLogging();](../../codigo/03/03-use-http-logging-en.png)

If it came after the exception handler, which article 02 introduced, it would see the exception go by, but not the 500 the client actually received. In front of everything, it records exactly what went out the door.

You may have noticed that the whole request body goes into the log, with the **CustomerId** inside. That's on purpose: the team needs to know **who** performed each operation to understand what happened to customer X. What never goes in is sensitive data, like cards and identity documents (the Orders contract doesn't even have them). If they ever come in, ASP NET Core has an extension point to mask them before logging, **IHttpLoggingInterceptor**. And headers are protected out of the box: only those on a default list (Accept, Content-Type, User-Agent...) show their value; all the others come out as **[Redacted]**. An authentication token, for example, doesn't leak by accident.

## 2. The trace id: the ticket number

Every request gets a **trace id**: a 32-character identifier, generated on the way in, that follows the request wherever it goes, including calls to other services. Every log entry written during the request carries this id. It's like a support ticket number: with it, anyone can find the whole story.

Until now, this number only showed up in the body of **error** responses (the **traceId** in ProblemDetails, from article 02). Now it comes in **every** response, in a header:

![The X-Trace-Id header in a response: HTTP/1.1 201 Created X-Trace-Id: 12b5ec520cc2e970ad0332a16f830b4d](../../codigo/03/03-x-trace-id.png)

The big win is for support: the client who complains sends the **X-Trace-Id** from the response, and whoever investigates pastes that value into the Kibana search (the screen that queries Elasticsearch). Every log entry from that request shows up, from every service. No more "what time was it again? Which customer was it?".

And there was a catch here. The obvious way to write the header is at the start of the request: grab the id, write it, move on. It works on every response except the one that matters most, **the error one**. When an exception escapes, the exception handler **clears the headers** before writing the 500 (it doesn't know what has already been written, so it prefers to start from scratch). The header written at the start disappears exactly when the client needs it most.

The solution is to write the header at the last moment, right before the response goes out, with **OnStarting**:

![The header written in OnStarting. Code: string traceId = Activity.Current?.TraceId.ToHexString() ?? httpContext.TraceIdentifier; // Written only when the response starts going out: // after any cleanup by the exception handler. httpContext.Response.OnStarting(() => { httpContext.Response.Headers["X-Trace-Id"] = traceId; return Task.CompletedTask; });](../../codigo/03/03-on-starting-en.png)

This didn't stay in theory: the naive version was written on purpose, and the test **Unexpected_Exception_Keeps_The_Trace_Id_Header** failed, with no header on the 500. With **OnStarting**, it passed. A test you've seen fail is worth a lot more than one that only ever passes.

## 3. The conversations with Payment

Often, the "B" the API responded with came from another service: "Payment returned a 500". To prove what Orders sent and what came back, each call to Payment also becomes an entry, with both bodies, the status and the duration.

The place for this is a **DelegatingHandler**: a stage on the path of every call an **HttpClient** makes, similar to the API's middlewares, only on the way out. It sees the call go and the response come back, without the code that calls Payment knowing it exists:

![The DelegatingHandler that logs the calls to the Payment service. Code: protected override async Task<HttpResponseMessage> SendAsync( HttpRequestMessage request, CancellationToken cancellationToken) { string? requestBody = await ReadBodyAsync(request.Content, ...); long startedAt = Stopwatch.GetTimestamp(); // No try/catch: an exception goes straight through (see section 5). HttpResponseMessage response = await base.SendAsync(request, cancellationToken); string? responseBody = await ReadBodyAsync(response.Content, ...); double elapsedMs = Stopwatch.GetElapsedTime(startedAt).TotalMilliseconds; logger.PaymentCallCompleted((int)response.StatusCode, elapsedMs, request.Method.Method, request.RequestUri, requestBody, responseBody); return response; }](../../codigo/03/03-delegating-handler-en.png)

And it's attached to the Payment client in the configuration:

![The handler attached to the Payment client. Code: services.AddHttpClient<IPaymentGateway, PaymentGateway>(...) .RemoveAllLoggers() .AddHttpMessageHandler<PaymentHttpLoggingHandler>();](../../codigo/03/03-add-http-client.png)

Notice the **RemoveAllLoggers**. **IHttpClientFactory**, which builds the **HttpClient** instances (article 01), already writes entries like "Sending HTTP request..." on its own, without the bodies. With our handler, they would become an echo: the same call, twice in the log. They're gone. This "the same thing, twice" comes back stronger in section 5.

An advantage that will only show up later on: when retry arrives, it sits on this same path, **outside** our handler. Each new attempt will become an entry of its own, and the log will show exactly how many times Orders knocked on Payment's door.

## 4. The business facts

So far, the logs tell the technical conversation: what came in, what went out, what was asked of Payment. What's missing is what matters to the business: **the order was created**, **the order was paid**. These facts are what turn into the monitoring dashboards: amount per hour, the 10 customers who buy the most, orders stuck in **Pending**. As I said at the start of the post: they're highlights for seeing the activity; the official number is still in the database.

The pattern I brought from my own experience is simple: every entry starts with a **fixed prefix** that says at which point in the flow it was written. Searching by the prefix, you follow the order through the system. Here, the prefix became the **EventName**, and the entries are defined with **[LoggerMessage]** (the message says "Customer {CustomerId} placed order {OrderId} of {Total} with {ItemCount} items, in {Status}"):

![OrderPlaced defined with [LoggerMessage]. Code: [LoggerMessage( EventId = 1001, EventName = "OrderPlaced", Level = LogLevel.Information, Message = "Cliente {CustomerId} fez o pedido {OrderId} de {Total} " + "com {ItemCount} itens, em {Status}")] public static partial void OrderPlaced( this ILogger logger, Guid customerId, Guid orderId, decimal total, int itemCount, string status);](../../codigo/03/03-logger-message.png)

**[LoggerMessage]** is an attribute (what many people call a decorator, since it "decorates" the method), read by a *source generator*.

For those who have never come across one: a source generator is a piece of code that runs **inside the compiler**, during the build. It reads the code you wrote and writes more C# code, which is compiled along with it, as if you had typed it yourself. Here, you only declare the method, with **partial** and no body, and the generator writes the body. The difference from the usual magic (reflection, which figures things out while the program is already running) is that everything happens before the program even exists: in production there's no discovery at all, just plain code. And nothing is hidden: the generated code shows up in Visual Studio, under **Dependencies > Analyzers**, for anyone who wants to read it.

Three gains:

- **One line in the handler.** Whoever logs writes **logger.OrderPlaced(...)**, and the definition (level, text, fields) lives in a class of its own, **OrderLogs**. The handler keeps talking about orders, not about logs.
- **One name, three uses.** **OrderPlaced** is the dashboard filter in Kibana, the name a code search finds and the "prefix" that says where the entry was born. From the dashboard to the code, in one step.
- **No waste.** The generated code checks whether the level is enabled before building anything. If Information is turned off, the message isn't even built.

If, like me, you've always logged with **logger.LogInformation(...)**, you must be wondering: where did **logger.OrderPlaced(...)** come from? **ILogger** doesn't have that method.

The answer is in one word of the declaration: the **this** before the first parameter (**this ILogger logger**). With it, the method of the **OrderLogs** class can be called as if it belonged to **ILogger** itself. C# calls this an *extension method*. In practice, when you write the first line below, the compiler understands the second:

![What you write and what the compiler understands. Code: logger.OrderPlaced(order.CustomerId, ...);            // what you write OrderLogs.OrderPlaced(logger, order.CustomerId, ...); // what the compiler understands](../../codigo/03/03-extension-method-en.png)

And how does the compiler know it's **OrderLogs**? The handler doesn't mention **OrderLogs** anywhere: there's no field, no injection, not even a **using**. The compiler looks for an **OrderPlaced** for **ILogger** in the namespace the handler is in. And it only finds it because the handler is inside the namespace of **OrderLogs**:

![The namespaces of OrderLogs and of the handler. Code: namespace ResilientOrders.Application.Orders;                     // OrderLogs namespace ResilientOrders.Application.Orders.Commands.PlaceOrder; // the handler](../../codigo/03/03-namespaces-en.png)

The handler's namespace starts with the namespace of **OrderLogs**, like a subfolder inside a folder. In C#, whatever is inside a namespace sees everything in it, with no need for a **using**.

That's also why **PaymentCallCompleted** doesn't show up in the handler: **PaymentLogs** lives in another namespace (**ResilientOrders.Infrastructure.Payments**), inside another project, which the orders layer has no access to. Not even a **using** would fix that. Each layer only sees its own logs, and the orders handler can't record, not even by mistake, a "Payment responded 200".

Each **{Placeholder}** in the message becomes a field of its own, like the **attributes.Total** from the start of the post. That's why the dashboard can sum it.

The details that look small, but aren't:

- **The fact is logged after the commit**, that is, after the database has confirmed the write. Logged before, the amount-per-hour dashboard would also add up orders that never made it to the database. The log states what happened, not what someone tried to do.
- **ItemCount is the sum of the quantities.** Two units of product A and one of B are 3 items, not 2. It sounds obvious, but an **order.Items.Count** would pass any review and lie on every dashboard.
- **Total also goes into the status change.** **OrderStatusChanged** (order paid) repeats the amount, which was already in **OrderPlaced**. Repeating it looks like waste, but Elasticsearch doesn't combine two entries the way a database JOIN does. To sum the "total paid", the amount has to be in the payment entry itself.
- **Status goes into both events.** With **OrderId** and **Status** in both, each order's latest event says what state it's in. That's how the dashboard of orders stuck in **Pending** works, in a later post.

So that a name never repeats, each area has its own **EventId** range: 10 for the API edge, 100 for the use cases, 1000 for orders, 2000 for the calls to Payment and 3000 for Payment itself. Today, **every** log entry our code writes has a name.

## 5. One failure, one log entry

Article 02 left something open: when Payment goes down, **PaymentGateway** swaps the exception (connection refused? timeout?) for the **Payment.Unavailable** error, and the reason went unrecorded. The obvious solution was to log the exception right there, before translating it. That's what the AI that helps me on the project proposed: first a log entry at Warning, then, in a second version, at Information.

I turned both down, with one question: **what's the rationale for writing it twice?** The Payment failure already has an owner, **LoggingDecorator**, which records it at Warning with the code **Payment.Unavailable** (article 02). A second log entry in the gateway would make the same failure show up twice. A dashboard that counts Warnings would count two problems where there was one, and the alert would fire too early. Changing the level only changes the size of the echo.

And the reason? It wasn't lost: it was just in the wrong place. Since DOTNET 9, **HttpClient** records in the **trace** (the record of each step of the request, the subject of a later post) a field called **error.type**, with the reason for the failure: connection refused, a name that doesn't resolve, timeout. Whoever investigates looks up the request by its trace id and sees three things: the request (the payload was right), the Warning (Payment failed) and, in the trace, the why. Each question has its answer, and none of them shows up twice.

So that the rule isn't lost the next time someone slips up, a test protects it. It takes Payment down in the three possible ways and checks that exactly **one** Warning comes out, and no other entry with the exception (the reason says "one failure, one log entry: a dashboard that counts Warnings can't count the same failure twice"):

![The test that ensures a single Warning. Code: warnings.Should().ContainSingle( "uma falha, um log: um painel que conta Warnings não pode " + "contar a mesma falha duas vezes");](../../codigo/03/03-um-warning.png)

## The result: one order, seven entries, one trace id

A **POST /api/orders** that succeeded leaves seven entries in Elasticsearch, from two services, all with the same **trace_id**:

![One order, seven entries, in the order they were written: 1. OrderPlaced, in the API, order saved as Pending, 21.00, 2 items; 2. PaymentAuthorizationCompleted, in Payment, charge approved; 3. RequestResponse, in Payment, POST /api/payments with 200; 4. PaymentCallCompleted, in the API, Payment responded 200 in 0.7 ms; 5. OrderStatusChanged, in the API, from Pending to Paid; 6. RequestCompleted, in the API, PlaceOrderCommand completed in 5.8 ms; 7. RequestResponse, in the API, POST /api/orders with 201. All with the trace id 12b5ec520cc2e970ad0332a16f830b4d](images/03-seven-entries.png)

Reading from top to bottom, the story tells itself: the order was saved as **Pending**, Orders called Payment, Payment approved, the order became **Paid**, the use case finished in 5.8 ms, and the API responded 201. If the client complains, the answer doesn't depend on anyone's memory.

In Kibana, the search is one line:

![The trace id search in Kibana: trace_id : "12b5ec520cc2e970ad0332a16f830b4d"](../../codigo/03/03-busca-trace-id.png)

Pasting just the value into the search bar also works. This is what shows up in Discover, Kibana's search screen:

![Kibana's Discover with the search 12b5ec520cc2e970ad0332a16f830b4d in the ResilientOrders data view: seven documents, from newest to oldest, with the columns @timestamp, service.name, event_name, log.level, CustomerId, OrderId and message. The three entries at 10:59:44.089 appear out of the order in which they were written](images/03-discover-trace-id.png)

Notice two things. First: the list is in reverse order, because Discover shows the newest first. Second: among the three entries at 10:59:44.089, the order is scrambled, and **OrderPlaced** shows up in the middle of the Payment entries, even though it was written before them.

The reason is the precision of the clock. The **@timestamp** field only keeps milliseconds, and the three entries happened within the same millisecond. For Elasticsearch, that's a tie, and in a tie it promises no order at all. The way out is in the document itself: OpenTelemetry also sends **observed_timestamp**, stored with nanosecond precision. In Discover, it takes two steps:

1. In the field list, on the left, click the **+** next to **observed_timestamp**: it becomes a column.
2. Click the new column's header and choose the sort order. **@timestamp** stays as the first criterion, and **observed_timestamp** breaks the ties within the same millisecond.

![The same Discover, now with the observed_timestamp column, in nanoseconds, used as the second sort criterion: from bottom to top, OrderPlaced (.089356800), PaymentAuthorizationCompleted (.089806700), Payment's RequestResponse (.089885300), PaymentCallCompleted, OrderStatusChanged, RequestCompleted and the API's RequestResponse](images/03-discover-sorted.png)

Now the seven entries show up exactly in the order they were written (from bottom to top, since the newest comes first).

The extra column solves it on the spot, but it's a patch: everyone who opens Discover has to remember it. Looking at the original document revealed the real cause. **@timestamp** already arrives from OpenTelemetry with nanoseconds; what cuts them off is Elasticsearch, which stores this field with the **date** type, with millisecond precision. There's a sibling type, **date_nanos**, that keeps everything.

After these screenshots, I asked the AI to adjust the project. ResilientOrders has a script of its own, **kibana-setup**, which runs every time Docker Compose brings everything up and gets Elastic and Kibana ready to use (the next post covers everything it does). Now it also declares **@timestamp** as **date_nanos**. Anyone who starts the project from scratch already gets the logs in the right order, with no extra column. Only the logs written before the adjustment remain in milliseconds, because a field's type doesn't change in an index that already exists. This detail about types, and how to change them, deserves a post of its own, later on.

![Discover after the adjustment, with a new order and only the @timestamp column: from bottom to top, OrderPlaced (.445), PaymentAuthorizationCompleted (.446), Payment's RequestResponse and PaymentCallCompleted (both at .447), OrderStatusChanged, RequestCompleted and the API's RequestResponse (all three at .449), in the order they were written](images/03-discover-nanoseconds.png)

Notice that the screen still shows only milliseconds, and there are two ties: two entries at .447 (one from each service) and three at .449. Even so, the order is right, because the sort uses the stored nanoseconds, not what appears on the screen.

One word of caution: here, both services run on the same machine and read the same clock. On different machines, each clock is slightly off from the others, and not even nanoseconds guarantee the order across services. The reliable order of who called whom comes from the trace, the subject of a later post.

## Pitfalls and limits

- **Logging bodies costs space.** Every request stores two JSON documents. For this project's orders, that's little; in an API that receives files or huge lists, the 32 KB limit and the storage cost need careful thought.
- **The combined entry only exists at the end.** If the process dies in the middle of a request (the container was killed, memory ran out), that request isn't recorded. Without **CombineLogs**, it would be written on arrival; we chose the everyday single search over a guarantee for a rare case.
- **Sensitive data requires discipline.** The log keeps whatever the contract carries. The day a sensitive field enters the contract, someone has to remember to mask it. **IHttpLoggingInterceptor** solves it, but only if it's used.
- **Logged after the commit, there's a window.** If the process dies between the commit and the log, the order exists in the database but not on the dashboard. It's rare, and it's the price of never stating what didn't happen. It's also one more reason to treat dashboards as highlights: when the number has to be exact, it comes from the database.
- **Counting logs isn't the only way to measure.** For aggregated numbers (orders per minute, latency), OpenTelemetry metrics would be the more "correct" path. We started with logs because they answer both questions: how many (counting the entries) and which (opening each one).
- **A name that isn't ours.** ASP NET Core's HTTP logging writes its entries with the fixed **EventName** **RequestResponseLog**, with no option to change it. It was renamed to **RequestResponse** on the way to Elasticsearch, and how that's done is for the next post.

## What's next

The logs are being written, but so far they only show up in the console. In the next post, they reach Kibana: how to set up the Elastic Stack in Docker Compose, piece by piece, for those who (like me) always had a DevOps team taking care of it.

## Links

- Repository: https://github.com/camilopedroso/ResilientOrders
- HTTP logging and X-Trace-Id: https://github.com/camilopedroso/ResilientOrders/commit/9f983e791e2e9c0952894832384b64c7500cb3bf
- The calls to Payment: https://github.com/camilopedroso/ResilientOrders/commit/ee84abace9eda351f75823647c098fa3497f9a86
- The business facts: https://github.com/camilopedroso/ResilientOrders/commit/f4fc76e8bd77b95fc0aa14a6cda02c1bbf50876a
- A name for every log entry: https://github.com/camilopedroso/ResilientOrders/commit/8f88c8f741d7ec4810bcea6a4c17b1300252f30f

So, **when a client says the API responded wrong, how long does it take you to find the request?** Tell me in the comments.
