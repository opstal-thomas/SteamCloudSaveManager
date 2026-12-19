using System;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;

namespace TMG {
    /// <summary>
    /// <see cref="Program"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    internal static class Program {
        private const int CALLBACK_INTERVAL_MS = 50;
        private static readonly JsonSerializerOptions jsonOptions = new JsonSerializerOptions { IncludeFields = true };

        internal static int Main(string[] args) {
            Console.InputEncoding = new UTF8Encoding(false);
            Console.OutputEncoding = new UTF8Encoding(false);
            TextWriter output = Console.Out;
            Console.SetOut(Console.Error);

            if (args.Length != 1 || !uint.TryParse(args[0], NumberStyles.None, CultureInfo.InvariantCulture, out uint appId) || appId == 0) {
                Send(output, Response(0, 0, null, false, "Invalid AppID.", true));
                return 1;
            }

            using SteamService steam = new SteamService(appId);
            int requestId = 0;
            int lastRequestId = 0;
            try {
                // Both variables and the isolated steam_appid.txt are supplied by the
                // parent before launch. The worker never changes its AppID.
                steam.Initialize();
                Send(output, Response(0, appId, steam.SteamId, true));

                Task<string> read = ReadCommand();
                while (true) {
                    steam.PumpCallbacks();
                    if (!read.Wait(CALLBACK_INTERVAL_MS))
                        continue;

                    string line = read.GetAwaiter().GetResult();
                    if (line == null)
                        return 0; // Parent closed stdin or exited.

                    SteamWorkerRequest request = JsonSerializer.Deserialize<SteamWorkerRequest>(line, jsonOptions);
                    requestId = request?.requestId ?? 0;
                    if (request == null || request.protocolVersion != SteamWorkerRequest.PROTOCOL_VERSION || requestId <= lastRequestId ||
                        request.appId != appId || request.steamId != steam.SteamId) {
                        Send(output, Response(requestId, appId, steam.SteamId, false, "Invalid worker request or Steam context.", true));
                        return 1;
                    }

                    lastRequestId = requestId;
                    SteamWorkerResponse response = Response(requestId, appId, steam.SteamId, false);
                    switch (request.command) {
                        case "ListFiles":
                            response.files = steam.ListFiles();
                            response.success = true;
                            break;
                        case "DeleteFile":
                            if (string.IsNullOrEmpty(request.fileName) || request.fileName.IndexOf('\0') >= 0) {
                                response.error = "Invalid save filename.";
                                break;
                            }
                            response.success = steam.DeleteFile(request.fileName, out response.error);
                            break;
                        default:
                            response.error = "Unknown worker command.";
                            break;
                    }
                    Send(output, response);
                    requestId = 0;
                    read = ReadCommand();
                }
            } catch (Exception error) {
                Console.Error.WriteLine(error);
                try {
                    Send(output, Response(requestId, appId, steam.SteamId, false, error.Message, true));
                } catch (IOException) {
                    // The parent has already closed the pipe.
                }
                return 1;
            }
        }

        private static Task<string> ReadCommand() {
            // Console.In may implement ReadLineAsync synchronously. Keep native callbacks
            // on this thread while the input reader waits on a background thread.
            return Task.Run(() => Console.ReadLine());
        }

        private static SteamWorkerResponse Response(int requestId, uint appId, string steamId, bool success, string error = null, bool fatal = false) {
            return new SteamWorkerResponse {
                protocolVersion = SteamWorkerRequest.PROTOCOL_VERSION,
                requestId = requestId,
                appId = appId,
                steamId = steamId,
                success = success,
                fatal = fatal,
                error = error ?? string.Empty
            };
        }

        private static void Send(TextWriter output, SteamWorkerResponse response) {
            output.WriteLine(JsonSerializer.Serialize(response, jsonOptions));
            output.Flush();
        }
    }
}
