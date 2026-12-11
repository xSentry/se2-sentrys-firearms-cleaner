using System.Windows;

namespace SentrysFirearms.Cleaner.Desktop;

public partial class App : Application
{
    private readonly Dictionary<string, object> normalPalette = new();

    protected override void OnStartup(StartupEventArgs e)
    {
        var defaults = new Dictionary<string, ResourceKey>
        {
            ["CanvasBrush"] = SystemColors.WindowBrushKey,
            ["SurfaceBrush"] = SystemColors.WindowBrushKey,
            ["InsetBrush"] = SystemColors.ControlBrushKey,
            ["LineBrush"] = SystemColors.WindowTextBrushKey,
            ["TextBrush"] = SystemColors.WindowTextBrushKey,
            ["MutedBrush"] = SystemColors.WindowTextBrushKey,
            ["AccentBrush"] = SystemColors.HighlightBrushKey,
            ["AccentInkBrush"] = SystemColors.HighlightTextBrushKey,
            ["HoverBrush"] = SystemColors.ControlBrushKey,
            ["ErrorBrush"] = SystemColors.WindowTextBrushKey
        };
        foreach (string key in defaults.Keys)
            normalPalette.Add(key, Resources[key]);

        void ApplyPalette()
        {
            foreach (var (key, value) in defaults)
                Resources[key] = SystemParameters.HighContrast ? FindResource(value) : normalPalette[key];
        }
        ApplyPalette();
        SystemParameters.StaticPropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(SystemParameters.HighContrast))
                Dispatcher.Invoke(ApplyPalette);
        };
        base.OnStartup(e);
    }
}
