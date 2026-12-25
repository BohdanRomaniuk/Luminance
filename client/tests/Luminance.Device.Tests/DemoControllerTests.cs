using Luminance.Core.Films;
using Luminance.Device.Demo;

namespace Luminance.Device.Tests;

public sealed class DemoControllerTests
{
    [Fact]
    public async Task Own_pictures_are_kept_and_shown_like_in_the_real_one()
    {
        using var demo = new DemoController(leds: 200);
        Film red = new(1, 1, [0xFF0000], [new FilmFrame(1000, [1])]);
        await demo.ShowEffectAsync(new EffectChoice("film", new Dictionary<string, int> { ["film"] = 2, ["size"] = 100, ["height"] = 50, ["sides"] = 0 }));
        int before = Colors(await demo.GetLiveAsync(), "white");
        Assert.True(before > 5, "an empty place shows the snowman of the example");

        int rev = (await demo.GetStatusAsync()).Rev;
        await demo.SendFilmAsync(2, red);
        Assert.True((await demo.GetStatusAsync()).Rev > rev);
        Assert.Equal(new FilmEntry(2, red.Id, red.ToFile().Length, 1, 1, 1), Assert.Single((await demo.GetFilmsAsync()).Films));
        Assert.Equal(red.Id, (await demo.GetFilmAsync(2))?.Id);
        Assert.Equal(0, Colors(await demo.GetLiveAsync(), "white"));
        Assert.True(Colors(await demo.GetLiveAsync(), "red") > 5);

        // A drawing is shown for a while, but neither kept nor counted as a change.
        rev = (await demo.GetStatusAsync()).Rev;
        await demo.ShowDrawingAsync(Film.Sample);
        Assert.Equal(("drawing", rev), ((await demo.GetStatusAsync()).Showing, (await demo.GetStatusAsync()).Rev));
        Assert.True(Colors(await demo.GetLiveAsync(), "white") > 5);
        await demo.ShowTestAsync(TestPicture.None);
        Assert.Equal("none", (await demo.GetStatusAsync()).Showing);
        Assert.Equal(0, Colors(await demo.GetLiveAsync(), "white"));

        await demo.DeleteFilmAsync(2);
        Assert.Empty((await demo.GetFilmsAsync()).Films);
        Assert.True(Colors(await demo.GetLiveAsync(), "white") > 5);
        await Assert.ThrowsAsync<ControllerException>(() => demo.SendFilmAsync(16, red));
    }

    private static int Colors(byte[] live, string name) => live.Chunk(3).Count(c => name == "red" ? c[0] > 20 && c[1] + c[2] < c[0] / 2 : c[0] > 20 && c[1] > 20 && c[2] > 20);
}
