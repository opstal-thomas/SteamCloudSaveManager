# Steam Cloud Save Manager

A simple Unity application that allows you to remove save files from supported steam games.

I will be looking into more functionality in the future but this is all i needed for the time being.


Created because Steam does not have this functionality within steam itself.

Note: Not all steam games use the steam API to manage cloud saves. This application only supports games that use the Cloud Save API that steam provides with it's SDK.

This project uses [Steamworks.NET 2025.165.0](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2025.165.0) (Steamworks SDK 1.65), installed via Unity Package Manager. Open the project with Unity 6000.0.32f1 and allow Unity to resolve the pinned Git dependency (Git must be installed).

Run the Steam client under the same OS user before connecting. For Windows/Linux standalone builds, launch the manager with its executable directory as the working directory so Steam can find the generated `steam_appid.txt`. If Steam retains a previous AppID when switching games, restart the manager (or Unity Editor) and reconnect. Only delete files you intend to remove; test with disposable cloud saves.

Simple usages guide: https://github.com/opstal-thomas/SteamCloudSaveManager/wiki
