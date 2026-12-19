using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace TMG {
    internal static class WorkerTests {
        private const uint GAME_A = 111;
        private const uint GAME_B = 222;
        private static readonly JsonSerializerOptions options = new JsonSerializerOptions { IncludeFields = true };
        private static string Executable => Path.Combine(AppContext.BaseDirectory, OperatingSystem.IsWindows() ? "SteamCloudWorker.Tests.exe" : "SteamCloudWorker.Tests");

        private static async Task<int> Main(string[] args) {
            if (args.Length != 0)
                return Program.Main(args);

            try {
                await TestSwitching();
                await TestFailedInitialization();
                await TestWrongContext();
                await TestRequestTimeout();
                Console.WriteLine("All worker lifecycle and protocol tests passed.");
                return 0;
            } catch (Exception error) {
                Console.Error.WriteLine(error);
                return 1;
            }
        }

        private static async Task TestSwitching() {
            foreach (uint appId in new[] { GAME_A, GAME_B, GAME_A }) {
                SteamWorkerClient client = new SteamWorkerClient(appId);
                try {
                    await client.StartAsync(Executable);
                    Require(!client.HasExited && !string.IsNullOrEmpty(client.SteamId), "Worker failed to initialize.");
                    SteamWorkerResponse list = await client.RequestAsync("ListFiles");
                    string expectedName = $"save-{appId}-é-雪.dat";
                    Require(list.success && list.appId == appId && list.files.Length == 1 && list.files[0] == expectedName, "Unexpected AppID or Unicode filename.");

                    SteamWorkerResponse missing = await client.RequestAsync("DeleteFile", "missing.dat");
                    Require(!missing.success && !missing.fatal, "Missing file must fail without disconnecting.");

                    SteamWorkerResponse deleted = await client.RequestAsync("DeleteFile", expectedName);
                    Require(deleted.success, "Delete failed.");
                    Require((await client.RequestAsync("ListFiles")).files.Length == 0, "Delete was not reflected in the list.");
                } finally {
                    Require(await client.StopAsync(), "Worker did not stop.");
                    Require(client.HasExited, "Stopped worker is still running.");
                }
            }
        }

        private static async Task TestFailedInitialization() {
            SteamWorkerClient client = new SteamWorkerClient(SteamService.FAIL_INIT_APP);
            try {
                await client.StartAsync(Executable);
                throw new Exception("Simulated init failure was ignored.");
            } catch (InvalidOperationException error) {
                Require(error.Message.Contains("Simulated initialization failure"), "Initialization error was not forwarded.");
            } finally {
                Require(await client.StopAsync(), "Failed worker did not stop.");
            }
        }

        private static async Task TestWrongContext() {
            // Bypass the client to exercise the worker's independent validation.
            foreach (bool wrongApp in new[] { true, false }) {
                string directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
                Directory.CreateDirectory(directory);
                File.WriteAllText(Path.Combine(directory, "steam_appid.txt"), GAME_A.ToString(CultureInfo.InvariantCulture));
                ProcessStartInfo startInfo = new ProcessStartInfo {
                    FileName = Executable,
                    Arguments = GAME_A.ToString(CultureInfo.InvariantCulture),
                    WorkingDirectory = directory,
                    UseShellExecute = false,
                    RedirectStandardInput = true,
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    StandardInputEncoding = new UTF8Encoding(false),
                    StandardOutputEncoding = Encoding.UTF8
                };
                startInfo.Environment["SteamAppId"] = startInfo.Arguments;
                startInfo.Environment["SteamGameId"] = startInfo.Arguments;
                using Process process = Process.Start(startInfo);
                try {
                    SteamWorkerResponse hello = JsonSerializer.Deserialize<SteamWorkerResponse>(await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)), options);
                    Require(hello.success, "Fake worker did not initialize.");
                    SteamWorkerRequest request = new SteamWorkerRequest {
                        protocolVersion = SteamWorkerRequest.PROTOCOL_VERSION,
                        requestId = 1,
                        appId = wrongApp ? GAME_B : GAME_A,
                        steamId = wrongApp ? hello.steamId : "76561198000000002",
                        command = "DeleteFile",
                        fileName = $"save-{GAME_A}-é-雪.dat"
                    };
                    await process.StandardInput.WriteLineAsync(JsonSerializer.Serialize(request, options));
                    await process.StandardInput.FlushAsync();
                    SteamWorkerResponse response = JsonSerializer.Deserialize<SteamWorkerResponse>(await process.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(10)), options);
                    Require(!response.success && response.fatal, "Worker accepted a request for the wrong application or account.");
                    Require(process.WaitForExit(5000), "Worker did not exit after a context mismatch.");
                } finally {
                    if (!process.HasExited) {
                        process.Kill();
                        process.WaitForExit(5000);
                    }
                    Directory.Delete(directory, true);
                }
            }
        }

        private static async Task TestRequestTimeout() {
            SteamWorkerClient client = new SteamWorkerClient(SteamService.HANG_APP);
            try {
                await client.StartAsync(Executable);
                await client.RequestAsync("DeleteFile", $"save-{SteamService.HANG_APP}-é-雪.dat");
                throw new Exception("Hung delete should time out.");
            } catch (TimeoutException) {
                // A failed request closes the worker rather than retrying the delete.
            } finally {
                Require(await client.StopAsync(), "Hung worker could not be terminated.");
                Require(client.HasExited, "Hung worker still running.");
            }
        }

        private static void Require(bool condition, string message) {
            if (!condition)
                throw new InvalidOperationException(message);
        }
    }
}
