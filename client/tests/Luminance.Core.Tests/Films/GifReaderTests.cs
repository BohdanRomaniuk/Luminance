using Luminance.Core.Films;

namespace Luminance.Core.Tests.Films;

/// <summary>The two files were written by another program (Pillow).</summary>
public class GifReaderTests
{
    private static byte[] Load(string name) => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Films", name));

    /// <summary>The picture as letters: R, G, B, W for the colours, a dot where it is transparent.</summary>
    private static string[] Letters(Artwork picture) => [.. Enumerable.Range(0, picture.Height).Select(y => string.Concat(Enumerable.Range(0, picture.Width).Select(x =>
    {
        ReadOnlySpan<byte> p = picture.Rgba.AsSpan(4 * (y * picture.Width + x), 4);
        return p[3] == 0 ? '.' : (p[0], p[1], p[2]) switch { (255, 0, 0) => 'R', (0, 255, 0) => 'G', (0, 0, 255) => 'B', (255, 255, 255) => 'W', _ => '?' };
    })))];

    [Fact]
    public void ALargePictureInFourPassesIsReadCompletely()
    {
        ArtworkFrame frame = Assert.Single(GifReader.Read(Load("pattern.gif")));
        Assert.Equal((112, 80), (frame.Picture.Width, frame.Picture.Height));
        for (int y = 0; y < 80; ++y)
        {
            for (int x = 0; x < 112; ++x)
            {
                int v = ((x * 7919) ^ (y * 104729) ^ (x * y)) >> 2 & 255;
                Assert.Equal([(byte)v, (byte)(255 - v), (byte)(7 * v), 255], frame.Picture.Rgba.AsSpan(4 * (y * 112 + x), 4).ToArray());
            }
        }
    }

    [Fact]
    public void EachPictureIsLaidOverThePreviousOneAsTheFileSays()
    {
        ArtworkFrame[] frames = [.. GifReader.Read(Load("moving.gif"))];
        Assert.Equal(["RRR...", "RRR...", "......"], Letters(frames[0].Picture));
        Assert.Equal(["RRGG..", "RRGG..", "......"], Letters(frames[1].Picture));    // afterwards the one before comes back
        Assert.Equal(["RRR...", "RBBBB.", "......"], Letters(frames[2].Picture));    // afterwards its area is cleared
        Assert.Equal(["R....W", "R.....", "W....W"], Letters(frames[3].Picture));
        Assert.Equal([100, 100, 250, 1000], frames.Select(f => f.Milliseconds));    // 0 means "as fast as usual"
    }

    [Fact]
    public void AFileThatIsCutOffGivesWhatThereIs()
    {
        byte[] file = Load("moving.gif");
        int most = GifReader.Read(file).Count();
        for (int length = 13; length < file.Length; ++length)
        {
            try
            {
                Assert.InRange(GifReader.Read(file[..length]).Count(), 1, most);
            }
            catch (InvalidDataException)
            {
                Assert.True(length < file.Length / 2);    // nothing of the first picture has arrived
            }
        }
    }

    [Fact]
    public void DamageNeverDoesMoreThanGiveAWrongPicture()
    {
        byte[] good = Load("moving.gif");
        var dice = new Random(1);
        for (int i = 0; i < 3000; ++i)
        {
            byte[] file = [.. good];
            for (int k = 0; k < 3; ++k) file[dice.Next(6, file.Length)] = (byte)dice.Next(256);
            (file[7], file[9]) = (0, 0);    // or the pictures could be 65535 points wide
            try
            {
                foreach (ArtworkFrame frame in GifReader.Read(file)) Assert.InRange(frame.Milliseconds, 20, 655350);
            }
            catch (InvalidDataException)
            {
            }
        }
        Assert.Throws<InvalidDataException>(() => GifReader.Read("no picture at all"u8.ToArray()));
        Assert.False(GifReader.IsGif("GIF"u8));
    }
}
