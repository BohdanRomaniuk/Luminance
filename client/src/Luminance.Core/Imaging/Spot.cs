namespace Luminance.Core.Imaging;

/// <summary>A spot of light in a picture.</summary>
/// <param name="X">Column, to fractions of a pixel.</param>
/// <param name="Y">Row, from the top.</param>
/// <param name="Brightness">Its highest brightness, with the light of the room taken away.</param>
public readonly record struct Spot(float X, float Y, float Brightness);
