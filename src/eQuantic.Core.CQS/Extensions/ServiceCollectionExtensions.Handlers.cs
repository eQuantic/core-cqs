using System.Diagnostics.CodeAnalysis;
using eQuantic.Core.CQS.Abstractions.Commands;
using eQuantic.Core.CQS.Abstractions.Handlers;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.Abstractions.Queries;
using eQuantic.Core.CQS.Abstractions.Streaming;
using eQuantic.Core.CQS.Dispatch;
using eQuantic.Core.CQS.Handlers;
using eQuantic.Core.CQS.Streaming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eQuantic.Core.CQS.Extensions;

/// <summary>
/// Registers one handler at a time, each with the dispatch the mediator uses without reflection. The
/// generated <c>AddGeneratedCQSHandlers()</c> calls these for every handler it finds, and a host may call
/// them by hand. A handler registered twice for the same request keeps the first registration, as
/// assembly scanning does.
/// </summary>
public static partial class ServiceCollectionExtensions
{
    /// <summary>
    /// Registers the handler of a command without a result.
    /// </summary>
    public static IServiceCollection AddCQSCommandHandler<
        TCommand,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TCommand : ICommand
        where THandler : class, ICommandHandler<TCommand>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<ICommandHandler<TCommand>, THandler>();
        return services.AddDispatch(
            typeof(TCommand), typeof(CommandHandlerWrapper), new CommandHandlerWrapperImpl<TCommand>());
    }

    /// <summary>
    /// Registers the handler of a command with a result.
    /// </summary>
    public static IServiceCollection AddCQSCommandHandler<
        TCommand,
        TResult,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TCommand : ICommand<TResult>
        where THandler : class, ICommandHandler<TCommand, TResult>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<ICommandHandler<TCommand, TResult>, THandler>();
        return services.AddDispatch(
            typeof(TCommand), typeof(CommandHandlerWrapper<TResult>), new CommandHandlerWrapperImpl<TCommand, TResult>());
    }

    /// <summary>
    /// Registers the handler of a query.
    /// </summary>
    public static IServiceCollection AddCQSQueryHandler<
        TQuery,
        TResult,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TQuery : IQuery<TResult>
        where TResult : class
        where THandler : class, IQueryHandler<TQuery, TResult>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IQueryHandler<TQuery, TResult>, THandler>();
        return services.AddDispatch(
            typeof(TQuery), typeof(QueryHandlerWrapper<TResult>), new QueryHandlerWrapperImpl<TQuery, TResult>());
    }

    /// <summary>
    /// Registers the handler of a paged query.
    /// </summary>
    public static IServiceCollection AddCQSPagedQueryHandler<
        TQuery,
        TResult,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TQuery : IPagedQuery<TResult>
        where TResult : class
        where THandler : class, IPagedQueryHandler<TQuery, TResult>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IPagedQueryHandler<TQuery, TResult>, THandler>();
        return services.AddDispatch(
            typeof(TQuery), typeof(PagedQueryHandlerWrapper<TResult>), new PagedQueryHandlerWrapperImpl<TQuery, TResult>());
    }

    /// <summary>
    /// Registers the handler of a stream query.
    /// </summary>
    public static IServiceCollection AddCQSStreamQueryHandler<
        TQuery,
        TResult,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TQuery : IStreamQuery<TResult>
        where THandler : class, IStreamQueryHandler<TQuery, TResult>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddTransient<IStreamQueryHandler<TQuery, TResult>, THandler>();
        return services.AddDispatch(
            typeof(TQuery), typeof(StreamQueryHandlerWrapper<TResult>), new StreamQueryHandlerWrapperImpl<TQuery, TResult>());
    }

    /// <summary>
    /// Registers a handler of a notification. A notification reaches every handler registered for it, and
    /// the same handler registered twice is kept once.
    /// </summary>
    public static IServiceCollection AddCQSNotificationHandler<
        TNotification,
        [DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors)] THandler>(
        this IServiceCollection services)
        where TNotification : INotification
        where THandler : class, INotificationHandler<TNotification>
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddEnumerable(ServiceDescriptor.Transient<INotificationHandler<TNotification>, THandler>());
        return services;
    }

    private static IServiceCollection AddDispatch(
        this IServiceCollection services,
        Type requestType,
        Type wrapperType,
        object wrapper)
    {
        services.AddSingleton(new DispatchRegistration(requestType, wrapperType, wrapper));
        services.TryAddSingleton(provider => new DispatchTable(provider.GetServices<DispatchRegistration>()));
        return services;
    }
}
