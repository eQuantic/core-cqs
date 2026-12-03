using System.Collections.Concurrent;
using System.Diagnostics.CodeAnalysis;
using System.Runtime.CompilerServices;
using eQuantic.Core.Collections;
using eQuantic.Core.CQS.Abstractions;
using eQuantic.Core.CQS.Abstractions.Commands;
using eQuantic.Core.CQS.Abstractions.Queries;
using eQuantic.Core.CQS.Abstractions.Streaming;
using eQuantic.Core.CQS.Dispatch;
using eQuantic.Core.CQS.Handlers;
using eQuantic.Core.CQS.Streaming;
using Microsoft.Extensions.DependencyInjection;

namespace eQuantic.Core.CQS;

/// <summary>
/// Default implementation of IMediator
/// </summary>
/// <remarks>
/// A request whose handler was registered with the generated <c>AddGeneratedCQSHandlers()</c>, or with
/// <c>AddCQSCommandHandler</c> and its siblings, is dispatched through the wrapper built when it was
/// registered, with no reflection, which Native AOT needs. Any other request is dispatched through a
/// wrapper made by reflection, which needs dynamic code: where there is none (Native AOT) it is refused
/// with an error that names the request.
/// </remarks>
public class Mediator : IMediator
{
    private readonly IServiceProvider _serviceProvider;
    private readonly DispatchTable? _dispatch;
    
    private static readonly ConcurrentDictionary<Type, object> QueryHandlers = new();
    private static readonly ConcurrentDictionary<Type, object> PagedQueryHandlers = new();
    private static readonly ConcurrentDictionary<Type, object> CommandHandlers = new();
    private static readonly ConcurrentDictionary<Type, object> CommandWithResultHandlers = new();
    private static readonly ConcurrentDictionary<Type, object> StreamQueryHandlers = new();

    /// <summary>
    /// Creates a new Mediator instance
    /// </summary>
    /// <param name="serviceProvider">The service provider for resolving handlers</param>
    public Mediator(IServiceProvider serviceProvider)
    {
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _dispatch = serviceProvider.GetService<DispatchTable>();
    }

    /// <inheritdoc />
    public Task<TResult> ExecuteAsync<TResult>(IQuery<TResult> query, CancellationToken cancellationToken = default) 
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(query);

        var handler = (QueryHandlerWrapper<TResult>)Wrapper(
            query.GetType(), typeof(QueryHandlerWrapper<TResult>),
            QueryHandlers, WrapperKind.Query, typeof(TResult),
            "AddCQSQueryHandler<TQuery, TResult, THandler>()");

