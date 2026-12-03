using System.Diagnostics.CodeAnalysis;
using System.Text.Json;
using eQuantic.Core.CQS.Abstractions.Outbox;

namespace eQuantic.Core.CQS.Outbox;

/// <summary>
/// Default outbox implementation
/// </summary>
public class Outbox : IOutbox
{
    private const string SerializationMessage =
        "Outbox serializes each message with System.Text.Json's reflection-based serializer, which trimming " +
        "and Native AOT do not support.";

    private readonly IOutboxRepository _repository;

    [RequiresUnreferencedCode(SerializationMessage)]
    [RequiresDynamicCode(SerializationMessage)]
    public Outbox(IOutboxRepository repository)
    {
        _repository = repository;
    }

    [UnconditionalSuppressMessage("Trimming", "IL2026",
        Justification = "The constructor carries the requirement, so no instance exists without it.")]
    [UnconditionalSuppressMessage("AotAnalysis", "IL3050",
        Justification = "The constructor carries the requirement, so no instance exists without it.")]
    public async Task Enqueue<T>(
        T message,
        string? correlationId = null,
        string? context = null,
        CancellationToken cancellationToken = default) where T : notnull
    {
        var outboxMessage = new OutboxMessage
        {
            MessageType = typeof(T).AssemblyQualifiedName ?? typeof(T).FullName ?? typeof(T).Name,
            Payload = JsonSerializer.Serialize(message),
            CorrelationId = correlationId,
            Context = context
        };

        await _repository.Add(outboxMessage, cancellationToken).ConfigureAwait(false);
    }
}