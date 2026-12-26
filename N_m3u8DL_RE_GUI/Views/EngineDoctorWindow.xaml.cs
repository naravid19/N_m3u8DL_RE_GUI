#nullable enable
using System;
using System.Diagnostics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Media;
using N_m3u8DL_RE_GUI.Core.Entities;
using N_m3u8DL_RE_GUI.Services;

namespace N_m3u8DL_RE_GUI.Views;

public partial class EngineDoctorWindow : Window
{
    private EngineDoctorResult _result;
    private readonly Func<Task<EngineDoctorResult>>? _retryRunner;
    private readonly Action? _onGetEngine;
    private CancellationTokenSource? _copyCts;

    public Action? OnNavigateToFfmpegPath { get; set; }

    public EngineDoctorWindow(EngineDoctorReport report)
        : this(new EngineDoctorResult(EngineDoctorStatus.Success, report ?? throw new ArgumentNullException(nameof(report))))
    {
    }

    public EngineDoctorWindow(
        EngineDoctorResult result,
        Func<Task<EngineDoctorResult>>? retryRunner = null,
        Action? onGetEngine = null)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        _retryRunner = retryRunner;
        _onGetEngine = onGetEngine;

        InitializeComponent();

        ApplyResult(_result);
    }

    public void ApplyResult(EngineDoctorResult result)
    {
        _result = result ?? throw new ArgumentNullException(nameof(result));
        var state = ToolCheckStateResolver.Resolve(result);

        TextBlock_Title.Text = state.Title;
        TextBlock_Lead.Text = state.Lead;
        Button_TryAgain.IsDefault = false;

        if (state.HasBanner)
        {
            Border_RequiredBanner.Visibility = Visibility.Visible;
            TextBlock_BannerTitle.Text = state.BannerTitle;
            TextBlock_BannerBody.Text = state.BannerBody;
            Button_BannerAction.Visibility = state.BannerActionText != null ? Visibility.Visible : Visibility.Collapsed;
            Button_BannerAction.Content = state.BannerActionText;
            AutomationProperties.SetName(Button_BannerAction, state.BannerActionText ?? "");
        }
        else
        {
            Border_RequiredBanner.Visibility = Visibility.Collapsed;
        }

        if (state.HasTable)
        {
            Border_RuntimeCard.Visibility = Visibility.Visible;
            Grid_ToolsTable.Visibility = Visibility.Visible;

            MinWidth = 700;
            MinHeight = 460;
            Width = 820;
            Height = state.HasBanner ? 710 : 620; // the banner takes about 90 px; keep all four rows visible
            SizeToContent = SizeToContent.Manual;
            WorkAreaFit.Apply(this);

            if (result.Report != null)
            {
                PopulateReport(result.Report);
            }

            Button_CopyReport.Visibility = Visibility.Visible;
            Button_GetEngine.Visibility = Visibility.Collapsed;
            Button_TryAgain.Visibility = Visibility.Collapsed;

            Button_Close.Style = (Style)FindResource("PrimaryButtonStyle");
            Button_Close.IsDefault = true;
        }
        else
        {
            Border_RuntimeCard.Visibility = Visibility.Collapsed;
            Grid_ToolsTable.Visibility = Visibility.Collapsed;

            MinHeight = 180;
            MinWidth = 440;
            Width = state.StateKind == ToolCheckStateKind.Timeout ? 480 : 520;
            SizeToContent = SizeToContent.Height;

            Button_CopyReport.Visibility = Visibility.Collapsed;

            if (state.CanGetEngine)
            {
                // The releases page is opened by the owner's existing Get Downloader path; with no
                // owner callback there is nothing to open, so the button is not offered.
                Button_GetEngine.Visibility = _onGetEngine != null ? Visibility.Visible : Visibility.Collapsed;
                Button_TryAgain.Visibility = Visibility.Collapsed;

                Button_Close.Style = (Style)FindResource("PrimaryButtonStyle");
                Button_Close.IsDefault = true;
            }
            else if (state.CanRetry)
            {
                Button_GetEngine.Visibility = Visibility.Collapsed;
                Button_TryAgain.Visibility = Visibility.Visible;
                Button_TryAgain.IsDefault = true;

                Button_Close.Style = (Style)FindResource("SecondaryButtonStyle");
                Button_Close.IsDefault = false;
            }
        }
    }

    private void PopulateReport(EngineDoctorReport report)
    {
        TextBlock_EngineVersion.Text = report.Application ?? "N_m3u8DL-RE";
        TextBlock_Runtime.Text = report.Runtime ?? ".NET";

        var osText = !string.IsNullOrEmpty(report.Os)
            ? $"{report.Os} · {report.OsArchitecture ?? "Unknown"}"
            : (report.OsArchitecture ?? "—");
        TextBlock_System.Text = osText;

        TextBlock_EnginePath.Text = report.Executable ?? "—";

        ItemsControl_Tools.ItemsSource = ToolCheckRowMapper.MapAll(report.Tools);
    }

    private void Button_BannerAction_Click(object sender, RoutedEventArgs e)
    {
        Close();
        OnNavigateToFfmpegPath?.Invoke();
    }

    private void Button_GetEngine_Click(object sender, RoutedEventArgs e)
    {
        _onGetEngine?.Invoke();
    }

    private async void Button_TryAgain_Click(object sender, RoutedEventArgs e)
    {
        if (_retryRunner == null) return;

        ShowChecking(true);
        try
        {
            var newResult = await _retryRunner();
            ApplyResult(newResult);
        }
        catch (Exception ex)
        {
            // Show it: a silent retry that changes nothing looks like a dead button.
            Trace.WriteLine($"[EngineDoctorWindow] Try again failed: {ex.Message}");
            ApplyResult(new EngineDoctorResult(EngineDoctorStatus.Failed, null, ex.Message));
        }
        finally
        {
            ShowChecking(false);
        }
    }

    /// <summary>A check can take up to 40 s; Try again says "Checking..." meanwhile, not only greyed out.</summary>
    internal void ShowChecking(bool checking)
    {
        Button_TryAgain.IsEnabled = !checking;
        Button_Close.IsEnabled = !checking;
        var key = checking ? "Str_UpdateChecking" : "Str_DoctorTryAgain";
        Button_TryAgain.SetResourceReference(ContentProperty, key);
        Button_TryAgain.SetResourceReference(AutomationProperties.NameProperty, key);
    }

    private async void Button_CopyReport_Click(object sender, RoutedEventArgs e)
    {
        if (_result.Report == null) return;
        var report = _result.Report;

        var sb = new StringBuilder();
        sb.AppendLine($"[Application] {report.Application}");
        sb.AppendLine($"[OS] {report.Os} ({report.OsArchitecture})");
        sb.AppendLine($"[Runtime] {report.Runtime}");
        sb.AppendLine($"[Executable] {report.Executable}");
        sb.AppendLine();
        sb.AppendLine("[Tools]");
        foreach (var tool in report.Tools)
        {
            sb.AppendLine($"- {tool.Name} (Required: {tool.Required}): {tool.Status} | Version: {tool.Version ?? tool.Detail ?? "-"} | Path: {tool.Path ?? "-"}");
        }

        try
        {
            // The clipboard can be held briefly by another program; retry before giving up.
            for (int attempt = 0; attempt < 3; attempt++)
            {
                try
                {
                    Clipboard.SetDataObject(sb.ToString(), true);
                    break;
                }
                catch (System.Runtime.InteropServices.ExternalException) when (attempt < 2)
                {
                    await Task.Delay(50);
                }
            }

            _copyCts?.Cancel();
            _copyCts = new CancellationTokenSource();
            var token = _copyCts.Token;

            var copiedText = LanguageService.Default.GetString("Str_DoctorCopied", "Copied");

            var stack = new StackPanel { Orientation = Orientation.Horizontal };
            var checkIcon = new System.Windows.Shapes.Path
            {
                Data = Geometry.Parse("M 2,7 L 5.5,10.5 L 12,3"),
                Stroke = (Brush)FindResource("OkBrush"),
                StrokeThickness = 2,
                StrokeStartLineCap = PenLineCap.Round,
                StrokeEndLineCap = PenLineCap.Round,
                StrokeLineJoin = PenLineJoin.Round,
                Width = 14,
                Height = 14,
                Margin = new Thickness(0, 0, 6, 0),
                VerticalAlignment = VerticalAlignment.Center
            };
            var textBlock = new TextBlock
            {
                Text = copiedText,
                VerticalAlignment = VerticalAlignment.Center
            };
            stack.Children.Add(checkIcon);
            stack.Children.Add(textBlock);

            Button_CopyReport.Content = stack;
            AutomationProperties.SetName(Button_CopyReport, copiedText);

            var peer = UIElementAutomationPeer.FromElement(Button_CopyReport)
                       ?? UIElementAutomationPeer.CreatePeerForElement(Button_CopyReport);
            peer?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);

            try
            {
                await Task.Delay(2000, token);
                if (!token.IsCancellationRequested && IsLoaded)
                {
                    Button_CopyReport.SetResourceReference(ContentProperty, "Str_DoctorCopy");
                    Button_CopyReport.SetResourceReference(AutomationProperties.NameProperty, "Str_DoctorCopy");
                }
            }
            catch (OperationCanceledException)
            {
                // Re-clicked or closed, ignore
            }
        }
        catch (Exception ex)
        {
            Trace.WriteLine($"[EngineDoctorWindow] Copy report failed: {ex.Message}");
            // No "Copied" was shown, so say why instead of leaving a button that did nothing.
            MessageBox.Show(this, ex.Message, LanguageService.Default.GetString("Str_Error", "Error"), MessageBoxButton.OK, MessageBoxImage.Warning);
        }
    }

    protected override void OnClosed(EventArgs e)
    {
        base.OnClosed(e);
        _copyCts?.Cancel();
        _copyCts?.Dispose();
        _copyCts = null;
    }

    private void Button_Close_Click(object sender, RoutedEventArgs e)
    {
        Close();
    }
}
