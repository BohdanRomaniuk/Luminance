namespace Luminance.Device.Tests;

public sealed class TimeZoneRuleTests
{
    [Theory]
    [InlineData("Europe/Kyiv", "<+02>-2<+03>,M3.5.0/3,M10.5.0/4")]
    [InlineData("Europe/Berlin", "<+01>-1<+02>,M3.5.0/2,M10.5.0/3")]
    [InlineData("Europe/London", "<+00>0<+01>,M3.5.0/1,M10.5.0/2")]
    [InlineData("America/New_York", "<-05>5<-04>,M3.2.0/2,M11.1.0/2")]
    [InlineData("Asia/Tokyo", "<+09>-9")]
    [InlineData("Asia/Kolkata", "<+0530>-5:30")]
    [InlineData("Australia/Sydney", "<+10>-10<+11>,M10.1.0/2,M4.1.0/3")]
    [InlineData("Australia/Lord_Howe", "<+1030>-10:30<+11>-11,M10.1.0/2,M4.1.0/2")]
    [InlineData("America/St_Johns", "<-0330>3:30<-0230>,M3.2.0/2,M11.1.0/2")]
    public void Rules_of_known_zones(string zone, string expected)
    {
        // Older systems only know Kyiv by its former spelling.
        if (!TimeZoneInfo.TryFindSystemTimeZoneById(zone, out TimeZoneInfo? info)) info = TimeZoneInfo.FindSystemTimeZoneById(zone.Replace("Kyiv", "Kiev"));
        // The rule must not depend on the calendar of the year it is made in.
        for (int year = 2024; year < 2032; ++year) Assert.Equal(expected, TimeZoneRule.For(info, year));
    }
}
