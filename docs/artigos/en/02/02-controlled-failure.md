# Payment went down, and the client got a stack trace

![Payment went down, and the client got a stack trace: before, a 500 with the internal details; after, a 503 with the code Payment.Unavailable](images/02-cover.png)

In the previous article, Orders called Payment with no protection at all, and we saw the damage. One of the worst moments: with Payment down, the client got a 500 with the whole stack trace in the response body. Payment had said "I'm unavailable, try again later" (a 503), and that message got lost along the way.

In this step, the topic is **controlled failure**. We still can't stop Payment from going down (that isn't even in our hands). What we can do is decide **how** Orders fails: with a response that says what happened, reveals nothing internal, and that a program can understand.

## Expected errors and unexpected errors

The core idea of this step is to separate two kinds of failure:

- **Expected:** something that is part of the service's life. An order with no items, an id that doesn't exist, Payment being down. It comes back as a value (the **Result** with a list of errors, which the series has used since step 0), and the API knows exactly which status to respond with.
- **Unexpected:** a bug, a situation nobody saw coming. It becomes an exception, bubbles up to the API and is handled in a single place.

The question that decides which side each thing falls on is: **can the caller do anything about it?** With Payment down, they can: try again later. With a bug in Orders, they can't do anything except tell someone.

## 1. One format, with stable codes

Every error response from the API was already a ProblemDetails, ASP.NET Core's standard format for errors (RFC 9457). Now it also gets an **errorCodes** extension (the project's messages are in Portuguese; the title below says "The payment service is unavailable. Please try again later."):

```json
{
  "title": "O serviço de pagamento está indisponível. Tente novamente mais tarde.",
  "status": 503,
  "traceId": "00-4bf92f3577b34da6a3ce929d0e0e4736-...",
  "errorCodes": [ "Payment.Unavailable" ]
}
```

Why a code, if the title already explains it? Because the title is for people, and the code is for programs. The title may change tomorrow in a copy review or a translation, and a client that compares sentences breaks along with it. **Payment.Unavailable** doesn't change.

The interesting part was how the code gets into the body. It works in two stages, because **whoever knows the errors isn't whoever builds the response**:

```csharp
// Stage 1, in the controller: store this request's errors.
ProblemErrorCodes.Remember(HttpContext, errors);

// Stage 2, registered once: ASP.NET Core calls this hook
// every time it builds a ProblemDetails.
services.AddProblemDetails(options =>
    options.CustomizeProblemDetails = ProblemErrorCodes.AddTo);
```

The controller knows the errors, but the one who writes the JSON is ASP.NET Core, later on. The message travels through **HttpContext.Items**, a dictionary that lives only for the duration of the request: **Remember** stores the errors there, and **AddTo** reads them when the body is built. And **CustomizeProblemDetails** is a single hook: the controllers go through it, and so does the exception handler, coming up next. One format, one place.

## 2. The last safety net

For unexpected errors, a global exception handler came in (**IExceptionHandler**, wired up by **UseExceptionHandler**). Every exception that escapes becomes a 500 with the code **General.Unexpected** and the title "An unexpected error occurred." (in Portuguese, in the project). No exception message, no stack trace, in any environment.

For investigating, the body carries the **traceId**. The exception is logged **only once** (I've seen them logged several times over), at Error level, with the full stack trace, and whoever needs to understand what happened looks that id up in the log. The client never sees table names, internal addresses or library versions.

You may have noticed that no handler or decorator catches exceptions. That's on purpose: if every layer handled and re-logged them, the same failure would show up three times in the log (as I'd been saying...), each time with a piece of the story. They all bubble up to the API and are logged only once, with the whole story.

## 3. The client gave up: 499

