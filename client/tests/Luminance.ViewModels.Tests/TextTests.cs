using System.Text.RegularExpressions;
using Luminance.Core.Effects;

namespace Luminance.ViewModels.Tests;

/// <summary>Every text of the application must have its translation.</summary>
public sealed partial class TextTests
{
    [GeneratedRegex("""Text\.Of\("((?:[^"\\]|\\.)*)"(?!\s*\+)""")]
    private static partial Regex InCode();

    /// <summary>{t:T 'Some text'} and {t:T Text='Some text'}.</summary>
    [GeneratedRegex(@"\{\w+:T (?:Text=)?'([^']*)'")]
    private static partial Regex InPages();

    private static IEnumerable<string> Used()
    {
        string source = Path.Combine(Root(), "client", "src");
        foreach (string file in Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")) continue;
            Regex? pattern = file.EndsWith(".cs") ? InCode() : file.EndsWith(".xaml") ? InPages() : null;
            if (pattern is null) continue;
            foreach (Match match in pattern.Matches(File.ReadAllText(file))) yield return match.Groups[1].Value.Replace("\\\"", "\"");
        }
        foreach (Effect effect in Effect.All)
        {
            yield return effect.Name;
            yield return effect.Group;
            foreach (EffectParam p in effect.Params)
            {
                yield return p.Name;
                if (p.Kind != ParamKind.Choice) continue;
                foreach (string option in p.Extra.Split('|')) yield return option;
            }
        }
        foreach (Palette palette in Palette.All) yield return palette.Name;
    }

    private static string Root()
    {
        string folder = AppContext.BaseDirectory;
        while (!File.Exists(Path.Combine(folder, "client", "Luminance.slnx"))) folder = Path.GetDirectoryName(folder)!;
        return folder;
    }

    [Fact]
    public void Every_text_is_translated() => IsEmpty(Used().Where(t => !Ukrainian.Texts.ContainsKey(t)));

    [Fact]
    public void No_translation_is_left_over() => IsEmpty(Ukrainian.Texts.Keys.Except(Used()));

    private static void IsEmpty(IEnumerable<string> texts) => Assert.True(!texts.Any(), string.Join("\n", texts.Distinct().Order()));

    [GeneratedRegex(@"\{\d[^}]*\}")]
    private static partial Regex Placeholder();

    [Fact]
    public void Translations_have_the_same_places_to_fill_in() => Assert.All(Ukrainian.Texts, t =>
        Assert.Equal(Placeholder().Matches(t.Key).Select(m => m.Value).Distinct().Order(), Placeholder().Matches(t.Value).Select(m => m.Value).Distinct().Order()));

    [Fact]
    public void The_language_can_be_chosen()
    {
        Assert.Equal("LED 5", Text.Of("LED {0}", 5));
        Assert.Equal("not translated", Text.Of("not translated"));
    }
}
