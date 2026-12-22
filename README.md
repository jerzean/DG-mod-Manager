# Dumpster Gang Mod Manager 0.2.2

A portable Windows manager for Dumpster Gang. Download mod ZIPs from Nexus Mods, then import them. No Nexus login, API key, subscription, or online service is required by the manager.

## Start

1. Extract the release ZIP to a writable folder and open `DumpsterGang-ModManager.exe`.
2. The manager searches your Steam libraries for Dumpster Gang (app 2870790). If needed, click **Browse** and select the game folder containing `RaccoonGame.exe`.
3. Close the game. Click **Install loader** once for a fresh UE4SS setup. This installs the bundled UE4SS 4.0.0 loader, Blueprint helpers and Dumpster Gang Mod API 0.1.0. Existing working loader files are kept; the manager does not replace an existing loader.
4. Use **Browse Nexus** to open the game's mod page. Select **Manual download** on the mod's file page.
5. Click **Import ZIP** or drag one ZIP onto the mod list. Review the names and replacement count, then confirm.
6. Select a mod to enable, disable or remove it. Use **Launch game** with Steam running.

The manager does not need to stay open while playing. Mods load when the game starts. The manager blocks changes while Dumpster Gang is running.

## Updating Six Players for game 1.0.2.1

The header reads the installed Steam build from the matching app 2870790 manifest. Build 27465015 is game 1.0.2.1. Earlier known builds remain labeled, and unknown builds remain untested. Missing or unrelated manifests show an unknown build.

1. Close the game. For a single Six Players 0.1.0 or 0.2.0 installation, click **Update Six Players**. Version 0.2.1 is bundled. A current installation does not offer the same update again.
2. If your only edit was changing MAX_PLAYERS, choose **Yes** to keep your limit or **No** to reset to six. Other limits remain experimental. The manager recognizes one to three digits and checks all other script bytes against the original. Back up and manually merge other changes.
3. The update replaces only main.lua and preserves disabled status. Use **Undo last change** immediately to restore it. Enable the mod if needed and check conflicts before hosting a new lobby.
4. For a fresh install, use **Import ZIP** with Six Players 0.2.1 after installing the loader. A normal ZIP import can replace edits.

Six Players 0.2.1 retains the fix for mismatched public slots and the separate MaxPlayers lobby setting, and adds game-mode/game-session and hook-availability diagnostics for game 1.0.2.1. Press F8 after hosting for diagnostics in UE4SS.log.

## Conflict detection

Use the **COMPATIBILITY** column and **Check conflicts** report to check known player-limit conflicts, literal Lua hook/hotkey overlaps, files a ZIP would replace, and optional author declarations of incompatible mods or shared assets. It previews the resulting enabled set before importing or enabling, and checks again before launching. Warnings require an explicit **Install anyway**, **Enable anyway**, or **Launch anyway** choice; Cancel is the default. Disable one of the listed mods to resolve a conflict, then refresh.

Shared hooks can be compatible, so they are warnings rather than automatic blocks. Disabled mods are excluded. **No flags\*** is not a compatibility guarantee. PAK/IoStore contents and compiled DLL behavior remain uninspected and are marked **Limited scan** unless a stronger warning applies. See [COMPATIBILITY.md](COMPATIBILITY.md) for limits and the optional `dgmm.json` author format.

To upgrade, close the old manager and run this version. Existing mods and backups are read directly from the same game folder; no migration is needed.

**Install mod API** separately adds/updates the bundled shared API for an existing UE4SS setup. The shared API is a dependency, not a toggleable gameplay mod; it does not appear as a mod row. The API is experimental and is only needed by mods that require it.

## Supported archives

| Contents | Installation |
| --- | --- |
| `ModName/Scripts/main.lua` and other files in that mod folder | `RaccoonGame/Binaries/Win64/ue4ss/Mods/ModName` |
| `ModName/dlls/main.dll` and other files in that mod folder | Same UE4SS Mods folder |
| Full `RaccoonGame/Binaries/Win64/ue4ss/Mods/...`, `ue4ss/Mods/...` or `Mods/...` layout | Recognized automatically, with an optional outer ZIP folder |
| `Mods/shared/LibraryName/...` or equivalent full game layout | Shared UE4SS library directory |
| Loose `.pak`, `.utoc` and `.ucas` files | `RaccoonGame/Content/Paks/~mods` |
| Files inside `~mods` or `LogicMods` | Preserve the folder and any subdirectories |

