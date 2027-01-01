namespace AllInFavorish.Mobile.Demo.Fixtures;

/// <summary>The app's clock in Debug builds. It stands still while a demo file is open.</summary>
internal sealed class DemoClock : TimeProvider
{
    private sealed record Moment(DateTimeOffset Now, TimeZoneInfo Zone);

    private volatile Moment? _fixed;

    /// <inheritdoc/>
    public override TimeZoneInfo LocalTimeZone => _fixed?.Zone ?? base.LocalTimeZone;

    /// <inheritdoc/>
    public override DateTimeOffset GetUtcNow() => _fixed?.Now ?? base.GetUtcNow();

    /// <summary>Stops the clock at the moment and in the time zone that a demo file names.</summary>
    /// <param name="clock">The file's clock.</param>
    public void Stop(FixtureClock clock) => _fixed = new Moment(
        FixtureReader.ToMoment(clock.ReferenceLocal, clock.TimeZone).ToUniversalTime(),
        TimeZoneInfo.FindSystemTimeZoneById(clock.TimeZone));

    /// <summary>Follows the phone's clock again.</summary>
    public void Run() => _fixed = null;
}
