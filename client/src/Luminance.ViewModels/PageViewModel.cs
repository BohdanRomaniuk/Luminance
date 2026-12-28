using CommunityToolkit.Mvvm.ComponentModel;
using Luminance.Device;

namespace Luminance.ViewModels;

/// <summary>What all pages have in common: they are busy sometimes, and something can go wrong.</summary>
public abstract partial class PageViewModel : ObservableObject
{
    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    /// <summary>What went wrong, or null.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    public partial string? Problem { get; set; }

    public bool HasProblem => Problem is not null;

    /// <summary>Does something that takes a moment. False if it failed; then <see cref="Problem"/> says why.</summary>
    protected async Task<bool> TryAsync(Func<Task> action)
    {
        IsBusy = true;
        Problem = null;
        try
        {
            await action();
            return true;
        }
        catch (ControllerException e)
        {
            Problem = Explain(e);
            return false;
        }
        finally
        {
            IsBusy = false;
        }
    }

    internal static string Explain(ControllerException e) => e.Problem switch
    {
        ControllerProblem.NoAnswer => Text.Of("The controller does not answer. Is it switched on, and is this phone in the same Wi-Fi?"),
        ControllerProblem.Refused => Text.Of("The controller says: {0}", e.Message),
        _ => Text.Of("There is no Luminance controller at this address, or its firmware does not match this application."),
    };
}
