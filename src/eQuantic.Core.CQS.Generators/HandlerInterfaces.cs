using Microsoft.CodeAnalysis;

namespace eQuantic.Core.CQS.Generators;

/// <summary>
/// The kinds of handler eQuantic.Core.CQS dispatches to.
/// </summary>
internal enum HandlerKind
{
    Command,
    CommandWithResult,
    Query,
    PagedQuery,
    StreamQuery,
    Notification
}

/// <summary>
/// Recognises the handler interfaces of eQuantic.Core.CQS.Abstractions by namespace and metadata name.
/// </summary>
internal static class HandlerInterfaces
{
    private const string HandlersNamespace = "eQuantic.Core.CQS.Abstractions.Handlers";
    private const string StreamingNamespace = "eQuantic.Core.CQS.Abstractions.Streaming";
    private const string NotificationsNamespace = "eQuantic.Core.CQS.Abstractions.Notifications";

    /// <summary>
    /// The kind of handler an interface declares, or null when it is not a handler interface.
    /// </summary>
    public static HandlerKind? KindOf(INamedTypeSymbol @interface)
    {
        var definition = @interface.OriginalDefinition;
        var ns = definition.ContainingNamespace?.ToDisplayString();
        var name = definition.MetadataName;

        if (ns == HandlersNamespace)
        {
            switch (name)
            {
                case "ICommandHandler`1": return HandlerKind.Command;
                case "ICommandHandler`2": return HandlerKind.CommandWithResult;
                case "IQueryHandler`2": return HandlerKind.Query;
                case "IPagedQueryHandler`2": return HandlerKind.PagedQuery;
            }
        }
        else if (ns == StreamingNamespace && name == "IStreamQueryHandler`2")
        {
            return HandlerKind.StreamQuery;
        }
        else if (ns == NotificationsNamespace && name == "INotificationHandler`1")
        {
            return HandlerKind.Notification;
        }

        return null;
    }
}
