using DynamicIsland.Platform.Services;
using DynamicIsland.UI.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;

namespace DynamicIsland.UI.Views;

public sealed partial class SettingsWindow : Window
{
    private readonly SettingsViewModel _viewModel;

    public SettingsWindow(SettingsViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();

        if (Content is FrameworkElement root)
        {
            root.DataContext = _viewModel;
        }

        if (WindowsVersionInfo.IsWindows11)
        {
            try
            {
                SystemBackdrop = new MicaBackdrop();
            }
            catch
            {
                // Fallback safely on unsupported systems.
            }
        }

        AppWindow.Resize(new Windows.Graphics.SizeInt32(860, 620));
        _ = _viewModel.InitializeAsync();
    }

    private void OnNavSelectionChanged(NavigationView sender, NavigationViewSelectionChangedEventArgs args)
    {
        if (args.SelectedItem is not NavigationViewItem item || item.Tag is not string tag)
        {
            return;
        }

        GeneralPanel.Visibility = tag == "general" ? Visibility.Visible : Visibility.Collapsed;
        AppearancePanel.Visibility = tag == "appearance" ? Visibility.Visible : Visibility.Collapsed;
        AnimationsPanel.Visibility = tag == "animations" ? Visibility.Visible : Visibility.Collapsed;
        ActivitiesPanel.Visibility = tag == "activities" ? Visibility.Visible : Visibility.Collapsed;
        BehaviorPanel.Visibility = tag == "behavior" ? Visibility.Visible : Visibility.Collapsed;
        PrivacyPanel.Visibility = tag == "privacy" ? Visibility.Visible : Visibility.Collapsed;
        DemoPanel.Visibility = tag == "demo" ? Visibility.Visible : Visibility.Collapsed;
    }
}
