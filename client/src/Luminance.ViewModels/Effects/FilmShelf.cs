using Luminance.Core.Films;
using Luminance.Device;

namespace Luminance.ViewModels.Effects;

/// <summary>A picture of the user's own in the controller.</summary>
/// <param name="Film">Null until it has been fetched.</param>
public sealed record StoredFilm(int Slot, uint Id, Film? Film);

/// <summary>
/// The user's own pictures that a controller keeps. Each is fetched only once: its checksum tells whether it is
/// still the same.
/// </summary>
public sealed class FilmShelf
{
    private readonly Dictionary<uint, Film> _known = [];
    private readonly HashSet<uint> _unreadable = [];

    /// <summary>Places for pictures. 0 until the controller has been asked, and with a firmware that keeps none.</summary>
    public int Places { get; private set; }

    /// <summary>In the order of their places.</summary>
    public IReadOnlyList<StoredFilm> Films { get; private set; } = [];

    /// <summary>The first place without a picture, or null.</summary>
    public int? FreePlace => Enumerable.Range(0, Places).Except(Films.Select(f => f.Slot)).Cast<int?>().FirstOrDefault();

    /// <summary>There are other pictures than before, or one of them has arrived.</summary>
    public event Action? Changed;

    /// <summary>What a place shows: the example if no picture is stored there. Null as long as the picture has not been fetched.</summary>
    public Film? At(int slot) => Films.FirstOrDefault(f => f.Slot == slot) is { } stored ? stored.Film : Film.Sample;

    internal void Follow(FilmList list)
    {
        Places = list.Slots;
        Take(list.Films.OrderBy(f => f.Slot).Select(f => new StoredFilm(f.Slot, f.Id, null)));
    }

    /// <summary>Fetches what is missing, one after another: a controller answers one request at a time.</summary>
    /// <param name="first">The place that matters most.</param>
    internal async Task LoadAsync(IController controller, int first, CancellationToken cancel)
    {
        var asked = new HashSet<int>();
        while (Films.Where(f => f.Film is null && !_unreadable.Contains(f.Id) && !asked.Contains(f.Slot)).OrderBy(f => f.Slot != first).FirstOrDefault() is { } missing)
        {
            asked.Add(missing.Slot);
            try
            {
                if (await controller.GetFilmAsync(missing.Slot, cancel) is not { } film) continue;    // deleted since: the next look at the list tells
                _known[film.Id] = film;
            }
            catch (ControllerException e) when (e.Problem != ControllerProblem.NoAnswer)
            {
                _unreadable.Add(missing.Id);
            }
            Take(Films);
        }
    }

    internal void Put(int slot, Film film)
    {
        _known[film.Id] = film;
        Take(Films.Where(f => f.Slot != slot).Append(new StoredFilm(slot, film.Id, film)).OrderBy(f => f.Slot));
    }

    internal void Remove(int slot) => Take(Films.Where(f => f.Slot != slot));

    private void Take(IEnumerable<StoredFilm> films)
    {
        StoredFilm[] now = [.. films.Select(f => f with { Film = _known.GetValueOrDefault(f.Id) })];
        if (now.SequenceEqual(Films)) return;
        Films = now;
        Changed?.Invoke();
    }
}
