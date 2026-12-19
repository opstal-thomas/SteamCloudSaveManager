using Steamworks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace TMG {
    /// <summary>
    /// <see cref="SteamController"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public class SteamController : MonoBehaviour {

        private bool initialized;
        private bool shutdownRequested;
        private bool restartRequired;
        private Callback<SteamShutdown_t> steamShutdownCallback;

        public uint ActiveAppID { get; private set; }

        public delegate void SteamHook(bool success, string error);
        public SteamHook onSteamHook;

        public delegate void SteamUnhooked();
        public SteamUnhooked onSteamUnhooked;

        public delegate void SaveFileDeleted(bool success);
        public SaveFileDeleted onSaveFileDeleted;

        private void Update() {
            if (!initialized)
                return;

            try {
                SteamAPI.RunCallbacks();
            } catch (Exception error) {
                Debug.LogException(error);
                HandleSteamShutdown("The Steam connection was lost. " + error.Message);
                return;
            }

            // Do not release the callback dispatcher while RunCallbacks is still executing.
            if (shutdownRequested)
                HandleSteamShutdown("Steam is shutting down. Start Steam and reconnect.");
        }

        private void OnSteamShutdown(SteamShutdown_t callback) {
            shutdownRequested = true;
        }

        private void HandleSteamShutdown(string error) {
            ShutdownSteam();
            onSteamUnhooked?.Invoke();
            onSteamHook?.Invoke(false, error);
        }

        private void OnDestroy() {
            ShutdownSteam();
        }

        public void HookToSteam(uint appID) {
            if (initialized)
                return;

            if (appID == 0) {
                onSteamHook?.Invoke(false, "Please enter a valid AppID.");
                return;
            }

            if (restartRequired || CallbackDispatcher.IsInitialized) {
                onSteamHook?.Invoke(false, "Steam has an existing or incomplete connection. Restart the manager (or Unity Editor) before trying again.");
                return;
            }

            string errorMessage = string.Empty;
            bool initializing = false;

            try {
                string appId = appID.ToString(CultureInfo.InvariantCulture);
                File.WriteAllText(GetSteamAppIdFilePath(), appId);

                // Supply the selected AppID before initializing the native API.
                // Change only the manager's process environment.
                Environment.SetEnvironmentVariable("SteamAppId", appId, EnvironmentVariableTarget.Process);
                Environment.SetEnvironmentVariable("SteamGameId", appId, EnvironmentVariableTarget.Process);

                // This is a standalone utility, not the Steam game being managed.
                // RestartAppIfNecessary could launch the selected game instead.
                initializing = true;
                ESteamAPIInitResult result = SteamAPI.InitEx(out errorMessage);
                initializing = false;
                if (result == ESteamAPIInitResult.k_ESteamAPIInitResult_OK) {
                    initialized = true;

                    // Steam may retain a previous AppID in the current process.
                    // Never allow save operations against an unexpected application.
                    uint actualAppID = SteamUtils.GetAppID().m_AppId;
                    if (actualAppID != appID) {
                        errorMessage = $"Steam initialized for AppID {actualAppID} instead of {appID}. Restart the manager (or Unity Editor) before trying again.";
                        ShutdownSteam();
                    } else {
                        ActiveAppID = actualAppID;
                        steamShutdownCallback = Callback<SteamShutdown_t>.Create(OnSteamShutdown);
                        errorMessage = string.Empty;
                    }
                } else {
                    if (string.IsNullOrEmpty(errorMessage))
                        errorMessage = $"Steam initialization failed ({result}).";

                    // InitEx can fail after native initialization but before the managed
                    // callback dispatcher is initialized. Do not unbalance its shutdown count.
                    if (SteamAPI.GetHSteamPipe().m_HSteamPipe != 0)
                        restartRequired = true;

                    if (!restartRequired)
                        errorMessage += " If switching AppIDs, restart the manager (or Unity Editor) and retry.";
                }
            } catch (Exception error) {
                // An exception during initialization may leave the native context incomplete.
                if (initializing)
                    restartRequired = true;

                ShutdownSteam();
                errorMessage = error.Message;
            }

            if (restartRequired)
                errorMessage += " Restart the manager (or Unity Editor) before trying again.";

            onSteamHook?.Invoke(initialized, errorMessage);
        }

        private string GetSteamAppIdFilePath() {
#if UNITY_EDITOR
            return Path.Combine(Directory.GetCurrentDirectory(), "steam_appid.txt");
#else
            return Path.GetFullPath(Path.Combine(Application.dataPath, "..", "steam_appid.txt"));
#endif
        }

        public string GetStoredSteamAppID() {
            try {
                string appIdFilePath = GetSteamAppIdFilePath();
                return File.Exists(appIdFilePath) ? File.ReadAllText(appIdFilePath).Trim() : string.Empty;
            } catch (Exception ex) {
                Debug.LogError($"[SteamAppIdUpdater] Failed to read steam_appid.txt: {ex}");
                return string.Empty;
            }
        }

        public void UnhookFromSteam() {
            ShutdownSteam();
            onSteamUnhooked?.Invoke();
            if (restartRequired)
                onSteamHook?.Invoke(false, "Steam could not shut down cleanly. Restart the manager (or Unity Editor).");
        }

        private void ShutdownSteam() {
            if (!initialized)
                return;

            initialized = false;
            ActiveAppID = 0;
            shutdownRequested = false;

            try {
                steamShutdownCallback?.Dispose();
            } catch (Exception error) {
                Debug.LogException(error);
            } finally {
                steamShutdownCallback = null;
                try {
                    SteamAPI.Shutdown();
                } catch (Exception error) {
                    // Do not attempt to open another app on an uncertain native context.
                    restartRequired = true;
                    Debug.LogException(error);
                }
            }
        }

        private bool IsExpectedApp(uint appID) {
            return initialized && !shutdownRequested && !restartRequired &&
                   appID != 0 && appID == ActiveAppID && SteamUtils.GetAppID().m_AppId == appID;
        }

        public void DeleteSaveFile(string fileName, uint appID) {
            bool success = false;

            try {
                if (!string.IsNullOrEmpty(fileName) && IsExpectedApp(appID))
                    success = SteamRemoteStorage.FileDelete(fileName);
            } catch (Exception error) {
                Debug.LogException(error);
            }

            if (!success)
                Debug.LogWarning($"[SteamController] Failed to delete '{fileName}' for AppID {appID}.");

            onSaveFileDeleted?.Invoke(success);
        }

        public string[] GetCloudSaveFiles() {
            try {
                if (!IsExpectedApp(ActiveAppID))
                    return Array.Empty<string>();

                int fileCount = SteamRemoteStorage.GetFileCount();
                if (fileCount <= 0)
                    return Array.Empty<string>();

                List<string> fileNames = new List<string>(fileCount);
                for (int i = 0; i < fileCount; i++) {
                    string fileName = SteamRemoteStorage.GetFileNameAndSize(i, out int fileSize);
                    if (!string.IsNullOrEmpty(fileName) && fileSize >= 0)
                        fileNames.Add(fileName);
                }

                return fileNames.ToArray();
            } catch (Exception error) {
                Debug.LogException(error);
                return Array.Empty<string>();
            }
        }
    }
}
