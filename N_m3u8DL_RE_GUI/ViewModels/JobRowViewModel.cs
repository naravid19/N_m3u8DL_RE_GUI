#nullable enable
using System;
using System.ComponentModel;
using System.Runtime.CompilerServices;
using System.Windows;
using N_m3u8DL_RE_GUI.Core.Jobs;

namespace N_m3u8DL_RE_GUI.ViewModels;

/// <summary>Colour of a job row's second line.</summary>
public enum JobRowTone { Normal, Warning, Error }

public class JobRowViewModel : INotifyPropertyChanged
{
    public DownloadJob Job { get; }

    public string Id => Job.Id;
    public JobKind Kind => Job.Kind;
    public string DisplayName => Job.DisplayName;
    public int Progress => Job.Progress;
    public string StatusText => string.IsNullOrWhiteSpace(Job.StatusText) ? GetDefaultStatusText(Job.State) : Job.StatusText;
    public JobState State => Job.State;

    public bool CanStop => Job.State is JobState.Running or JobState.Queued;
    public Visibility StopVisibility => Job.State is JobState.Running or JobState.Queued or JobState.Stopping ? Visibility.Visible : Visibility.Collapsed;
    // Resume rebuilds the job as an Engine run from its saved options. A Cloudflare, Abyss or
    // Batch job has no such rebuild, so offering it would silently run the wrong pipeline.
    // Those rows can still be re-run from the form, which loads the selected job's fields.
    // A start that never ran is the exception: its Resume runs the form, so any kind can offer it.
    public bool CanResume => (Job.State is JobState.Cancelled or JobState.Failed) && Job.Resume switch
    {
        JobResume.FromForm => true,
        JobResume.None => false,
        _ => Job.Kind == JobKind.Engine,
    };
    public Visibility ResumeVisibility => CanResume ? Visibility.Visible : Visibility.Collapsed;
    public Visibility OpenFolderVisibility => (Job.State == JobState.Succeeded && !string.IsNullOrWhiteSpace(Job.SaveDir)) ? Visibility.Visible : Visibility.Collapsed;
    public Visibility RemoveVisibility => Job.State is JobState.Succeeded or JobState.Failed or JobState.Cancelled ? Visibility.Visible : Visibility.Collapsed;

    /// <summary>
    /// True during pre-flight (connecting/parsing m3u8). Bytes end it as well as a percent does:
    /// a long video stays under 1% for a while.
    /// </summary>
    public bool IsIndeterminate => State == JobState.Running && Progress == 0 && Job.DownloadedSize == null;

    // Kind is a label, not a state: the badge stays neutral and colour is left to the state.
    public string KindBadgeText => Kind switch
    {
        JobKind.Engine => Services.LanguageService.Default.GetString("Str_JobKindEngine", "Engine"),
        JobKind.Cloudflare => Services.LanguageService.Default.GetString("Str_JobKindCF", "CF"),
        JobKind.Abyss => Services.LanguageService.Default.GetString("Str_JobKindAbyss", "Abyss"),
        JobKind.Batch => Services.LanguageService.Default.GetString("Str_JobKindBatch", "Batch"),
        _ => Kind.ToString()
    };

    /// <summary>Second line under the name: source host and stream format, or empty if unknown.</summary>
    public string Subline => JobSublineBuilder.Build(Job);

    public Visibility SublineVisibility => string.IsNullOrWhiteSpace(Subline) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Short text for the row; the full <see cref="StatusText"/> is its tooltip.</summary>
    public string RowStatus => State == JobState.Running && Progress > 0
        ? $"{Progress}%"
        : GetDefaultStatusText(State);

    /// <summary>The word after the progress bar: the state until the engine reports progress, then the percent.</summary>
    public string ProgressPercentText => State switch
    {
        JobState.Queued => GetLocalizedState(JobState.Queued),
        JobState.Stopping => GetLocalizedState(JobState.Stopping),
        JobState.Running when IsIndeterminate => Services.LanguageService.Default.GetString("Str_RowConnecting", "Connecting"),
        _ => $"{Progress}%"
    };

