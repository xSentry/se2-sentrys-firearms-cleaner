using System.Buffers.Binary;
using Keen.VRage.Library.Serialization.Binary.Reflection;

namespace SentrysFirearms.Cleaner;

public enum FindingKind { Inventory, Pickup, Projectile, WorkshopEntry, Deferred }

public sealed record CleanupFinding(FindingKind Kind, string Item, string Location, string Archive, decimal Quantity = 1);

internal sealed class ChunkCleanup(byte[] data, string archiveLabel)
{
    private const string InventoryType = "Game2:Keen.Game2.Simulation.WorldObjects.Items.InventoryObjectBuilder";
    private const string PickupType = "Game2:Keen.Game2.Simulation.WorldObjects.FloatingObjects.FloatingObjectObjectBuilder";
    private const string BundleType = "VRage:Keen.VRage.Core.Game.Systems.EntityBundle";
    private const string ModListType = "VRage:Keen.VRage.Core.Worlds.ModList";
    private static readonly byte[][] ItemBytes = FirearmsCatalog.Items.Keys.Select(id => id.ToByteArray()).ToArray();
    private static readonly byte[][] ProjectileBytes = FirearmsCatalog.Projectiles.Keys.Select(id => id.ToByteArray()).ToArray();
    private readonly List<Edit> edits = [];
    private readonly List<CleanupFinding> findings = [];

    internal IReadOnlyList<CleanupFinding> Findings => findings;
    internal bool HasEdits => edits.Count > 0;

    internal static bool MayContainTargets(byte[] payload) =>
        ContainsAny(payload, ItemBytes) || ContainsAny(payload, ProjectileBytes) ||
        payload.AsSpan().IndexOf(FirearmsCatalog.Project.ToByteArray()) >= 0;

    private static bool ContainsAny(byte[] payload, byte[][] patterns) =>
        patterns.Any(pattern => payload.AsSpan().IndexOf(pattern) >= 0);

    internal void Analyze(SerializedField root)
    {
        if (root.HasError || root.End != data.Length)
        {
            if (ContainsAny(data, ProjectileBytes) || Type(root) != "Game2:Keen.Game2.Simulation.RuntimeSystems.Saves.SessionComponentsSnapshot")
                throw new InvalidDataException($"{archiveLabel} contains Firearms data in a layout the reader could not fully decode.");

            Add(FindingKind.Deferred, "Saved item references", "Session data", 0);
            return;
        }

        Visit(root, "World state");
        byte[] result = Apply();
        if (ContainsAny(result, ProjectileBytes))
            throw new InvalidDataException($"{archiveLabel} still contains a Firearms projectile ID in an unsupported field.");
    }

    private void Visit(SerializedField field, string location)
    {
        if (field.Members.IsEmpty && field.Name != "Projectile")
            return;
        string type = Type(field);
        if (type == BundleType)
        {
            VisitBundle(field, location);
            return;
        }
        if (type == ModListType)
        {
            if (Member(field, "Records") is { } records)
                RemoveRecords(records, record =>
                {
                    if (ReadGuid(Member(Member(record, "Project"), "Guid")) != FirearmsCatalog.Project)
                        return false;
                    Add(FindingKind.WorkshopEntry, "Sentry's Firearms", "Enabled mods");
                    return true;
                });
            return;
        }
        if (type == InventoryType && Member(field, "Items") is { } items)
        {
            RemoveRecords(items, stack =>
            {
                if (!FirearmsCatalog.Items.TryGetValue(ReadGuid(Member(stack, "Definition")), out string? item))
                {
                    Visit(stack, location);
                    return false;
                }
                Add(FindingKind.Inventory, item, location, Amount(stack));
                return true;
            });
            foreach (var member in field.Members)
                if (member != items)
                    Visit(member, location);
            return;
        }

        if (type == PickupType && Member(field, "Item") is { } pickup &&
            FirearmsCatalog.Items.TryGetValue(ReadGuid(Member(pickup, "Definition")), out string? pickupName))
            Add(FindingKind.Deferred, pickupName, "Pickup left for the game's missing-mod cleanup", Amount(pickup));

        if (field.Name == "Projectile" && type.EndsWith(".ProjectileDefinition", StringComparison.Ordinal) &&
            FirearmsCatalog.Projectiles.TryGetValue(ReadGuid(field), out Guid replacement))
        {
            int position = field.End - 16;
            if (position < field.Start || new Guid(data.AsSpan(position, 16)) != ReadGuid(field))
                throw new InvalidDataException($"Unexpected projectile encoding in {archiveLabel}.");
            edits.Add(new Edit(position, field.End, replacement.ToByteArray()));
            Add(FindingKind.Projectile, "Custom projectile", location);
        }

        foreach (var member in field.Members)
            Visit(member, location);
    }

