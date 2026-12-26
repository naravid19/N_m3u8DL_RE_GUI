#nullable enable
using System;
using System.Windows;
using N_m3u8DL_RE_GUI.ViewModels;

namespace N_m3u8DL_RE_GUI.Views;

public partial class CloseConfirmationWindow : Window
{
    public CloseConfirmationViewModel ViewModel { get; }

    public CloseConfirmationWindow(CloseConfirmationViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += (_, _) => Button_KeepOpen.Focus();
        Closed += (_, _) => ViewModel.Detach();
    }

    private void Button_KeepOpen_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
        Close();
    }

    private void Button_StopAndClose_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
        Close();
    }
}
