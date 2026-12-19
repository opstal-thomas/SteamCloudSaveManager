using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading.Tasks;
using UnityEngine;

namespace TMG {
    /// <summary>
    /// <see cref="SteamWorkerClient"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public sealed class SteamWorkerClient {
        private const int START_TIMEOUT_MS = 15000;
        private const int REQUEST_TIMEOUT_MS = 10000;
        private const int GRACEFUL_STOP_TIMEOUT_MS = 3000;
        private const int KILL_TIMEOUT_MS = 2000;

        private readonly uint appId;
        private Process process;
        private StreamWriter input;
        private StreamReader output;
        private string workingDirectory;
        private bool started;
        private bool requestPending;
        private int requestId;
        private Task<bool> stopTask;
        private volatile string lastError;

        public string SteamId { get; private set; }

        public bool HasExited {
            get {
                if (!started || process == null)
                    return true;

                try {
                    return process.HasExited;
                } catch (InvalidOperationException) {
                    return false;
                }
            }
        }

        public SteamWorkerClient(uint appId) {
            if (appId == 0)
                throw new ArgumentOutOfRangeException(nameof(appId));
            this.appId = appId;
        }

        public async Task StartAsync(string executable) {
            if (process != null || stopTask != null)
                throw new InvalidOperationException("The worker cannot be started twice.");
            if (!File.Exists(executable))
                throw new FileNotFoundException("Steam worker is missing. Build the worker before launching the manager.", executable);

            workingDirectory = Path.Combine(Path.GetTempPath(), "SteamCloudSaveManager", Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(workingDirectory);

            string id = appId.ToString(CultureInfo.InvariantCulture);
            File.WriteAllText(Path.Combine(workingDirectory, "steam_appid.txt"), id, new UTF8Encoding(false));

            ProcessStartInfo startInfo = new ProcessStartInfo {
                FileName = Path.GetFullPath(executable),
                Arguments = id,
                WorkingDirectory = workingDirectory,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardInput = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                StandardOutputEncoding = Encoding.UTF8,
                StandardErrorEncoding = Encoding.UTF8
            };
            startInfo.EnvironmentVariables["SteamAppId"] = id;
            startInfo.EnvironmentVariables["SteamGameId"] = id;

            process = new Process { StartInfo = startInfo };
            process.ErrorDataReceived += OnWorkerError;
            if (!process.Start())
                throw new InvalidOperationException("Failed to start the Steam worker.");

            started = true;
            input = new StreamWriter(process.StandardInput.BaseStream, new UTF8Encoding(false));
            output = process.StandardOutput;
            process.BeginErrorReadLine();

            StreamReader reader = output;
            SteamWorkerResponse response = Parse(await WithTimeout(Task.Run(() => reader.ReadLine()), START_TIMEOUT_MS), 0);
            if (!response.success || response.fatal)
                throw new InvalidOperationException(response.error ?? "Steam initialization failed.");
            if (!ulong.TryParse(response.steamId, NumberStyles.None, CultureInfo.InvariantCulture, out ulong steamId) || steamId == 0)
                throw new InvalidDataException("Worker did not provide a valid Steam account.");

            SteamId = response.steamId;
        }

        public async Task<SteamWorkerResponse> RequestAsync(string command, string fileName = null) {
            if (requestPending || stopTask != null || HasExited || string.IsNullOrEmpty(SteamId))
                throw new InvalidOperationException("The Steam worker is not available.");

            requestPending = true;
            try {
                int id = checked(++requestId);
                SteamWorkerRequest request = new SteamWorkerRequest {
                    protocolVersion = SteamWorkerRequest.PROTOCOL_VERSION,
                    requestId = id,
                    appId = appId,
                    steamId = SteamId,
                    command = command,
                    fileName = fileName
                };
                string json = JsonUtility.ToJson(request);
                StreamWriter writer = input;
                StreamReader reader = output;
                string line = await WithTimeout(Task.Run(() => {
                    writer.WriteLine(json);
                    writer.Flush();
                    return reader.ReadLine();
                }), REQUEST_TIMEOUT_MS);

                SteamWorkerResponse response = Parse(line, id);
                if (response.steamId != SteamId)
                    throw new InvalidDataException("Worker returned an unexpected Steam account.");
                if (response.fatal)
                    throw new InvalidOperationException(response.error ?? "Steam connection lost.");

                return response;
            } catch {
                // A failed or timed-out request must never be retried on this pipe.
                _ = StopAsync();
                throw;
            } finally {
                requestPending = false;
            }
        }

        private SteamWorkerResponse Parse(string line, int expectedRequestId) {
            if (line == null)
                throw new EndOfStreamException(string.IsNullOrEmpty(lastError) ? "Steam worker exited." : lastError);

            SteamWorkerResponse response = JsonUtility.FromJson<SteamWorkerResponse>(line);
            if (response == null || response.protocolVersion != SteamWorkerRequest.PROTOCOL_VERSION ||
                response.requestId != expectedRequestId || response.appId != appId)
                throw new InvalidDataException("Worker returned an unexpected response or AppID.");

            return response;
        }

        private static async Task<T> WithTimeout<T>(Task<T> task, int timeoutMs) {
            if (await Task.WhenAny(task, Task.Delay(timeoutMs)) != task) {
                // Closing the worker will unblock the pipe. Observe any delayed exception.
                _ = task.ContinueWith(completed => { _ = completed.Exception; }, TaskContinuationOptions.OnlyOnFaulted);
                throw new TimeoutException("The Steam worker did not respond in time.");
            }
            return await task;
        }

        private void OnWorkerError(object sender, DataReceivedEventArgs args) {
            if (!string.IsNullOrEmpty(args.Data))
                lastError = args.Data;
        }

        public Task<bool> StopAsync() {
            if (stopTask == null || (stopTask.IsCompleted && !stopTask.GetAwaiter().GetResult()))
                stopTask = Task.Run(Stop);
            return stopTask;
        }

        private bool Stop() {
            Process current = process;
            if (current != null && started) {
                // EOF asks the worker to finish its current operation and shut down Steam.
                // Keep this close separate from the exit wait in case pipe I/O is stuck.
                StreamWriter writer = input;
                _ = Task.Run(() => {
                    try {
                        if (writer != null)
                            writer.Dispose();
                        else
                            current.StandardInput.Close();
                    } catch (Exception) {
                        // The worker may already have exited or the pipe may be broken.
                    }
                });

                try {
                    if (!current.WaitForExit(GRACEFUL_STOP_TIMEOUT_MS)) {
                        current.Kill();
                        if (!current.WaitForExit(KILL_TIMEOUT_MS))
                            return false;
                    }
                } catch (Exception error) {
                    lastError = error.Message;
                    // Do not release the process handle unless its exit is confirmed.
                    try {
                        if (!current.HasExited)
                            return false;
                    } catch (Exception) {
                        return false;
                    }
                }
            }

            try {
                current?.Dispose();
            } catch (Exception) {
                // The worker has already exited.
            }

            process = null;
            input = null;
            output = null;
            started = false;

            if (!string.IsNullOrEmpty(workingDirectory)) {
                try {
                    Directory.Delete(workingDirectory, true);
                } catch (Exception) {
                    // A leftover temporary directory contains only the AppID file.
                }
            }
            return true;
        }
    }
}