    private void VisitBundle(SerializedField bundle, string location)
    {
        var builders = Member(bundle, "Builders") ?? throw new InvalidDataException("Entity builders are missing.");
        var entities = Member(bundle, "Entities") ?? throw new InvalidDataException("Entity IDs are missing.");
        var roots = Member(bundle, "Roots") ?? throw new InvalidDataException("Entity root count is missing.");
        if (entities.Members.Length != builders.Members.Length || roots.Value is not int rootCount ||
            rootCount < 0 || rootCount > builders.Members.Length)
            throw new InvalidDataException("The save's entity counts are inconsistent.");

        var dropIndexes = new HashSet<int>();
        var occurrences = new Dictionary<int, int>();
        foreach (var child in Descendants(bundle))
        {
            if (EntityId(child) is { } id)
                occurrences[id] = occurrences.GetValueOrDefault(id) + 1;
        }

        for (int i = 0; i < builders.Members.Length; i++)
        {
            var builder = builders.Members[i];
            string label = Member(builder, "DebugName")?.Value is string { Length: > 0 } name ? name : $"Entity {i + 1}";
            if (label.StartsWith("Grid_Server", StringComparison.Ordinal))
                label = "Grid inventory";
            else if (label.Contains("NPC", StringComparison.OrdinalIgnoreCase))
                label = "NPC inventory";
            else if (label.StartsWith("Character_", StringComparison.Ordinal))
                label = "Character inventory";
            var pickup = Member(builder, "ObjectBuilders")?.Members
                .Select(pair => Member(pair, "Value"))
                .FirstOrDefault(component => component is not null && Type(component) == PickupType);
            var item = Member(pickup, "Item");
            if (item is not null && i < rootCount && EntityId(entities.Members[i]) is { } id && occurrences[id] == 1 &&
                !Descendants(builder).Any(node => node.ObjectId.HasValue) &&
                FirearmsCatalog.Items.TryGetValue(ReadGuid(Member(item, "Definition")), out string? itemName))
            {
                dropIndexes.Add(i);
                Add(FindingKind.Pickup, itemName, "Dropped pickup", Amount(item));
                continue;
            }
            Visit(builder, label);
        }

        if (dropIndexes.Count > 0)
        {
            RemoveRecords(entities, entry => dropIndexes.Contains(entities.Members.IndexOf(entry)));
            RemoveRecords(builders, entry => dropIndexes.Contains(builders.Members.IndexOf(entry)));
            if (roots.End - roots.Start != sizeof(int))
                throw new InvalidDataException("Unexpected entity root count encoding.");
            var bytes = new byte[sizeof(int)];
            BinaryPrimitives.WriteInt32LittleEndian(bytes, rootCount - dropIndexes.Count);
            edits.Add(new Edit(roots.Start, roots.End, bytes));
        }

        foreach (var member in bundle.Members)
            if (member != builders && member != entities && member != roots)
                Visit(member, location);
    }

    private void RemoveRecords(SerializedField list, Func<SerializedField, bool> predicate)
    {
        int removed = 0;
        foreach (var record in list.Members)
        {
            if (!predicate(record))
                continue;
            if (Descendants(record).Any(node => node.ObjectId.HasValue))
                throw new InvalidDataException($"A target record in {archiveLabel} is shared between objects.");
            edits.Add(new Edit(record.Start, record.End, []));
            removed++;
        }
        if (removed == 0)
            return;
        var count = data.AsSpan(list.Start, 4);
        if (DecodeCount(count) != list.Members.Length || list.Members[0].Start < list.Start + 4)
            throw new InvalidDataException($"Unexpected collection encoding in {archiveLabel}.");
        int remaining = list.Members.Length - removed;
        edits.Add(new Edit(list.Start, list.Start + 4,
            [(byte)(remaining >> 24), (byte)remaining, (byte)(remaining >> 8), (byte)(remaining >> 16)]));
    }

    private static int DecodeCount(ReadOnlySpan<byte> prefix) =>
        prefix[0] << 24 | prefix[3] << 16 | prefix[2] << 8 | prefix[1];

    internal byte[] Apply()
    {
        if (edits.Count == 0)
            return data;
        using var output = new MemoryStream(data.Length);
        int cursor = 0;
        foreach (var edit in edits.OrderBy(edit => edit.Start))
        {
            if (edit.Start < cursor || edit.End < edit.Start || edit.End > data.Length)
                throw new InvalidDataException($"Internal edit ranges overlap or are invalid in {archiveLabel}.");
            output.Write(data.AsSpan(cursor, edit.Start - cursor));
            output.Write(edit.Replacement);
            cursor = edit.End;
        }
        output.Write(data.AsSpan(cursor));
        return output.ToArray();
    }

    private static int? EntityId(SerializedField field) =>
        Type(field) == "VRage:Keen.VRage.DCS.Components.Entity" && field.Flags.HasFlag(SerializedFieldFlags.Name) &&
        int.TryParse(field.GetShortValueString().TrimStart('$'), out int id) ? id : null;

    private static IEnumerable<SerializedField> Descendants(SerializedField field)
    {
        yield return field;
        foreach (var child in field.Members)
            foreach (var descendant in Descendants(child))
                yield return descendant;
    }

    private static string Type(SerializedField field) => field.Schema.Name.ToString();
    private static SerializedField? Member(SerializedField? field, string name) => field?.Members.FirstOrDefault(m => m.Name == name);
    private static decimal Amount(SerializedField field) => Member(field, "Amount")?.Value is decimal amount ? amount : 1;

    private static Guid ReadGuid(SerializedField? field) => field?.Value is Guid value ? value :
        Guid.TryParse(field?.GetShortValueString().TrimStart('$'), out var parsed) ? parsed : Guid.Empty;

    private void Add(FindingKind kind, string item, string location, decimal quantity = 1) =>
        findings.Add(new CleanupFinding(kind, item, location, archiveLabel, quantity));

    private sealed record Edit(int Start, int End, byte[] Replacement);
}
