using System.Collections.Immutable;
using System.Text;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace eQuantic.Core.CQS.Generators;

/// <summary>
/// Writes <c>AddGeneratedCQSHandlers()</c>, which registers every handler the compilation declares. Where
/// the compilation references eQuantic.Core.CQS 3.1 or later, each handler is registered through
/// <c>AddCQSCommandHandler</c> and its siblings, which also register the dispatch the mediator uses
/// without reflection, so the host can be published with Native AOT. Otherwise each handler is
/// registered on its own, as assembly scanning would.
/// </summary>
/// <remarks>
/// A handler is left out when generated code could not name it: an abstract or generic class, a class
/// nested in a generic one, or a class (or a request or result type) that is private, protected or local
/// to its file. Assembly scanning would register an abstract or open generic class no better.
/// </remarks>
[Generator]
public class HandlerRegistrationGenerator : IIncrementalGenerator
{
    private const string DispatchApiType = "eQuantic.Core.CQS.Extensions.ServiceCollectionExtensions";
    private const string DispatchApiMember = "AddCQSQueryHandler";

    private static readonly SymbolDisplayFormat TypeFormat =
        SymbolDisplayFormat.FullyQualifiedFormat.AddMiscellaneousOptions(
            SymbolDisplayMiscellaneousOptions.IncludeNullableReferenceTypeModifier);

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var handlers = context.SyntaxProvider
            .CreateSyntaxProvider(
                predicate: static (node, _) =>
                    node is ClassDeclarationSyntax { BaseList: not null } or RecordDeclarationSyntax { BaseList: not null },
                transform: static (ctx, ct) => ToHandler(ctx, ct))
            .Where(static h => h is not null)
            .Select(static (h, _) => h!);

        var target = context.CompilationProvider.Select(static (compilation, _) => new Target(
            SafeNamespace(compilation.AssemblyName ?? "Generated"),
            HasDispatchApi(compilation)));

