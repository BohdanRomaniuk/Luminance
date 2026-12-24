using Android.Content;
using Android.Content.Res;
using Android.Views.InputMethods;
using Luminance.ViewModels.Trees;
using Microsoft.Maui.Handlers;

namespace Luminance.App;

/// <summary>What every operating system does in its own way.</summary>
internal static class PhoneServices
{
    public static INetwork CreateNetwork() => new AndroidNetwork(Platform.AppContext);

    public static ILockedCamera CreateCamera() => new LockedCamera(Platform.AppContext);

    /// <summary>Whether the user lets the application speak to devices in the home network.</summary>
    public static async Task<bool> MayUseNetworkAsync() => await Permissions.RequestAsync<LocalNetworkPermission>() == PermissionStatus.Granted;

    public static void OpenWifiSettings()
    {
        var settings = new Intent(Android.Provider.Settings.ActionWifiSettings);
        settings.AddFlags(ActivityFlags.NewTask);
        Platform.AppContext.StartActivity(settings);
    }

    /// <summary>It would stay open over the page that comes next.</summary>
    public static void HideKeyboard()
    {
        if (Platform.CurrentActivity is not { Window.DecorView.WindowToken: { } window } activity) return;
        (activity.GetSystemService(Context.InputMethodService) as InputMethodManager)?.HideSoftInputFromWindow(window, HideSoftInputFlags.None);
    }

    public static void Register(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<Controls.PixelView, PixelViewHandler>();

        // The fields have a frame of their own; Android's line below the text would be too much.
        EntryHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
        PickerHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
        TimePickerHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
    }

    private static ColorStateList NoLine => ColorStateList.ValueOf(Android.Graphics.Color.Transparent);
}
