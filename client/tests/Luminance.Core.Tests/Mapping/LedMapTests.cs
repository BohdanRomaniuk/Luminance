using Luminance.Core.Mapping;

namespace Luminance.Core.Tests.Mapping;

public class LedMapTests
{
    [Fact]
    public void FileOfTheFirmwareIsWrittenBackByteForByte()
    {
        byte[] file = File.ReadAllBytes("shared/effects.lmap");
        LedMap map = LedMap.FromFile(file);
        Assert.Equal(180, map.Count);
        Assert.Equal(MapView.AllSides, map.View);
        Assert.Equal(5u, map.Id);
        Assert.Equal(file, map.ToFile());
    }

    [Fact]
    public void DamageIsNoticed()
    {
        byte[] good = LedMap.Guess(20, 3).ToFile();
        for (int i = 0; i < good.Length; ++i)
        {
            byte[] bad = [.. good];
            bad[i] ^= 0x10;
            Assert.Throws<InvalidDataException>(() => LedMap.FromFile(bad));
        }
        Assert.Throws<InvalidDataException>(() => LedMap.FromFile(good.AsSpan(0, good.Length - 8)));
        Assert.Throws<InvalidDataException>(() => LedMap.FromFile([]));
    }

    [Fact]
    public void ChangedLedsAreTakenOver()
    {
        LedMap map = LedMap.Guess(20, 3).With([new LedPosition(4, 0.1f, 0.2f, -0.1f, LedFlags.ByHand)], 77);
        LedMap back = LedMap.FromFile(map.ToFile());
        Assert.Equal(77u, back.Id);
        Assert.Equal(LedFlags.ByHand, back[4].Flags);
        Assert.Equal(0.2f, back[4].Y, 3);
        Assert.Equal(0.375f, back[4].Turn, 3);
    }
}
