# Steam Cloud Save Manager

A simple Unity application that allows you to remove save files from supported Steam games.

Not all Steam games use the Steam Cloud API. This application supports games whose saves are accessible through the Steam Remote Storage API. File deletion removes the local Steam Remote Storage file and requests propagation of the deletion to the cloud.

## Setup

This project uses [Facepunch.Steamworks 2.5.2](https://github.com/Facepunch/Facepunch.Steamworks/releases/tag/2.5.2).

Before opening Unity 6000.0.32f1, install the pinned official Unity release:

```sh
python3 Tools/install_facepunch.py
```

On Windows use `py -3 Tools/install_facepunch.py`. Python 3.9+ is required. You can also download the official release archive separately and pass `--archive PATH` to the installer. It verifies the SHA-256 digest and extracts the release Unity binaries and their original plugin import metadata, adjusting the managed POSIX editor selector on Linux. Re-run it when switching between macOS and Linux editor hosts. The generated dependency directory is ignored by Git; Steamworks.NET is no longer installed via UPM.

Run the Steam client under the same OS user before connecting. The manager initializes Facepunch with the selected AppID and manually pumps callbacks on Unity's main thread. The actual native AppID is checked before enumerating or deleting files.

Switching AppIDs without restarting is attempted using Facepunch's shutdown and initialization APIs, but is not guaranteed by Valve's native Steamworks SDK. If Steam reports the wrong AppID or initialization fails after switching, restart the manager (or Unity Editor). Test with disposable cloud saves.

Simple usage guide: https://github.com/opstal-thomas/SteamCloudSaveManager/wiki
