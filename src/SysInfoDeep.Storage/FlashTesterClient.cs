using System.Diagnostics;
using System.Text;

namespace SysInfoDeep.Storage;

/// <summary>One FlashTester process run.</summary>
public sealed record FlashTesterRun(int ExitCode, string StandardOutput, string StandardError, bool TimedOut);

/// <summary>
/// Runs the bundled FlashTester as a subprocess with a hard timeout (FR-011).
/// Every command is started with <c>-q --json</c> so stdout stays parseable.
/// Exit codes: 0 OK, 1 problem found, 2 refused, 3 error, 130 cancelled.
/// </summary>
public sealed class FlashTesterClient
{
    private readonly FlashTesterBinary _binary;

    public FlashTesterClient(FlashTesterBinary binary)
    {
        _binary = binary;
    }

    public FlashTesterBinary Binary => _binary;

    public async Task<FlashTesterRun> RunAsync(
        IEnumerable<string> arguments,
        TimeSpan timeout,
        CancellationToken cancellationToken = default)
    {
        var startInfo = new ProcessStartInfo
        {
            FileName = _binary.Path,
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetDirectoryName(_binary.Path) ?? AppContext.BaseDirectory,
        };

        startInfo.ArgumentList.Add("-q");
        foreach (var argument in arguments)
        {
            startInfo.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = startInfo };
        if (!process.Start())
        {
            return new FlashTesterRun(-1, string.Empty, "FlashTester не запустился.", false);
        }

        var stdout = process.StandardOutput.ReadToEndAsync();
        var stderr = process.StandardError.ReadToEndAsync();

        using var timeoutSource = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeoutSource.CancelAfter(timeout);

        bool timedOut = false;
        try
        {
            await process.WaitForExitAsync(timeoutSource.Token).ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            timedOut = !cancellationToken.IsCancellationRequested;
            try
            {
                process.Kill(entireProcessTree: true);
            }
            catch (Exception)
            {
                // The process may have exited between the check and the kill.
            }
        }

        string output = await stdout.ConfigureAwait(false);
        string error = await stderr.ConfigureAwait(false);
        int exitCode = timedOut ? -2 : process.ExitCode;

        return new FlashTesterRun(exitCode, output, error, timedOut);
    }
}
