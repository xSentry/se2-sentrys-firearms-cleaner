# Validation

Game and reference SDK build **4.1.1.90**. Local saves and their cleaned copies are outside version control.

| Fixture | Offline result |
| --- | --- |
| Welcome To Verdure 2 | Scanned 510 archives. Removed an AR320, a BRR800, 16 AR320 magazines, and 19 BRR ammo boxes. Removed Firearms from the copy's mod list. One session metadata notice remains for the game to resolve. |
| Firearms Test 2 | Scanned 479 archives and rewrote 24. Removed six inventory weapons, five dropped weapons, 97 magazines, and the Firearms mod entry. Updated three lingering projectile references. |

The checker re-read the resulting archive chunks with the installed VRage parser. It rescanned each output for remaining actionable matches, verified all original hashes, and confirmed that unmodified files in each copy matched the source byte for byte.

## Desktop and package

- The WPF window rendered the Verdure scan at standard and minimum window widths. The preview showed all four result columns and the deferred session reference.
- The cleaner builds as a self-contained Windows x64 MSIX with the .NET 10.0.16 runtime. MakeAppx packed and unpacked the unsigned candidate, and the unpacked executable passed a startup smoke test. The package uses the development identity until it is rebuilt with the Partner Center identity.

## Pending game acceptance

1. Load a cleaned copy in game build 4.1.1.90 with Firearms disabled in its mod list.
2. Check that the world opens and that unrelated inventory, grids, and progression are present.
3. Save, exit the game, and reload that copy. For the encounter fixture, revisit an area whose inventory was offloaded and confirm the area initializes.

A complete game test is required before describing this as a verified recovery for public release.
