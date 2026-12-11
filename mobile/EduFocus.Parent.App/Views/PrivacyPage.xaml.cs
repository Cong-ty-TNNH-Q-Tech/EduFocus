using System.Diagnostics;

namespace EduFocus.Parent.App.Views;

public partial class PrivacyPage : ContentPage
{
    private bool _navigating;

    public PrivacyPage()
    {
        InitializeComponent();
    }

    private async void OnBackClicked(object sender, EventArgs e)
    {
        if (_navigating)
            return;

        _navigating = true;
        try
        {
            await Shell.Current.GoToAsync("..");
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Privacy back navigation failed: {ex.GetType().Name}");
        }
        finally
        {
            _navigating = false;
        }
    }
}
