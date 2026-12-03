namespace eQuantic.Core.CQS.Dispatch;

/// <summary>
/// Every wrapper registered for dispatch without reflection, looked up by the request's type and the
/// wrapper's base type. A request type registered twice keeps its first wrapper, as a handler
/// registered twice keeps its first implementation.
/// </summary>
internal sealed class DispatchTable
{
    private readonly Dictionary<(Type Request, Type Wrapper), object> _wrappers = new();

    public DispatchTable(IEnumerable<DispatchRegistration> registrations)
    {
        foreach (var registration in registrations)
        {
            var key = (registration.RequestType, registration.WrapperType);
            if (!_wrappers.ContainsKey(key))
            {
                _wrappers.Add(key, registration.Wrapper);
            }
        }
    }

    /// <summary>
    /// The wrapper registered for the request type, or null when it was not registered.
    /// </summary>
    public object? Find(Type requestType, Type wrapperType) =>
        _wrappers.TryGetValue((requestType, wrapperType), out var wrapper) ? wrapper : null;
}
