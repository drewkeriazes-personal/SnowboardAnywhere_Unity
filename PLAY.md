# How to Play SnowboardAnywhere (Unity build)

The short version for riders. No coding and nothing to install. This is the native Unity game; the browser version's guide is [PLAY.md in the TS repo](https://github.com/drewkeriazes-personal/SnowboardAnywhere/blob/main/PLAY.md).

> **Port in progress.** The Unity game is still being built (EPIC-19). You can ride the resorts in free ride, time trials and Outrun; some things from the browser game are not in yet (you can't ride the lifts).

## Windows

Windows 10 or 11, 64-bit. You need about 1 GB of free space and, the first time, an internet connection.

1. Open the downloads page (https://github.com/drewkeriazes/releases) and, under **Unity version**, click **Windows**. The file is named `SnowboardAnywhere-Unity-<version>-win.zip`, for example `SnowboardAnywhere-Unity-0.2.2-win.zip`.
2. Right-click the downloaded zip > **Extract All** > **Extract**.
3. It makes a folder with the zip's name, with a second folder of the same name inside it. Open both, and double-click the **SnowboardAnywhere.exe** you find there, beside `UnityPlayer.dll` and `README.txt`.
4. If Windows says **"Windows protected your PC"**: click **More info**, then **Run anyway**. The game isn't code-signed yet, so Windows warns about it once.

The game opens full screen. The first time, it asks you to pick a resort to download (see **Resorts** below). **Alt+F4 quits.**

**Is it the right game?** The browser version's download also holds a `SnowboardAnywhere.exe`. The Unity game's folder has "Unity" and the version in its name and holds `UnityPlayer.dll`. If the game opens in your web browser, you started the browser version: look for the folder named `SnowboardAnywhere-Unity-<version>-win`.

**Updating:** download the newest zip, extract it and delete the old folder. Each version unpacks into its own folder, named with its version. Your resorts, settings and best times are kept in your user folder, not in the game's folder, so the new version finds them.

## Mac

For Macs with Apple Silicon (M1 or newer: Apple menu > About This Mac says "Chip Apple M..."). Intel Macs are not supported.

1. On the same downloads page (https://github.com/drewkeriazes/releases, **Unity version**), click **Mac (Apple Silicon)**. The file is named `SnowboardAnywhere-Unity-<version>-mac.zip`.
2. Double-click the zip (in Downloads). It makes a folder with the same name, `SnowboardAnywhere-Unity-<version>-mac`, holding **SnowboardAnywhere** (the app).
3. Clear the download block once: open **Terminal**, type `xattr -dr com.apple.quarantine ` (with the space at the end), drag that folder onto the Terminal window, and press Enter.
4. Double-click **SnowboardAnywhere**. The first time, it asks you to pick a resort to download (see **Resorts** below). **Cmd+Q quits.**

No Terminal? Double-click **SnowboardAnywhere**, click **Done** on the box that says Apple could not verify it, then open **System Settings** > **Privacy & Security**, scroll to **"SnowboardAnywhere" was blocked** and click **Open Anyway**, enter your password, and double-click it again.

**Updating:** the same as the first time, with the new zip. Your resorts, settings and best times are kept in your user folder, so the new version finds them.

## Resorts

Resorts are not in the zip (Vail alone is about 300 MB). The first time you start the game it shows **No resorts yet** with the list of resorts: pick one (Vail is a good first one) and it downloads, then opens when it is ready. This needs an internet connection; if the list can't be reached, check the connection and press **Retry**. Each resort downloads once and is kept in your user folder.

After that the game opens on the main menu of the last resort you rode. For another resort, pick **Change resort** on the main menu: one you don't have shows **Download** with its size.

No internet on that computer? Copy a resort folder from a computer that has it (a folder like `vail` holding `meta.json`) into a folder named `packs` beside the game, so that `packs\vail\meta.json` exists beside `SnowboardAnywhere.exe` (Windows) or beside the **SnowboardAnywhere** app (Mac). Or start the game with `-packs <a folder of packs>` (Windows: in a shortcut's Target, after the exe's path). On a Mac the `packs` folder is only found after step 3 of the Mac steps (the `xattr` line); without it macOS runs the app from a hidden copy.

## Basic controls

| Keyboard | Controller | What it does |
| --- | --- | --- |
| A / D | left stick | steer |
| W | R2 / RT | tuck (go faster) |
| S | L2 / LT | brake |
| Space (hold, let go) | Cross / A | jump |
| Shift | Square / X | carve hard, grab in the air |
| M | D-pad right | map (drop in anywhere) |
| C | D-pad up | change camera |
| R | | restart |
| Esc | Options / Start | pause and settings |

Plug in a PlayStation or Xbox controller before starting the game. **Controls** on the main menu shows every key and button and lets you change them. The browser game's full list is in the [README](README.md#controls); a few of its rows (riding a lift with E) are not in the Unity build yet.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| "Windows protected your PC" | Click **More info**, then **Run anyway**. |
| The game won't start from inside the zip | Extract it first (right-click > **Extract All**), then open the exe in the extracted folder. |
| "SnowboardAnywhere is damaged and can't be opened" (Mac) | The download block. Do step 3 of the Mac steps (the `xattr` line), then open it again. |
| "Apple could not verify SnowboardAnywhere" | Step 3 of the Mac steps, or **Open Anyway** (above). |
| "No resorts yet" shows no list, or a download stops | The game could not reach the resort list. Check the internet connection, then press **Retry** (or pick the resort again). |
| A resort you copied into `packs` doesn't show | Check the path: the `packs` folder sits beside `SnowboardAnywhere.exe` (or the Mac app) and holds `vail/meta.json`, not `vail/vail/meta.json`. On a Mac, do step 3. |
| Something else | Send Drew the log: Windows `%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\Player.log`, Mac `~/Library/Logs/SnowboardAnywhere/SnowboardAnywhere/Player.log`. |
