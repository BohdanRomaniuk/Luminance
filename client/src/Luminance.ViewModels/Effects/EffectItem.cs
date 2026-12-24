using CommunityToolkit.Mvvm.ComponentModel;
using Luminance.Device;

namespace Luminance.ViewModels.Effects;

/// <summary>An effect in the list.</summary>
public sealed partial class EffectItem(int number, EffectState state) : ObservableObject
{
    /// <summary>Place in the list of the controller; a bit of the setting "favourites".</summary>
    public int Number { get; } = number;
    public string Key { get; } = state.Key;
    public string Name { get; } = Text.Of(state.Name);

    /// <summary>With the present values of its parameters.</summary>
    [ObservableProperty]
    public partial EffectState State { get; set; } = state;

    /// <summary>Whether the tree shows it.</summary>
    [ObservableProperty]
    public partial bool IsCurrent { get; set; }

    /// <summary>Whether it takes part when the effects change by themselves.</summary>
    [ObservableProperty]
    public partial bool IsFavourite { get; set; }

    /// <summary>The same, but only while the effects really do change by themselves.</summary>
    [ObservableProperty]
    public partial bool IsInTurn { get; set; }
}

/// <summary>Effects of the same kind.</summary>
public sealed record EffectGroup(string Name, IReadOnlyList<EffectItem> Effects);