    /// <summary>
    /// Second line of the row: why a job failed or is still connecting, who stopped it, where it
    /// was saved, or else the source line (host and format).
    /// </summary>
    public string RowDetail => State switch
    {
        JobState.Failed => Job.LastProblem ?? StatusText,
        JobState.Cancelled => Services.LanguageService.Default.GetString("Str_RowStoppedByYou", "Stopped by you"),
        JobState.Succeeded when !string.IsNullOrWhiteSpace(Job.StatusText) => Job.StatusText,
        JobState.Running when IsIndeterminate && Job.LastProblem != null => Job.LastProblem,
        _ => Subline
    };

    public JobRowTone RowDetailTone => State switch
    {
        JobState.Failed => JobRowTone.Error,
        JobState.Running when IsIndeterminate && Job.LastProblem != null => JobRowTone.Warning,
        _ => JobRowTone.Normal
    };

    public Visibility RowDetailVisibility => string.IsNullOrWhiteSpace(RowDetail) ? Visibility.Collapsed : Visibility.Visible;

    /// <summary>Formatted size: for completed jobs keeps final size; for active jobs shows downloaded/total or recorded size; em dash when missing.</summary>
    public string SizeText
    {
        get
        {
            if (State == JobState.Succeeded)
            {
                return Job.TotalSize ?? Job.DownloadedSize ?? "—";
            }

            if (!string.IsNullOrEmpty(Job.DownloadedSize) && !string.IsNullOrEmpty(Job.TotalSize))
            {
                return $"{Job.DownloadedSize} / {Job.TotalSize}";
            }

            if (!string.IsNullOrEmpty(Job.DownloadedSize))
            {
                return Job.DownloadedSize;
            }

            if (!string.IsNullOrEmpty(Job.TotalSize))
            {
                return Job.TotalSize;
            }

            return "—";
        }
    }

    /// <summary>Formatted download speed: only shown while running, otherwise em dash.</summary>
    public string SpeedText => (State == JobState.Running && !string.IsNullOrEmpty(Job.Speed))
        ? Job.Speed
        : "—";

    /// <summary>Formatted remaining time: engine-reported time left while running, otherwise em dash.</summary>
    public string TimeLeftText => (State == JobState.Running && !string.IsNullOrEmpty(Job.TimeLeft))
        ? Job.TimeLeft
        : "—";

    public string SizeAccessibleName => $"{Services.LanguageService.Default.GetString("Str_HeaderSize", "Size")}: {SizeText}";
    public string SpeedAccessibleName => $"{Services.LanguageService.Default.GetString("Str_HeaderSpeed", "Speed")}: {SpeedText}";
    public string TimeLeftAccessibleName => $"{Services.LanguageService.Default.GetString("Str_HeaderTimeLeft", "Time left")}: {TimeLeftText}";

    /// <summary>Accessible name for the row state icon (never colour-only).</summary>
    public string StateAccessibleName => GetLocalizedState(State);

    /// <summary>Localizes the job state using the existing Str_State* keys.</summary>
    public static string GetLocalizedState(JobState state) => state switch
    {
        JobState.Running => Services.LanguageService.Default.GetString("Str_StateRunning", "Running"),
        JobState.Queued => Services.LanguageService.Default.GetString("Str_StateQueued", "Queued"),
        JobState.Stopping => Services.LanguageService.Default.GetString("Str_StateStopping", "Stopping"),
        JobState.Succeeded => Services.LanguageService.Default.GetString("Str_StateCompleted", "Completed"),
        JobState.Failed => Services.LanguageService.Default.GetString("Str_StateFailed", "Failed"),
        JobState.Cancelled => Services.LanguageService.Default.GetString("Str_StateStopped", "Stopped"),
        _ => state.ToString()
    };

    public event PropertyChangedEventHandler? PropertyChanged;

