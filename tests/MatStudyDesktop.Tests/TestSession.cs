using System.Collections.Concurrent;
using System.Reflection;
using Avalonia;
using Avalonia.Headless;

namespace MatStudyDesktop.Tests;

/// <summary>A window system of its own for one test.</summary>
internal sealed class TestSession : IDisposable
{
    private static readonly Type Locator = typeof(AvaloniaObject).Assembly.GetType("Avalonia.AvaloniaLocator", throwOnError: true)!;
    private static readonly PropertyInfo[] Services = [Locator.GetProperty("Current")!, Locator.GetProperty("CurrentMutable")!];

    private readonly object?[] _before = [.. Services.Select(one => one.GetValue(null))];
    private readonly HeadlessUnitTestSession _session = HeadlessUnitTestSession.StartNew(typeof(WindowTest));

    public Task<T> Dispatch<T>(Func<T> work, CancellationToken cancel) => _session.Dispatch(work, cancel);
    public Task<T> Dispatch<T>(Func<Task<T>> work, CancellationToken cancel) => _session.Dispatch(work, cancel);

    // Two things of Avalonia 11.3 that let every test after this one fail, now and then: it says that the work is done before it has put its services away, and when that
    // fails (it tells nobody) the next session finds those of this one, whose fonts are gone. So wait until its queue is through, and give back what was there before.
    public void Dispose()
    {
        using var isThrough = new ManualResetEventSlim();
        var queue = (BlockingCollection<(Action, ExecutionContext?)>)typeof(HeadlessUnitTestSession).GetField("_queue", BindingFlags.Instance | BindingFlags.NonPublic)!.GetValue(_session)!;
        queue.Add((isThrough.Set, null));
        if (!isThrough.Wait(TimeSpan.FromSeconds(60))) throw new TimeoutException("the session does not end");
        for (var i = 0; i < Services.Length; i++) Services[i].SetValue(null, _before[i]);
        try { _session.Dispose(); }
        catch (Exception exception) when (exception is NullReferenceException or AggregateException) { } // it does not know its own task, or that one ended with its empty queue
    }
}
