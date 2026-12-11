using System.Diagnostics;

namespace EduFocus.Parent.App.Views;

public partial class WelcomePage : ContentPage
{
    private bool _navigating;

    public WelcomePage()
    {
        InitializeComponent();
    }

    private async void OnPairClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("//pairing");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Welcome pair navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }

    private async void OnPrivacyTapped(object sender, TappedEventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("privacy");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Welcome privacy navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }
}
