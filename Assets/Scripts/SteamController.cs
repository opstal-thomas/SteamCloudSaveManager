using Steamworks;
using System;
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

        private bool initialized = false;

        public delegate void SteamHook(bool success, string error);
        public SteamHook onSteamHook;

        public delegate void SteamUnhooked();
        public SteamUnhooked onSteamUnhooked;

        public delegate void SaveFileDeleted(bool success);
        public SaveFileDeleted onSaveFileDeleted;

        private void Update() {
            if (!initialized)
                return;

            SteamAPI.RunCallbacks();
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

            string errorMessage = string.Empty;

            try {
                File.WriteAllText(GetSteamAppIdFilePath(), appID.ToString(CultureInfo.InvariantCulture));

                // This is a standalone utility, not the Steam game being managed.
                // RestartAppIfNecessary could launch the selected game instead.
                ESteamAPIInitResult result = SteamAPI.InitEx(out errorMessage);
                if (result == ESteamAPIInitResult.k_ESteamAPIInitResult_OK) {
                    initialized = true;

                    // Steam may retain a previous AppID in the current process.
                    // Never allow save operations against an unexpected application.
                    uint actualAppID = SteamUtils.GetAppID().m_AppId;
                    if (actualAppID != appID) {
                        errorMessage = $"Steam initialized for AppID {actualAppID} instead of {appID}. Restart the manager (or Unity Editor) before trying again.";
                        ShutdownSteam();
                    } else {
                        errorMessage = string.Empty;
                    }
                } else if (string.IsNullOrEmpty(errorMessage)) {
                    errorMessage = $"Steam initialization failed ({result}).";
                }
            } catch (Exception error) {
                ShutdownSteam();
                errorMessage = error.Message;
            }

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
        }

        private void ShutdownSteam() {
            if (!initialized)
                return;

            initialized = false;
            try {
                SteamAPI.Shutdown();
            } catch (Exception error) {
                Debug.LogException(error);
            }
        }

        public void DeleteSaveFile(string fileName) {
            bool success = initialized && !string.IsNullOrEmpty(fileName) && SteamRemoteStorage.FileDelete(fileName);
            onSaveFileDeleted?.Invoke(success);
        }

        public string[] GetCloudSaveFiles() {
            if (!initialized)
                return Array.Empty<string>();

            int fileCount = SteamRemoteStorage.GetFileCount();
            string[] fileNames = new string[fileCount];
            for (int i = 0; i < fileCount; i++)
                fileNames[i] = SteamRemoteStorage.GetFileNameAndSize(i, out _);

            return fileNames;
        }
    }
}
