using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;

namespace SentrysFirearms.Cleaner;

public sealed record CleanupProgress(string Phase, int Completed, int Total);
public sealed record WorldEntry(string Directory, string DisplayName, DateTime LastSaved);

public sealed class ScanResult
{
    public string Source { get; }
    public string WorldName { get; }
    public bool IsTestedSaveBuild { get; }
    public int ArchiveCount { get; }
    public IReadOnlyList<CleanupFinding> Findings { get; }
    public int ChangedFiles => Replacements.Count;
    public bool CanCreateCopy => ChangedFiles > 0;

    internal IReadOnlyList<FileStamp> Files { get; }
    internal IReadOnlyDictionary<string, ArchiveReplacement> Replacements { get; }

    internal ScanResult(string source, string worldName, bool isTestedSaveBuild, int archiveCount, List<CleanupFinding> findings,
        List<FileStamp> files, Dictionary<string, ArchiveReplacement> replacements)
    {
        Source = source;
        WorldName = worldName;
        IsTestedSaveBuild = isTestedSaveBuild;
        ArchiveCount = archiveCount;
        Findings = findings.AsReadOnly();
        Files = files.AsReadOnly();
        Replacements = replacements;
    }
}

internal sealed record FileStamp(string RelativePath, long Length, DateTime LastWriteUtc);
internal sealed record ArchiveReplacement(byte[] SourceHash, byte[] Bytes);

