#nullable enable
using System;
using System.ComponentModel;
using N_m3u8DL_RE_GUI.Core.Resume;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.ViewModels;

public class DiscardConfirmationViewModel : INotifyPropertyChanged
{
    public string DownloadName { get; }
    public string SizeOnDisk { get; }
    public string? FolderPath { get; }

    public string TitleText => LanguageService.Default.GetString("Str_DiscardConfirmTitle", "Discard the unfinished download?");

    public string FolderPathDisplay => !string.IsNullOrWhiteSpace(FolderPath)
        ? FolderPath
        : LanguageService.Default.GetString("Str_DiscardConfirmNoFolder", "No files on disk");

    public string DeleteButtonText => string.Format(
        LanguageService.Default.GetString("Str_DiscardConfirmDelete", "Delete {0}"),
        SizeOnDisk);

    public string DeleteButtonAccessibleName => DeleteButtonText;

    public string DownloadRowAccessibleName =>
        $"{LanguageService.Default.GetString("Str_DiscardConfirmDownloadLabel", "Download")}: {DownloadName}";

    public string SizeRowAccessibleName =>
        $"{LanguageService.Default.GetString("Str_DiscardConfirmOnDiskLabel", "On disk")}: {SizeOnDisk}";

    public string FolderRowAccessibleName =>
        $"{LanguageService.Default.GetString("Str_DiscardConfirmFolderLabel", "Folder")}: {FolderPathDisplay}";

    public event PropertyChangedEventHandler? PropertyChanged;

    public DiscardConfirmationViewModel(ResumeJob job, string? folderPath)
        : this(
            string.IsNullOrWhiteSpace(job?.SaveName)
                ? LanguageService.Default.GetString("Str_ResumeTitleUnnamed", "Unfinished download")
                : job.SaveName.Trim(),
            ResumeBannerText.FormatByteSize(job?.ExistingBytes ?? 0),
            folderPath)
    {
    }

    public DiscardConfirmationViewModel(string downloadName, string sizeOnDisk, string? folderPath)
    {
        DownloadName = string.IsNullOrWhiteSpace(downloadName)
            ? LanguageService.Default.GetString("Str_ResumeTitleUnnamed", "Unfinished download")
            : downloadName.Trim();
        SizeOnDisk = sizeOnDisk ?? "0 B";
        FolderPath = folderPath;
        LanguageService.Default.LanguageChanged += OnLanguageChanged;
    }

    private void OnLanguageChanged(object? sender, EventArgs e)
    {
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(TitleText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FolderPathDisplay)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeleteButtonText)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DeleteButtonAccessibleName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(DownloadRowAccessibleName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(SizeRowAccessibleName)));
        PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(nameof(FolderRowAccessibleName)));
    }

    /// <summary>Unsubscribes from global language service events to prevent memory leaks.</summary>
    public void Detach()
    {
        LanguageService.Default.LanguageChanged -= OnLanguageChanged;
    }

    public override string ToString() => $"{DownloadName}, {SizeOnDisk}, {FolderPathDisplay}";
}
