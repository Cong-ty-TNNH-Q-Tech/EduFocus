using System.Diagnostics;
using EduFocus.Parent.App.Services;
using EduFocus.Parent.Core.Presentation;

namespace EduFocus.Parent.App.Views;

public partial class SessionReportPage : ContentPage, IQueryAttributable
{
    private readonly SessionReportViewModel _viewModel;
    private Guid? _reportId;
    private Guid? _sessionId;
    private bool _deleting;

    public SessionReportPage()
    {
        InitializeComponent();
        _viewModel = ServiceHelper.GetService<SessionReportViewModel>();
        BindingContext = _viewModel;
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query.TryGetValue("reportId", out var reportValue)
            && Guid.TryParse(reportValue?.ToString(), out var reportId))
        {
            _reportId = reportId;
        }

        if (query.TryGetValue("sessionId", out var sessionValue)
            && Guid.TryParse(sessionValue?.ToString(), out var sessionId))
        {
            _sessionId = sessionId;
        }

        if (_reportId is not null || _sessionId is not null)
            _ = LoadPendingAsync();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _ = LoadPendingAsync();
    }

    private async Task LoadPendingAsync()
    {
        var reportId = _reportId;
        var sessionId = _sessionId;
        _reportId = null;
        _sessionId = null;

        try
        {
            if (reportId is { } id)
                await _viewModel.LoadByReportIdAsync(id);
            else if (sessionId is { } session)
                await _viewModel.LoadBySessionIdAsync(session);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Session report load failed: {ex.GetType().Name}");
        }
    }

    private async void OnDeleteClicked(object? sender, EventArgs e)
    {
        if (_deleting)
            return;

        _deleting = true;
        try
        {
            var confirmed = await DisplayAlertAsync(
                "Xoá báo cáo phiên học",
                "Báo cáo hoạt động của phiên này sẽ bị xoá khỏi cloud. Bạn không thể hoàn tác.",
                "Xoá",
                "Huỷ");
            if (!confirmed)
                return;

            await _viewModel.DeleteCommand.ExecuteAsync(null);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Session report delete failed: {ex.GetType().Name}");
        }
        finally
        {
            _deleting = false;
        }
    }
}
