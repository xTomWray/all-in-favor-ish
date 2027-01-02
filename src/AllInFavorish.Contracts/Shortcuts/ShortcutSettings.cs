namespace AllInFavorish.Contracts.Shortcuts;

/// <summary>What the signed-in person decided about the ready-made shortcuts. It holds for all of their groups.</summary>
/// <param name="Choice">The shortcut that includes them.</param>
public sealed record ShortcutSettings(ShortcutChoice Choice);
