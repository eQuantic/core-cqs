using System.Runtime.CompilerServices;
using eQuantic.Core.Collections;
using eQuantic.Core.CQS.Abstractions.Commands;
using eQuantic.Core.CQS.Abstractions.Handlers;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.Abstractions.Queries;
using eQuantic.Core.CQS.Abstractions.Streaming;

namespace eQuantic.Core.CQS.Tests.Fixtures;

// Requests that only GeneratedDispatchTests sends. No other test dispatches them, so whether the mediator
// ever made a wrapper for one by reflection says which path it took.

public sealed class GeneratedLog
{
    private readonly List<string> _entries = new();

    public IReadOnlyList<string> Entries
    {
        get { lock (_entries) return _entries.ToList(); }
    }

    public void Add(string entry)
    {
        lock (_entries) _entries.Add(entry);
    }
}

public sealed record GeneratedCommand(GeneratedLog Log) : ICommand;

// Declared before the real handler: were the generator to register an abstract class, it would be the
// first registration and the command would fail to reach a handler.
public abstract class GeneratedAbstractCommandHandler : ICommandHandler<GeneratedCommand>
{
    public abstract Task Execute(GeneratedCommand command, CancellationToken cancellationToken);
}

public sealed class GeneratedCommandHandler : ICommandHandler<GeneratedCommand>
{
    public Task Execute(GeneratedCommand command, CancellationToken cancellationToken)
    {
        command.Log.Add("command");
        return Task.CompletedTask;
    }
}

public sealed record GeneratedCommandWithResult(int Value) : ICommand<int>;

public sealed class GeneratedCommandWithResultHandler : ICommandHandler<GeneratedCommandWithResult, int>
{
    public Task<int> Execute(GeneratedCommandWithResult command, CancellationToken cancellationToken) =>
        Task.FromResult(command.Value * 2);
}

public sealed record GeneratedResult(string Name);

public sealed record GeneratedQuery(string Name) : IQuery<GeneratedResult>;

public sealed class GeneratedQueryHandler : IQueryHandler<GeneratedQuery, GeneratedResult>
{
    public Task<GeneratedResult> Execute(GeneratedQuery query, CancellationToken cancellationToken) =>
        Task.FromResult(new GeneratedResult($"query {query.Name}"));
}

public sealed record GeneratedPagedQuery(int PageIndex, int PageSize) : IPagedQuery<GeneratedResult>;

public sealed class GeneratedPagedQueryHandler : IPagedQueryHandler<GeneratedPagedQuery, GeneratedResult>
{
    public Task<IPagedEnumerable<GeneratedResult>> Execute(GeneratedPagedQuery query, CancellationToken cancellationToken) =>
        Task.FromResult<IPagedEnumerable<GeneratedResult>>(
            new PagedList<GeneratedResult>(new[] { new GeneratedResult("a"), new GeneratedResult("b") }, 7));
}

public sealed record GeneratedStreamQuery(int Count) : IStreamQuery<int>;

public sealed class GeneratedStreamQueryHandler : IStreamQueryHandler<GeneratedStreamQuery, int>
{
    public async IAsyncEnumerable<int> Handle(
        GeneratedStreamQuery query,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        for (var i = 1; i <= query.Count; i++)
        {
            await Task.Yield();
            yield return i;
        }
    }
}

public sealed class GeneratedNotification(GeneratedLog log) : NotificationBase
{
    public GeneratedLog Log { get; } = log;
}

// Declared in two parts, each naming the interface: registered once, so it handles a notification once.
public sealed partial class GeneratedNotificationHandler : INotificationHandler<GeneratedNotification>
{
    public Task Handle(GeneratedNotification notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("first");
        return Task.CompletedTask;
    }
}

public sealed partial class GeneratedNotificationHandler : INotificationHandler<GeneratedNotification>
{
}

public sealed class GeneratedSecondNotificationHandler : INotificationHandler<GeneratedNotification>
{
    public Task Handle(GeneratedNotification notification, CancellationToken cancellationToken)
    {
        notification.Log.Add("second");
        return Task.CompletedTask;
    }
}

// Handlers generated code cannot name. Were the generator to register any of them, this project would not
// compile.

public static class GeneratedUnnameableHandlers
{
    private sealed class PrivateHandler : ICommandHandler<GeneratedCommand>
    {
        public Task Execute(GeneratedCommand command, CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed record PrivateQuery : IQuery<GeneratedResult>;

    private sealed class PrivateRequestHandler : IQueryHandler<PrivateQuery, GeneratedResult>
    {
        public Task<GeneratedResult> Execute(PrivateQuery query, CancellationToken cancellationToken) =>
            Task.FromResult(new GeneratedResult("private"));
    }
}

public sealed class GeneratedOpenHandler<TCommand> : ICommandHandler<TCommand>
    where TCommand : ICommand
{
    public Task Execute(TCommand command, CancellationToken cancellationToken) => Task.CompletedTask;

    public sealed class Nested : ICommandHandler<GeneratedCommand>
    {
        public Task Execute(GeneratedCommand command, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}

file sealed class GeneratedFileLocalHandler : ICommandHandler<GeneratedCommand>
{
    public Task Execute(GeneratedCommand command, CancellationToken cancellationToken) => Task.CompletedTask;
}

// Nested in a file-local class: named through it, so as unnameable as the class itself.
file static class GeneratedFileLocalContainer
{
    public sealed class NestedHandler : ICommandHandler<GeneratedCommand>
    {
        public Task Execute(GeneratedCommand command, CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
