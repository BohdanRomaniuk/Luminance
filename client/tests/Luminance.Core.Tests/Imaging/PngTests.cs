using Luminance.Core.Imaging;

namespace Luminance.Core.Tests.Imaging;

public sealed class PngTests
{
    [Fact]
    public void A_photo_comes_back_without_loss()
    {
        var photo = new Photo(61, 40);
        new Random(4).NextBytes(photo.Rgb);
        using var file = new MemoryStream();
        Png.Write(photo, file);
        file.Position = 0;
        Photo again = Png.Read(file);
        Assert.Equal((61, 40), (again.Width, again.Height));
        Assert.Equal(photo.Rgb, again.Rgb);
    }

    /// <summary>Written by another program (Python with zlib), every row with another one of the five filters.</summary>
    [Fact]
    public void All_filters_are_understood()
    {
        const string file = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAFCAIAAADtz9qMAAAATElEQVR4nAFBAL7/AAAHHD9wr/xXwDe8TwHwn1w3YYu13wkzXYcC0HggyHAYwGgQuGAIAxBkPuhROqMMdd5HsASQOOAfMNid9/EbIMhQHxsoXjIdMwAAAABJRU5ErkJggg==";
        Photo photo = Png.Read(new MemoryStream(Convert.FromBase64String(file)));
        Assert.Equal((4, 5), (photo.Width, photo.Height));
        Assert.Equal(Enumerable.Range(0, 60).Select(i => (byte)(i * i * 7)), photo.Rgb);
    }

    [Theory]
    [InlineData("no picture")]
    [InlineData("\u0089PNG")]
    public void Other_files_are_refused(string text) => Assert.ThrowsAny<SystemException>(() => Png.Read(new MemoryStream([.. text.Select(c => (byte)c)])));
}
