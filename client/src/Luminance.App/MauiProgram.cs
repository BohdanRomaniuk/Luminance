using CommunityToolkit.Maui;

namespace Luminance.App;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp() => MauiApp.CreateBuilder()
        .UseMauiApp<App>()
        .UseMauiCommunityToolkitCamera()
        .ConfigureMauiHandlers(PhoneServices.Register)
        .Build();
}
