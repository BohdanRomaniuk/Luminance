using CameraTest.Measurement;

namespace CameraTest.Tests;

public class VerdictTests
{
    static Verdict Judge(CameraRun main, CameraFacts? phone = null, CameraRun? darker = null) =>
        Verdict.Judge(phone ?? Sample.Phone, Sample.Asked, darker ?? Sample.Darker, main);

    static Result ResultOf(Verdict verdict, string check) => Assert.Single(verdict.Checks, c => c.Name == check).Result;

    static void AssertOnlyFailure(Verdict verdict, string check)
    {
        Assert.Equal(Outcome.Failed, verdict.Outcome);
        Assert.Equal(check, Assert.Single(verdict.Checks, c => c.Result != Result.Passed).Name);
        Assert.Equal(Result.Failed, ResultOf(verdict, check));
    }

    [Fact]
    public void Everything_held_means_that_the_camera_works()
    {
        var verdict = Judge(Sample.Run());

        Assert.Equal(Outcome.Works, verdict.Outcome);
        Assert.All(verdict.Checks, c => Assert.Equal(Result.Passed, c.Result));
    }

    [Fact]
    public void Exposure_may_be_rounded_to_a_sensor_line() =>
        Assert.Equal(Outcome.Works, Judge(Sample.RunWith(r => r with { ExposureNs = 9_978_000 })).Outcome);

    [Fact]
    public void Exposure_of_the_automatic_mode_fails() =>
        AssertOnlyFailure(Judge(Sample.RunWith(r => r with { ExposureNs = 33_000_000 })), "Exposure time");

    [Fact]
    public void Exposure_that_changes_fails_even_when_it_stays_near() =>
        AssertOnlyFailure(Judge(Sample.RunThatChanges(r => r with { ExposureNs = 10_300_000 })), "Exposure time");

    [Fact]
    public void A_single_picture_with_another_exposure_fails() =>
        AssertOnlyFailure(Judge(Sample.Run(change: (i, r) => i == 1000 ? r with { ExposureNs = 33_000_000 } : r)), "Exposure time");

    [Fact]
    public void Sensitivity_that_changes_fails() =>
        AssertOnlyFailure(Judge(Sample.RunThatChanges(r => r with { Iso = 100 })), "Sensitivity");

    [Fact]
    public void Automatic_white_balance_fails() =>
        AssertOnlyFailure(Judge(Sample.RunWith(r => r with { AutoWhiteBalance = true })), "White balance");

    [Fact]
    public void Colour_gains_that_drift_fail() =>
        AssertOnlyFailure(Judge(Sample.RunThatChanges(r => r with { BlueGain = 1.7f })), "White balance");

    [Fact]
    public void White_balance_passes_when_only_the_gains_are_not_reported() =>
        Assert.Equal(Outcome.Works, Judge(Sample.RunWith(r => r with { RedGain = null, BlueGain = null })).Outcome);

    [Fact]
    public void Autofocus_fails_even_when_the_lens_stands_still() =>
        AssertOnlyFailure(Judge(Sample.RunWith(r => r with { AutoFocus = true })), "Focus");

    [Fact]
    public void A_lens_that_moves_fails() =>
        AssertOnlyFailure(Judge(Sample.RunThatChanges(r => r with { Focus = 0.6f })), "Focus");

    [Fact]
    public void A_lens_with_fixed_focus_passes()
    {
        var phone = Sample.Phone with { NearestFocus = 0 };
        var verdict = Verdict.Judge(phone, LockSettings.For(phone), Sample.Darker, Sample.RunWith(r => r with { Focus = null, AutoFocus = null }));

        Assert.Equal(Outcome.Works, verdict.Outcome);
    }

    [Fact]
    public void Switching_to_another_lens_fails() =>
        AssertOnlyFailure(Judge(Sample.Run(change: (i, r) => r with { Lens = i < 900 ? "2" : "5" })), "Lens");

    [Fact]
    public void Smaller_pictures_fail() =>
        AssertOnlyFailure(Judge(Sample.Run(width: 1280, height: 720)), "Picture size");

    [Theory]
    [InlineData(15, Outcome.Works)]
    [InlineData(14, Outcome.Failed)]
    public void Fifteen_pictures_per_second_are_needed(double rate, Outcome expected) =>
        Assert.Equal(expected, Judge(Sample.Run(rate: rate)).Outcome);

