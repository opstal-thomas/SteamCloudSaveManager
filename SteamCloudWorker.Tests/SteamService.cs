using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Threading;

namespace TMG {
    // Test-only backend; no real Steam calls or files are modified.
    internal sealed class SteamService : IDisposable {
        internal const uint FAIL_INIT_APP = 9001;
        internal const uint HANG_APP = 9002;
        private readonly uint appId;
        private readonly List<string> files = new List<string>();

        public string SteamId => "76561198000000001";

        public SteamService(uint appId) {
            this.appId = appId;
        }

        public void Initialize() {
            string id = appId.ToString(CultureInfo.InvariantCulture);
            if (Environment.GetEnvironmentVariable("SteamAppId") != id ||
                Environment.GetEnvironmentVariable("SteamGameId") != id ||
                File.ReadAllText("steam_appid.txt") != id)
                throw new InvalidOperationException("The child did not receive an isolated AppID.");

            if (appId == FAIL_INIT_APP)
                throw new InvalidOperationException("Simulated initialization failure.");
            files.Add($"save-{appId}-é-雪.dat");
        }

        public void PumpCallbacks() { }

        public string[] ListFiles() {
            return files.ToArray();
        }

        public bool DeleteFile(string fileName, out string error) {
            if (appId == HANG_APP)
                Thread.Sleep(TimeSpan.FromSeconds(30));

            bool success = files.Remove(fileName);
            error = success ? string.Empty : "The selected save no longer exists.";
            return success;
        }

        public void Dispose() { }
    }
}
