using System.Globalization;

namespace Luminance.ViewModels;

/// <summary>
/// The texts of the application. They are written in English where they are used, and
/// <see cref="Ukrainian"/> translates them. {0}, {1} ... stand for numbers and names filled in.
/// </summary>
public static class Text
{
    /// <summary>Follows the language of the phone.</summary>
    public static bool InUkrainian { get; set; } = CultureInfo.CurrentUICulture.TwoLetterISOLanguageName == "uk";

    public static string Of(string english) => InUkrainian ? Ukrainian.Texts.GetValueOrDefault(english, english) : english;

    public static string Of(string english, params object[] values) => string.Format(CultureInfo.CurrentCulture, Of(english), values);
}
