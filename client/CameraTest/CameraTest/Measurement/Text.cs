namespace CameraTest.Measurement;

/// <summary>Writes camera values the way photographers do.</summary>
static class Text
{
    public static string Exposure(long ns) => ns switch
    {
        <= 0 => "0 s",
        < 300_000_000 => $"1/{1e9 / ns:0} s",
        _ => $"{ns / 1e9:0.0} s",
    };

    /// <param name="dioptres">1 / metres, as the camera reports it.</param>
    public static string Distance(float dioptres) => dioptres <= 0.01f ? "infinity" : $"{1 / dioptres:0.0#} m";
}
