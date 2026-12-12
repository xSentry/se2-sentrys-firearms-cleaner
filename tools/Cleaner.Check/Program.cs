using System.Security.Cryptography;
using SentrysFirearms.Cleaner;

if (args.Length != 1 && args.Length != 2)
{
    Console.Error.WriteLine("Usage: Cleaner.Check <save-directory> [new-output-directory]");
    return 2;
}

try
{
    string gameDirectory = GameInstallation.Detect() ?? throw new InvalidOperationException("Game installation not found.");
    string gameVersion = GameInstallation.GetVersion(gameDirectory);
    if (!GameInstallation.IsTestedVersion(gameVersion))
        Console.Error.WriteLine($"Warning: Game build {gameVersion} has not been tested. Tested builds {GameInstallation.TestedBuilds}.");
    GameInstallation.Configure(gameDirectory);
    string source = Path.GetFullPath(args[0]);
    var before = args.Length == 2 ? ContentHashes(source) : null;
    ScanResult plan = SaveCleaner.Scan(source);
    if (!plan.IsTestedSaveBuild)
        Console.Error.WriteLine($"Warning: This save build has not been tested. Tested builds {GameInstallation.TestedBuilds}.");
    Console.WriteLine($"{plan.WorldName} | {plan.ArchiveCount} archives | {plan.ChangedFiles} planned archive edits");
    foreach (var group in plan.Findings.GroupBy(finding => new { finding.Kind, finding.Item }))
        Console.WriteLine($"{group.Key.Kind,-14} {group.Key.Item,-24} {group.Count(),4} records / {group.Sum(item => item.Quantity),5} units / {group.Select(item => item.Archive).Distinct().Count(),3} chunks");

    if (args.Length == 2)
    {
        string destination = SaveCleaner.CreateCopy(plan, args[1]);
        ScanResult after = SaveCleaner.Scan(destination);
        if (after.CanCreateCopy || after.Findings.Any(finding => finding.Kind != FindingKind.Deferred))
            throw new InvalidDataException("The copied save still contains actionable cleanup targets.");
        if (!before!.SequenceEqual(ContentHashes(source)))
            throw new IOException("The original fixture changed.");
        foreach (var file in before!)
        {
            if (plan.Replacements.ContainsKey(file.Key) || file.Key == ".container-info")
                continue;
            string path = Path.Combine(destination, file.Key);
            if (!File.Exists(path) || file.Value != Hash(path))
                throw new IOException($"Unrelated file changed in the copy: {file.Key}.");
        }
        Console.WriteLine($"Pass: source hashes intact, unchanged files match, and {after.ArchiveCount} archives rescanned.");
        Console.WriteLine($"Deferred reference notices: {after.Findings.Count}. Output: {destination}");
    }
    return 0;
}
catch (Exception error)
{
    Console.Error.WriteLine(error);
    return 1;
}

static SortedDictionary<string, string> ContentHashes(string root)
{
    var files = new SortedDictionary<string, string>(StringComparer.OrdinalIgnoreCase);
    foreach (string file in Directory.EnumerateFiles(root, "*", SearchOption.AllDirectories))
    {
        string relative = Path.GetRelativePath(root, file);
        if (!SaveCleaner.IsCheckpointDirectory(relative.Split(Path.DirectorySeparatorChar, 2)[0]))
            files.Add(relative, Hash(file));
    }
    return files;
}

static string Hash(string file)
{
    using var stream = File.OpenRead(file);
    return Convert.ToHexString(SHA256.HashData(stream));
}
