using System.Globalization;
using CommunityToolkit.Maui;

namespace CameraTest;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        // The report is read by other people and tools, so its numbers look the same on every phone.
        CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
        CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;

        return MauiApp.CreateBuilder()
            .UseMauiApp<App>()
            .UseMauiCommunityToolkitCamera()
            .Build();
    }
}
