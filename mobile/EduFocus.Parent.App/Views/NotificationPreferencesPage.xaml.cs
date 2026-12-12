using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

public partial class NotificationPreferencesPage : ContentPage
{
    private readonly NotificationPreferencesViewModel _viewModel;
    private bool _navigating;

    public NotificationPreferencesPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<NotificationPreferencesViewModel>();
        BindingContext = _viewModel;
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = _viewModel.LoadAsync();
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            if (Navigation.NavigationStack.Count > 1)
                await Shell.Current.GoToAsync("..");
            else
                await Shell.Current.GoToAsync("//settings");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Notification preferences back navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }
}
