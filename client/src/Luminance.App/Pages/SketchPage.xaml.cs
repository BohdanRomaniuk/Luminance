using Luminance.ViewModels;
using Luminance.ViewModels.Effects;

namespace Luminance.App.Pages;

/// <summary>A picture of the user's own is drawn here, or made from a photo. The tree follows the finger.</summary>
public partial class SketchPage : WatchingPage
{
    private const int LargestFile = 40 << 20;

    private readonly SketchViewModel _model;

    public SketchPage(SketchViewModel model)
    {
        InitializeComponent();
        BindingContext = _model = model;
    }

    protected override async Task WatchAsync(CancellationToken cancel)
    {
        Preview.IsAnimated = true;
        try
        {
            await _model.WatchAsync(cancel);
        }
        finally
        {
            Preview.IsAnimated = false;
        }
    }

    protected override void OnSizeAllocated(double width, double height)
    {
        Sheet.MaximumHeightRequest = Math.Max(0.55 * height, 160);    // the tools need room as well
        base.OnSizeAllocated(width, height);
    }

    private void OnToolTapped(object? sender, TappedEventArgs e) => _model.ChooseCommand.Execute((ToolItem)((BindableObject)sender!).BindingContext);

    private async void OnPhotoClicked(object? sender, EventArgs e) => await _model.ImportAsync(ChoosePhotoAsync, PhoneServices.DecodePicture);

    private static async Task<byte[]?> ChoosePhotoAsync()
    {
        if ((await MediaPicker.Default.PickPhotosAsync(new MediaPickerOptions { SelectionLimit = 1 }))?.FirstOrDefault() is not { } photo) return null;
        using Stream from = await photo.OpenReadAsync();
        using var file = new MemoryStream();
        var part = new byte[1 << 16];
        for (int read; file.Length < LargestFile && (read = await from.ReadAsync(part)) > 0;) file.Write(part, 0, read);
        return file.ToArray();
    }

    private async void OnSaveClicked(object? sender, EventArgs e)
    {
        await _model.SaveCommand.ExecuteAsync(null);
        if (!_model.HasChanges && Navigation.NavigationStack.LastOrDefault() == this) await Navigation.PopAsync();
    }

    protected override async void OnClosed()
    {
        if (!_model.HasChanges || Application.Current?.Windows[0].Page is not { } page) return;
        if (!await page.DisplayAlertAsync(Text.Of("Save the picture?"), Text.Of("It is not stored in the controller yet."), Text.Of("Save"), Text.Of("Discard"))) return;
        await _model.SaveCommand.ExecuteAsync(null);
        if (_model.HasChanges) await page.Navigation.PushAsync(new SketchPage(_model));    // it could not be stored: nothing is to be lost
    }
}
