using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Billing;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

public partial class QuietHoursOnboardingPage : ContentPage
{
    private readonly QuietHoursOnboardingViewModel _viewModel;
    private readonly SubscriptionStateStore _subscriptionStore;
    private int _completing;

    public QuietHoursOnboardingPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<QuietHoursOnboardingViewModel>();
        _subscriptionStore = ServiceHelper.GetService<SubscriptionStateStore>();
        BindingContext = _viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _viewModel.Completed -= OnCompleted;
        _viewModel.Completed += OnCompleted;
        _ = _viewModel.InitializeAsync();
    }

    protected override void OnDisappearing()
    {
        _viewModel.Completed -= OnCompleted;
        base.OnDisappearing();
    }

    protected override bool OnBackButtonPressed()
    {
        if (_viewModel.CanInteract)
        {
            _viewModel.SkipCommand.Execute(null);
        }

        return true;
    }

    private void OnCompleted(object? sender, EventArgs e) =>
        MainThread.BeginInvokeOnMainThread(async () =>
        {
            if (Shell.Current is null || Interlocked.CompareExchange(ref _completing, 1, 0) != 0)
                return;

            try
            {
                await Shell.Current.GoToAsync("//overview", animate: false);
                if (_subscriptionStore.IsPaywallRequired)
                {
                    PushTapRouter.ConsumePending();
                    await Shell.Current.GoToAsync("paywall", animate: false);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Quiet hours onboarding completion navigation failed: {ex.GetType().Name}");
            }
            finally
            {
                Interlocked.Exchange(ref _completing, 0);
            }
        });
}
