using CameraTest.Measurement;

namespace CameraTest.Tests;

public class MeasurementTests
{
    [Fact]
    public void Settings_use_a_hundredth_of_a_second_the_lowest_iso_and_two_and_a_half_metres() =>
        Assert.Equal(new LockSettings(10_000_000, 50, 0.4f, true), LockSettings.For(Sample.Phone));

    [Fact]
    public void Settings_stay_inside_the_range_of_the_camera()
    {
        var phone = Sample.Phone with { ExposureNs = (4_000_000, 8_000_000), NearestFocus = 0.2f };

        var asked = LockSettings.For(phone);

        Assert.Equal(8_000_000, asked.ExposureNs);
        Assert.Equal(0.2f, asked.Focus);
        Assert.Equal(4_000_000, asked.Darker(phone).ExposureNs);
    }

    [Fact]
    public void Settings_do_not_need_the_ranges() =>
        Assert.Equal(
            new LockSettings(10_000_000, 100, null, false),
            LockSettings.For(Sample.Phone with { ExposureNs = null, Iso = null, NearestFocus = 0, DaylightPreset = false }));

    [Fact]
    public void Rates_and_gaps_are_measured_over_the_whole_run()
    {
        // 30 per second, but nothing between 20 and 23 s.
        var run = Sample.Run();
        run = run with { Pictures = [.. run.Pictures.Where(p => p.Time.TotalSeconds is < 20 or >= 23)] };

        Assert.Equal(28.5, run.Rate, 1);
        Assert.Equal(21, run.SlowestRate, 1);
        Assert.Equal(3.03, run.LongestGap.TotalSeconds, 2);
        Assert.Equal(30, run.CameraRate, 1);
    }

    [Fact]
    public void Pictures_that_stop_early_leave_a_gap_at_the_end()
    {
        var run = Sample.Run();
        run = run with { Pictures = [.. run.Pictures.Where(p => p.Time.TotalSeconds < 45)] };

        Assert.Equal(0, run.SlowestRate);
        Assert.Equal(15, run.LongestGap.TotalSeconds, 1);
    }

    [Fact]
    public void Recorder_forgets_what_came_before_a_restart()
    {
        var recorder = new Recorder();
        recorder.AddPicture(640, 480, 10, 0);
        recorder.AddReading(new Reading { Iso = 800 });

        recorder.Restart();
        recorder.AddPicture(1920, 1080, 80, 0);
        recorder.AddReading(new Reading { Iso = 50 });
        var run = recorder.Snapshot();

        Assert.Equal(1920, Assert.Single(run.Pictures).Width);
        Assert.Equal(50, Assert.Single(run.Readings).Iso);
        Assert.InRange(run.Pictures[0].Time, TimeSpan.Zero, run.Duration);
    }

    [Fact]
    public void Report_says_what_the_phone_can_do_and_what_happened()
    {
        var report = new Report();
        report.Add(Sample.Phone);
        report.Add(Sample.Asked);
        report.Add(Sample.Asked.Darker(Sample.Phone), Sample.Darker);
        report.Add(Sample.Asked, Sample.Run());
        report.Add(Verdict.Judge(Sample.Phone, Sample.Asked, Sample.Darker, Sample.Run()));

        Assert.Equal(
            """
            Camera: 0, hardware level Full, manual sensor yes
            Exposure range: 1/50000 s to 0.5 s
            ISO range: 50 to 3200
            White balance: daylight preset
            Focus: from 0.1 m, scale Calibrated
            1080p pictures: up to 60 per second
            Asked for: 1/100 s, ISO 50, white balance daylight, focus 2.5 m
            With 1/400 s: 5 s, 150 pictures received, 150 taken by the camera, longest gap 33 ms, brightness 45 to 45 of 255
            With 1/100 s: 60 s, 1800 pictures received, 1800 taken by the camera, longest gap 33 ms, brightness 85 to 85 of 255
            Result: The camera can be locked
            ✓ Exposure time: 1/100 s in every picture.
            ✓ Sensitivity: ISO 50 in every picture.
            ✓ White balance: Fixed, the colour gains did not change.
            ✓ Focus: Fixed at 2.5 m.
            ✓ Picture size: 1920 × 1080.
            ✓ Picture rate: 30.0 per second, 30.0 in the slowest ten seconds.
            ✓ Effect on the picture: A quarter of the exposure makes it darker (brightness 45 instead of 85).
            """,
            report.ToString(),
            ignoreLineEndingDifferences: true);
    }
}
