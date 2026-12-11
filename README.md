# Sentry's Firearms Save Cleaner

A Windows desktop utility for making a copy of a Space Engineers 2 world with Sentry's Firearms removed. It addresses a load failure in **Space Engineers 2 4.1.1.90** where the game tries to restore a modded gun's saved projectile definition after the Workshop mod has been disabled.

## Use the cleaner

1. Close Space Engineers 2. Open the cleaner and choose your world under **World save**, or browse to its save folder. Use **Game folder** if the Steam installation was not detected.
2. Select **Scan save** to preview inventory stacks, pickups, and saved projectile references. The scan includes the current world's offloaded data.
3. Select **Create cleaned copy**. The output is a sibling world folder with `- Firearms removed` in its name. Firearms is disabled in that copy's mod list and the other mod entries are preserved.
4. Open the copy in the game's **Load Game** menu. Check the world and inventories, save, then exit and reopen the same copy. Keep the original as the backup.

The utility runs locally. The original, its checkpoints, and the Steam installation are read-only to the cleaner. The output contains the current snapshot and its blobs. Its historical checkpoints stay with the original.

## What the scan changes

- Removes inventory stacks matching the five Firearms weapons and four ammo items by definition GUID.
- Removes identifiable standalone Firearms pickups. It preserves pickups with unresolved references for the game's own missing-mod cleanup.
- Updates recognized lingering references to Firearms-only projectile definitions to stock definitions so the loader can finish its recovery. The scan reports these separately.
- Preserves session metadata the reader cannot fully decode when it contains item references without a known Firearms projectile ID. The preview marks those references for the game to resolve. Unsupported layouts containing a known Firearms projectile ID stop the operation.

This release is limited to Windows x64, with the Steam game and save both on build **4.1.1.90**. Copies from two local saves passed [offline verification](docs/validation.md). In-game acceptance on a cleaned copy is pending.

## Build from source

Requires the .NET 10 SDK, PowerShell 7, and a local Space Engineers 2 installation on build 4.1.1.90. The Windows SDK is required for MSIX packaging.

```powershell
$env:SE2_GAME_DIR = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
dotnet build SentrysFirearmsCleaner.sln
dotnet run --project src/Cleaner.Desktop
```

`SE2_GAME_DIR` is a build-time reference to the game installation. At runtime, the cleaner can find Steam library paths or accept an explicit folder. VRage is loaded from that installation and excluded from the shipped package.

### Build the MSIX

```powershell
./scripts/Build-Msix.ps1 -GameDirectory $env:SE2_GAME_DIR
```

The build produces a self-contained, unsigned x64 MSIX and a SHA-256 checksum in `artifacts/`. It uses .NET 10.0.16 by default and packs and unpacks the candidate with the Windows SDK's MakeAppx. The default package identity is for development. For a Microsoft Store submission, supply the reserved identity and publisher values with `-IdentityName`, `-Publisher`, and `-PublisherDisplayName`. Store review and signing are separate from this build. [Microsoft's MSIX distribution documentation](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/choose-distribution-path)

### Re-run a save check

Use the development checker on a disposable fixture. One path runs a read-only scan. A second path writes and rescans a copy, compares the source hashes, and checks that unrelated files are byte-identical.

```powershell
dotnet run --project tools/Cleaner.Check -- 'C:\Temp\Save fixture' 'C:\Temp\Save fixture - cleaned'
```

## Repository map

| Path | Purpose |
| --- | --- |
| `src/Cleaner.Core` | VRage archive parsing, typed cleanup, verification, and copy output |
| `src/Cleaner.Desktop` | WPF interface styled from the Sentry's Firearms Workshop artwork |
| `tools/Cleaner.Check` | Read-only and copy verification command for development |
| `packaging` | MSIX manifest and icons |
| `docs/keen-bug-report.md` | Prepared Keen report with the reproduced loader exception |

This utility is a companion to [Sentry's Firearms](https://steamcommunity.com/sharedfiles/filedetails/?id=3852628651). It does not contain game code or assets. Drydock's public documentation served as a reference for the VRB format. The cleaner uses its own implementation and the locally installed VRage reader. [Drydock](https://github.com/MPZ-00/Drydock)
