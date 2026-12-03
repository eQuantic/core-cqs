using System.Runtime.CompilerServices;
using eQuantic.Core.Collections;
using eQuantic.Core.CQS.Abstractions.Commands;
using eQuantic.Core.CQS.Abstractions.Handlers;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.Abstractions.Queries;
using eQuantic.Core.CQS.Abstractions.Streaming;

namespace eQuantic.Core.CQS.AotSmoke;

public sealed class Log
{
    public List<string> Entries { get; } = new();
}

public sealed record Ping(Log Log) : ICommand;

public sealed class PingHandler : ICommandHandler<Ping>
{
    public Task Execute(Ping command, CancellationToken cancellationToken)
    {
        command.Log.Entries.Add("ping");
        return Task.CompletedTask;
    }
}

// A value-type request and a value-type result: their generic instantiations are the ones Native AOT
// cannot make at runtime.
public readonly record struct Twice(int Value) : ICommand<int>;

public sealed class TwiceHandler : ICommandHandler<Twice, int>
{
    public Task<int> Execute(Twice command, CancellationToken cancellationToken) =>
        Task.FromResult(command.Value * 2);
}

public sealed record Greet(string Name) : ICommand<string>;

public sealed class GreetHandler : ICommandHandler<Greet, string>
{
    public Task<string> Execute(Greet command, CancellationToken cancellationToken) =>
        Task.FromResult($"hello {command.Name}");
}

public sealed record Item(int Id);

public sealed record Find(int Id) : IQuery<Item>;

public sealed class FindHandler : IQueryHandler<Find, Item>
{
    public Task<Item> Execute(Find query, CancellationToken cancellationToken) =>
        Task.FromResult(new Item(query.Id));
}

public sealed record Page(int PageIndex, int PageSize) : IPagedQuery<Item>;

public sealed class PageHandler : IPagedQueryHandler<Page, Item>
{
    public Task<IPagedEnumerable<Item>> Execute(Page query, CancellationToken cancellationToken) =>
        Task.FromResult<IPagedEnumerable<Item>>(new PagedList<Item>(new[] { new Item(1), new Item(2) }, 5));
}

public sealed record Count(int To) : IStreamQuery<int>;

public sealed class CountHandler : IStreamQueryHandler<Count, int>
{
    public async IAsyncEnumerable<int> Handle(Count query, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 1; i <= query.To; i++)
        {
            await Task.Yield();
            yield return i;
        }
    }
}

public sealed class Happened(Log log) : NotificationBase
{
    public Log Log { get; } = log;
}

public sealed class FirstHappenedHandler : INotificationHandler<Happened>
{
    public Task Handle(Happened notification, CancellationToken cancellationToken)
    {
        notification.Log.Entries.Add("happened first");
        return Task.CompletedTask;
    }
}

public sealed class SecondHappenedHandler : INotificationHandler<Happened>
{
    public Task Handle(Happened notification, CancellationToken cancellationToken)
    {
        notification.Log.Entries.Add("happened second");
        return Task.CompletedTask;
    }
}

// No handler: the mediator must refuse it by name.
public sealed record Unhandled : IQuery<Item>;
