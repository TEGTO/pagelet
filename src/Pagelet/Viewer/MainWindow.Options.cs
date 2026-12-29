using System.Drawing;
using Pagelet.App;
using Pagelet.Settings;

namespace Pagelet.Viewer;

internal sealed unsafe partial class MainWindow
{
    private bool _showsOptions;

    // For tests: null while closed.
    public Rectangle? OptionsBounds => _showsOptions ? OptionsPanel.Bounds(Bar, _dpiScale) : null;

    private IReadOnlyList<BarItem> OptionsItems => OptionsBounds is { } panel ? OptionsPanel.Items(panel, _dpiScale) : [];

    private void ShowOptions(bool isOpen)
    {
        _showsOptions = isOpen;
        Resize(); // in full screen the bar comes and goes with it
    }

    private void RunOption(ViewCommand command)
    {
        switch (command)
        {
            case ViewCommand.ShowLicence:
                _actions.OpenAddress(AppInfo.Licence);
                return;
            case ViewCommand.ShowSource:
                _actions.OpenAddress(AppInfo.Source);
                return;
        }

        Change(command switch
        {
            ViewCommand.WindowsTheme => _settings with { Theme = Theme.Windows },
            ViewCommand.DarkTheme => _settings with { Theme = Theme.Dark },
            ViewCommand.LightTheme => _settings with { Theme = Theme.Light },
            ViewCommand.OpenAtFitWidth => _settings with { DefaultZoom = DefaultZoom.FitWidth },
            ViewCommand.OpenAtFitPage => _settings with { DefaultZoom = DefaultZoom.FitPage },
            ViewCommand.OpenAtActualSize => _settings with { DefaultZoom = DefaultZoom.ActualSize },
            ViewCommand.ScrollSmoothly or ViewCommand.ScrollAtOnce => _settings with { SmoothScrolling = command == ViewCommand.ScrollSmoothly },
            _ => _settings with { WriteIntoPdf = command == ViewCommand.KeepInPdf },
        });
        ApplyTheme();
        if (_actions.Changes.IsPreferred == _settings.WriteIntoPdf)
        {
            _actions.Changes.IsPreferred = !_settings.WriteIntoPdf;
            _tabs.ForEach(t => t.MoveChanges());
        }
    }

    private Zoom StartZoom => _settings.DefaultZoom switch
    {
        DefaultZoom.FitWidth => new Zoom(ZoomMode.FitWidth),
        DefaultZoom.ActualSize => Zoom.Custom(1),
        _ => new Zoom(ZoomMode.FitPage),
    };
}