using System.ComponentModel;
using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using EduFocus.WPF.Services;
using EduFocus.WPF.ViewModels;

namespace EduFocus.WPF;

public partial class ParentModeWindow : Window
{
    private readonly ParentModeViewModel _viewModel;
    private readonly DispatcherTimer _timer;

    public ParentModeWindow(ParentModeViewModel viewModel)
    {
        InitializeComponent();

        _viewModel = viewModel;
        DataContext = viewModel;

        _viewModel.PropertyChanged += OnViewModelPropertyChanged;
        _viewModel.PasswordBoxesShouldClear += OnPasswordBoxesShouldClear;
        _viewModel.CloseRequested += OnCloseRequested;
        _viewModel.Privacy.DeleteSecretShouldClear += OnPasswordBoxesShouldClear;
        _viewModel.CloudLink.PrivacyNoticeRequested += OnPrivacyNoticeRequested;

        _timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        _timer.Tick += OnTimerTick;

        SourceInitialized += OnSourceInitialized;
        Loaded += OnLoaded;
        Closing += OnClosing;
        Closed += OnClosed;
        PreviewMouseDown += OnPreviewUserInput;
        PreviewKeyDown += OnPreviewUserInput;
    }

    private void OnSourceInitialized(object? sender, EventArgs e) =>
        WindowViewportSizer.FitToWorkArea(
            this,
            desiredWidth: 1080,
            desiredHeight: 720,
            preferredMinWidth: 860,
            preferredMinHeight: 520);

    private async void OnLoaded(object sender, RoutedEventArgs e)
    {
        try
        {
            _timer.Start();
            _viewModel.HandleWindowOpened();
            await _viewModel.LoadCommand.ExecuteAsync(null);
            ScheduleFocusForCurrentView();
        }
        catch (Exception)
        {
            // ViewModel handles and logs operational errors cleanly.
        }
    }

    private void OnClosing(object? sender, CancelEventArgs e)
    {
        if (_viewModel.Update?.IsDownloading == true)
            e.Cancel = true;
    }

    private void OnClosed(object? sender, EventArgs e)
    {
        SourceInitialized -= OnSourceInitialized;
        _timer.Stop();
        PreviewMouseDown -= OnPreviewUserInput;
        PreviewKeyDown -= OnPreviewUserInput;
        _timer.Tick -= OnTimerTick;
        _viewModel.HandleWindowClosed();
        _viewModel.PropertyChanged -= OnViewModelPropertyChanged;
        _viewModel.PasswordBoxesShouldClear -= OnPasswordBoxesShouldClear;
        _viewModel.CloseRequested -= OnCloseRequested;
        _viewModel.Privacy.DeleteSecretShouldClear -= OnPasswordBoxesShouldClear;
        _viewModel.CloudLink.PrivacyNoticeRequested -= OnPrivacyNoticeRequested;
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ParentModeViewModel.View))
            ScheduleFocusForCurrentView();
    }

    private void ScheduleFocusForCurrentView()
    {
        if (!IsLoaded)
            return;

        _ = Dispatcher.BeginInvoke(
            DispatcherPriority.Input,
            new Action(FocusCurrentViewPrimaryControl));
    }

    internal void FocusCurrentViewPrimaryControl()
    {
        if (!IsLoaded)
            return;

        UIElement? target = _viewModel.View switch
        {
            ParentModeView.Login => LoginPinBox,
            ParentModeView.ChangePin => CurrentPinBox,
            ParentModeView.RecoveryReset => RecoveryCodeBox,
            ParentModeView.RecoveryCode => AcknowledgeRecoveryCodeButton,
            ParentModeView.NotConfigured => RetryNotConfiguredButton,
            ParentModeView.Error => RetryErrorButton,
            ParentModeView.Management => ParentNav,
            _ => null,
        };

        if (target is { IsVisible: true, IsEnabled: true })
        {
            target.Focus();
            Keyboard.Focus(target);
        }
    }

    private void OnTimerTick(object? sender, EventArgs e) => _viewModel.HandleTick();

    private void OnPreviewUserInput(object sender, RoutedEventArgs e) => _viewModel.RecordUserActivity();

    private void OpenPrivacyNotice_OnClick(object sender, RoutedEventArgs e) =>
        new PrivacyNoticeWindow { Owner = this }.ShowDialog();

    private void OnPrivacyNoticeRequested(object? sender, EventArgs e) =>
        new PrivacyNoticeWindow { Owner = this }.ShowDialog();

    private void OnPasswordBoxesShouldClear(object? sender, EventArgs e)
    {
        LoginPinBox.Clear();
        CurrentPinBox.Clear();
        NewPinBox.Clear();
        ConfirmNewPinBox.Clear();
        RecoveryCodeBox.Clear();
        ResetNewPinBox.Clear();
        ConfirmResetPinBox.Clear();
        PrivacyDeletePinBox.Clear();
    }

    private void OnCloseRequested(object? sender, EventArgs e) => Close();

    private void LoginPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.LoginPin = LoginPinBox.Password;

    private void CurrentPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.CurrentPin = CurrentPinBox.Password;

    private void NewPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.NewPin = NewPinBox.Password;

    private void ConfirmNewPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmNewPin = ConfirmNewPinBox.Password;

    private void RecoveryCodeBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.RecoveryCode = RecoveryCodeBox.Password;

    private void ResetNewPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ResetNewPin = ResetNewPinBox.Password;

    private void ConfirmResetPinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.ConfirmResetPin = ConfirmResetPinBox.Password;

    private void PrivacyDeletePinBox_OnPasswordChanged(object sender, RoutedEventArgs e) =>
        _viewModel.Privacy.DeletePin = PrivacyDeletePinBox.Password;

    private void LoginPinBox_OnKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key != Key.Enter)
            return;

        e.Handled = true;

        if (_viewModel.LoginCommand.CanExecute(null))
            _viewModel.LoginCommand.Execute(null);
    }
}
