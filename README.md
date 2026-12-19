# Steam Cloud Save Manager

A simple Unity application that allows you to remove save files from supported Steam games.

Not all Steam games use the Steam Cloud API. This application supports games whose saves are accessible through the Steam Remote Storage API. File deletion removes the local Steam Remote Storage file and requests propagation of the deletion to the cloud.

## Setup

This project uses [Steamworks.NET 2025.165.0](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2025.165.0) (Steamworks SDK 1.65), installed via Unity Package Manager. Open the project with Unity 6000.0.32f1 and allow Unity to resolve the pinned Git dependency (Git must be installed).

If you previously installed the intermediate Facepunch dependency, close Unity and remove the generated `Assets/Facepunch.Steamworks/` directory and its `Assets/Facepunch.Steamworks.meta` file before reopening the project. Having both SDKs installed can produce conflicting assemblies and native plugins. No Python installer is needed.

## Switching games

Run the Steam client under the same OS user before connecting. For Windows/Linux standalone builds, launch the manager with its executable directory as the working directory so Steam can find the generated `steam_appid.txt`.

1. Enter the desired AppID and connect. The manager sets the process-local `SteamAppId` and `SteamGameId` environment variables as well as saving the selected ID to `steam_appid.txt`.
2. Disconnect before selecting another AppID. The previous callback is disposed and Steamworks.NET is shut down, then the new ID is used for initialization.
3. The manager checks the native AppID with `SteamUtils.GetAppID()` on connection and before listing or deleting files. A mismatch prevents save operations.

Valve does not guarantee AppID switching within an existing process. If Steam reports the wrong AppID or initialization or shutdown fails in a way that leaves the context incomplete, restart the manager (or Unity Editor).

## Testing

Use two owned games with distinct, disposable cloud saves. Connect to game A, disconnect, connect to game B, then switch back to A without closing the manager. Verify the file list against each game before testing deletion. Also test invalid/unowned AppIDs, retrying after a failed connection, and exiting/restarting Steam while connected. Confirm files are removed from the intended game only, including after cloud synchronization.

Simple usage guide: https://github.com/opstal-thomas/SteamCloudSaveManager/wiki
