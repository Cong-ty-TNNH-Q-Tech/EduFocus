using System.Windows;
using EduFocus.WPF.Services;

namespace EduFocus.WPF;

public partial class PrivacyNoticeWindow : Window
{
    public PrivacyNoticeWindow()
    {
        InitializeComponent();
        VersionSubtitleText.Text = AppVersionInfo.BuildPrivacyNoticeSubtitle();
        SourceInitialized += (_, _) => WindowViewportSizer.FitToWorkArea(
            this,
            desiredWidth: 860,
            desiredHeight: 680,
            preferredMinWidth: 640,
            preferredMinHeight: 480);

        try
        {
            NoticeViewer.Document = PrivacyNoticeRenderer.CreateDocument();
        }
        catch (Exception exception)
        {
            NoticeViewer.Document = PrivacyNoticeRenderer.CreateErrorDocument(exception);
        }

        Loaded += (_, _) => CloseButton.Focus();
    }

    private void Close_OnClick(object sender, RoutedEventArgs e) => Close();
}
