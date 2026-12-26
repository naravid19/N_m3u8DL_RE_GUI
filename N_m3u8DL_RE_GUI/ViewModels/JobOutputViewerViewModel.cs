#nullable enable
using System.ComponentModel;
using System.Runtime.CompilerServices;
using N_m3u8DL_RE_GUI.Core.Jobs;

namespace N_m3u8DL_RE_GUI.ViewModels;

public enum OutputViewerTab
{
    Log,
    Command
}

/// <summary>
/// State of the viewer under the Job List: which Job is selected, which tab is shown
/// and whether the body is collapsed. The log text itself lives in the LogViewer control.
/// </summary>
public class JobOutputViewerViewModel : INotifyPropertyChanged
{
    private DownloadJob? _selectedJob;
    private OutputViewerTab _activeTab = OutputViewerTab.Log;
    private bool _isCollapsed;

    public DownloadJob? SelectedJob => _selectedJob;
    public string SelectedJobName => _selectedJob?.DisplayName ?? string.Empty;
    public string CommandText => _selectedJob?.Command ?? string.Empty;

    public OutputViewerTab ActiveTab
    {
        get => _activeTab;
        private set
        {
            if (_activeTab == value) return;
            _activeTab = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsLogTab));
            OnPropertyChanged(nameof(IsCommandTab));
        }
    }

    public bool IsLogTab => ActiveTab == OutputViewerTab.Log;
    public bool IsCommandTab => ActiveTab == OutputViewerTab.Command;

    public bool IsCollapsed
    {
        get => _isCollapsed;
        private set
        {
            if (_isCollapsed == value) return;
            _isCollapsed = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(CollapseIconKey));
        }
    }

    /// <summary>Resource key of the chevron: up to expand a collapsed viewer, down to collapse it.</summary>
    public string CollapseIconKey => IsCollapsed ? "Icon.ExpandLess" : "Icon.ExpandMore";

    public event PropertyChangedEventHandler? PropertyChanged;

    /// <summary>Points the viewer at a Job (or at nothing). The tab and collapse choices are kept.</summary>
    public void SelectJob(DownloadJob? job)
    {
        _selectedJob = job;
        OnPropertyChanged(nameof(SelectedJob));
        OnPropertyChanged(nameof(SelectedJobName));
        OnPropertyChanged(nameof(CommandText));
    }

    public void SelectTab(OutputViewerTab tab) => ActiveTab = tab;

    public void ToggleCollapse() => IsCollapsed = !IsCollapsed;

    /// <summary>The Command tab copies the exact command; the Log tab copies the log that is on screen.</summary>
    public string GetTextToCopy(string logText) => IsCommandTab ? CommandText : logText;

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
        => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
}
