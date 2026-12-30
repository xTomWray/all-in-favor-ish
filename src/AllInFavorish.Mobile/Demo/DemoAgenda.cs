using AllInFavorish.Core.Agenda;

namespace AllInFavorish.Mobile.Demo;

/// <summary>Fictional data for Debug builds. The project file leaves this folder out of every other build.</summary>
internal static class DemoAgenda
{
    /// <summary>Creates a dinner at 18:30 local time, one week from today.</summary>
    public static AgendaEvent CreateDinner(TimeProvider timeProvider)
    {
        var startsAt = timeProvider.GetLocalNow().Date.AddDays(7).AddHours(18.5);

        return new AgendaEvent(
            new Guid("0b9a7c52-3f0e-4d53-9a51-6f1f0f5b7d10"),
            "Fictional Friends Dinner",
            new DateTimeOffset(startsAt, timeProvider.LocalTimeZone.GetUtcOffset(startsAt)),
            "The Imaginary Bistro",
            "Alex Example");
    }
}
