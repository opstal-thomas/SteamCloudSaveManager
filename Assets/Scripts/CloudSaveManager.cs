using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TMG {
    /// <summary>
    /// <see cref="CloudSaveManager"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public class CloudSaveManager : MonoBehaviour {

        [SerializeField] private SteamController steamController;
        [SerializeField] private GameObject managementPanel;
        [SerializeField] private GameObject saveGameEntry;
        [SerializeField] private GameObject noSaveFilesEntry;
        [SerializeField] private RectTransform contentPanel;
        [SerializeField] private Button unhookFromSteamButton;
        [SerializeField] private Button refreshButton;

        private GameObject errorEntry;

        private void Start() {
            steamController.onSteamHook += OnSteamHooked;
            steamController.onSteamUnhooked += OnSteamUnhooked;
            steamController.onSaveFileDeleted += OnSaveFileDeleted;
            steamController.onBusyChanged += OnBusyChanged;
            unhookFromSteamButton.onClick.AddListener(steamController.UnhookFromSteam);
            refreshButton.onClick.AddListener(DrawSaveFiles);
        }

        private void OnDestroy() {
            steamController.onSteamHook -= OnSteamHooked;
            steamController.onSteamUnhooked -= OnSteamUnhooked;
            steamController.onSaveFileDeleted -= OnSaveFileDeleted;
            steamController.onBusyChanged -= OnBusyChanged;
            unhookFromSteamButton.onClick.RemoveAllListeners();
            refreshButton.onClick.RemoveAllListeners();
        }

        private void OnBusyChanged(bool busy) {
            refreshButton.interactable = !busy;
            unhookFromSteamButton.interactable = !busy;
        }

        private void OnSaveFileDeleted(bool success) {
            if (success) {
                DrawSaveFiles();
            } else if (steamController.ActiveAppID != 0 && !string.IsNullOrEmpty(steamController.LastDeleteError)) {
                if (errorEntry != null) {
                    errorEntry.SetActive(false);
                    Destroy(errorEntry);
                }
                errorEntry = Instantiate(noSaveFilesEntry, contentPanel);
                errorEntry.transform.SetAsFirstSibling();
                TMP_Text message = errorEntry.GetComponentInChildren<TMP_Text>();
                if (message != null) {
                    message.richText = false;
                    message.text = steamController.LastDeleteError;
                } else {
                    errorEntry.SetActive(false);
                    Destroy(errorEntry);
                    errorEntry = null;
                }
            }
        }

        private void OnSteamHooked(bool success, string error) {
            if (success) {
                managementPanel.SetActive(true);
                DrawSaveFiles();
            }
        }

        private void OnSteamUnhooked() {
            managementPanel.SetActive(false);
            ClearSaveFiles();
        }

        private void ClearSaveFiles() {
            errorEntry = null;
            for (int i = 0; i < contentPanel.childCount; i++) {
                GameObject entry = contentPanel.GetChild(i).gameObject;
                entry.SetActive(false);
                Destroy(entry);
            }
        }

        private async void DrawSaveFiles() {
            if (steamController.IsBusy || steamController.ActiveAppID == 0)
                return;

            int sessionID = steamController.SessionID;
            ClearSaveFiles();

            string[] saveFiles = await steamController.GetCloudSaveFilesAsync();
            if (this == null || saveFiles == null || steamController.ActiveAppID == 0 || sessionID != steamController.SessionID)
                return;

            foreach (string file in saveFiles) {
                GameObject entry = Instantiate(saveGameEntry, contentPanel);
                entry.GetComponent<SaveFileEntry>().SetupEntry(file, steamController);
            }

            if (saveFiles.Length == 0)
                Instantiate(noSaveFilesEntry, contentPanel);

        }
    }
}
