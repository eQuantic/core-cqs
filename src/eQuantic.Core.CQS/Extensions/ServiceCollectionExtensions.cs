using System.Diagnostics.CodeAnalysis;
using System.Reflection;
using eQuantic.Core.CQS.Abstractions;
using eQuantic.Core.CQS.Abstractions.Handlers;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.Abstractions.Options;
using eQuantic.Core.CQS.Abstractions.Streaming;
using eQuantic.Core.CQS.Handlers;
using eQuantic.Core.CQS.Notifications;
using eQuantic.Core.CQS.Pipeline;
using eQuantic.Core.CQS.Streaming;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace eQuantic.Core.CQS.Extensions;

/// <summary>
/// Extension methods for registering CQS services with Microsoft.Extensions.DependencyInjection
/// </summary>
public static partial class ServiceCollectionExtensions
{
    private const string ScanningMessage =
        "AddCQS finds handlers by scanning assemblies and dispatches them by reflection, which trimming and " +
        "Native AOT do not support. Call AddCQSCore and register the handlers with the generated " +
        "AddGeneratedCQSHandlers(), or with AddCQSCommandHandler and its siblings.";

    /// <summary>
    /// Adds CQS services to the service collection using fluent configuration
    /// </summary>
    /// <param name="services">The service collection</param>
    /// <param name="configure">Configuration action with fluent API</param>
    /// <returns>The service collection for chaining</returns>
    /// <example>
    /// <code>
    /// services.AddCQS(options => options
    ///     .FromAssemblyContaining&lt;Program&gt;()
    ///     .UseRedis(redis => redis.ConnectionString = "...")
    ///     .UseAzureServiceBus(sb => sb.ConnectionString = "..."));
    /// </code>
    /// </example>
    [RequiresUnreferencedCode(ScanningMessage)]
    [RequiresDynamicCode(ScanningMessage)]
    public static IServiceCollection AddCQS(
        this IServiceCollection services,
        Action<CQSOptions> configure)
    {
        var options = Configure(services, configure);
        RegisterCore(services, options);

        var assembliesToScan = options.Assemblies.Count > 0 
            ? options.Assemblies.ToArray() 
            : new[] { Assembly.GetCallingAssembly() };

        RegisterHandlers(services, assembliesToScan);
        RegisterNotificationHandlers(services, assembliesToScan);
        RegisterStreamHandlers(services, assembliesToScan);
        RegisterPipelineBehaviors(services, assembliesToScan);

        return services;
    }

    /// <summary>
    /// Adds the mediator, the notification publisher and the options, and registers no handler: the
    /// generated <c>AddGeneratedCQSHandlers()</c> registers them, or <see cref="AddCQSCommandHandler{TCommand, THandler}"/>
    /// and its siblings do. Nothing here scans an assembly or dispatches by reflection, so trimmed and
    /// Native AOT hosts can use it.
    /// </summary>
    /// <param name="services">The service collection</param>
    /// <param name="configure">Configuration action with fluent API. It may not name assemblies to scan.</param>
    /// <returns>The service collection for chaining</returns>
    /// <exception cref="InvalidOperationException">The configuration named assemblies to scan.</exception>
    /// <example>
    /// <code>
    /// services.AddCQSCore()
    ///     .AddGeneratedCQSHandlers();
    /// </code>
    /// </example>
    public static IServiceCollection AddCQSCore(
        this IServiceCollection services,
        Action<CQSOptions>? configure = null)
    {
        var options = Configure(services, configure ?? (_ => { }));

        if (options.Assemblies.Count > 0)
        {
            throw new InvalidOperationException(
                "AddCQSCore scans no assembly, so it cannot honour FromAssembly and its siblings. Register the " +
                "handlers with the generated AddGeneratedCQSHandlers(), or call AddCQS to scan.");
        }

        RegisterCore(services, options);
        return services;
    }

    private static CQSOptions Configure(IServiceCollection services, Action<CQSOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configure);

