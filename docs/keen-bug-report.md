# Save fails to load after removing a mod with a custom handheld projectile

## Environment

- Space Engineers 2 for Windows on Steam, version **4.1.1.90**.
- Sentry's Firearms, Workshop item **3852628651**.
- Reproduced on December 11, 2026 in the local Survival world **Welcome To Verdure 2**. The other enabled mods were the same for the failed load and the successful reload.

## Observed reproduction

1. Save a world that contains an AR320 from Sentry's Firearms in an inventory.
2. In **Load Game → Manage Mods**, disable Sentry's Firearms for that save and load it.
3. Re-enable Sentry's Firearms for the same save and load it again.

**Actual result.** The mod-off load returned to the menu with **Loading Failed**. Re-enabling the mod restored access to the same save. The failed load reached `savegame.vrb` at 17:34:23. The re-enabled load completed `WorldTransitionToGame` at 17:35:32.

**Expected result.** The world loads with the mod disabled. The game can discard the unavailable item or report that it was removed. It should preserve the rest of the world.

## Suggested minimal reproduction

Start a disposable Survival world with only Sentry's Firearms enabled. Craft an AR320 and a magazine, equip the rifle, reload, stow it, then manually save. Duplicate the save and compare a load with the mod enabled to a load with the mod disabled. This minimal sequence is proposed for isolation. The observed failure above used the existing Verdure world.

## Diagnostic evidence

```text
BinarySerializationException: While processing ...\savegame.vrb:[Main]:0xA6A911:
Could not deserialize type 'Keen.VRage.Library.Serialization.ISerializable'.

InvalidOperationException: Can't compile a NewExpression with a constructor declared on an abstract class
  at ...ExpressionBaseActivatorFactory.CreateActivator[T](Type subtype)
  at ...DeferredDefinitionLocationErrorContext.TryLocateDefinition(Guid id, Type hintType, Definition& definition)
  at ...GunItemMetaData.Serializer.DeserializeFast(...)
  at ...InventoryObjectBuilder.ItemStackSerializable.Serializer.DeserializeFast(...)
```

The 16 bytes at `0xA6A901` through `0xA6A910` in the decompressed main chunk are GUID `b8738fe8-7ec7-5e16-9a8d-ac98199806c4`. This is the AR320's custom hitscan projectile. The reader position in the exception is immediately after that reference. The inventory deserializer looks for the missing definition using the abstract `ProjectileDefinition` type. The fallback attempts to instantiate that type and throws before inventory validation can discard the missing item.

## Attachments for submission

- [Sentry's Firearms Workshop item](https://steamcommunity.com/sharedfiles/filedetails/?id=3852628651)
- Main log `SpaceEngineers2_261211_162445_442_41140.log` from `%APPDATA%\SpaceEngineers2\Temp\Logs`.
- A zipped copy of the affected save or a small reproduction save. Use a copy that can be shared with Keen.

[Keen's Space Engineers 2 support portal](https://support.keenswh.com/spaceengineers2/pc)
