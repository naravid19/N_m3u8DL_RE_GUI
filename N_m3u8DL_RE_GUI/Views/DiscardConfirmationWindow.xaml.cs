#nullable enable
using System;
using System.Windows;
using N_m3u8DL_RE_GUI.ViewModels;

namespace N_m3u8DL_RE_GUI.Views;

public partial class DiscardConfirmationWindow : Window
{
    public DiscardConfirmationViewModel ViewModel { get; }

    public DiscardConfirmationWindow(DiscardConfirmationViewModel viewModel)
    {
        ViewModel = viewModel ?? throw new ArgumentNullException(nameof(viewModel));
        DataContext = ViewModel;
        InitializeComponent();

        Loaded += (_, _) => Button_Keep.Focus();
        Closed += (_, _) => ViewModel.Detach();
    }

    private void Button_Keep_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = false;
    }

    private void Button_Delete_Click(object sender, RoutedEventArgs e)
    {
        DialogResult = true;
    }
}