public static class SaveCleaner
{
    private const string MetadataName = ".container-info";
    private const string WorldArchiveName = "savegame.vrb";
    // The two metadata fields for the tested game version, 4.1.1.90.
    private const int TestedSaveVersion = 4_001_001;
    private const int TestedSaveBuild = 90;
    public static string DefaultSaveDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "SpaceEngineers2", "AppData", "SaveGames");

    internal static bool IsCheckpointDirectory(string name) =>
        name.Equals(".autosaves", StringComparison.OrdinalIgnoreCase) || name.Equals(".backups", StringComparison.OrdinalIgnoreCase);

    public static IReadOnlyList<WorldEntry> RecentWorlds()
    {
        if (!Directory.Exists(DefaultSaveDirectory))
            return [];
        var worlds = new List<WorldEntry>();
        foreach (string folder in Directory.EnumerateDirectories(DefaultSaveDirectory))
        {
            string archive = Path.Combine(folder, WorldArchiveName);
            if (!File.Exists(archive))
                continue;
            try
            {
                var meta = ReadMetadata(folder)["$Value"]?["Meta"];
                string displayName = meta?["DisplayName"]?.GetValue<string>() ?? Path.GetFileName(folder);
                worlds.Add(new WorldEntry(folder, displayName, File.GetLastWriteTime(archive)));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidOperationException)
            {
                // This list is a convenience. The folder picker can open a world directly.
            }
        }
        return worlds.OrderByDescending(world => world.LastSaved).ToList();
    }

    public static ScanResult Scan(string source, IProgress<CleanupProgress>? progress = null, CancellationToken token = default)
    {
        source = Path.GetFullPath(source);
        var metadata = ReadMetadata(source);
        var meta = metadata["$Value"]?["Meta"] ?? throw new InvalidDataException("The selected folder has no save metadata.");
        bool isTestedSaveBuild = meta["GameVersion"] is JsonValue version && version.TryGetValue(out int gameVersion) && gameVersion == TestedSaveVersion
            && meta["GameBuildNumber"] is JsonValue build && build.TryGetValue(out int gameBuild) && gameBuild == TestedSaveBuild;
        string world = meta["DisplayName"]?.GetValue<string>() ?? Path.GetFileName(source);
        var files = Snapshot(source);
        if (!files.Any(file => file.RelativePath.Equals(WorldArchiveName, StringComparison.OrdinalIgnoreCase)))
            throw new InvalidDataException("Choose a world folder containing savegame.vrb.");

        var findings = new List<CleanupFinding>();
        var replacements = new Dictionary<string, ArchiveReplacement>(StringComparer.OrdinalIgnoreCase);
        var candidates = files.Where(file => Path.GetExtension(file.RelativePath).Equals(".vrb", StringComparison.OrdinalIgnoreCase) ||
            file.RelativePath.StartsWith("Blobs" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)).ToArray();
        int archiveCount = 0;
        for (int i = 0; i < candidates.Length; i++)
        {
            token.ThrowIfCancellationRequested();
            var file = candidates[i];
            if (i % 8 == 0)
                progress?.Report(new CleanupProgress("Scanning world data", i, candidates.Length));
            string path = Path.Combine(source, file.RelativePath);
            try
            {
                using var input = File.OpenRead(path);
                Span<byte> header = new byte[4];
                int read = input.ReadAtLeast(header, header.Length, throwOnEndOfStream: false);
                if (read != header.Length || !header.SequenceEqual("VR3B"u8))
                {
                    if (Path.GetExtension(file.RelativePath).Equals(".vrb", StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("Expected a VR3B archive.");
                    continue;
                }

                input.Position = 0;
                var original = new byte[checked((int)input.Length)];
                input.ReadExactly(original);
                archiveCount++;
                ArchiveReplacement? replacement = CleanArchive(file.RelativePath, original, findings, token);
                if (replacement is not null)
                    replacements.Add(file.RelativePath, replacement);
            }
            catch (Exception ex) when (ex is IOException or InvalidDataException or OverflowException or ArgumentException)
            {
                throw new InvalidDataException($"Couldn't scan {file.RelativePath}. {ex.Message}", ex);
            }
        }
        EnsureUnchanged(source, files);
        progress?.Report(new CleanupProgress("Scan complete", candidates.Length, candidates.Length));
        return new ScanResult(source, world, isTestedSaveBuild, archiveCount, findings, files, replacements);
    }

    private static ArchiveReplacement? CleanArchive(string label, byte[] original, List<CleanupFinding> findings,
        CancellationToken token)
    {
        using var archive = new SaveArchive(label, original);
        var changes = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        foreach (var (name, entry) in archive.Chunks)
        {
            token.ThrowIfCancellationRequested();
            byte[] data = archive.Payload(name, entry);
            if (!ChunkCleanup.MayContainTargets(data))
                continue;
            string chunkLabel = name == "[Main]" ? label : $"{label} / {name}";
            var cleanup = new ChunkCleanup(data, chunkLabel);
            cleanup.Analyze(archive.Parse(name, entry, data));
            findings.AddRange(cleanup.Findings);
            if (cleanup.HasEdits)
                changes.Add(name, cleanup.Apply());
        }

        if (changes.Count == 0)
            return null;

        var rebuilt = archive.Rebuild(changes);
        using var verified = new SaveArchive(label, rebuilt);
        foreach (var (name, entry) in verified.Chunks)
        {
            byte[] readback = verified.Payload(name, entry);
            if (!changes.TryGetValue(name, out byte[]? expected))
            {
                var untouched = archive.Chunks.Single(chunk => chunk.Key == name).Value;
                if (!archive.Payload(name, untouched).AsSpan().SequenceEqual(readback))
                    throw new InvalidDataException($"Untouched chunk {name} changed during rewriting.");
                continue;
            }

            var root = verified.Parse(name, entry, readback);
            if (!expected.AsSpan().SequenceEqual(readback) || root.HasError || root.End != readback.Length)
                throw new InvalidDataException($"Readback failed for rewritten chunk {name}.");
            var check = new ChunkCleanup(readback, label);
            check.Analyze(root);
            if (check.HasEdits)
                throw new InvalidDataException($"Rewritten chunk {name} still contains data scheduled for cleanup.");
        }

        return new ArchiveReplacement(SHA256.HashData(original), rebuilt);
    }

    public static string SuggestCopyPath(ScanResult plan)
    {
        string stem = plan.Source.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar) + " - Firearms removed";
        string target = stem;
        for (int suffix = 2; Directory.Exists(target) || File.Exists(target); suffix++)
            target = $"{stem} ({suffix})";
        return target;
    }

    public static string CreateCopy(ScanResult plan, string destination, IProgress<CleanupProgress>? progress = null,
        CancellationToken token = default)
    {
        if (!plan.CanCreateCopy)
            throw new InvalidOperationException("The scan found no changes to apply.");
        destination = Path.GetFullPath(destination);
        string parent = Path.GetDirectoryName(destination) ?? throw new IOException("Choose a new world folder.");
        string relative = Path.GetRelativePath(plan.Source, destination);
        if (!Path.IsPathRooted(relative) && relative != ".." && !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal))
            throw new IOException("The copy must be outside the original world folder.");
        if (!Directory.Exists(parent) || File.Exists(destination) || Directory.Exists(destination))
            throw new IOException("Choose a new folder name in an existing directory.");
        EnsureUnchanged(plan.Source, plan.Files);

        string staging = Path.Combine(parent, ".firearms-cleaner-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(staging);
        try
        {
            for (int i = 0; i < plan.Files.Count; i++)
            {
                token.ThrowIfCancellationRequested();
                var entry = plan.Files[i];
                if (i % 8 == 0)
                    progress?.Report(new CleanupProgress("Creating clean copy", i, plan.Files.Count));
                string source = Path.Combine(plan.Source, entry.RelativePath);
                string target = Path.Combine(staging, entry.RelativePath);
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                if (plan.Replacements.TryGetValue(entry.RelativePath, out var replacement))
                {
                    using var original = File.OpenRead(source);
                    if (!SHA256.HashData(original).AsSpan().SequenceEqual(replacement.SourceHash))
                        throw new IOException($"{entry.RelativePath} changed since scanning. Scan again.");
                    File.WriteAllBytes(target, replacement.Bytes);
                    using var written = File.OpenRead(target);
                    if (!SHA256.HashData(written).AsSpan().SequenceEqual(SHA256.HashData(replacement.Bytes)))
                        throw new IOException($"Write verification failed for {entry.RelativePath}.");
                }
                else
                    File.Copy(source, target);
            }

            var metadata = ReadMetadata(staging);
            metadata["$Value"]!["Meta"]!["DisplayName"] = Path.GetFileName(destination);
            File.WriteAllText(Path.Combine(staging, MetadataName), metadata.ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
            EnsureUnchanged(plan.Source, plan.Files);
            token.ThrowIfCancellationRequested();
            Directory.Move(staging, destination);
            progress?.Report(new CleanupProgress("Copy verified", plan.Files.Count, plan.Files.Count));
            return destination;
        }
        catch
        {
            try { Directory.Delete(staging, recursive: true); }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
            throw;
        }
    }

    private static JsonNode ReadMetadata(string path)
    {
        string metadata = Path.Combine(path, MetadataName);
        if (!File.Exists(metadata))
            throw new InvalidDataException("Choose the top-level Space Engineers 2 world folder.");
        var json = JsonNode.Parse(File.ReadAllText(metadata));
        if (json?["$Value"]?["Meta"] is not JsonObject)
            throw new InvalidDataException("The save metadata format is unsupported.");
        return json;
    }

    private static List<FileStamp> Snapshot(string root)
    {
        var files = new List<FileStamp>();
        Collect(new DirectoryInfo(root), isRoot: true);
        return files.OrderBy(entry => entry.RelativePath, StringComparer.OrdinalIgnoreCase).ToList();

        void Collect(DirectoryInfo folder, bool isRoot)
        {
            if (folder.Attributes.HasFlag(FileAttributes.ReparsePoint))
                throw new IOException("Select a local save folder without symbolic links or junctions.");
            foreach (var entry in folder.EnumerateFileSystemInfos())
            {
                if (isRoot && IsCheckpointDirectory(entry.Name))
                    continue;
                if (entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
                    throw new IOException($"The save contains a symbolic link or junction named {entry.Name}.");
                if (entry is DirectoryInfo directory)
                    Collect(directory, isRoot: false);
                else if (entry is FileInfo file)
                    files.Add(new FileStamp(Path.GetRelativePath(root, file.FullName), file.Length, file.LastWriteTimeUtc));
            }
        }
    }

    private static void EnsureUnchanged(string source, IReadOnlyList<FileStamp> expected)
    {
        if (!expected.SequenceEqual(Snapshot(source)))
            throw new IOException("The original world changed during this operation. Close the game and scan it again.");
    }
}
