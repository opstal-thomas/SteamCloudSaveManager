# Steam Cloud Save Manager

A Unity application that allows you to remove save files from supported Steam games.

The application supports games whose saves are accessible using Steam Remote Storage. Deletion removes the local Steam Remote Storage file and requests propagation to Steam Cloud. A successful response is not proof that the server-side synchronization has completed. Games that use only Steam Auto-Cloud or other save systems may not expose their saves through this interface.

## Setup

Unity 6000.0.32f1, Git, and the .NET 10 SDK are required to develop and build the project. The installed application does not require the .NET SDK or a separate .NET runtime.

The standalone C# worker uses [Steamworks.NET 2025.165.0](https://github.com/rlabrecque/Steamworks.NET/releases/tag/2025.165.0) (Steamworks SDK 1.65), pinned to commit `ea51b029a5dbcb47a99d3c1fac930b811672ed32`. Unity no longer depends on the Steamworks.NET UPM package.

If you installed the intermediate Facepunch version, close Unity and remove `Assets/Facepunch.Steamworks/` and `Assets/Facepunch.Steamworks.meta`.

From the repository root, clone the pinned dependency once:

```sh
git clone --depth 1 --branch 2025.165.0 https://github.com/rlabrecque/Steamworks.NET.git SteamCloudWorker/.steamworks
```

Publish the worker for the platform you want to run the manager on:

**Windows x64:**

```sh
dotnet publish SteamCloudWorker/SteamCloudWorker.csproj -c Release -r win-x64 --self-contained true -o SteamCloudWorker/publish/win-x64
```

**Linux x64:**

```sh
dotnet publish SteamCloudWorker/SteamCloudWorker.csproj -c Release -r linux-x64 --self-contained true -o SteamCloudWorker/publish/linux-x64
```

Re-run the relevant publish command after worker code changes. Alternatively, extract the corresponding GitHub Actions worker artifact into the same publish directory (Linux: extract the contained tar.gz). Keep the entire published directory, including the native Steam library and .NET runtime files.

Open Unity and enter Play Mode. The editor uses the worker for its **host OS**. Unity's build processor checks the worker for the **target OS** and packages its complete publish directory next to the game executable as `SteamCloudWorker/`. Distribute that directory with the manager build. If you cross-build or extract a Linux build on Windows, restore the execute permission on Linux:

```sh
chmod +x SteamCloudWorker/SteamCloudWorker
```

Windows and Linux x64 are the supported worker targets.

## Switching games

Run Steam under the same OS user, log in, enable Steam Cloud, and close the selected game before managing its saves.

1. Enter an AppID and connect. Unity starts one background worker with process-local `SteamAppId` and `SteamGameId` variables and a private temporary directory containing `steam_appid.txt`. The app's own last selected AppID is saved separately using PlayerPrefs.
2. The worker initializes Steam exactly once, checks the native AppID and active Steam account, and sends a handshake. Only then does Unity enable save management.
3. Refresh and delete requests reuse the same worker. Each request and response is correlated with the AppID and Steam account; the worker independently verifies the live native Steam context before operations. Deletes are blocked when Steam Cloud is disabled for the application or account.
4. Disconnect to select another AppID. Closing the pipe asks the worker to finish its current operation and shut down Steam. If it does not exit within the grace period, the manager terminates it and waits for its exit. A new worker cannot start unless the old worker has exited.
5. The manager remains open. Steamworks never needs to change AppID within a running process.

Native calls and callback pumping are confined to the worker's main thread. JSON messages are exchanged asynchronously via stdin/stdout; diagnostic logs use stderr. One request at a time is allowed, and the UI disables conflicting operations while waiting. The manager will not automatically retry a timed-out deletion: reconnect and refresh first, because its outcome may be unknown.

Closing the manager or stopping Unity Play Mode cleans up the worker. EOF also normally shuts the worker down if the parent exits unexpectedly; a hang inside native Steam code may require terminating the worker. This architecture isolates the native process context, but does not bypass Steam's ownership, account, cloud configuration, or synchronization restrictions.

## Testing

The standalone test runner uses a fake Steam service, not the live Steam client:

```sh
dotnet run --project SteamCloudWorker.Tests/SteamCloudWorker.Tests.csproj -c Release
```

It exercises A → B → A switching, Unicode filenames, successful and failed deletions, initialization failure, wrong AppID/account requests, timeouts and process exit. The GitHub Actions workflow runs those tests and publishes the real worker for both platforms. This does not substitute for Unity or live Steam testing.

For live validation, use two owned games with distinct, disposable cloud saves. Connect to game A, disconnect, connect to game B, then switch back to A without closing the manager. Verify each file list before deleting anything. Also test invalid/unowned AppIDs, account changes, Steam shutdown/reconnect, quitting during an operation, disabled Steam Cloud, and server-side synchronization. Confirm that files are deleted only from the intended game/account.

Simple usage guide: https://github.com/opstal-thomas/SteamCloudSaveManager/wiki
