namespace AllInFavorish.Mobile.Events;

/// <summary>A label whose text a person can select and copy on Android.</summary>
/// <remarks>An iPhone label can't be selected, so a screen that uses this also needs a copy button.</remarks>
public sealed partial class SelectableLabel : Label
{
    /// <inheritdoc />
    protected override void OnHandlerChanged()
    {
        base.OnHandlerChanged();
#if ANDROID
        (Handler?.PlatformView as Android.Widget.TextView)?.SetTextIsSelectable(true);
#endif
    }
}
