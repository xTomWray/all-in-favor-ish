using Android.Content.Res;
using Microsoft.Maui.Handlers;
using Microsoft.Maui.Platform;

namespace AllInFavorish.Mobile;

/// <summary>Gives the line under a text field the app's colors.</summary>
internal static class EntryLine
{
    /// <summary>Applies to every field that is created afterwards. Call it once, at startup.</summary>
    /// <remarks>
    /// Android picks the line's color when it creates the field and keeps it. A page that stays open while the phone
    /// switches from dark to light would then have a white line on white. The text color follows each switch, so the line
    /// changes along with it.
    /// </remarks>
    public static void FollowTheme() => EntryHandler.Mapper.AppendToMapping(nameof(ITextStyle.TextColor), (handler, _) =>
    {
        var isDark = Microsoft.Maui.Controls.Application.Current?.RequestedTheme == AppTheme.Dark;
        handler.PlatformView.BackgroundTintList = new ColorStateList(
            [[Android.Resource.Attribute.StateFocused], []],
            [ColorOf(isDark ? "PrimaryOnDark" : "Primary"), ColorOf(isDark ? "QuietTextOnDark" : "QuietTextOnLight")]);
    });

    private static int ColorOf(string resource) => 
        ((Color)Microsoft.Maui.Controls.Application.Current!.Resources[resource]).ToPlatform().ToArgb();
}
