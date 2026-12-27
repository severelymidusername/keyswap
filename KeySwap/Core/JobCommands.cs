using System;
using System.Linq;
using System.Text;

namespace KeySwap.Core;

/// <summary>A job preset's "Run command after" setting.</summary>
public sealed class JobCommand
{
    public bool Enabled { get; set; }

    public string Command { get; set; } = string.Empty;
}

/// <summary>Runs a job preset's command once its preset has loaded.</summary>
public sealed class JobCommandRunner
{
    /// <summary>The game's limit on a chat line, in bytes.</summary>
    public const int MaxBytes = 500;

    // A command that changes job would run that job's command, which could change back, without end.
    private static readonly TimeSpan MinimumGap = TimeSpan.FromSeconds(3);

    private readonly Action<string> execute;
    private readonly Func<DateTime> clock;
    private readonly Func<bool> noCooldown;
    private DateTime? lastRun;

    public JobCommandRunner(Action<string> execute, Func<DateTime>? clock = null, Func<bool>? noCooldown = null)
    {
        this.execute = execute;
        this.noCooldown = noCooldown ?? (() => false);
        this.clock = clock ?? (() => DateTime.UtcNow);
    }

    /// <summary>Null if the text can be run, otherwise why not.</summary>
    public static string? Problem(string command)
    {
        // Anything else would be sent to chat as a message.
        if (!command.StartsWith('/')) return "Commands start with /.";
        if (command.Any(char.IsControl)) return "A command has to be a single line.";
        if (Encoding.UTF8.GetByteCount(command) > MaxBytes) return "That command is too long.";
        return null;
    }

    /// <returns>What to report, or null when there was nothing to run or it ran.</returns>
    public Outcome? Run(JobCommand? setting)
    {
        if (setting is not { Enabled: true }) return null;
        var command = setting.Command.Trim();
        if (command.Length == 0) return null;
        if (Problem(command) is { } problem)
            return new Outcome(false, $"The job's command was not run. {problem}");

        var now = clock();
        if (!noCooldown() && now - lastRun < MinimumGap)
            return new Outcome(false, "The job's command was not run: another one ran a moment ago.");
        lastRun = now;

        try
        {
            execute(command);
            return null;
        }
        catch (Exception ex)
        {
            return new Outcome(false, $"The job's command was not run. {ex.Message}");
        }
    }
}
