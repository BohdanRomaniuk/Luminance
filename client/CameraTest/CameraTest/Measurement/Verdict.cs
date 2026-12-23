namespace CameraTest.Measurement;

public enum Result
{
    Passed,
    Failed,
    Unclear,
}

public enum Outcome
{
    /// <summary>Everything held: the app can rely on this camera.</summary>
    Works,

    /// <summary>The phone itself does not offer what failed, so no other app could do better.</summary>
    PhoneLimit,

    /// <summary>The phone offers it, but this app did not get it.</summary>
    Failed,

    /// <summary>Nothing failed, but at least one point could not be checked.</summary>
    Unclear,
}

public sealed record Check(string Name, Result Result, string Detail)
{
    public string Symbol => Result switch
    {
        Result.Passed => "✓",
        Result.Failed => "✕",
        _ => "?",
    };
}

/// <summary>Compares what the camera did with what it was asked to do.</summary>
public sealed record Verdict(Outcome Outcome, IReadOnlyList<Check> Checks)
{
    public const int NeededWidth = 1920;
    public const int NeededHeight = 1080;
    public const double NeededRate = 15;

    // Phones round the exposure to whole sensor lines and the sensitivity to their own steps.
    const double RoundingTolerance = 0.05;

    // A locked value stays the same. This leaves room for noise in the reported numbers only.
    const double ChangeTolerance = 0.01;
    const double GainTolerance = 0.02;
    const float FocusTolerance = 0.05f;

    // A quarter of the light gives about half the brightness after the camera's tone curve. Noise alone stays above 0.85.
    const double DarkerThan = 0.85;

    // Below this brightness, the noise of the camera is as strong as the picture.
    const double TooDark = 12;

    public string Headline => Outcome switch
    {
        Outcome.Works => "The camera can be locked",
        Outcome.PhoneLimit => "This phone cannot do everything",
        Outcome.Failed => "The test found a problem",
        _ => "No clear answer yet",
    };

    public string Meaning => Outcome switch
    {
        Outcome.Works => "The camera kept every setting for the whole test. MAUI is a safe choice for the Luminance app on this phone.",
        Outcome.PhoneLimit => "The phone itself does not offer what failed below, so another app would not do better. MAUI is not the cause.",
        Outcome.Failed => "The phone promises what failed below, but this app did not get it. The reason has to be found before MAUI is chosen.",
        _ => "Nothing failed, but one point below could not be checked.",
    };

    public static Verdict Judge(CameraFacts facts, LockSettings asked, CameraRun darker, CameraRun main)
    {
        // Each check comes with what the phone promised. A failure without a promise is a limit of the phone.
        bool offersRate = facts.MaxRate >= NeededRate;
        (Check Check, bool Promised)[] judged =
        [
            (Exposure(asked, main, facts.ManualSensor), facts.ManualSensor),
            (Sensitivity(asked, main, facts.ManualSensor), facts.ManualSensor),
            (WhiteBalance(main), true),
            (Focus(asked, main), facts.ManualSensor),
            .. Lens(main) is { } lens ? [(lens, true)] : Array.Empty<(Check, bool)>(),
            (PictureSize(main), facts.MaxRate is not null),
            (PictureRate(main), offersRate),
            (RealEffect(darker, main), facts.ManualSensor),
        ];

        var failed = judged.Where(j => j.Check.Result == Result.Failed).ToList();
        var outcome =
            failed.Exists(j => j.Promised) ? Outcome.Failed :
            failed.Count > 0 ? Outcome.PhoneLimit :
            judged.Any(j => j.Check.Result == Result.Unclear) ? Outcome.Unclear :
            Outcome.Works;

        return new Verdict(outcome, [.. judged.Select(j => j.Check)]);
    }

    static Check Exposure(LockSettings asked, CameraRun run, bool promised) =>
        Fixed("Exposure time", asked.ExposureNs, run.Readings.Select(r => (double?)r.ExposureNs), promised, ns => Text.Exposure((long)ns));

    static Check Sensitivity(LockSettings asked, CameraRun run, bool promised) =>
        Fixed("Sensitivity", asked.Iso, run.Readings.Select(r => (double?)r.Iso), promised, iso => $"ISO {iso:0}");

    static Check Fixed(string name, double asked, IEnumerable<double?> reported, bool promised, Func<double, string> format)
    {
        var seen = reported.OfType<double>().ToList();
        if (seen.Count == 0)
        {
            return promised
                ? new Check(name, Result.Unclear, "The phone does not report it.")
                : new Check(name, Result.Failed, "This phone does not let an app set it.");
        }

        double min = seen.Min(), max = seen.Max();
        bool kept = max - min <= asked * ChangeTolerance;
        bool right = Math.Abs(min - asked) <= asked * RoundingTolerance;
        return (kept, right) switch
        {
            (true, true) => new Check(name, Result.Passed, $"{format(min)} in every picture."),
            (true, false) => new Check(name, Result.Failed, $"Asked for {format(asked)}, but the camera used {format(min)}."),
            _ => new Check(name, Result.Failed, $"Asked for {format(asked)}, but it changed between {format(min)} and {format(max)}."),
        };
    }

