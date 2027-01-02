using System.Collections.Concurrent;
using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Tests.Events;

// A screen has one thread. Updates from other threads wait here until the test runs them, so they never overlap with it.
internal sealed class ScreenQueue : IUiDispatcher
{
    private readonly ConcurrentQueue<Action> _updates = new();

    public void Post(Action action) => _updates.Enqueue(action);

    public void Run()
    {
        while (_updates.TryDequeue(out var update))
        {
            update();
        }
    }
}
