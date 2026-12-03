using System.Runtime.CompilerServices;
using eQuantic.Core.CQS.Abstractions;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.AotSmoke;
using eQuantic.Core.CQS.Extensions;
using Microsoft.Extensions.DependencyInjection;
#if !SCAN
using eQuantic_Core_CQS_AotSmoke.Generated;
#endif

var services = new ServiceCollection();
#if SCAN
services.AddCQS(options => options.FromAssemblyContaining<Ping>());
#else
services.AddCQSCore().AddGeneratedCQSHandlers();
#endif

await using var provider = services.BuildServiceProvider(validateScopes: true);
await using var scope = provider.CreateAsyncScope();
var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
var failures = 0;

void Check(string what, bool passed)
{
    Console.WriteLine($"{(passed ? "ok  " : "FAIL")} {what}");
    if (!passed) failures++;
}

// Run as published: a JIT run proves nothing about Native AOT.
Check("runs without dynamic code (Native AOT)", !RuntimeFeature.IsDynamicCodeSupported);

var log = new Log();
await mediator.ExecuteAsync(new Ping(log));
Check("command", log.Entries.SequenceEqual(new[] { "ping" }));

Check("command with a value-type request and result", await mediator.ExecuteAsync(new Twice(21)) == 42);
Check("command with a result", await mediator.ExecuteAsync(new Greet("aot")) == "hello aot");
Check("query", (await mediator.ExecuteAsync(new Find(7))).Id == 7);

var page = await mediator.ExecuteAsync(new Page(1, 2));
Check("paged query", page.Select(item => item.Id).SequenceEqual(new[] { 1, 2 }) && page.TotalCount == 5);

var counted = new List<int>();
await foreach (var number in mediator.ExecuteStreamAsync(new Count(3)))
{
    counted.Add(number);
}
Check("stream query", counted.SequenceEqual(new[] { 1, 2, 3 }));

var notified = new Log();
await scope.ServiceProvider.GetRequiredService<INotificationPublisher>().Publish(new Happened(notified));
Check("notification reaches both handlers", notified.Entries.OrderBy(e => e).SequenceEqual(new[] { "happened first", "happened second" }));

try
{
    await mediator.ExecuteAsync(new Unhandled());
    Check("a request with no handler is refused", false);
}
catch (InvalidOperationException exception)
{
    Check("a request with no handler is refused by name",
        exception.Message.Contains(typeof(Unhandled).FullName!) && exception.Message.Contains("no dispatch registered"));
}

Console.WriteLine(failures == 0 ? "all checks passed" : $"{failures} check(s) failed");
return failures == 0 ? 0 : 1;
