using System.Text.Json;
using System.Text.Json.Serialization;
using Luminance.ViewModels.Trees;

namespace Luminance.App;

/// <summary>Keeps the known trees among the settings of the application.</summary>
internal sealed partial class TreeStore : ITreeStore
{
    private const string Key = "trees";

    public IReadOnlyList<KnownTree> Load()
    {
        try
        {
            return JsonSerializer.Deserialize(Preferences.Default.Get(Key, "[]"), Json.Default.KnownTreeArray) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    public void Save(IReadOnlyList<KnownTree> trees) => Preferences.Default.Set(Key, JsonSerializer.Serialize([.. trees], Json.Default.KnownTreeArray));

    [JsonSourceGenerationOptions(IgnoreReadOnlyProperties = true)]
    [JsonSerializable(typeof(KnownTree[]))]
    private sealed partial class Json : JsonSerializerContext;
}
