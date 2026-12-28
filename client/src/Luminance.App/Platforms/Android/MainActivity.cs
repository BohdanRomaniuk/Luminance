using Android.App;
using Android.Content.PM;
using Android.OS;
using Luminance.ViewModels;

namespace Luminance.App;

[Activity(
    Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTop,
    ScreenOrientation = ScreenOrientation.Portrait,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        // Android starts the activity anew when the language is changed, but not the process.
        Text.InUkrainian = Resources?.Configuration?.Locales.Get(0)?.Language == "uk";
        base.OnCreate(savedInstanceState);
    }
}
