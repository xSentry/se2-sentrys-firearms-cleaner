using System.Diagnostics;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Keen.VRage.Library.Memory;
using Keen.VRage.Library.Reflection;
using Keen.VRage.Library.Serialization;
using Microsoft.Win32;

namespace SentrysFirearms.Cleaner;

public static partial class GameInstallation
{
    public const string SupportedVersion = "4.1.1.90";
    private static readonly Lock Gate = new();
    private static string? directory;
    private static bool metadataLoaded;

    public static string? Detect()
    {
        string? configured = Environment.GetEnvironmentVariable("SE2_GAME_DIR");
        if (configured is not null && File.Exists(Path.Combine(configured, "SpaceEngineers2.exe")))
            return configured;
        if (!OperatingSystem.IsWindows())
            return null;

        string? steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam")?.GetValue("SteamPath") as string;
        steam ??= Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86), "Steam");
        var libraries = new List<string> { steam };
        string libraryList = Path.Combine(steam, "steamapps", "libraryfolders.vdf");
        if (File.Exists(libraryList))
        {
            foreach (Match match in LibraryPath().Matches(File.ReadAllText(libraryList)))
                libraries.Add(match.Groups[1].Value.Replace("\\\\", "\\", StringComparison.Ordinal));
        }

        return libraries.Select(path => Path.Combine(path, "steamapps", "common", "SpaceEngineers2", "Game2"))
            .FirstOrDefault(path => File.Exists(Path.Combine(path, "SpaceEngineers2.exe")));
    }

    public static string CheckVersion(string gameDirectory)
    {
        string exe = Path.Combine(gameDirectory, "SpaceEngineers2.exe");
        if (!File.Exists(exe) || !File.Exists(Path.Combine(gameDirectory, "VRage.Library.dll")))
            throw new InvalidDataException("Choose the Game2 folder of your Space Engineers 2 installation.");
        string? version = FileVersionInfo.GetVersionInfo(exe).FileVersion;
        if (version != SupportedVersion)
            throw new InvalidDataException($"Game build {version ?? "unknown"} is unsupported. This release requires {SupportedVersion}.");
        return version;
    }

    public static void Configure(string gameDirectory)
    {
        gameDirectory = Path.GetFullPath(gameDirectory);
        CheckVersion(gameDirectory);
        lock (Gate)
        {
            if (directory is not null)
            {
                if (!StringComparer.OrdinalIgnoreCase.Equals(directory, gameDirectory))
                    throw new InvalidOperationException("Restart the cleaner before changing the game installation.");
                return;
            }
            directory = gameDirectory;
            AssemblyLoadContext.Default.Resolving += ResolveGameAssembly;
        }
    }

    private static Assembly? ResolveGameAssembly(AssemblyLoadContext context, AssemblyName name)
    {
        string path = Path.Combine(directory!, name.Name + ".dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    internal static void PrepareReader()
    {
        if (directory is null)
            throw new InvalidOperationException("Configure the game installation before reading a save.");
        if (!BumpAllocator.Instance.Initialized)
            BumpAllocator.Instance.Initialize();
        lock (Gate)
        {
            if (metadataLoaded)
                return;
            MetadataManager.Instance.PushContext(typeof(SerializationContext).Assembly);
            metadataLoaded = true;
        }
    }

    [GeneratedRegex("\"path\"\\s+\"([^\"]+)\"")]
    private static partial Regex LibraryPath();
}
