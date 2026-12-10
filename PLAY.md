# How to Play SnowboardAnywhere (Unity build)

The short version for riders. No coding and nothing to install. This is the native Unity game; the browser version's guide is [PLAY.md in the TS repo](https://github.com/drewkeriazes-personal/SnowboardAnywhere/blob/main/PLAY.md).

> **Port in progress.** The Unity game is still being built (EPIC-19). Until the main menu and the resort list are ported, a release opens on an empty sky, and resorts come from a `packs` folder you copy in (see **Resorts** below).

## Windows

Windows 10 or 11, 64-bit. You need about 1 GB of free space.

1. Open the downloads page (https://github.com/drewkeriazes/releases) and, under **Unity version**, download **SnowboardAnywhere-win.zip**.
2. Right-click the downloaded zip > **Extract All** > **Extract**.
3. Open the folder it made (`SnowboardAnywhere-win`) and double-click **SnowboardAnywhere.exe**.
4. If Windows says **"Windows protected your PC"**: click **More info**, then **Run anyway**. The game isn't code-signed yet, so Windows warns about it once.

The game opens full screen. **Alt+F4 quits.**

**Updating:** download the newest zip and extract it. Move the `packs` folder from your old `SnowboardAnywhere-win` folder into the new one, so you don't copy your resorts again.

## Mac

For Macs with Apple Silicon (M1 or newer: Apple menu > About This Mac says "Chip Apple M..."). Intel Macs are not supported.

1. Download **SnowboardAnywhere-mac.zip** from the same downloads page (https://github.com/drewkeriazes/releases, **Unity version**).
2. Double-click the zip (in Downloads). It makes a folder, `SnowboardAnywhere-mac`, holding **SnowboardAnywhere** (the app).
3. Clear the download block once, so macOS opens the app where it is (and finds the `packs` folder beside it): open **Terminal**, type `xattr -dr com.apple.quarantine ` (with the space at the end), drag the `SnowboardAnywhere-mac` folder onto the Terminal window, and press Enter.
4. Double-click **SnowboardAnywhere**. **Cmd+Q quits.**

No Terminal? Double-click **SnowboardAnywhere**, click **Done** on the box that says Apple could not verify it, then open **System Settings** > **Privacy & Security**, scroll to **"SnowboardAnywhere" was blocked** and click **Open Anyway**, enter your password, and double-click it again. That works too, but until you drag the app out of the folder and back in with Finder, macOS runs it from a hidden copy that can't see the `packs` folder.

**Updating:** the same as the first time, with the new zip; move your `packs` folder into the new `SnowboardAnywhere-mac` folder.

## Resorts

Resorts are not in the zip (Vail alone is about 300 MB). Until the **Change resort** list is ported (it will download them for you), get a resort from Drew (a folder like `vail` holding `meta.json`) and put it in a folder named `packs` beside the game:

- Windows: `SnowboardAnywhere-win\packs\vail\meta.json`
- Mac: `SnowboardAnywhere-mac/packs/vail/meta.json`

Or start the game with `-packs <a folder of packs>` (Windows: in a shortcut's Target, after the exe's path).

## Basic controls

The same as the browser game: [README > Controls](README.md#controls). Plug in a PlayStation or Xbox controller before starting the game.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| "Windows protected your PC" | Click **More info**, then **Run anyway**. |
| The game won't start from inside the zip | Extract it first (right-click > **Extract All**), then open the exe in the extracted folder. |
| "SnowboardAnywhere is damaged and can't be opened" (Mac) | The download block. Do step 3 of the Mac steps (the `xattr` line), then open it again. |
| "Apple could not verify SnowboardAnywhere" | Step 3 of the Mac steps, or **Open Anyway** (above). |
| The resort doesn't load | Check the path: the `packs` folder sits beside `SnowboardAnywhere.exe` (or the Mac app) and holds `vail/meta.json`, not `vail/vail/meta.json`. On a Mac, do step 3. |
| Something else | Send Drew the log: Windows `%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\Player.log`, Mac `~/Library/Logs/SnowboardAnywhere/SnowboardAnywhere/Player.log`. |
