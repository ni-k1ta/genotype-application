using System.Diagnostics;
using System.Text;

namespace GenotypeApplication.Services.Application_configuration.External_program_interaction
{
    /// <summary>
    /// Starts an external console program without a window, streams its output and
    /// kills the whole process tree when the operation is cancelled.
    /// </summary>
    public static class ExternalProcessRunner
    {
        public record ProcessResult(int ExitCode, string StandardOutput, string StandardError);

        /// <summary>Runs the program and passes every non-empty output line to the callbacks. Returns the exit code.</summary>
        public static async Task<int> RunAsync(
            string executablePath,
            string arguments,
            string? workingDirectory,
            Action<string>? onOutput,
            Action<string>? onError,
            CancellationToken cancellationToken,
            bool closeStandardInput = false)
        {
            var startInfo = new ProcessStartInfo
            {
                FileName = executablePath,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                // some programs (CLUMPP) wait for "Enter" before exiting - closing stdin avoids that
                RedirectStandardInput = closeStandardInput
            };
            if (!string.IsNullOrWhiteSpace(workingDirectory))
                startInfo.WorkingDirectory = workingDirectory;

            using var process = new Process { StartInfo = startInfo };

            process.OutputDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) onOutput?.Invoke(e.Data);
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (!string.IsNullOrWhiteSpace(e.Data)) onError?.Invoke(e.Data);
            };

            cancellationToken.ThrowIfCancellationRequested();

            process.Start();
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            if (closeStandardInput)
                process.StandardInput.Close();

            try
            {
                // also waits until the redirected streams are fully read
                await process.WaitForExitAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                Kill(process);
                throw;
            }

            return process.ExitCode;
        }

        /// <summary>Runs the program and returns its exit code together with the complete output.</summary>
        public static async Task<ProcessResult> RunAndCaptureAsync(
            string executablePath,
            string arguments,
            string? workingDirectory,
            CancellationToken cancellationToken)
        {
            var stdout = new StringBuilder();
            var stderr = new StringBuilder();

            var exitCode = await RunAsync(
                executablePath,
                arguments,
                workingDirectory,
                line => { lock (stdout) stdout.AppendLine(line); },
                line => { lock (stderr) stderr.AppendLine(line); },
                cancellationToken);

            return new ProcessResult(exitCode, stdout.ToString(), stderr.ToString());
        }

        private static void Kill(Process process)
        {
            try
            {
                if (!process.HasExited)
                {
                    process.Kill(entireProcessTree: true);
                    // give the process a moment to release its files (results are cleaned up afterwards)
                    process.WaitForExit(5000);
                }
            }
            catch (Exception) { /* the process has already exited */ }
        }
    }
}
