using Luminance.ViewModels;

namespace Luminance.App;

/// <summary>A text in the language of the phone: {app:T 'Some text'}.</summary>
[ContentProperty(nameof(Text)), AcceptEmptyServiceProvider]
public sealed class T : IMarkupExtension<string>
{
    public string Text { get; set; } = "";

    public string ProvideValue(IServiceProvider serviceProvider) => ViewModels.Text.Of(Text);

    object IMarkupExtension.ProvideValue(IServiceProvider serviceProvider) => ProvideValue(serviceProvider);
}
