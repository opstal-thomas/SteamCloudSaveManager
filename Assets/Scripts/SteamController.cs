using Steamworks;
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Runtime.InteropServices;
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
                SteamClient.RunCallbacks();
            } catch (Exception error) {
                Debug.LogException(error);
                HandleSteamShutdown("The Steam connection was lost. " + error.Message);
                return;
            }

            // Facepunch cleans up its own interfaces on Steam shutdown.
            // Update the UI only after the callback pump has returned.
            if (shutdownRequested || !SteamClient.IsValid)
                HandleSteamShutdown("Steam is shutting down. Start Steam and reconnect.");
        }

        private void OnSteamShutdown() {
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

            string errorMessage = string.Empty;

            try {
                if (SteamClient.IsValid) {
                    onSteamHook?.Invoke(false, "Steam is already initialized. Restart the manager (or Unity Editor).");
                    return;
                }

                // Keep the selected AppID on disk for the next launch.
                File.WriteAllText(GetSteamAppIdFilePath(), appID.ToString(CultureInfo.InvariantCulture));

                // Facepunch sets SteamAppId and SteamGameId itself.
                // Pump callbacks on Unity's main thread.
                SteamClient.Init(appID, asyncCallbacks: false);

                if (!SteamClient.IsValid)
                    throw new InvalidOperationException("Steam initialization failed.");

                // SteamClient.AppId is assigned from the Init argument.
                // Query the actual native context before exposing destructive operations.
                uint actualAppID = GetNativeAppID();
                if (actualAppID != appID)
                    throw new InvalidOperationException($"Steam initialized for AppID {actualAppID} instead of {appID}. Restart the manager (or Unity Editor) before trying again.");

                ActiveAppID = actualAppID;
                SteamUtils.OnSteamShutdown += OnSteamShutdown;
                initialized = true;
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
            initialized = false;
            ActiveAppID = 0;
            shutdownRequested = false;

            SteamUtils.OnSteamShutdown -= OnSteamShutdown;

            try {
                if (SteamClient.IsValid)
                    SteamClient.Shutdown();
            } catch (Exception error) {
                Debug.LogException(error);
            }
        }

        private bool IsExpectedApp(uint appID) {
            return initialized && !shutdownRequested && SteamClient.IsValid &&
                   appID != 0 && appID == ActiveAppID && GetNativeAppID() == appID;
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

                List<string> fileNames = new List<string>();
                foreach (string fileName in SteamRemoteStorage.Files) {
                    if (!string.IsNullOrEmpty(fileName))
                        fileNames.Add(fileName);
                }

                return fileNames.ToArray();
            } catch (Exception error) {
                Debug.LogException(error);
                return Array.Empty<string>();
            }
        }

        // Facepunch 2.5.2 exposes ISteamUtils.GetAppID internally only.
        // Match the native flat API and library names used by the pinned release.
#if UNITY_EDITOR_WIN || (!UNITY_EDITOR && UNITY_STANDALONE_WIN)
        [DllImport("steam_api64", EntryPoint = "SteamAPI_SteamUtils_v010", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr GetSteamUtils64();

        [DllImport("steam_api64", EntryPoint = "SteamAPI_ISteamUtils_GetAppID", CallingConvention = CallingConvention.Cdecl)]
        private static extern uint GetAppID64(IntPtr self);

        [DllImport("steam_api", EntryPoint = "SteamAPI_SteamUtils_v010", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr GetSteamUtils32();

        [DllImport("steam_api", EntryPoint = "SteamAPI_ISteamUtils_GetAppID", CallingConvention = CallingConvention.Cdecl)]
        private static extern uint GetAppID32(IntPtr self);

        private static uint GetNativeAppID() {
            bool is64Bit = IntPtr.Size == 8;
            IntPtr steamUtils = is64Bit ? GetSteamUtils64() : GetSteamUtils32();
            if (steamUtils == IntPtr.Zero)
                return 0;

            return is64Bit ? GetAppID64(steamUtils) : GetAppID32(steamUtils);
        }
#else
        [DllImport("libsteam_api", EntryPoint = "SteamAPI_SteamUtils_v010", CallingConvention = CallingConvention.Cdecl)]
        private static extern IntPtr GetSteamUtils();

        [DllImport("libsteam_api", EntryPoint = "SteamAPI_ISteamUtils_GetAppID", CallingConvention = CallingConvention.Cdecl)]
        private static extern uint GetAppID(IntPtr self);

        private static uint GetNativeAppID() {
            IntPtr steamUtils = GetSteamUtils();
            return steamUtils == IntPtr.Zero ? 0 : GetAppID(steamUtils);
        }
#endif
    }
}