        context.RegisterSourceOutput(
            target.Combine(handlers.Collect()),
            static (spc, source) => Execute(spc, source.Left, source.Right));
    }

    private static Handler? ToHandler(GeneratorSyntaxContext context, CancellationToken cancellationToken)
    {
        if (context.SemanticModel.GetDeclaredSymbol(context.Node, cancellationToken) is not INamedTypeSymbol symbol)
            return null;

        if (symbol.TypeKind != TypeKind.Class || symbol.IsAbstract || symbol.IsStatic || symbol.IsGenericType)
            return null;

        if (!IsNameable(symbol))
            return null;

        var registrations = ImmutableArray.CreateBuilder<Registration>();

        foreach (var @interface in symbol.AllInterfaces)
        {
            if (HandlerInterfaces.KindOf(@interface) is not { } kind)
                continue;

            var arguments = @interface.TypeArguments;
            if (arguments.Any(argument => !IsNameable(argument)))
                continue;

            registrations.Add(new Registration(
                kind,
                arguments[0].ToDisplayString(TypeFormat),
                arguments.Length > 1 ? arguments[1].ToDisplayString(TypeFormat) : null));
        }

        if (registrations.Count == 0)
            return null;

        return new Handler(
            symbol.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat),
            new EquatableArray<Registration>(registrations.ToImmutable()));
    }

    /// <summary>
    /// Whether code generated in the same assembly can name the type.
    /// </summary>
    private static bool IsNameable(ITypeSymbol type)
    {
        switch (type)
        {
            case ITypeParameterSymbol:
            case IPointerTypeSymbol:
            case IFunctionPointerTypeSymbol:
            case IErrorTypeSymbol:
                return false;
            case IArrayTypeSymbol array:
                return IsNameable(array.ElementType);
            case INamedTypeSymbol named:
                // Every enclosing type counts: a type nested in a file-local, private or generic one is
                // named through it.
                for (var current = named; current is not null; current = current.ContainingType)
                {
                    if (current.IsFileLocal ||
                        current.DeclaredAccessibility is not
                            (Accessibility.Public or Accessibility.Internal or Accessibility.ProtectedOrInternal) ||
                        !current.TypeArguments.All(IsNameable))
                    {
                        return false;
                    }
                }

                return true;
            default:
                return true;
        }
    }

    private static bool HasDispatchApi(Compilation compilation) =>
        compilation.GetTypeByMetadataName(DispatchApiType) is { } type &&
        !type.GetMembers(DispatchApiMember).IsEmpty;

    private static string SafeNamespace(string assemblyName)
    {
        var builder = new StringBuilder(assemblyName.Length + 1);
        foreach (var character in assemblyName)
        {
            builder.Append(char.IsLetterOrDigit(character) || character == '_' ? character : '_');
        }

        if (builder.Length == 0 || char.IsDigit(builder[0]))
            builder.Insert(0, '_');

        return builder.ToString();
    }

    private static void Execute(SourceProductionContext context, Target target, ImmutableArray<Handler> handlers)
    {
        // A partial class is declared more than once; it is registered once, where it first appears.
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var unique = handlers.Where(handler => seen.Add(handler.TypeName)).ToList();

        if (unique.Count == 0)
            return;

        context.AddSource("CQSHandlerRegistration.g.cs", SourceText.From(Generate(target, unique), Encoding.UTF8));
    }

    private static string Generate(Target target, List<Handler> handlers)
    {
        var version = typeof(HandlerRegistrationGenerator).Assembly.GetName().Version?.ToString() ?? "0.0.0.0";
        var sb = new StringBuilder();

        sb.AppendLine("// <auto-generated />");
        sb.AppendLine("#nullable enable");
        sb.AppendLine();
        sb.AppendLine($"namespace {target.Namespace}.Generated");
        sb.AppendLine("{");
        sb.AppendLine("    /// <summary>");
        sb.AppendLine("    /// Auto-generated extension methods for registering CQS handlers");
        sb.AppendLine("    /// </summary>");
        sb.AppendLine($"    [global::System.CodeDom.Compiler.GeneratedCode(\"eQuantic.Core.CQS.Generators\", \"{version}\")]");
        sb.AppendLine("    public static class CQSHandlerRegistrationExtensions");
        sb.AppendLine("    {");
        sb.AppendLine("        /// <summary>");
        sb.AppendLine(target.HasDispatchApi
            ? "        /// Registers every CQS handler this assembly declares, each with the dispatch the mediator uses without reflection"
            : "        /// Registers every CQS handler this assembly declares");
        sb.AppendLine("        /// </summary>");
        sb.AppendLine("        public static global::Microsoft.Extensions.DependencyInjection.IServiceCollection AddGeneratedCQSHandlers(");
        sb.AppendLine("            this global::Microsoft.Extensions.DependencyInjection.IServiceCollection services)");
        sb.AppendLine("        {");

        foreach (var handler in handlers)
        {
            foreach (var registration in handler.Registrations)
            {
                sb.Append("            ");
                sb.Append(target.HasDispatchApi
                    ? DispatchRegistration(handler.TypeName, registration)
                    : PlainRegistration(handler.TypeName, registration));
                sb.AppendLine(";");
            }
        }

        sb.AppendLine("            return services;");
        sb.AppendLine("        }");
        sb.AppendLine("    }");
        sb.AppendLine("}");

        return sb.ToString();
    }

    private static string DispatchRegistration(string handler, Registration registration)
    {
        const string api = "global::eQuantic.Core.CQS.Extensions.ServiceCollectionExtensions";
        var request = registration.Request;
        var result = registration.Result;

        return registration.Kind switch
        {
            HandlerKind.Command => $"{api}.AddCQSCommandHandler<{request}, {handler}>(services)",
            HandlerKind.CommandWithResult => $"{api}.AddCQSCommandHandler<{request}, {result}, {handler}>(services)",
            HandlerKind.Query => $"{api}.AddCQSQueryHandler<{request}, {result}, {handler}>(services)",
            HandlerKind.PagedQuery => $"{api}.AddCQSPagedQueryHandler<{request}, {result}, {handler}>(services)",
            HandlerKind.StreamQuery => $"{api}.AddCQSStreamQueryHandler<{request}, {result}, {handler}>(services)",
            _ => $"{api}.AddCQSNotificationHandler<{request}, {handler}>(services)"
        };
    }

    private static string PlainRegistration(string handler, Registration registration)
    {
        const string extensions = "global::Microsoft.Extensions.DependencyInjection.Extensions.ServiceCollectionDescriptorExtensions";
        const string handlers = "global::eQuantic.Core.CQS.Abstractions.Handlers";
        var request = registration.Request;
        var result = registration.Result;

        var service = registration.Kind switch
        {
            HandlerKind.Command => $"{handlers}.ICommandHandler<{request}>",
            HandlerKind.CommandWithResult => $"{handlers}.ICommandHandler<{request}, {result}>",
            HandlerKind.Query => $"{handlers}.IQueryHandler<{request}, {result}>",
            HandlerKind.PagedQuery => $"{handlers}.IPagedQueryHandler<{request}, {result}>",
            HandlerKind.StreamQuery => $"global::eQuantic.Core.CQS.Abstractions.Streaming.IStreamQueryHandler<{request}, {result}>",
            _ => $"global::eQuantic.Core.CQS.Abstractions.Notifications.INotificationHandler<{request}>"
        };

        return registration.Kind == HandlerKind.Notification
            ? $"{extensions}.TryAddEnumerable(services, global::Microsoft.Extensions.DependencyInjection.ServiceDescriptor.Transient<{service}, {handler}>())"
            : $"{extensions}.TryAddTransient<{service}, {handler}>(services)";
    }

    private sealed record Target(string Namespace, bool HasDispatchApi);

    private sealed record Handler(string TypeName, EquatableArray<Registration> Registrations);

    private sealed record Registration(HandlerKind Kind, string Request, string? Result);
}