**Not every exception is an error** (I've said this N times in my life!). When the client closes the connection in the middle of the request, ASP.NET Core cancels the **CancellationToken** that Orders passes on to the database and to Payment, and that arrives as an **OperationCanceledException**. Treating it as a 500 would blame the API for a failure that wasn't its own, and flood the dashboard (and/or the logs) with errors from people who just hit F5.

The status code for this is 499 (*client closed request*, created by nginx). And here came a discovery: **UseExceptionHandler** already responds 499 on its own in this case, but it only logs at Debug level, which doesn't show up with the default configuration. That's why a small middleware came in, right after it, that logs the cancellation at Information level.

And there's a catch: the **HttpClient** timeout throws the same exception. That's why the middleware doesn't look only at the type; it looks at **who** canceled:

```csharp
catch (OperationCanceledException)
    when (httpContext.RequestAborted.IsCancellationRequested)
```

If the request's token was canceled, the one who gave up was the client: 499. If it wasn't, the one who gave up was the API itself, while waiting on someone, and that's a real failure.

## 4. Payment being down becomes a 503

Finally, the case that motivated this step. **PaymentGateway**, the class that calls Payment, now translates three situations into the expected error **Payment.Unavailable**, which the API responds to with a 503:

- Payment didn't even answer (connection refused, a name that doesn't resolve);
- it answered with any 5xx;
- it took so long that the **HttpClient** timeout ran out (that same catch: the exception counts as a timeout only when the caller's token was **not** canceled).

The handler just passes the error along. The signature tells the story: **AuthorizeAsync** now returns **Result&lt;Success&gt;**, and whoever reads the code knows the call can fail without having to open the implementation.

You may have noticed that a 4xx from Payment did **not** become a 503. That's on purpose: a 400 from Payment means Orders sent something wrong, in other words, a bug on our side. Responding 503 would tell the client "try again later", and trying again doesn't fix any bug. That one stays a 500.

## The result

![Before and after step 2: with Payment down, from a 500 with a stack trace to a 503 Payment.Unavailable; with Payment hung, from a 500 after 100 s to a 503 after 100 s; on an unexpected exception, from a 500 with a stack trace to a 500 General.Unexpected with a traceId; with the client giving up, a 499 logged at Information level](images/02-before-and-after.png)

The test that in step 1 was called **PlaceOrder_Returns_A_Raw_500_When_The_Payment_Fails** is now called **PlaceOrder_Returns_503_When_The_Payment_Is_Unavailable**, and it checks the title and **errorCodes**. The tests that describe the damage change together with the decision that fixes part of it, as promised. The script to see it with your own eyes is in section 4 of **_requests/orders.rest**.

## Pitfalls and limits

- **The order is still stuck in Pending.** That's on purpose: the failure is now controlled, but the silent damage from the previous article is still there. It's a matter for idempotency, the outbox and the saga, later on.
- **The 503 for a hung Payment still arrives after 100 seconds.** The response is right now, but it still comes late. That's a job for the timeout, also later on.
- **A 503 is an invitation to try again.** If a thousand clients accept the invitation at the same time, the Payment that was coming back goes down again. Retry with growing waits and the circuit breaker will take care of that in the future.
- **The reason for the failure got lost.** **PaymentGateway** swaps the exception (connection refused? timeout?) for the error, and today that reason doesn't go to the log. It's left for when the observability is wrapped up.
- **The framework's own errors were left out.** A route 404 or a malformed JSON body still comes in ASP.NET Core's default format, without **errorCodes**. Standardizing them would make the API more polished, **but it doesn't teach anything about resilience**.

## A detail from the review

The description of **Payment.Unavailable** is long, and during the review I tried to swap the concatenation for a raw string literal (C# 11's **"""**), which looked cleaner. I backed off: it keeps the line breaks from the source code, and the 503 title would come out with a **\n** in the middle. And the **+** between two literals, which I wanted to avoid, costs nothing: the compiler joins everything into a single constant, with no intermediate string. Sometimes the "ugly" version is the right one.

## What's next

The next step is **observability**: OpenTelemetry and the Elastic Stack, with structured logs, traces and latency history. It comes early on purpose: from here on, every resilience pattern will show up in the charts, not only in the tests.

## Links

- Repository: https://github.com/camilopedroso/ResilientOrders
- Commit that closes the code of step 2: https://github.com/camilopedroso/ResilientOrders/commit/c7ff96904fcfa83ac96b36b2f39e939996e325d7

So, **how does your API respond when a dependency goes down?** A generic 500, a 503, or a code the client understands? Tell me in the comments.
