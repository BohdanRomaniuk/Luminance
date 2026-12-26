using Android.Content;
using Android.Content.Res;
using Android.Graphics;
using Android.Media;
using Android.Views.InputMethods;
using Luminance.Core.Films;
using Luminance.ViewModels.Trees;
using Microsoft.Maui.Handlers;
using Color = Android.Graphics.Color;
using Orientation = Android.Media.Orientation;
using Stream = System.IO.Stream;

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

    /// <summary>Reads a picture of any kind the phone knows, turned the way it was taken. Null if it is none.</summary>
    public static Artwork? DecodePicture(byte[] file)
    {
        const int enough = 1024;    // pixels on the longer side: a picture for the tree has 16 points
        using var options = new BitmapFactory.Options { InJustDecodeBounds = true };
        BitmapFactory.DecodeByteArray(file, 0, file.Length, options);
        if (options.OutWidth <= 0 || options.OutHeight <= 0) return null;
        options.InSampleSize = 1;
        while (Math.Max(options.OutWidth, options.OutHeight) / options.InSampleSize > enough) options.InSampleSize *= 2;
        options.InJustDecodeBounds = false;
        using Bitmap? raw = BitmapFactory.DecodeByteArray(file, 0, file.Length, options);
        if (raw is null) return null;

        using Matrix turn = TurnOf(file);
        using Bitmap picture = Bitmap.CreateBitmap(raw, 0, 0, raw.Width, raw.Height, turn, filter: true)!;
        var pixels = new int[picture.Width * picture.Height];
        picture.GetPixels(pixels, 0, picture.Width, 0, 0, picture.Width, picture.Height);
        var rgba = new byte[4 * pixels.Length];
        for (int i = 0; i < pixels.Length; ++i)
        {
            int p = pixels[i];
            (rgba[4 * i], rgba[4 * i + 1], rgba[4 * i + 2], rgba[4 * i + 3]) = ((byte)(p >> 16), (byte)(p >> 8), (byte)p, (byte)(p >> 24));
        }
        return new Artwork(picture.Width, picture.Height, rgba);
    }

    /// <summary>A phone stores a photo as the sensor sees it, and how it was held beside it.</summary>
    private static Matrix TurnOf(byte[] file)
    {
        var turn = new Matrix();
        try
        {
            using Stream stream = new MemoryStream(file);
            using var about = new ExifInterface(stream);
            switch ((Orientation)about.GetAttributeInt(ExifInterface.TagOrientation, (int)Orientation.Normal))
            {
                case Orientation.FlipHorizontal:
                    turn.PostScale(-1, 1);
                    break;
                case Orientation.Rotate180:
                    turn.PostRotate(180);
                    break;
                case Orientation.FlipVertical:
                    turn.PostScale(1, -1);
                    break;
                case Orientation.Transpose:
                    turn.PostRotate(90);
                    turn.PostScale(-1, 1);
                    break;
                case Orientation.Rotate90:
                    turn.PostRotate(90);
                    break;
                case Orientation.Transverse:
                    turn.PostRotate(-90);
                    turn.PostScale(-1, 1);
                    break;
                case Orientation.Rotate270:
                    turn.PostRotate(270);
                    break;
            }
        }
        catch (Java.IO.IOException)
        {
            // This kind of file says nothing about it.
        }
        return turn;
    }

    public static void Register(IMauiHandlersCollection handlers)
    {
        handlers.AddHandler<Controls.PixelView, PixelViewHandler>();

        // The fields have a frame of their own; Android's line below the text would be too much.
        EntryHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
        PickerHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
        TimePickerHandler.Mapper.AppendToMapping("NoLine", (handler, _) => handler.PlatformView.BackgroundTintList = NoLine);
    }

    private static ColorStateList NoLine => ColorStateList.ValueOf(Color.Transparent);
}
