using eQuantic.Core.CQS.Abstractions;
using eQuantic.Core.CQS.Abstractions.Handlers;
using eQuantic.Core.CQS.Abstractions.Notifications;
using eQuantic.Core.CQS.Extensions;
using eQuantic.Core.CQS.Tests.Fixtures;
using eQuantic_Core_CQS_Tests.Generated;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace eQuantic.Core.CQS.Tests.Unit.Mediator;

/// <summary>
/// The dispatch the generated registration builds: every kind of request reaches its handler, and the
/// mediator never makes a wrapper by reflection for it.
/// </summary>
public class GeneratedDispatchTests
{
    private static IServiceScope Scope(Action<IServiceCollection>? register = null)
    {
        var services = new ServiceCollection().AddCQSCore();
        (register ?? (s => s.AddGeneratedCQSHandlers()))(services);
        return services.BuildServiceProvider(validateScopes: true).CreateScope();
    }

    private static bool WasReflected(Type requestType) => global::eQuantic.Core.CQS.Mediator.WasReflected(requestType);

    [Fact]
    public async Task Command_without_result_reaches_its_handler_without_reflection()
    {
        using var scope = Scope();
        var log = new GeneratedLog();

        await scope.ServiceProvider.GetRequiredService<IMediator>().ExecuteAsync(new GeneratedCommand(log));

        log.Entries.Should().Equal("command");
        WasReflected(typeof(GeneratedCommand)).Should().BeFalse();
    }

    [Fact]
    public async Task Command_with_a_value_type_result_answers_without_reflection()
    {
        using var scope = Scope();

        var result = await scope.ServiceProvider.GetRequiredService<IMediator>()
            .ExecuteAsync(new GeneratedCommandWithResult(21));

        result.Should().Be(42);
        WasReflected(typeof(GeneratedCommandWithResult)).Should().BeFalse();
    }

    [Fact]
    public async Task Query_answers_without_reflection()
    {
        using var scope = Scope();

        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().ExecuteAsync(new GeneratedQuery("x"));

        result.Should().Be(new GeneratedResult("query x"));
        WasReflected(typeof(GeneratedQuery)).Should().BeFalse();
    }

    [Fact]
    public async Task Paged_query_answers_without_reflection()
    {
        using var scope = Scope();

        var page = await scope.ServiceProvider.GetRequiredService<IMediator>()
            .ExecuteAsync(new GeneratedPagedQuery(1, 2));

        page.Select(r => r.Name).Should().Equal("a", "b");
        page.TotalCount.Should().Be(7);
        WasReflected(typeof(GeneratedPagedQuery)).Should().BeFalse();
    }

    [Fact]
    public async Task Stream_query_streams_without_reflection()
    {
        using var scope = Scope();
        var items = new List<int>();

        await foreach (var item in scope.ServiceProvider.GetRequiredService<IMediator>()
                           .ExecuteStreamAsync(new GeneratedStreamQuery(3)))
        {
            items.Add(item);
        }

        items.Should().Equal(1, 2, 3);
        WasReflected(typeof(GeneratedStreamQuery)).Should().BeFalse();
    }

    [Fact]
    public async Task Notification_reaches_each_handler_once()
    {
        using var scope = Scope();
        var log = new GeneratedLog();

        await scope.ServiceProvider.GetRequiredService<INotificationPublisher>().Publish(new GeneratedNotification(log));

        log.Entries.Should().BeEquivalentTo("first", "second");
    }

    [Fact]
    public void Generated_registration_leaves_out_what_it_cannot_name()
    {
        var services = new ServiceCollection().AddGeneratedCQSHandlers();

        services.Where(d => d.ServiceType == typeof(ICommandHandler<GeneratedCommand>))
            .Select(d => d.ImplementationType)
            .Should().Equal(typeof(GeneratedCommandHandler));
    }

    [Fact]
    public async Task A_handler_registered_by_hand_is_dispatched_without_reflection()
    {
        using var scope = Scope(s => s.AddCQSQueryHandler<GeneratedQuery, GeneratedResult, GeneratedQueryHandler>());

        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().ExecuteAsync(new GeneratedQuery("y"));

        result.Should().Be(new GeneratedResult("query y"));
        WasReflected(typeof(GeneratedQuery)).Should().BeFalse();
    }

    [Fact]
    public async Task A_handler_registered_without_dispatch_is_still_reached_by_reflection()
    {
        using var scope = Scope(s => s
            .AddCQSQueryHandler<GeneratedQuery, GeneratedResult, GeneratedQueryHandler>()
            .AddTransient<IQueryHandler<TestQuery, TestResult>, TestQueryHandler>());

        var result = await scope.ServiceProvider.GetRequiredService<IMediator>().ExecuteAsync(new TestQuery(5));

        result.Id.Should().Be(5);
        WasReflected(typeof(TestQuery)).Should().BeTrue();
    }

    [Fact]
    public void AddCQSCore_refuses_assemblies_to_scan()
    {
        var act = () => new ServiceCollection().AddCQSCore(options => options.FromAssemblyContaining<TestCommand>());

        act.Should().Throw<InvalidOperationException>().WithMessage("*scans no assembly*");
    }
}
