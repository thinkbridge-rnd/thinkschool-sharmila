using Microsoft.Extensions.Options;

namespace Quotes.Tests.Unit.Auth;

/// <summary>
/// A simple IOptionsMonitor for tests. Options.Create(...) only gives an IOptions,
/// but TokenService (a singleton) takes an IOptionsMonitor.
/// Change() acts like saving a new appsettings.json while the app runs:
/// CurrentValue returns the new value and every OnChange listener is called.
/// </summary>
public sealed class TestOptionsMonitor<T>(T value) : IOptionsMonitor<T>
{
    private readonly List<Action<T, string?>> _listeners = [];

    public T CurrentValue { get; private set; } = value;

    public T Get(string? name) => CurrentValue;

    public IDisposable? OnChange(Action<T, string?> listener)
    {
        _listeners.Add(listener);
        return new Subscription(() => _listeners.Remove(listener));
    }

    public void Change(T newValue)
    {
        CurrentValue = newValue;
        foreach (var listener in _listeners.ToList())
            listener(newValue, Options.DefaultName);
    }

    private sealed class Subscription(Action unsubscribe) : IDisposable
    {
        public void Dispose() => unsubscribe();
    }
}
