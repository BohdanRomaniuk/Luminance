using Luminance.Core.Mapping;
using Luminance.Core.Preview;

namespace Luminance.Core.Tests.Preview;

public sealed class TreeProjectionTests
{
    private static readonly LedMap Map = LedMap.Guess(300, 12);

    private static TreeProjection From(float turn, float tilt = 0f, float width = 600, float height = 800)
    {
        var projection = new TreeProjection();
        projection.Set(Map, width, height, turn, tilt);
        return projection;
    }

    [Theory]
    [InlineData(600, 800, 0f, 0f)]
    [InlineData(300, 900, 0.3f, 0.1f)]
    [InlineData(1200, 500, 0.8f, -0.1f)]
    [InlineData(600, 800, 0.5f, 0.2f)]
    public void The_whole_tree_is_in_the_picture(float width, float height, float turn, float tilt)
    {
        TreeProjection projection = From(turn, tilt, width, height);
        float glow = 0.05f * Math.Min(width, height);    // the light round an LED needs some space, too
        Assert.All(Map.Leds.ToArray(), led =>
        {
            TreeProjection.Spot spot = projection.Project(led);
            Assert.InRange(spot.X, glow, width - glow);
            Assert.InRange(spot.Y, glow, height - glow);
        });
    }

    [Fact]
    public void Sides_are_where_they_belong()
    {
        var right = new LedPosition(0, 0.3f, 0.2f, 0f);    // hangs on the right side of the tree
        TreeProjection.Spot front = From(0f).Project(right), side = From(0.25f).Project(right), back = From(0.5f).Project(right);
        Assert.True(front.X > 400 && back.X < 200);
        Assert.Equal(300, side.X, 0.5f);
        Assert.True(side.Near > 1.05f);
        Assert.True(From(0f).Project(new LedPosition(0, 0, 0.9f, 0)).Y < From(0f).Project(new LedPosition(0, 0, 0.1f, 0)).Y);
        // Looking down on the tree, what is in front is lower in the picture.
        Assert.True(From(0f, 0.1f).Project(new LedPosition(0, 0, 0.5f, 0.2f)).Y > From(0f, 0.1f).Project(new LedPosition(0, 0, 0.5f, -0.2f)).Y);
    }

    [Theory]
    [InlineData(0f, 0f)]
    [InlineData(0.37f, 0.08f)]
    public void A_touched_led_is_found_and_can_be_moved(float turn, float tilt)
    {
        TreeProjection projection = From(turn, tilt);
        foreach (int led in new[] { 3, 77, 150, 299 })
        {
            TreeProjection.Spot spot = projection.Project(Map[led]);
            int found = projection.Find(Map, spot.X + 1, spot.Y, 20)!.Value;
            // Itself, or one that is drawn over it.
            Assert.True(found == led || projection.Project(Map[found]).Near > spot.Near);

            LedPosition moved = projection.Move(Map[led], spot.X + 40, spot.Y - 25);
            TreeProjection.Spot now = projection.Project(moved);
            Assert.Equal((spot.X + 40, spot.Y - 25, spot.Near), (now.X, now.Y, now.Near), new Close());
            Assert.Equal((LedFlags.ByHand, led), (moved.Flags, moved.Index));
        }
        Assert.Null(projection.Find(Map, 5, 5, 20));
    }

    [Fact]
    public void A_moved_led_that_was_switched_off_stays_off() => Assert.Equal(LedFlags.Off | LedFlags.ByHand,
        From(0f).Move(new LedPosition(1, 0, 0.5f, 0, LedFlags.Off | LedFlags.Interpolated), 100, 100).Flags);

    private sealed class Close : IEqualityComparer<(float, float, float)>
    {
        public bool Equals((float, float, float) a, (float, float, float) b) =>
            Math.Abs(a.Item1 - b.Item1) < 0.1f && Math.Abs(a.Item2 - b.Item2) < 0.1f && Math.Abs(a.Item3 - b.Item3) < 0.001f;

        public int GetHashCode((float, float, float) value) => 0;
    }
}
