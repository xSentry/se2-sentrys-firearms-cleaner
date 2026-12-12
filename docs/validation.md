# Validation

## v0.2.0

The cleaner was built and run with Space Engineers 2 **4.1.1.97**. The catalog covers all 11 item and five hitscan projectile definitions in the Firearms source at `fdf9c93`.

| Fixture | Offline result |
| --- | --- |
| Welcome To Verdure 2 (4.1.1.97) | Rescanned 523 archives after rewriting two. Removed the mod entry, two inventory items, 17 AR320 magazines, one SMG45 magazine and 19 BRR ammo boxes. One deferred session metadata notice remains. |
| Firearms Test 2 (4.1.1.90) | Rescanned 479 archives after rewriting 24. The counts matched the previous run below. |
| Synthetic SR500 fixture | Substituted SR500 IDs for existing item, magazine and projectile IDs in 23 Firearms Test 2 archives. The packaged library removed six inventory items, five pickups and 97 magazines, replaced three projectile references and rescanned with no findings. |

All three checks verified the original file hashes and unchanged files in the copies. The portable ZIP passed SHA-256 verification. The SR500 fixture tests serialized references only. In-game loading remains unverified.

## Earlier offline checks

Game and reference SDK build **4.1.1.90**. Local saves and their cleaned copies are outside version control.

| Fixture | Offline result |
| --- | --- |
| Welcome To Verdure 2 | Scanned 510 archives. Removed an AR320, a BRR800, 16 AR320 magazines, and 19 BRR ammo boxes. Removed Firearms from the copy's mod list. One session metadata notice remains for the game to resolve. |
| Firearms Test 2 | Scanned 479 archives and rewrote 24. Removed six inventory weapons, five dropped weapons, 97 magazines, and the Firearms mod entry. Updated three lingering projectile references. |

The checker re-read the resulting archive chunks with the installed VRage parser. It rescanned each output for remaining actionable matches, verified all original hashes, and confirmed that unmodified files in each copy matched the source byte for byte.

## Desktop and package

- The WPF window rendered the Verdure scan at standard and minimum window widths. The preview showed all four result columns and the deferred session reference.
- The self-contained Windows x64 ZIP includes .NET 10.0.16. Its checksum matched, and the executable opened from a fresh extraction. The extracted cleanup library processed a disposable copy of Firearms Test 2, rewrote 24 archives in the output, and rescanned all 479 archives with no actionable matches. The source fixture hashes matched before and after.
- In v0.1.1, the extracted app showed the compatibility warning and kept **Scan save** enabled when presented with a substitute executable reporting a different build. With the 4.1.1.90 VRage library and a Firearms Test 2 fixture labeled with a different build, the checker reported both warnings and verified the cleaned copy and source hashes.

## Pending game acceptance

1. Load a cleaned copy in game build 4.1.1.97 with Firearms disabled in its mod list.
2. Check that the world opens and that unrelated inventory, grids, and progression are present.
3. Save, exit the game, and reload that copy. For the encounter fixture, revisit an area whose inventory was offloaded and confirm the area initializes.

A complete game test is required before describing this as a verified recovery for public release.
