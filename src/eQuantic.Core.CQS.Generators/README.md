# eQuantic.Core.CQS.Generators

[![NuGet](https://img.shields.io/nuget/v/eQuantic.Core.CQS.Generators.svg)](https://www.nuget.org/packages/eQuantic.Core.CQS.Generators/)

Source generators for eQuantic.Core.CQS - Auto-registration of handlers and compile-time validation.

## Installation

```bash
dotnet add package eQuantic.Core.CQS.Generators
```

## Handler registration

The generator writes `AddGeneratedCQSHandlers()` for the project it is added to, in the namespace
`<assembly name, dots and dashes as underscores>.Generated`. It registers every handler the project
declares (commands, commands with a result, queries, paged queries, stream queries and notifications),
each through `AddCQSCommandHandler` and its siblings, which also register the dispatch the mediator
uses without reflection. A host published with Native AOT registers its handlers this way:

```csharp
using MyApp_Application.Generated;

services.AddCQSCore()
    .AddGeneratedCQSHandlers();
```

A handler is left out when generated code could not name it: an abstract or generic class, a class
nested in a generic one, or a class (or its request or result) that is private, protected or local to
its file. A partial class is registered once. Where the project references only
`eQuantic.Core.CQS.Abstractions`, each handler is registered on its own, without the dispatch.

The generator needs a compiler from the .NET 10 SDK or later.

## Analyzer

`ECQS001` (Info) suggests sealing a handler class, so the JIT can devirtualize its calls.

## License

MIT License
