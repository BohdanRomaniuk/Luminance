namespace Luminance.Device;

public enum ControllerProblem
{
    /// <summary>Not reached: switched off, another network, or a wrong address.</summary>
    NoAnswer,

    /// <summary>It answered, and said no.</summary>
    Refused,

    /// <summary>Something answered that is no Luminance controller, or a much newer one.</summary>
    NotUnderstood,
}

/// <summary>A request to the controller failed.</summary>
/// <param name="message">For <see cref="ControllerProblem.Refused"/> the reason the controller gave.</param>
public sealed class ControllerException(ControllerProblem problem, string message, Exception? inner = null) : Exception(message, inner)
{
    public ControllerProblem Problem { get; } = problem;
}
