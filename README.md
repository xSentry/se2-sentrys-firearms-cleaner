# Sentry's Firearms Save Cleaner

[![GitHub Releases](https://img.shields.io/badge/Download-Windows_x64-E5B64C?style=flat-square&logo=github&logoColor=white)](https://github.com/xSentry/se2-sentrys-firearms-cleaner/releases)
[![Steam Workshop](https://img.shields.io/badge/Steam-Workshop-496D92?style=flat-square&logo=steam&logoColor=white)](https://steamcommunity.com/sharedfiles/filedetails/?id=3852628651)
[![Conventional Commits 1.0.0](https://img.shields.io/badge/Conventional_Commits-1.0.0-FE5196?style=flat-square&logo=conventionalcommits&logoColor=white)](https://www.conventionalcommits.org/en/v1.0.0/)

![Save Cleaner preview showing Firearms weapons, ammunition, and the mod entry queued for removal from a copy of the selected world](docs/media/save-cleaner.png)

Remove Sentry's Firearms from a **copy of a Space Engineers 2 world**. The cleaner previews the changes and addresses a load failure caused by the game's attempt to restore saved custom projectile references after the mod is disabled. [Technical report](docs/keen-bug-report.md)

## Download and run

[**Download the portable Windows x64 ZIP**](https://github.com/xSentry/se2-sentrys-firearms-cleaner/releases/download/v0.2.0/SentrysFirearmsCleaner-0.2.0.0-portable-x64.zip) · [Release notes and checksum](https://github.com/xSentry/se2-sentrys-firearms-cleaner/releases/tag/v0.2.0)

The cleaner runs on Windows x64 with Space Engineers 2 installed. Offline tests used builds **4.1.1.90** and **4.1.1.97**. The app warns about untested builds and still attempts cleanup if it can read the save. Extract the whole ZIP and keep the files together. The cleaner bundles .NET and runs without an installer.

1. Close Space Engineers 2 and run `SentrysFirearmsCleaner.exe` from the extracted folder.
2. Select a world under **World save** or use **Browse…**. Use **Game folder** if the Steam installation was missed.
3. Select **Scan save**, review the changes, then select **Create cleaned copy**. The new save appears alongside the original with `- Firearms removed` in its name.
4. Open the copy from **Load Game**. Check your world and inventories, save, then exit and reopen the same copy. Keep the original as your backup.

The preview release passed offline checks. Loading a cleaned copy in the game still needs confirmation. The executable is unsigned, so Windows SmartScreen may flag the download as unrecognized. [Validation results](docs/validation.md) · [Microsoft SmartScreen guidance](https://learn.microsoft.com/en-us/windows/apps/package-and-deploy/smartscreen-reputation)

## Cleanup coverage

| Save data | Changes in the cleaned copy |
| --- | --- |
| Inventories | Removes known G90, SMG45, AR320, SR500, BRR800, and BRR1800 items and their ammunition, including stacks in offloaded world data. |
| Dropped items | Removes identifiable Firearms pickups and leaves unresolved pickups for the game to handle. |
| Saved projectile references | Replaces recognized lingering Firearms projectile references with stock definitions. The preview reports references deferred to the game. |
| World mod list | Removes the Sentry's Firearms entry and keeps the remaining entries. |

The cleaner runs locally on one selected world at a time. The copy contains the current snapshot and its blobs. Historical checkpoints stay with the original. If the cleaner finds a known Firearms projectile in an unsupported layout, it stops before writing a copy.

## Develop locally

Install the **.NET 10 SDK** and **PowerShell 7**. The build references `VRage.Library.dll` from a local Steam installation of Space Engineers 2. Build **4.1.1.97** is the tested reference. The cleaner loads VRage from the installed game at runtime.

```powershell
git clone https://github.com/xSentry/se2-sentrys-firearms-cleaner.git
Set-Location se2-sentrys-firearms-cleaner
$env:SE2_GAME_DIR = 'D:\SteamLibrary\steamapps\common\SpaceEngineers2\Game2'
dotnet build SentrysFirearmsCleaner.sln
dotnet run --project src/Cleaner.Desktop
```

### Build the portable ZIP

```powershell
./scripts/Build-Portable.ps1 -GameDirectory $env:SE2_GAME_DIR
```

The build writes the Windows x64 ZIP and its SHA-256 checksum to `artifacts/`. It bundles .NET 10.0.16 by default and excludes the game's assemblies.

### Verify a save fixture

Use the development checker on a disposable fixture. Pass only the source path for a read-only scan. Add a new output path to write and rescan a copy, compare source hashes, and verify that unrelated files match byte for byte.

```powershell
dotnet run --project tools/Cleaner.Check -- 'C:\Temp\Save fixture' 'C:\Temp\Save fixture - cleaned'
```

| Path | Purpose |
| --- | --- |
| [`src/Cleaner.Core`](src/Cleaner.Core) | VRB reader, cleanup rules, and copy verification |
| [`src/Cleaner.Desktop`](src/Cleaner.Desktop) | WPF interface and world selection workflow |
| [`tools/Cleaner.Check`](tools/Cleaner.Check) | Command-line checks for development fixtures |
| [`scripts/Build-Portable.ps1`](scripts/Build-Portable.ps1) | Portable Windows build and checksum |
| [`docs/validation.md`](docs/validation.md) | Offline results and in-game acceptance steps |

Keep changes focused and follow [Conventional Commits 1.0.0](https://www.conventionalcommits.org/en/v1.0.0/).

## Credits

**xSentry** maintains the cleaner and the Sentry's Firearms Workshop mod. Drydock's public documentation served as a reference for the VRB format. The cleaner uses its own implementation and the locally installed VRage reader. [Sentry's Firearms mod repository](https://github.com/xSentry/se2-sentrys-firearms) · [Drydock](https://github.com/MPZ-00/Drydock)
