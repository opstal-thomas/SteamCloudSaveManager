using System;
using System.Globalization;
using System.IO;
using System.Threading.Tasks;
using UnityEngine;

namespace TMG {
    /// <summary>
    /// <see cref="SteamController"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public class SteamController : MonoBehaviour {
        private const string STORED_APP_ID_KEY = "SteamCloudSaveManager.AppID";
        private const int QUIT_TIMEOUT_MS = 6000;

        private SteamWorkerClient worker;
        private bool destroyed;

        public uint ActiveAppID { get; private set; }
        public int SessionID { get; private set; }
        public bool IsBusy { get; private set; }
        public string LastDeleteError { get; private set; }

        public delegate void SteamHook(bool success, string error);
        public SteamHook onSteamHook;

        public delegate void SteamUnhooked();
        public SteamUnhooked onSteamUnhooked;

        public delegate void SaveFileDeleted(bool success);
        public SaveFileDeleted onSaveFileDeleted;

        public event Action<bool> onBusyChanged;

        private void Update() {
            if (!destroyed && !IsBusy && ActiveAppID != 0 && worker != null && worker.HasExited)
                HandleWorkerExit();
        }

        private async void HandleWorkerExit() {
            SetBusy(true);
            try {
                await DisconnectAsync("The Steam worker exited. Reconnect to continue.");
            } finally {
                SetBusy(false);
            }
        }

        private void OnDestroy() {
            destroyed = true;
            ActiveAppID = 0;
            if (worker == null)
                return;

            try {
                Task<bool> stopped = worker.StopAsync();
                if (!stopped.Wait(QUIT_TIMEOUT_MS) || !stopped.Result)
                    Debug.LogWarning("[SteamController] The Steam worker did not exit within the quit timeout.");
            } catch (Exception error) {
                Debug.LogException(error);
            }
        }

        public async void HookToSteam(uint appID) {
            if (destroyed || IsBusy || ActiveAppID != 0)
                return;

            if (appID == 0) {
                onSteamHook?.Invoke(false, "Please enter a valid AppID.");
                return;
            }

            SetBusy(true);
            string errorMessage = string.Empty;
            bool success = false;
            try {
                // Never start a second worker before the old process has exited.
                if (worker != null && !await StopWorkerAsync())
                    throw new InvalidOperationException("The previous Steam worker could not exit. Close it before reconnecting.");
                if (destroyed)
                    return;

                worker = new SteamWorkerClient(appID);
                await worker.StartAsync(GetWorkerPath());
                if (destroyed)
                    return;

                ActiveAppID = appID;
                SessionID++;
                success = true;
                try {
                    PlayerPrefs.SetString(STORED_APP_ID_KEY, appID.ToString(CultureInfo.InvariantCulture));
                    PlayerPrefs.Save();
                } catch (Exception error) {
                    Debug.LogException(error);
                }
            } catch (Exception error) {
                if (!destroyed) {
                    errorMessage = error.Message;
                    if (!await StopWorkerAsync())
                        errorMessage += " The worker could not exit. Close it before reconnecting.";
                }
            } finally {
                SetBusy(false);
            }

            if (!destroyed)
                onSteamHook?.Invoke(success, errorMessage);
        }

        public string GetStoredSteamAppID() {
            if (PlayerPrefs.HasKey(STORED_APP_ID_KEY))
                return PlayerPrefs.GetString(STORED_APP_ID_KEY);

            // Migrate the previous manager preference without using it as a Steam context.
            try {
                string legacyPath = Path.Combine(Application.dataPath, "..", "steam_appid.txt");
                return File.Exists(legacyPath) ? File.ReadAllText(legacyPath).Trim() : string.Empty;
            } catch (Exception error) {
                Debug.LogException(error);
                return string.Empty;
            }
        }

        private static string GetWorkerPath() {
            string rid;
            string executable;
            switch (Application.platform) {
                case RuntimePlatform.WindowsEditor:
                case RuntimePlatform.WindowsPlayer:
                    rid = "win-x64";
                    executable = "SteamCloudWorker.exe";
                    break;
                case RuntimePlatform.LinuxEditor:
                case RuntimePlatform.LinuxPlayer:
                    rid = "linux-x64";
                    executable = "SteamCloudWorker";
                    break;
                default:
                    throw new PlatformNotSupportedException("The Steam worker supports Windows and Linux x64.");
            }

            string root = Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
#if UNITY_EDITOR
            return Path.Combine(root, "SteamCloudWorker", "publish", rid, executable);
#else
            return Path.Combine(root, "SteamCloudWorker", executable);
#endif
        }

        public async void UnhookFromSteam() {
            if (destroyed || IsBusy)
                return;

            SetBusy(true);
            try {
                await DisconnectAsync(null);
            } finally {
                SetBusy(false);
            }
        }

        private async Task<bool> StopWorkerAsync() {
            ActiveAppID = 0;
            SteamWorkerClient current = worker;
            if (current == null)
                return true;

            try {
                bool exited = await current.StopAsync();
                if (exited && worker == current)
                    worker = null;
                return exited;
            } catch (Exception error) {
                Debug.LogException(error);
                return false;
            }
        }

        private async Task DisconnectAsync(string error) {
            if (!await StopWorkerAsync())
                error = (string.IsNullOrEmpty(error) ? string.Empty : error + " ") + "The Steam worker could not exit. Close it before reconnecting.";

            if (destroyed)
                return;

            onSteamUnhooked?.Invoke();
            if (!string.IsNullOrEmpty(error))
                onSteamHook?.Invoke(false, error);
        }

        private void SetBusy(bool busy) {
            if (destroyed)
                return;
            IsBusy = busy;
            onBusyChanged?.Invoke(busy);
        }

        public async void DeleteSaveFile(string fileName, uint appID, int sessionID) {
            if (destroyed || IsBusy || worker == null || appID == 0 || appID != ActiveAppID || sessionID != SessionID || string.IsNullOrEmpty(fileName))
                return;

            bool success = false;
            LastDeleteError = string.Empty;
            SetBusy(true);
            try {
                SteamWorkerResponse response = await worker.RequestAsync("DeleteFile", fileName);
                success = response.success;
                if (!success && !destroyed) {
                    LastDeleteError = string.IsNullOrEmpty(response.error) ? "Steam could not delete the save file." : response.error;
                    Debug.LogWarning("[SteamController] " + LastDeleteError);
                }
            } catch (Exception error) {
                if (!destroyed)
                    await DisconnectAsync("The delete result could not be confirmed. Reconnect and refresh the file list before retrying. " + error.Message);
            } finally {
                SetBusy(false);
            }

            if (!destroyed)
                onSaveFileDeleted?.Invoke(success);
        }

        public async Task<string[]> GetCloudSaveFilesAsync() {
            if (destroyed || IsBusy || ActiveAppID == 0 || worker == null)
                return null;

            SetBusy(true);
            try {
                SteamWorkerResponse response = await worker.RequestAsync("ListFiles");
                if (!response.success || response.files == null)
                    throw new InvalidOperationException(response.error ?? "Steam could not list the saves.");
                return destroyed ? null : response.files;
            } catch (Exception error) {
                if (!destroyed)
                    await DisconnectAsync("Could not retrieve cloud saves. " + error.Message);
                return null;
            } finally {
                SetBusy(false);
            }
        }
    }
}
