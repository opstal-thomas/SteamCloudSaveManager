using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TMG {
    /// <summary>
    /// <see cref="SaveFileEntry"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public class SaveFileEntry : MonoBehaviour {
        [SerializeField] private Button deleteButton;
        [SerializeField] private TextMeshProUGUI fileNameDisplay;

        private SteamController steamController;
        private string fileName;
        private uint appID;
        private int sessionID;

        public void SetupEntry(string file, SteamController sController) {
            steamController = sController;
            fileName = file;
            appID = steamController.ActiveAppID;
            sessionID = steamController.SessionID;
            steamController.onBusyChanged += OnBusyChanged;
            OnBusyChanged(steamController.IsBusy);
            fileNameDisplay.richText = false;
            fileNameDisplay.text = file;
            deleteButton.onClick.AddListener(RemoveFile);
        }

        private void OnBusyChanged(bool busy) {
            deleteButton.interactable = !busy;
        }

        private void OnDestroy() {
            if (steamController != null)
                steamController.onBusyChanged -= OnBusyChanged;
            if (deleteButton != null)
                deleteButton.onClick.RemoveListener(RemoveFile);
        }

        private void RemoveFile() {
            steamController.DeleteSaveFile(fileName, appID, sessionID);
        }
    }
}
