# Compatibility checks in 0.2.1

The manager checks the enabled set when refreshing, before launching, and before installing or enabling a mod. **Check conflicts** opens a scrollable report. Red **Conflict** rows indicate known or author-declared conflicts. Amber **Warning** rows indicate possible interactions. **Limited scan** means important behavior could not be inspected. **No flags\*** means only that these checks found nothing; it is never a guarantee that mods will work together.

When an import or enable operation would leave conflicts or warnings, the manager shows the report before making changes. **Cancel** is the default. You can explicitly choose **Install anyway**, **Enable anyway**, or **Launch anyway**. It does not silently disable, reorder or edit mods. To resolve a conflict, cancel and disable one of the affected mods, then check again. Launch warnings are enforced only when launching through this manager.

## Detected automatically

- **Known player-limit conflict:** `DumpsterGangSixPlayers` and `DGSixPlayersExample` enabled together. Use one player-limit mod at a time.
- **Potential player-limit conflict:** another Lua mod containing a `:setPlayerLimit(...)` or `.setPlayerLimit(...)` call alongside a known player-limit mod or another matching script.
- **Shared Unreal function hooks:** literal targets in `RegisterHook("/Script/...:Function", ...)` or `installHook("/Script/...:Function", ...)` or the API's `mod:hook("...", ...)`. Two mods hooking a function can work correctly together; this is a warning, not proof of incompatibility.
- **Shared hotkeys:** literal `RegisterKeyBind(Key.X, function...)` and literal modifier lists. `F8` differs from `Ctrl+F8`; ordering of modifiers does not matter.
- **File replacements during ZIP import:** an incoming file differs from one already at its destination. This can be a normal update or a collision with another package. The report shows the destination. Identical bytes and manager-generated load-list/enable markers do not generate replacement warnings. The manager cannot reconstruct old package ownership after files have already been overwritten or merged.
- **Duplicate active/stored copies**, malformed compatibility manifests, and incomplete scan coverage.

Lua source is tokenized without executing it. Comments and string contents that merely contain example code are excluded. Literal long-bracket strings are supported. Dynamic function names, computed strings, aliased registration functions, conditional execution, dependency code outside the mod folder, and arbitrary property changes cannot be reliably inferred. Literal calls anywhere in a script may be flagged even when a runtime branch would not execute them.

The scanner does not inspect compiled DLL behavior or internal PAK/IoStore assets. Different PAK names can still replace the same game asset. Those mods are marked as having limited coverage even if optional metadata is present. Lua scan limits are 2 MB per file, 16 MB per mod and 64 MB per report; skipped coverage is reported. Reports show at most 400 findings plus a truncation warning.

## Optional author metadata

Metadata adds declarations to the checks; it is not executed and is not treated as proof of compatibility. No metadata is required to load a mod.

For a UE4SS mod, include `ModName/dgmm.json` next to its `Scripts` or `dlls` folder:

```json
{
  "schemaVersion": 1,
  "conflictsWith": ["lua:OtherMod", "pak:~mods/OtherReplacement"],
  "exclusiveGroups": ["weather-controller"],
  "assets": ["/Game/Characters/Raccoon"]
}
```

For a PAK/IoStore group named `MyReplacement.pak` (or `.utoc`/`.ucas`), put the same schema in **MyReplacement.dgmm.json** beside the containers. Include the matching container in the ZIP. This sidecar moves, disables, removes and restores with that row. Explicit `~mods` or `LogicMods` folder layouts are preserved. A standalone sidecar ZIP is rejected.

All list fields are optional:

| Field | Meaning |
| --- | --- |
| `schemaVersion` | Required integer `1` |
| `conflictsWith` | Explicit mod IDs that must not be enabled together; one side declaring the conflict is sufficient |
| `exclusiveGroups` | At most one enabled mod in each named group |
| `assets` | Asset packages this mod replaces; shared entries create a potential-overlap warning |

IDs are case-insensitive. UE4SS IDs use `lua:<folder name>` (also for C++ mods); PAK IDs use `pak:<path relative to Content/Paks, without extension>`, for example `pak:~mods/Skins/MySkin` or `pak:LogicMods/Weather`. They identify installed folders/containers, not the name of the downloaded ZIP. Changing a folder/container name changes its ID.

Asset declarations use canonical `/Game/...` package paths. Case and slash direction are normalized, and `.uasset`, `.uexp`, `.ubulk` or `.umap` suffixes are removed before comparison. Asset contents and completeness of the list are not independently verified. Other Unreal mount points are not supported by this metadata version.

Manifests are limited to 64 KB, 256 strings per list, and 512 characters per string. Strings must be nonempty and contain no control characters. Invalid or unsupported metadata produces a warning instead of stopping ordinary mods from loading. The manager does not download conflict rules or upload mod information.

## Verification

Automated tests cover current-install scans, hypothetical imports and enables, disabled-mod exclusion, same-folder updates, Lua comments/strings, modifier ordering, dynamic-argument limitations, known player-limit conflicts, one-sided author declarations, exclusive groups, PAK sidecar lifecycle, declared asset overlap, malformed metadata, file-overwrite previews and scan budgets. Full UI interaction and in-game compatibility of arbitrary mod combinations remain unverified.
