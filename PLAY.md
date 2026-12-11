# How to Play SnowboardAnywhere (Unity build)

The short version for riders. No coding and nothing to install. This is the native Unity game; the browser version's guide is [PLAY.md in the TS repo](https://github.com/drewkeriazes-personal/SnowboardAnywhere/blob/main/PLAY.md).

> **Port in progress.** The Unity game is still being built (EPIC-19), so parts of the browser game are not in it yet. It needs the internet the first time, to download a resort (see **Resorts** below).

## Windows

Windows 10 or 11, 64-bit. You need about 1 GB of free space (the game and one resort).

1. Open the downloads page (https://github.com/drewkeriazes/releases) and, under **Unity version**, download **SnowboardAnywhere-win.zip**.
2. Right-click the downloaded zip > **Extract All** > **Extract**.
3. Open the folder it made (`SnowboardAnywhere-win`) and double-click **SnowboardAnywhere.exe**.
4. If Windows says **"Windows protected your PC"**: click **More info**, then **Run anyway**. The game isn't code-signed, so Windows warns about it once.
5. The first time, the game opens on **No resorts yet**: pick a resort (Vail is selected; Enter, or click it). It downloads, then the main menu opens over it.

The game opens full screen. **Alt+F4 quits.**

**Updating:** download the newest zip, extract it and delete the old folder. Your resorts, settings and saves are in your user folder, not in the game's folder, so they stay.

## Mac

For Macs with Apple Silicon (M1 or newer: Apple menu > About This Mac says "Chip Apple M..."). Intel Macs are not supported.

1. Download **SnowboardAnywhere-mac.zip** from the same downloads page (https://github.com/drewkeriazes/releases, **Unity version**).
2. Double-click the zip (in Downloads). It makes a folder, `SnowboardAnywhere-mac`, holding **SnowboardAnywhere** (the app).
3. Clear the download block once: open **Terminal**, type `xattr -dr com.apple.quarantine ` (with the space at the end), drag the `SnowboardAnywhere-mac` folder onto the Terminal window, and press Enter.
4. Double-click **SnowboardAnywhere**. **Cmd+Q quits.**
5. The first time, the game opens on **No resorts yet**: pick a resort (Vail is selected; Enter, or click it). It downloads, then the main menu opens over it.

No Terminal? Double-click **SnowboardAnywhere**, click **Done** on the box that says Apple could not verify it, then open **System Settings** > **Privacy & Security**, scroll to **"SnowboardAnywhere" was blocked** and click **Open Anyway**, enter your password, and double-click it again. That works too. The game isn't signed by an Apple developer, so macOS asks once for each new version.

**Updating:** the same as the first time, with the new zip. Your resorts, settings and saves are in your user folder, so they stay.

## Resorts

Resorts are not in the zip (Vail alone is about 300 MB): the game downloads them. The first start lists them, and **Change resort** on the main menu lists them again, with **Download** beside each one you don't have and **Update** when a newer build of one is out. Each resort downloads once, into your user folder:

- Windows: `%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\packs`
- Mac: `~/Library/Application Support/SnowboardAnywhere/SnowboardAnywhere/packs`

Delete a resort's folder there to free its space.

**No internet on that computer?** Copy a resort's folder from a computer that has it (a folder like `vail` holding `meta.json`, from the path above) into a folder named `packs` beside the game: `SnowboardAnywhere-win\packs\vail\meta.json`, or `SnowboardAnywhere-mac/packs/vail/meta.json`. Or start the game with `-packs <a folder of packs>` (Windows: in a shortcut's Target, after the exe's path). On a Mac the `packs` folder beside the game is found only after step 3 of the Mac steps (the `xattr` line): without it macOS runs the app from a hidden copy.

## Basic controls

The same as the browser game: [README > Controls](README.md#controls). Plug in a PlayStation or Xbox controller before starting the game.

## Troubleshooting

| Problem | Fix |
| --- | --- |
| "Windows protected your PC" | Click **More info**, then **Run anyway**. |
| The game won't start from inside the zip | Extract it first (right-click > **Extract All**), then open the exe in the extracted folder. |
| "SnowboardAnywhere is damaged and can't be opened" (Mac) | The download block. Do step 3 of the Mac steps (the `xattr` line), then open it again. |
| "Apple could not verify SnowboardAnywhere" | Step 3 of the Mac steps, or **Open Anyway** (above). |
| "Could not reach the resort list" | The game can't get to github.com. Check the internet connection, then **Retry**. |
| "Download failed" beside a resort | Pick it again. If it keeps failing, check the free space on your disk (a resort is 40 to 300 MB). |
| A resort copied into `packs` doesn't show | Check the path: the `packs` folder sits beside `SnowboardAnywhere.exe` (or the Mac app) and holds `vail/meta.json`, not `vail/vail/meta.json`. On a Mac, do step 3. |
| Something else | Send Drew the log: Windows `%USERPROFILE%\AppData\LocalLow\SnowboardAnywhere\SnowboardAnywhere\Player.log`, Mac `~/Library/Logs/SnowboardAnywhere/SnowboardAnywhere/Player.log`. |