        var options = new CQSOptions { Services = services };
        configure(options);
        return options;
    }

    private static void RegisterCore(IServiceCollection services, CQSOptions options)
    {
        services.TryAddSingleton(options);
        services.TryAddScoped<IMediator, Mediator>();
        
        // Register NotificationPublisher with factory to support optional IExternalEventPublisher
        services.TryAddScoped<INotificationPublisher>(sp =>
        {
            var externalPublisher = sp.GetService<eQuantic.Core.Eventing.IExternalEventPublisher>();
            return new NotificationPublisher(sp, externalPublisher);
        });

        // Register HostedService for external subscriber if registered
        var subscriberDescriptor = services.FirstOrDefault(d => 
            d.ServiceType == typeof(eQuantic.Core.Eventing.IExternalEventSubscriber));
        if (subscriberDescriptor != null)
        {
            services.AddHostedService<CQSSubscriberHostedService>();
        }

        if (options.UsePreProcessor)
        {
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PreProcessorBehavior<,>));
        }

        if (options.UsePostProcessor)
        {
            services.AddTransient(typeof(IPipelineBehavior<,>), typeof(PostProcessorBehavior<,>));
        }
    }

    /// <summary>
    /// A class a scan can register as a handler. An open generic class handles no one request, and
    /// registering it made the container refuse to build.
    /// </summary>
    private static bool IsRegistrableHandler(Type type) =>
        type is { IsClass: true, IsAbstract: false, ContainsGenericParameters: false };

    [RequiresUnreferencedCode(ScanningMessage)]
    private static void RegisterHandlers(IServiceCollection services, Assembly[] assemblies)
    {
        var handlerTypes = new[]
        {
            typeof(ICommandHandler<>),
            typeof(ICommandHandler<,>),
            typeof(IQueryHandler<,>),
            typeof(IPagedQueryHandler<,>)
        };

        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes().Where(IsRegistrableHandler))
            {
                foreach (var handlerType in handlerTypes)
                {
                    var interfaces = type.GetInterfaces()
                        .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == handlerType);

                    foreach (var @interface in interfaces)
                    {
                        services.TryAddTransient(@interface, type);
                    }
                }
            }
        }
    }

    [RequiresUnreferencedCode(ScanningMessage)]
    private static void RegisterNotificationHandlers(IServiceCollection services, Assembly[] assemblies)
    {
        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes().Where(IsRegistrableHandler))
            {
                var interfaces = type.GetInterfaces()
                    .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(INotificationHandler<>));

                foreach (var @interface in interfaces)
                {
                    // Notifications can have multiple handlers
                    services.AddTransient(@interface, type);
                }
            }
        }
    }

    [RequiresUnreferencedCode(ScanningMessage)]
    private static void RegisterStreamHandlers(IServiceCollection services, Assembly[] assemblies)
    {
        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes().Where(IsRegistrableHandler))
            {
                var interfaces = type.GetInterfaces()
                    .Where(i => i.IsGenericType && i.GetGenericTypeDefinition() == typeof(IStreamQueryHandler<,>));

                foreach (var @interface in interfaces)
                {
                    services.TryAddTransient(@interface, type);
                }
            }
        }
    }

    [RequiresUnreferencedCode(ScanningMessage)]
    private static void RegisterPipelineBehaviors(IServiceCollection services, Assembly[] assemblies)
    {
        foreach (var assembly in assemblies)
        {
            foreach (var type in assembly.GetTypes().Where(t => t is { IsClass: true, IsAbstract: false }))
            {
                var pipelineInterfaces = type.GetInterfaces()
                    .Where(i => i.IsGenericType && 
                               (i.GetGenericTypeDefinition() == typeof(IPipelineBehavior<>) ||
                                i.GetGenericTypeDefinition() == typeof(IPipelineBehavior<,>)));

                foreach (var @interface in pipelineInterfaces)
                {
                    services.TryAddTransient(@interface, type);
                }
            }
        }
    }
}
