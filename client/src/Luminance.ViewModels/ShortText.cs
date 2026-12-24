using System.Text;

namespace Luminance.ViewModels;

/// <summary>Texts for the controller. Its limits count bytes, and a Cyrillic letter takes two.</summary>
internal static class ShortText
{
    /// <summary>As much of the beginning as fits into so many bytes.</summary>
    public static string Cut(this string text, int bytes)
    {
        while (Encoding.UTF8.GetByteCount(text) > bytes) text = text[..^(char.IsLowSurrogate(text[^1]) ? 2 : 1)];
        return text;
    }
}
