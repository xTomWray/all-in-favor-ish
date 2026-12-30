using AllInFavorish.Core.Agenda;

namespace AllInFavorish.Tests.Agenda;

/// <summary>Fictional events for tests.</summary>
internal static class TestEvents
{
    public static AgendaEvent Dinner { get; } = new(
        new Guid("11111111-1111-1111-1111-111111111111"),
        "Taco night",
        new DateTimeOffset(2030, 1, 15, 23, 30, 0, TimeSpan.Zero),
        "The Example Kitchen",
        "Robin Sample");
}
