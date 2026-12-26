#nullable enable
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using N_m3u8DL_RE_GUI.Core.Jobs;

namespace N_m3u8DL_RE_GUI.ViewModels;

public class CloseConfirmationJobItem
{
    public string Name { get; }
    public string State { get; }

    public CloseConfirmationJobItem(string name, string state)
    {
        Name = name;
        State = state;
    }

    // A list item takes its UIA name from ToString(); the default would read out the type name.
    public override string ToString() => $"{Name}, {State}";
}

public class CloseConfirmationViewModel : INotifyPropertyChanged
{
    public IReadOnlyList<CloseConfirmationJobItem> Jobs { get; }
    public int Count => Jobs.Count;
    public string TitleText => FormatTitle(Count);

    public event PropertyChangedEventHandler? PropertyChanged;

    public CloseConfirmationViewModel(IEnumerable<DownloadJob> jobs)
        : this((jobs ?? throw new ArgumentNullException(nameof(jobs)))
            .Select(j => new CloseConfirmationJobItem(j.DisplayName, JobRowViewModel.GetLocalizedState(j.State)))
            .ToList())
    {
    }

    public CloseConfirmationViewModel(IReadOnlyList<CloseConfirmationJobItem> jobs)
    {
        Jobs = jobs ?? throw new ArgumentNullException(nameof(jobs));
        Services.LanguageService.Default.LanguageChanged += OnLanguageChanged;
    }

    public static string FormatTitle(int count)
    {
        if (count == 1)
        {
            var pattern = Services.LanguageService.Default.GetString("Str_CloseConfirmTitle_Single", "Stop 1 download and close?");
            return string.Format(pattern, count);
        }
        else
        {
            var pattern = Services.LanguageService.Default.GetString("Str_CloseConfirmTitle_Plural", "Stop {0} downloads and close?");
            return string.Format(pattern, count);
        }
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TitleText)));
    }

    /// <summary>Unsubscribes from global language service events to prevent memory leaks.</summary>
    public void Detach()
    {
        Services.LanguageService.Default.LanguageChanged -= OnLanguageChanged;
    }
}
