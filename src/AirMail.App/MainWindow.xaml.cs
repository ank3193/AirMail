using AirMail.App.Services;
using AirMail.App.ViewModels;
using AirMail.Core.Model;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;

namespace AirMail.App;

public sealed partial class MainWindow : Window
{
    private readonly AppServices _services;
    private readonly DispatcherTimer _syncTimer = new() { Interval = TimeSpan.FromMinutes(3) };
    private bool _firstActivation = true;

    public MainWindow()
    {
        _services = AppServices.Create(() => WinRT.Interop.WindowNative.GetWindowHandle(this));
        ViewModel = new MainViewModel(_services, DispatcherQueue);

        InitializeComponent();
        ExtendsContentIntoTitleBar = true;
        SetTitleBar(AppTitleBar);
        AppWindow.Resize(new SizeInt32(1360, 860));

        // Paint stored mail right away; the network comes after.
        ViewModel.Reload();
        AccountsList.SelectedIndex = 0;

        Activated += OnActivated;
        Closed += (_, _) =>
        {
            _syncTimer.Stop();
            _services.Dispose();
        };
        _syncTimer.Tick += async (_, _) => await ViewModel.SyncAsync();
    }

    public MainViewModel ViewModel { get; }

    public static Visibility NotVisible(bool value) => value ? Visibility.Collapsed : Visibility.Visible;

    private async void OnActivated(object sender, WindowActivatedEventArgs args)
    {
        if (!_firstActivation)
        {
            return;
        }

        _firstActivation = false;
        _syncTimer.Start();
        await ViewModel.SyncAsync();
    }

    private async void AddMicrosoft_Click(object sender, RoutedEventArgs e) => await ViewModel.AddAccountAsync(ProviderKind.Microsoft);

    private async void AddGmail_Click(object sender, RoutedEventArgs e) => await ViewModel.AddAccountAsync(ProviderKind.Gmail);

    private async void Sync_Click(object sender, RoutedEventArgs e) => await ViewModel.SyncAsync();

    private void AccountsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectAccount(AccountsList.SelectedItem as AccountItem);

    private void RowsList_SelectionChanged(object sender, SelectionChangedEventArgs e) =>
        ViewModel.SelectRow(RowsList.SelectedItem as InboxRowItem);

    private void Search_TextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason == AutoSuggestionBoxTextChangeReason.UserInput)
        {
            ViewModel.Search(sender.Text);
        }
    }

    private void Archive_Click(object sender, RoutedEventArgs e) => ViewModel.Apply(MailActionKind.Archive);

    private void Delete_Click(object sender, RoutedEventArgs e) => ViewModel.Apply(MailActionKind.Trash);

    private void Flag_Click(object sender, RoutedEventArgs e) => ViewModel.Apply(MailActionKind.Flag);

    private void MarkUnread_Click(object sender, RoutedEventArgs e) => ViewModel.Apply(MailActionKind.MarkUnread);

    private void Error_Closed(InfoBar sender, object args) => ViewModel.Error = null;
}
