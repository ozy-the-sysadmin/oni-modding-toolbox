namespace OniProbe.Harness;

/// <summary>Exit codes shared by the tool and the MCP server.</summary>
public static class ExitCode
{
    public const int Ok = 0;
    /// <summary>A test or scenario failed, or the probe answered ERR.</summary>
    public const int Failed = 1;
    /// <summary>The instance is not running or did not answer.</summary>
    public const int NotRunning = 2;
    /// <summary>Refused: this instance already runs, or a game that is not a harness instance runs.</summary>
    public const int RefusedOtherGame = 3;
    /// <summary>Refused: not enough free memory, or too many instances.</summary>
    public const int RefusedMemory = 4;
    /// <summary>Wrong usage or configuration.</summary>
    public const int Usage = 64;
}

/// <summary>A failure to report to the user as one message, with the exit code to end with.</summary>
public sealed class HarnessException : Exception
{
    public HarnessException(string message, int exitCode = ExitCode.Failed) : base(message) => Code = exitCode;

    public HarnessException() : this("harness error") { }

    public HarnessException(string message, Exception inner) : base(message, inner) => Code = ExitCode.Failed;

    public int Code { get; }
}
