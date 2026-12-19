using System;
using System.Collections.Generic;
using System.Globalization;
using Steamworks;

namespace TMG {
    /// <summary>
    /// <see cref="SteamService"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    internal sealed class SteamService : IDisposable {
        private readonly uint appId;
        private bool initialized;
        private bool shutdownRequested;
        private Callback<SteamShutdown_t> steamShutdownCallback;

        public string SteamId { get; private set; }

        public SteamService(uint appId) {
            this.appId = appId;
        }

        public void Initialize() {
            ESteamAPIInitResult result = SteamAPI.InitEx(out string error);
            if (result != ESteamAPIInitResult.k_ESteamAPIInitResult_OK)
                throw new InvalidOperationException(string.IsNullOrEmpty(error) ? $"Steam initialization failed ({result})." : error);

            initialized = true;
            SteamId = SteamUser.GetSteamID().m_SteamID.ToString(CultureInfo.InvariantCulture);
            VerifyContext();
            steamShutdownCallback = Callback<SteamShutdown_t>.Create(OnSteamShutdown);
        }

        private void OnSteamShutdown(SteamShutdown_t callback) {
            shutdownRequested = true;
        }

        public void PumpCallbacks() {
            SteamAPI.RunCallbacks();
            if (shutdownRequested)
                throw new InvalidOperationException("Steam is shutting down. Start Steam and reconnect.");
        }

        public void VerifyContext() {
            if (!initialized || shutdownRequested)
                throw new InvalidOperationException("The Steam connection is no longer active.");

            uint actualAppId = SteamUtils.GetAppID().m_AppId;
            if (actualAppId != appId)
                throw new InvalidOperationException($"Steam initialized for AppID {actualAppId} instead of {appId}.");

            CSteamID currentUser = SteamUser.GetSteamID();
            if (!currentUser.IsValid() || currentUser.m_SteamID.ToString(CultureInfo.InvariantCulture) != SteamId)
                throw new InvalidOperationException("The active Steam account changed. Reconnect before managing saves.");

            if (!SteamUser.BLoggedOn())
                throw new InvalidOperationException("Steam is not connected. Reconnect to Steam before managing saves.");
        }

        public string[] ListFiles() {
            VerifyContext();
            int fileCount = SteamRemoteStorage.GetFileCount();
            if (fileCount < 0)
                throw new InvalidOperationException("Steam could not enumerate the cloud saves.");

            List<string> files = new List<string>(fileCount);
            for (int i = 0; i < fileCount; i++) {
                string fileName = SteamRemoteStorage.GetFileNameAndSize(i, out int fileSize);
                if (!string.IsNullOrEmpty(fileName) && fileSize >= 0)
                    files.Add(fileName);
            }
            return files.ToArray();
        }

        public bool DeleteFile(string fileName, out string error) {
            VerifyContext();
            if (!SteamRemoteStorage.IsCloudEnabledForAccount() || !SteamRemoteStorage.IsCloudEnabledForApp()) {
                error = "Steam Cloud is disabled for this account or game. No file was deleted.";
                return false;
            }
            if (!SteamRemoteStorage.FileExists(fileName)) {
                error = "The selected save no longer exists.";
                return false;
            }

            // Revalidate immediately before the destructive call.
            VerifyContext();
            bool deleted = SteamRemoteStorage.FileDelete(fileName);
            error = deleted ? string.Empty : "Steam could not delete the save file.";
            return deleted;
        }

        public void Dispose() {
            if (!initialized)
                return;

            initialized = false;
            try {
                steamShutdownCallback?.Dispose();
            } finally {
                steamShutdownCallback = null;
                SteamAPI.Shutdown();
            }
        }
    }
}
