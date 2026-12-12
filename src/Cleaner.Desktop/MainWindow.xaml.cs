using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using Microsoft.Win32;

namespace SentrysFirearms.Cleaner.Desktop;

public partial class MainWindow : Window
{
    private string? gameDirectory;
    private string? gameBuild;
    private string? source;
    private string? completedCopy;
    private ScanResult? scan;
    private CancellationTokenSource? operation;
    private readonly List<WorldEntry> worlds;

    public MainWindow()
    {
        InitializeComponent();
        gameDirectory = GameInstallation.Detect();
        UpdateGameText();
        worlds = SaveCleaner.RecentWorlds().ToList();
        Worlds.ItemsSource = worlds;
        if (worlds.Count > 0)
            Worlds.SelectedIndex = 0;
        else
            UpdateSelection(null);
        SourceInitialized += (_, _) => SetTitleBar();
    }

    private void SetTitleBar()
    {
        int dark = SystemParameters.HighContrast ? 0 : 1;
        if (OperatingSystem.IsWindowsVersionAtLeast(10, 0, 17763))
            DwmSetWindowAttribute(new WindowInteropHelper(this).Handle, 20, ref dark, sizeof(int));
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);

    private void WorldChanged(object sender, SelectionChangedEventArgs args) =>
        UpdateSelection((Worlds.SelectedItem as WorldEntry)?.Directory);

    private void UpdateSelection(string? directory)
    {
        source = directory;
        scan = null;
        completedCopy = null;
        Results.ItemsSource = null;
        ResultCount.Text = "";
        EmptyState.Visibility = Visibility.Visible;
        EmptyText.Text = "Scan the selected world to preview changes.";
        SourcePath.Text = directory ?? "Browse to a folder containing a Space Engineers 2 save.";
        SourcePath.ToolTip = directory;
        Status("Ready to scan", "The original save stays available as your backup.");
        RefreshControls();
    }

    private void BrowseSave(object sender, RoutedEventArgs args)
    {
        string initial = source ?? SaveCleaner.DefaultSaveDirectory;
        var picker = new OpenFolderDialog { Title = "Choose a Space Engineers 2 save folder" };
        if (Directory.Exists(initial)) picker.InitialDirectory = initial;
        if (picker.ShowDialog(this) != true) return;
        var existing = worlds.FirstOrDefault(entry => StringComparer.OrdinalIgnoreCase.Equals(entry.Directory, picker.FolderName));
        if (existing is null)
        {
            existing = new WorldEntry(picker.FolderName, Path.GetFileName(picker.FolderName), DateTime.Now);
            worlds.Insert(0, existing);
            Worlds.Items.Refresh();
        }
        Worlds.SelectedItem = existing;
    }

    private void BrowseGame(object sender, RoutedEventArgs args)
    {
        var picker = new OpenFolderDialog { Title = "Choose the Space Engineers 2 Game2 folder" };
        if (gameDirectory is not null) picker.InitialDirectory = gameDirectory;
        if (picker.ShowDialog(this) != true) return;
        gameDirectory = picker.FolderName;
        UpdateGameText();
        UpdateSelection(source);
    }

    private void UpdateGameText()
    {
        gameBuild = null;
        GameText.ToolTip = gameDirectory;
        try
        {
            gameBuild = gameDirectory is null ? null : GameInstallation.GetVersion(gameDirectory);
            GameText.Text = gameBuild is null ? "Choose your Space Engineers 2 installation." : $"Space Engineers 2 build {gameBuild}";
        }
        catch (InvalidDataException ex)
        {
            GameText.Text = ex.Message;
        }
    }

    private async void ScanSave(object sender, RoutedEventArgs args)
    {
        if (source is null) return;
        if (gameDirectory is null)
        {
            Status("Game installation needed", "Choose the Game2 folder to use the installed VRage reader.", error: true);
            GameButton.Focus();
            return;
        }

        string selected = source;
        scan = null;
        completedCopy = null;
        Results.ItemsSource = null;
        ResultCount.Text = "";
        EmptyState.Visibility = Visibility.Visible;
        EmptyText.Text = "Reading save archives…";
        await RunOperation("Scanning save", "Checking inventories, dropped items, and offloaded areas.", async (progress, token) =>
        {
            GameInstallation.Configure(gameDirectory);
            scan = await Task.Run(() => SaveCleaner.Scan(selected, progress, token), token);
            var rows = scan.Findings.GroupBy(finding => new { finding.Kind, finding.Item, finding.Location, finding.Archive })
                .Select(group => new ResultRow(group.Key.Item, ActionText(group.Key.Kind),
                    group.Sum(finding => finding.Quantity) is > 0 and var quantity ? quantity.ToString("0.##") : "—",
                    group.Key.Location + (group.Key.Archive.StartsWith("Blobs", StringComparison.OrdinalIgnoreCase) ? " · offloaded" : "")))
                .OrderBy(row => row.Item).ToList();
            Results.ItemsSource = rows;
            EmptyState.Visibility = rows.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            EmptyText.Text = "No Firearms items or mod entry were found.";
            ResultCount.Text = $"{scan.ArchiveCount:N0} archives checked";
            bool deferred = scan.Findings.Any(item => item.Kind == FindingKind.Deferred);
            if (scan.CanCreateCopy)
                Status("Ready to create a copy", deferred
                    ? "The game will try to resolve the references marked in the preview when it loads the copy."
                    : $"Output folder: {Path.GetFileName(SaveCleaner.SuggestCopyPath(scan))}");
            else
                Status("Nothing to change", deferred ? "Only references handled by the game were found." : "You can select another world to scan.");
        });
    }