    [Fact]
    public void A_phone_that_slows_down_fails_although_the_mean_is_fine()
    {
        var run = Sample.Run();
        var slower = run with { Pictures = [.. run.Pictures.Where((p, i) => p.Time < TimeSpan.FromSeconds(50) || i % 3 == 0)] };

        Assert.True(slower.Rate > 25);
        AssertOnlyFailure(Judge(slower), "Picture rate");
    }

    [Fact]
    public void Reported_values_without_an_effect_on_the_picture_fail() =>
        AssertOnlyFailure(Judge(Sample.Run(), darker: Sample.Run(seconds: 5, brightness: 84)), "Effect on the picture");

    [Theory]
    [InlineData(5, 3)]
    [InlineData(255, 250)]
    public void A_picture_that_is_black_or_white_gives_no_clear_answer(double brightness, double darkerBrightness)
    {
        var verdict = Judge(Sample.Run(brightness: brightness), darker: Sample.Run(seconds: 5, brightness: darkerBrightness));

        Assert.Equal(Outcome.Unclear, verdict.Outcome);
        Assert.Equal(Result.Unclear, ResultOf(verdict, "Effect on the picture"));
    }

    [Fact]
    public void A_bare_bulb_in_a_dark_room_gives_no_clear_answer()
    {
        // The bulb is white in both runs, and the rest of the picture is nearly black.
        var verdict = Judge(BulbRun(60, rest: 2), darker: BulbRun(5, rest: 1));

        Assert.Equal(Outcome.Unclear, verdict.Outcome);
        Assert.Equal(Result.Unclear, ResultOf(verdict, "Effect on the picture"));
    }

    [Theory]
    [InlineData(20, Outcome.Works)]
    [InlineData(39, Outcome.Failed)]
    public void A_bare_bulb_does_not_hide_what_the_rest_of_the_picture_shows(double darkerRest, Outcome expected) =>
        Assert.Equal(expected, Judge(BulbRun(60, rest: 40), darker: BulbRun(5, rest: darkerRest)).Outcome);

    static CameraRun BulbRun(double seconds, double rest)
    {
        const double bulb = 100;
        var run = Sample.Run(seconds: seconds);
        return run with { Pictures = [.. run.Pictures.Select(p => p with { Brightness = bulb + rest, White = bulb })] };
    }

    [Fact]
    public void Values_that_the_phone_does_not_report_give_no_clear_answer()
    {
        var verdict = Judge(Sample.RunWith(r => r with { ExposureNs = null }));

        Assert.Equal(Outcome.Unclear, verdict.Outcome);
        Assert.Equal(Result.Unclear, ResultOf(verdict, "Exposure time"));
    }

    [Fact]
    public void What_the_phone_never_promised_is_a_limit_of_the_phone()
    {
        var phone = Sample.Phone with { ManualSensor = false, HardwareLevel = "Limited" };
        var automatic = Sample.RunThatChanges(r => r with { ExposureNs = 33_000_000, Iso = 400 });

        Assert.Equal(Outcome.PhoneLimit, Judge(automatic, phone).Outcome);
    }

    [Fact]
    public void A_phone_without_manual_exposure_is_the_limit_even_when_it_reports_nothing()
    {
        var phone = Sample.Phone with { ManualSensor = false };
        var silent = Sample.RunWith(r => r with { ExposureNs = null, Iso = null });

        Assert.Equal(Outcome.PhoneLimit, Judge(silent, phone).Outcome);
    }

    [Fact]
    public void A_slow_app_is_not_excused_by_a_phone_without_manual_exposure()
    {
        var phone = Sample.Phone with { ManualSensor = false };
        var automatic = Sample.Run(rate: 10, change: (_, r) => r with { ExposureNs = 33_000_000 });

        Assert.Equal(Outcome.Failed, Judge(automatic, phone).Outcome);
    }

    [Fact]
    public void A_phone_without_1080p_pictures_is_the_limit()
    {
        var phone = Sample.Phone with { MaxRate = null };

        Assert.Equal(Outcome.PhoneLimit, Judge(Sample.Run(width: 1280, height: 720, rate: 10), phone).Outcome);
    }

    [Fact]
    public void No_picture_at_all_fails()
    {
        var verdict = Judge(new CameraRun(TimeSpan.FromSeconds(60), [], []));

        Assert.Equal(Outcome.Failed, verdict.Outcome);
        Assert.Equal(Result.Failed, ResultOf(verdict, "Picture size"));
    }
}
