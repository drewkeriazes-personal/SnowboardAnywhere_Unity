using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnowboardAnywhere.BuildIt
{
    /// <summary>How a command ended. ExitCode is null when it never ran (NotFound) or was killed (TimedOut).</summary>
    public sealed class CommandResult
    {
        public int? ExitCode { get; set; }
        public string Stdout { get; set; } = "";
        public string Stderr { get; set; } = "";
        public bool NotFound { get; set; }
        public bool TimedOut { get; set; }
        /// <summary>Why it could not start.</summary>
        public string Message { get; set; }

        /// <summary>The last non-empty line of its error output, short enough for a reply.</summary>
        public string LastErrorLine
        {
            get
            {
                string line = Stderr.Split('\n').Select(l => l.Trim()).LastOrDefault(l => l != "") ?? "";
                return line.Length > 300 ? line.Substring(0, 300) : line;
            }
        }
    }

    /// <summary>Runs gh and Python. The tests pass a fake one, so no test ever starts a real build.</summary>
    public interface ICommandRunner
    {
        Task<CommandResult> Run(string command, IReadOnlyList<string> args, string workingDirectory, TimeSpan timeout);
    }

    /// <summary>The real runner: the arguments go as an array, never through a shell, and a time limit kills it.</summary>
    public sealed class ProcessRunner : ICommandRunner
    {
        public async Task<CommandResult> Run(string command, IReadOnlyList<string> args, string workingDirectory, TimeSpan timeout)
        {
            var info = new ProcessStartInfo(command)
            {
                WorkingDirectory = workingDirectory ?? "",
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            foreach (string arg in args) info.ArgumentList.Add(arg);
            using var process = new Process { StartInfo = info };
            try { process.Start(); }
            catch (Win32Exception e) { return new CommandResult { NotFound = true, Message = e.Message }; }
            // both streams are read while it runs, so a full pipe never blocks it
            var stdout = process.StandardOutput.ReadToEndAsync();
            var stderr = process.StandardError.ReadToEndAsync();
            using var limit = new CancellationTokenSource(timeout);
            try { await process.WaitForExitAsync(limit.Token); }
            catch (OperationCanceledException)
            {
                process.Kill(entireProcessTree: true);
                return new CommandResult { TimedOut = true, Message = $"killed after {timeout.TotalSeconds:0.#} s" };
            }
            return new CommandResult { ExitCode = process.ExitCode, Stdout = await stdout, Stderr = await stderr };
        }
    }
}