    private async void CreateCopy(object sender, RoutedEventArgs args)
    {
        if (scan is not { CanCreateCopy: true } plan) return;
        Process[] gameProcesses = Process.GetProcessesByName("SpaceEngineers2");
        foreach (Process gameProcess in gameProcesses) gameProcess.Dispose();
        if (gameProcesses.Length > 0)
        {
            Status("Close Space Engineers 2 first", "Exit the game, then select Create cleaned copy again.", error: true);
            return;
        }

        string destination = SaveCleaner.SuggestCopyPath(plan);
        await RunOperation("Creating cleaned copy", Path.GetFileName(destination), async (progress, token) =>
        {
            completedCopy = await Task.Run(() => SaveCleaner.CreateCopy(plan, destination, progress, token), token);
            Status("Cleaned copy created", $"Open {Path.GetFileName(completedCopy)} in the game to verify the load.");
        });
    }

    private async Task RunOperation(string title, string detail, Func<IProgress<CleanupProgress>, CancellationToken, Task> work)
    {
        using var cancellation = new CancellationTokenSource();
        operation = cancellation;
        Status(title, detail);
        RefreshControls();
        Progress.Value = 0;
        Progress.IsIndeterminate = true;
        var progress = new Progress<CleanupProgress>(update =>
        {
            if (operation != cancellation) return;
            Progress.IsIndeterminate = update.Total == 0;
            Progress.Maximum = Math.Max(1, update.Total);
            Progress.Value = update.Completed;
        });
        try
        {
            await work(progress, cancellation.Token);
        }
        catch (OperationCanceledException)
        {
            EmptyText.Text = "Scan the selected world to preview changes.";
            Status("Cancelled", "The original save is still available.");
        }
        catch (Exception ex)
        {
            EmptyText.Text = "No preview available.";
            Status("The cleaner stopped", ex.Message, error: true);
        }
        finally
        {
            operation = null;
            RefreshControls();
        }
    }

    private void OpenCopy(object sender, RoutedEventArgs args)
    {
        if (completedCopy is not null && Directory.Exists(completedCopy))
            Process.Start(new ProcessStartInfo { FileName = completedCopy, UseShellExecute = true });
    }

    private void CancelOperation(object sender, RoutedEventArgs args) => operation?.Cancel();

    protected override void OnClosing(CancelEventArgs e)
    {
        if (operation is not null)
        {
            e.Cancel = true;
            operation.Cancel();
            Status("Cancelling", "Wait for the current operation to stop before closing.");
        }
        base.OnClosing(e);
    }

    private void Status(string title, string detail, bool error = false)
    {
        StatusText.Text = title;
        StatusText.SetResourceReference(TextBlock.ForegroundProperty, error ? "ErrorBrush" : "TextBrush");
        StatusDetail.Text = detail;
    }

    private void RefreshControls()
    {
        bool untestedGame = gameBuild is not null && !GameInstallation.IsTestedVersion(gameBuild);
        bool untestedSave = scan?.IsTestedSaveBuild == false;
        string? warning = (untestedGame, untestedSave) switch
        {
            (true, true) => "This game build and save build have not been tested with the cleaner.",
            (true, false) => "This game build has not been tested with the cleaner.",
            (false, true) => "This save build has not been tested with the cleaner.",
            _ => null
        };
        CompatibilityWarning.Text = warning is null ? "" : $"{warning} Tested builds {GameInstallation.TestedBuilds}.";
        CompatibilityWarning.Visibility = warning is null ? Visibility.Collapsed : Visibility.Visible;

        bool busy = operation is not null;
        Worlds.IsEnabled = BrowseButton.IsEnabled = GameButton.IsEnabled = !busy;
        ScanButton.IsEnabled = !busy && source is not null;
        CreateButton.IsEnabled = !busy && completedCopy is null && scan is { CanCreateCopy: true };
        CancelButton.Visibility = Progress.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
        OpenCopyButton.Visibility = completedCopy is null ? Visibility.Collapsed : Visibility.Visible;
    }

    private static string ActionText(FindingKind kind) => kind switch
    {
        FindingKind.Inventory => "Remove from inventory",
        FindingKind.Pickup => "Remove pickup",
        FindingKind.Projectile => "Repair saved reference",
        FindingKind.WorkshopEntry => "Disable in the copy",
        FindingKind.Deferred => "Leave for game to resolve",
        _ => kind.ToString()
    };

    public sealed record ResultRow(string Item, string Action, string Quantity, string Location);
}