IoStore `.utoc` and `.ucas` companions must be present together with matching names. A `.pak` alone is also valid. Each PAK basename is one row; mods made of several differently named PAK files will have multiple rows and should be toggled together. Blueprint mods need the installed and enabled Blueprint loader helpers.

The previous DumpsterGang-SixPlayers-v0.1.0.zip and DumpsterGang-ModAPI-v0.1.0.zip are supported. Importing a mod ZIP ignores bundled loader DLLs, global UE4SS settings, and replacement `mods.txt` files. It updates only the imported mods' entries in your existing list. Explicit game/Mods layouts take precedence over documentation examples in the same ZIP.

ZIP only in this release. RAR, 7z, FOMOD installers, root-only `Scripts/main.lua` archives without a named mod folder, arbitrary game-file replacements and custom UE4SS mod paths are not supported. Repack a supported folder layout as a ZIP when necessary. Archive limits: 20,000 entries, 2 GB expanded total, 1 GB per file.

## Changes and recovery

- Updates merge the new files into the same named mod folder. Files absent from the update are retained, including existing settings. Supplied files replace matching files after confirmation, with backups. For a clean replacement, remove the old mod first, then import the update.
- Disabling a mod stores its files under `<game>/.dgmm/disabled`, outside the game's load folders. Enabling restores them. A disabled copy must be enabled or removed before an update.
- Uninstall removes the selected mod's files, including its settings. A backup remains.
- Each write operation saves a journal and prior file contents under `<game>/.dgmm/backups`. **Undo last change** reverses the most recent successful operation. Pressing it again reverses that undo; it is not a multi-step history browser.
- Undo stops if affected files were edited after that operation. This protects later user edits. Older backups remain on disk for manual recovery; `journal.json` maps numbered backup files to their original paths.
- Interrupted writes are restored when you next select/open that game folder. Keep `.dgmm` until recovery finishes. Do not run the game during a manager operation.
- Backups accumulate; the manager does not automatically purge them. After confirming that your setup works, you may archive old backup directories outside the game. Keep the backup named in `.dgmm/last.txt` if you want Undo to work, and never remove a backup named in `.dgmm/pending.txt`.
- The selected game folder is remembered locally in `%LOCALAPPDATA%/DumpsterGangModManager/game.txt`.

## Compatibility and limits

Windows 10/11 x64 with .NET Framework 4.8. No separate Python or .NET SDK installation is needed to run the app. Install in a game directory your Windows account can write to; access errors are reported without automatically requesting elevation.

A separate local copy of Steam build 27465015 loaded UE4SS and Six Players 0.2.1, registered all five hooks, and read back six in the game instance, lobby mode and online cache. Native constructor-argument checks observed MaxPlayers change to six while CurrentPlayers stayed unchanged; no online session was created. The manager's tests exercise upgrades from both 0.1.0 and 0.2.0, preserved custom limits, disabled installations, Undo, current-version detection, build recognition, ZIP import and conflict detection. Full interactive testing, online listings, six-player joining and mission travel remain unverified.

This release handles the standard `dwmapi.dll` + `ue4ss` layout. It stops for custom mod paths, a custom controlling list, or `mods.json`. A different or partially installed proxy DLL is left untouched. Use one mod manager at a time. Third-party launchers that disable UE4SS can prevent mods from loading.

Mods can execute code inside the game. Import files from authors you trust. The app rejects archive traversal, duplicate destinations, ZIP links and linked destination folders; it is not a malware scanner. The Windows executable is unsigned.

## Build from source

Run `powershell -ExecutionPolicy Bypass -File .\build.ps1` from the source folder on Windows with .NET Framework 4.8. This compiles and runs the filesystem and compatibility checks, then builds `dist/v0.2.2/DumpsterGang-ModManager.exe` using the Windows framework compiler. The two ZIPs and SixPlayers.lua under `resources` are embedded in the single executable. No NuGet restore or Internet access is needed.

`prepare_resources.py` is only for maintainers regenerating those ZIPs from the sibling local six-player/API projects. It is not needed for a normal source build. `resources/provenance.json` records the bundled files and hashes. The behavioral suite uses synthetic game folders under `tests/runtime`; those fixtures contain no game assets. `package_release.py` produces the Nexus release and source archives after a successful build.

## Credits

Unofficial community project; not affiliated with Dumpster Gang's developers, Steam or Nexus Mods. Original manager code is MIT licensed. UE4SS and Dumpster Gang Mod API retain their MIT notices in `licenses` and their installed locations. No game executables, game assets, save files, accounts, or unrelated third-party mods are included.