    static Check WhiteBalance(CameraRun run)
    {
        const string name = "White balance";
        if (run.Readings.Any(r => r.AutoWhiteBalance == true))
        {
            return new Check(name, Result.Failed, "It stayed automatic.");
        }

        // Only the ratio of the gains matters for colours, but a phone that changes one of them does not hold the setting.
        double change = Math.Max(Change(run.Readings.Select(r => r.RedGain)), Change(run.Readings.Select(r => r.BlueGain)));
        if (change > GainTolerance)
        {
            return new Check(name, Result.Failed, $"The colours changed by {change:0%} during the test.");
        }

        if (run.Readings.Any(r => r.RedGain is not null))
        {
            return new Check(name, Result.Passed, "Fixed, the colour gains did not change.");
        }

        return run.Readings.Any(r => r.AutoWhiteBalance == false)
            ? new Check(name, Result.Passed, "Fixed. The phone does not report its colour gains.")
            : new Check(name, Result.Unclear, "The phone does not report it.");
    }

    static double Change(IEnumerable<float?> gains)
    {
        var seen = gains.OfType<float>().ToList();
        return seen.Count > 0 && seen.Min() > 0 ? seen.Max() / seen.Min() - 1 : 0;
    }

    static Check Focus(LockSettings asked, CameraRun run)
    {
        const string name = "Focus";
        if (asked.Focus is null)
        {
            return new Check(name, Result.Passed, "This lens has a fixed focus.");
        }

        if (run.Readings.Any(r => r.AutoFocus == true))
        {
            return new Check(name, Result.Failed, "It stayed automatic.");
        }

        var seen = run.Readings.Select(r => r.Focus).OfType<float>().ToList();
        if (seen.Count == 0)
        {
            return new Check(name, Result.Unclear, "The phone does not report it.");
        }

        return seen.Max() - seen.Min() <= FocusTolerance
            ? new Check(name, Result.Passed, $"Fixed at {Text.Distance(seen[0])}.")
            : new Check(name, Result.Failed, $"It moved between {Text.Distance(seen.Max())} and {Text.Distance(seen.Min())}.");
    }

    /// <summary>Only phones that join several lenses report the one in use. A change moves every LED in the picture.</summary>
    static Check? Lens(CameraRun run)
    {
        var used = run.Readings.Select(r => r.Lens).OfType<string>().Distinct().ToList();
        return used.Count switch
        {
            0 => null,
            1 => new Check("Lens", Result.Passed, "The same lens all the time."),
            _ => new Check("Lens", Result.Failed, $"The phone switched between lenses {string.Join(", ", used)}."),
        };
    }

    static Check PictureSize(CameraRun run)
    {
        const string name = "Picture size";
        var sizes = run.Pictures.Select(p => (p.Width, p.Height)).Distinct().ToList();
        if (sizes.Count == 0)
        {
            return new Check(name, Result.Failed, "No picture arrived.");
        }

        var (width, height) = sizes.MinBy(s => s.Width * s.Height);
        return new Check(name, width >= NeededWidth && height >= NeededHeight ? Result.Passed : Result.Failed, $"{width} × {height}.");
    }

    static Check PictureRate(CameraRun run)
    {
        string detail = $"{run.Rate:0.0} per second, {run.SlowestRate:0.0} in the slowest ten seconds.";
        return run.SlowestRate >= NeededRate
            ? new Check("Picture rate", Result.Passed, detail)
            : new Check("Picture rate", Result.Failed, $"{detail} At least {NeededRate:0} are needed.");
    }

    /// <summary>A phone could report the values it was asked for and still use its own, so the picture has to show the difference.</summary>
    static Check RealEffect(CameraRun darker, CameraRun main)
    {
        const string name = "Effect on the picture";
        if (darker.Pictures.Count == 0 || main.Pictures.Count == 0)
        {
            return new Check(name, Result.Unclear, "There were no pictures to compare.");
        }

        // What is still white with a quarter of the exposure, such as a bare bulb, was white before as well and shows no difference.
        double before = main.Brightness - darker.White;
        double after = darker.Brightness - darker.White;
        if (before < TooDark)
        {
            return new Check(name, Result.Unclear, "The picture was too dark or too bright to tell. Point the camera at a lit wall and run the test again.");
        }

        string values = $"brightness {darker.Brightness:0} instead of {main.Brightness:0}";
        return after < before * DarkerThan
            ? new Check(name, Result.Passed, $"A quarter of the exposure makes it darker ({values}).")
            : new Check(name, Result.Failed, $"A quarter of the exposure does not make it darker ({values}).");
    }
}
