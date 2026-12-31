using AllInFavorish.Core.Rsvps;

namespace AllInFavorish.Mobile;

/// <summary>Runs work on the app's main thread.</summary>
internal sealed class UiDispatcher : IUiDispatcher
{
    /// <inheritdoc/>
    public void Post(Action action)
    {
        var dispatcher = Application.Current!.Dispatcher;
        if (dispatcher.IsDispatchRequired)
        {
            dispatcher.Dispatch(action);
        }
        else
        {
            action();
        }
    }
}
