namespace Luminance.App.Pages;

internal static class NavigationExtensions
{
    /// <summary>
    /// Opens pages from which the way back leads to the list of trees. Those that are open already stay as they
    /// are, all others are closed.
    /// </summary>
    public static async Task GoFromStartAsync(this INavigation navigation, params Page[] pages)
    {
        Page[] before = [.. navigation.NavigationStack.Skip(1)];
        foreach (Page page in pages.Except(before)) await navigation.PushAsync(page, animated: page == pages[^1]);
        foreach (Page page in before.Except(pages)) navigation.RemovePage(page);
    }
}
