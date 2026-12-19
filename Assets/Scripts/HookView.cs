using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace TMG {
    /// <summary>
    /// <see cref="HookView"/>
    ///
    /// Author: Thomas van Opstal for Total Mayhem Games
    /// </summary>
    public class HookView : MonoBehaviour {

        [SerializeField] private GameObject initializePanel;
        [SerializeField] private SteamController steamController;
        [SerializeField] private TMP_InputField appIdInputfield;
        [SerializeField] private TextMeshProUGUI warningText;
        [SerializeField] private Button initializeButton;

        private void Start() {
            appIdInputfield.text = steamController.GetStoredSteamAppID();
            steamController.onSteamHook += OnSteamHooked;
            steamController.onSteamUnhooked += OnSteamUnhooked;
            steamController.onBusyChanged += OnBusyChanged;
            initializeButton.onClick.AddListener(HookToSteam);
        }

        private void OnDestroy() {
            steamController.onSteamHook -= OnSteamHooked;
            steamController.onSteamUnhooked -= OnSteamUnhooked;
            steamController.onBusyChanged -= OnBusyChanged;
            initializeButton.onClick.RemoveAllListeners();
        }
        
        private void OnBusyChanged(bool busy) {
            initializeButton.interactable = !busy;
            appIdInputfield.interactable = !busy;
        }

        private void OnSteamUnhooked() {
            warningText.text = string.Empty;
            initializePanel.SetActive(true);
        }

        private void OnSteamHooked(bool success, string error) {
            warningText.text = success ? string.Empty : "An error occurred. " + error;
            if (success)
                initializePanel.SetActive(false);
        }

        private void HookToSteam() {
            if (string.IsNullOrEmpty(appIdInputfield.text)) {
                warningText.text = "Please enter a valid appID";
                return;
            }

            if (uint.TryParse(appIdInputfield.text, out uint appID)) {
                steamController.HookToSteam(appID);
                return;
            }

            warningText.text = "Please enter a valid AppID";
        }
    }
}
