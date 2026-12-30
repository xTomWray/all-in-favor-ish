using AllInFavorish.Core.Agenda;
using AllInFavorish.Mobile.Agenda;
using Microsoft.Extensions.Logging;

namespace AllInFavorish.Mobile;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder.UseMauiApp<App>();

        builder.Services.AddSingleton(TimeProvider.System);
        builder.Services.AddTransient<AppShell>();
        builder.Services.AddTransient<AgendaPage>();
        builder.Services.AddTransient<AgendaViewModel>();

#if DEBUG
        builder.Logging.AddDebug();
        builder.Services.AddSingleton<IAgendaSource>(services =>
            new InMemoryAgendaSource([Demo.DemoAgenda.CreateDinner(services.GetRequiredService<TimeProvider>())]));
#else
        builder.Services.AddSingleton<IAgendaSource>(new InMemoryAgendaSource([]));
#endif

        return builder.Build();
    }
}
