namespace eQuantic.Core.CQS.Dispatch;

/// <summary>
/// The typed wrapper that dispatches one request type, built where the request and result types are
/// known at compile time, so the mediator needs no reflection to reach its handler.
/// </summary>
/// <param name="RequestType">The request's own type, as <c>request.GetType()</c> answers it.</param>
/// <param name="WrapperType">The wrapper's base type the mediator asks for, which names the kind of
/// request and its result.</param>
/// <param name="Wrapper">The wrapper instance.</param>
internal sealed record DispatchRegistration(Type RequestType, Type WrapperType, object Wrapper);
