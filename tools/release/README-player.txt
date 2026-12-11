SnowboardAnywhere {version} (Unity build, from commit {commit})
=================================================================

Nothing to install. The full guide with screenshots and fixes: PLAY.md in the game's repo.

Windows (10 or 11, 64-bit)
  1. Right-click the zip > Extract All > Extract.
  2. Open the SnowboardAnywhere-win folder and double-click SnowboardAnywhere.exe.
  3. "Windows protected your PC": click More info, then Run anyway (the game is not code-signed yet).
  Quit: Alt+F4.

Mac (Apple Silicon: M1 or newer)
  1. Double-click the zip in Finder. It makes a folder, SnowboardAnywhere-mac.
  2. Open it and double-click SnowboardAnywhere. macOS blocks it the first time (not signed by an Apple developer):
     click Done, then System Settings > Privacy & Security > "SnowboardAnywhere" was blocked > Open Anyway.
     Or in Terminal: xattr -dr com.apple.quarantine (then a space, drag this folder onto the window, press Enter).
  Quit: Cmd+Q.

Resorts
  Resorts are not in the zip: the game downloads them, so the first start needs the internet. It opens on
  "No resorts yet": pick one (Vail is selected) and it downloads, then the main menu opens. Change resort on the main
  menu gets more. They are kept in your user folder, so a new version of the game finds them again.
  No internet there? Copy a resort's folder into a folder named packs beside the game, so that
  (Windows) SnowboardAnywhere-win\packs\vail\meta.json or (Mac) SnowboardAnywhere-mac/packs/vail/meta.json exists.