    // WPF shapes have no automation peer, so the row's own name is what a screen reader hears for the state icon.
    public override string ToString() => $"{DisplayName}, {StateAccessibleName}";

    public JobRowViewModel(DownloadJob job)
    {
        Job = job ?? throw new ArgumentNullException(nameof(job));
        Job.Changed += OnJobChanged;
        Services.LanguageService.Default.LanguageChanged += OnLanguageChanged;
    }

    /// <summary>Stops listening to the job and language changes once its row leaves the list.</summary>
    public void Detach()
    {
        Job.Changed -= OnJobChanged;
        Services.LanguageService.Default.LanguageChanged -= OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(RefreshLanguage);
        }
        else
        {
            RefreshLanguage();
        }
    }

    private void RefreshLanguage()
    {
        OnPropertyChanged(nameof(KindBadgeText));
        OnPropertyChanged(nameof(RowStatus));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(StateAccessibleName));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(RowDetail));
        OnPropertyChanged(nameof(SizeAccessibleName));
        OnPropertyChanged(nameof(SpeedAccessibleName));
        OnPropertyChanged(nameof(TimeLeftAccessibleName));
    }

    private void OnJobChanged(DownloadJob job)
    {
        var dispatcher = Application.Current?.Dispatcher;
        if (dispatcher != null && !dispatcher.CheckAccess())
        {
            dispatcher.BeginInvoke(RefreshAll);
        }
        else
        {
            RefreshAll();
        }
    }

    private void RefreshAll()
    {
        OnPropertyChanged(nameof(Progress));
        OnPropertyChanged(nameof(StatusText));
        OnPropertyChanged(nameof(RowStatus));
        OnPropertyChanged(nameof(IsIndeterminate));
        OnPropertyChanged(nameof(State));
        OnPropertyChanged(nameof(StateAccessibleName));
        OnPropertyChanged(nameof(ProgressPercentText));
        OnPropertyChanged(nameof(CanStop));
        OnPropertyChanged(nameof(StopVisibility));
        OnPropertyChanged(nameof(CanResume));
        OnPropertyChanged(nameof(ResumeVisibility));
        OnPropertyChanged(nameof(OpenFolderVisibility));
        OnPropertyChanged(nameof(RemoveVisibility));
        OnPropertyChanged(nameof(Subline));
        OnPropertyChanged(nameof(SublineVisibility));
        OnPropertyChanged(nameof(RowDetail));
        OnPropertyChanged(nameof(RowDetailTone));
        OnPropertyChanged(nameof(RowDetailVisibility));
        OnPropertyChanged(nameof(SizeText));
        OnPropertyChanged(nameof(SpeedText));
        OnPropertyChanged(nameof(TimeLeftText));
        OnPropertyChanged(nameof(SizeAccessibleName));
        OnPropertyChanged(nameof(SpeedAccessibleName));
        OnPropertyChanged(nameof(TimeLeftAccessibleName));
    }

    private string GetDefaultStatusText(JobState state) => state switch
    {
        JobState.Queued => Services.LanguageService.Default.GetString("Str_StatusQueued", "Queued"),
        JobState.Running => IsIndeterminate
            ? Services.LanguageService.Default.GetString("Str_StatusConnecting", "Connecting…")
            : Services.LanguageService.Default.GetString("Str_StatusDownloading", "Downloading…"),
        JobState.Stopping => Services.LanguageService.Default.GetString("Str_StatusStopping", "Stopping…"),
        JobState.Succeeded => Services.LanguageService.Default.GetString("Str_StatusCompleted", "Completed"),
        JobState.Failed => Services.LanguageService.Default.GetString("Str_StatusFailed", "Failed"),
        JobState.Cancelled => Services.LanguageService.Default.GetString("Str_StatusCancelled", "Cancelled."),
        _ => state.ToString()
    };

    protected void OnPropertyChanged([CallerMemberName] string? propertyName = null)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(propertyName));
    }
}
