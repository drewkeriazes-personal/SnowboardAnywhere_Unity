SnowboardAnywhere {version} (Unity build, from commit {commit})
=================================================================

Nothing to install. The full guide with screenshots and fixes: PLAY.md in the game's repo.

Windows (10 or 11, 64-bit)
  1. Right-click the zip > Extract All > Extract.
  2. Extract All makes a folder named SnowboardAnywhere-Unity-{version}-win with a second folder of the same name
     inside it. The game is the SnowboardAnywhere.exe in the inner folder, beside this file and UnityPlayer.dll:
     double-click it. Any other SnowboardAnywhere.exe is not this game (the browser version has one too).
  3. "Windows protected your PC": click More info, then Run anyway (the game is not code-signed yet).
  Quit: Alt+F4.

Mac (Apple Silicon: M1 or newer)
  1. Double-click the zip in Finder. It makes a folder, SnowboardAnywhere-Unity-{version}-mac.
  2. Open it and double-click SnowboardAnywhere. macOS blocks it the first time (not signed by an Apple developer):
     click Done, then System Settings > Privacy & Security > "SnowboardAnywhere" was blocked > Open Anyway.
     Or in Terminal: xattr -dr com.apple.quarantine (then a space, drag this folder onto the window, press Enter).
  Quit: Cmd+Q.

Updates
  The game updates itself when you open it. Your resorts, settings, best times and own files stay.

Resorts
  Resorts are not in the zip. The first start shows "No resorts yet" with the list: pick one (Vail is about 300 MB) and
  it downloads, then opens. This needs an internet connection. More resorts: Change resort on the main menu. They are
  kept in your user folder, so a newer version of the game finds them.
  No internet: copy a resort folder into a folder named packs beside the game, so that
  packs\vail\meta.json exists beside SnowboardAnywhere.exe (Windows) or beside the SnowboardAnywhere app (Mac),
  or start the game with -packs <folder of packs>. On a Mac the packs folder needs the xattr line above.
