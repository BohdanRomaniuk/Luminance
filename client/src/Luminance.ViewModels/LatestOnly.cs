using Luminance.Device;

namespace Luminance.ViewModels;

/// <summary>
/// Sends changes one after another. While one is on its way, only the newest of the others waits: a
/// slider moves faster than a controller can follow.
/// </summary>
internal sealed class LatestOnly(Action<ControllerException> failed)
{
    private Func<Task>? _next;

    /// <summary>Whether something is on its way.</summary>
    public bool Busy { get; private set; }

    public async void Send(Func<Task> change)
    {
        _next = change;
        if (Busy) return;
        Busy = true;
        try
        {
            while (_next is { } next)
            {
                _next = null;
                await next();
            }
        }
        catch (ControllerException e)
        {
            _next = null;
            failed(e);
        }
        finally
        {
            Busy = false;
        }
    }
}
