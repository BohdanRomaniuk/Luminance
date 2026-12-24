namespace Luminance.App.Pages;

internal static class NavigationExtensions
{
    /// <summary>Opens pages from which the way back leads to the list of trees; the pages opened before are closed.</summary>
    public static async Task GoFromStartAsync(this INavigation navigation, params Page[] pages)
    {
        Page[] old = [.. navigation.NavigationStack.Skip(1)];
        foreach (Page page in pages) await navigation.PushAsync(page, animated: page == pages[^1]);
        foreach (Page page in old) navigation.RemovePage(page);
    }
}