        return handler.Execute(query, cancellationToken, _serviceProvider);
    }

    /// <inheritdoc />
    public Task<IPagedEnumerable<TResult>> ExecuteAsync<TResult>(IPagedQuery<TResult> query, CancellationToken cancellationToken = default) 
        where TResult : class
    {
        ArgumentNullException.ThrowIfNull(query);

        var handler = (PagedQueryHandlerWrapper<TResult>)Wrapper(
            query.GetType(), typeof(PagedQueryHandlerWrapper<TResult>),
            PagedQueryHandlers, WrapperKind.PagedQuery, typeof(TResult),
            "AddCQSPagedQueryHandler<TQuery, TResult, THandler>()");

        return handler.Execute(query, cancellationToken, _serviceProvider);
    }

    /// <inheritdoc />
    public Task ExecuteAsync(ICommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var handler = (CommandHandlerWrapper)Wrapper(
            command.GetType(), typeof(CommandHandlerWrapper),
            CommandHandlers, WrapperKind.Command, null,
            "AddCQSCommandHandler<TCommand, THandler>()");

        return handler.Execute(command, cancellationToken, _serviceProvider);
    }

    /// <inheritdoc />
    public Task<TResult> ExecuteAsync<TResult>(ICommand<TResult> command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var handler = (CommandHandlerWrapper<TResult>)Wrapper(
            command.GetType(), typeof(CommandHandlerWrapper<TResult>),
            CommandWithResultHandlers, WrapperKind.CommandWithResult, typeof(TResult),
            "AddCQSCommandHandler<TCommand, TResult, THandler>()");

        return handler.Execute(command, cancellationToken, _serviceProvider);
    }

    /// <inheritdoc />
    public IAsyncEnumerable<TResult> ExecuteStreamAsync<TResult>(IStreamQuery<TResult> query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);

        var handler = (StreamQueryHandlerWrapper<TResult>)Wrapper(
            query.GetType(), typeof(StreamQueryHandlerWrapper<TResult>),
            StreamQueryHandlers, WrapperKind.StreamQuery, typeof(TResult),
            "AddCQSStreamQueryHandler<TQuery, TResult, THandler>()");

        return handler.Handle(query, cancellationToken, _serviceProvider);
    }

    /// <summary>
    /// Whether a request type was ever dispatched through a wrapper made by reflection, in this process.
    /// </summary>
    internal static bool WasReflected(Type requestType) =>
        QueryHandlers.ContainsKey(requestType) ||
        PagedQueryHandlers.ContainsKey(requestType) ||
        CommandHandlers.ContainsKey(requestType) ||
        CommandWithResultHandlers.ContainsKey(requestType) ||
        StreamQueryHandlers.ContainsKey(requestType);

#if !NET9_0_OR_GREATER
    // .NET 9 marks RuntimeFeature.IsDynamicCodeSupported as the guard of RequiresDynamicCode, and its
    // analyzer reads the check below. .NET 8's reference assemblies do not, so the same check is stated here.
    [UnconditionalSuppressMessage("AotAnalysis", "IL3050",
        Justification = "CreateWrapper is called only when RuntimeFeature.IsDynamicCodeSupported is true.")]
#endif
    private object Wrapper(
        Type requestType,
        Type wrapperType,
        ConcurrentDictionary<Type, object> reflected,
        WrapperKind kind,
        Type? resultType,
        string registration)
    {
        var registered = _dispatch?.Find(requestType, wrapperType);
        if (registered is not null)
        {
            return registered;
        }

        if (reflected.TryGetValue(requestType, out var cached))
        {
            return cached;
        }

        if (RuntimeFeature.IsDynamicCodeSupported)
        {
            return reflected.GetOrAdd(requestType, CreateWrapper(kind, requestType, resultType));
        }

        throw new InvalidOperationException(
            $"'{requestType.FullName}' has no dispatch registered, and this runtime cannot make one by reflection " +
            $"(Native AOT). Register its handler with the generated AddGeneratedCQSHandlers(), or with " +
            $"services.{registration}.");
    }

    [RequiresDynamicCode("Makes a generic wrapper for a request type known only at runtime.")]
    private static object CreateWrapper(WrapperKind kind, Type request, Type? result) => kind switch
    {
        WrapperKind.Query => Activator.CreateInstance(typeof(QueryHandlerWrapperImpl<,>).MakeGenericType(request, result!))!,
        WrapperKind.PagedQuery => Activator.CreateInstance(typeof(PagedQueryHandlerWrapperImpl<,>).MakeGenericType(request, result!))!,
        WrapperKind.Command => Activator.CreateInstance(typeof(CommandHandlerWrapperImpl<>).MakeGenericType(request))!,
        WrapperKind.CommandWithResult => Activator.CreateInstance(typeof(CommandHandlerWrapperImpl<,>).MakeGenericType(request, result!))!,
        WrapperKind.StreamQuery => Activator.CreateInstance(typeof(StreamQueryHandlerWrapperImpl<,>).MakeGenericType(request, result!))!,
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null)
    };

    private enum WrapperKind
    {
        Query,
        PagedQuery,
        Command,
        CommandWithResult,
        StreamQuery
    }
}