using System.IO;
using CommunityToolkit.Mvvm.ComponentModel;
using WifiManager.App.Services;

namespace WifiManager.App.ViewModels;

public sealed partial class SettingsViewModel : PageViewModel
{
    private readonly string _path;
    private readonly IUserInteraction _user;

    [ObservableProperty]
    private AppTheme _theme;

    [ObservableProperty]
    private int _autoScanSeconds;

    [ObservableProperty]
    private bool _measureLatency;

    [ObservableProperty]
    private bool _compactMenu;

    public SettingsViewModel(string path, IUserInteraction user)
        : base("Cài đặt", "Settings24", "Settings", "Giao diện và đo đạc")
    {
        _path = path;
        _user = user;
        Current = AppSettings.Load(path);
        _theme = Current.Theme;
        _autoScanSeconds = Current.AutoScanSeconds;
        _measureLatency = Current.MeasureLatency;
        _compactMenu = Current.CompactMenu;
    }

    public event Action? Changed;

    public AppSettings Current { get; private set; }

    partial void OnThemeChanged(AppTheme value) => Save();

    partial void OnAutoScanSecondsChanged(int value) => Save();

    partial void OnMeasureLatencyChanged(bool value) => Save();

    partial void OnCompactMenuChanged(bool value) => Save();

    private void Save()
    {
        Current = new AppSettings(Theme, AutoScanSeconds, MeasureLatency, CompactMenu);
        Changed?.Invoke();
        try
        {
            Current.Save(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _user.Notify("Không lưu được cài đặt", e.Message, isError: true);
        }
    }
}
