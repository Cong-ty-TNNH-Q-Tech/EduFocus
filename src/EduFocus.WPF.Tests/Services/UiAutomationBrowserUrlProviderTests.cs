using EduFocus.WPF.Services;
using FluentAssertions;

namespace EduFocus.WPF.Tests.Services;

public sealed class UiAutomationBrowserUrlProviderTests
{
    [Fact]
    public void Extracts_Vietnamese_Chromium_and_Firefox_address_bars_while_pruning_entire_Document_DOM()
    {
        var domChildrenVisited = 0;

        // 1. Deeply nested Vietnamese Chrome UI tree (Pane -> Pane -> Pane -> Pane -> ToolBar -> Pane -> Edit[OmniboxViewViews])
        // alongside a rendered Document node whose children must NEVER be traversed!
        var poisonedDomChild = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: false,
                IsToolBar: false,
                IsEdit: true,
                IsPassword: false,
                ClassName: "OmniboxViewViews",
                AutomationId: "urlbar-input",
                Name: "Thanh địa chỉ và tìm kiếm"),
            RawValue: "https://spoofed-inside-webpage.example.com");

        var documentNode = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: true,
                IsToolBar: false,
                IsEdit: false,
                IsPassword: false,
                ClassName: "Chrome_RenderWidgetHostHWND",
                AutomationId: null,
                Name: "Google Meet"),
            ChildrenFactory: () =>
            {
                domChildrenVisited++;
                return [poisonedDomChild];
            });

        var vietnameseOmnibox = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: false,
                IsToolBar: false,
                IsEdit: true,
                IsPassword: false,
                ClassName: "OmniboxViewViews",
                AutomationId: null,
                Name: "Thanh địa chỉ và tìm kiếm"),
            RawValue: "meet.google.com/abc-defg-hij");

        var chromeRoot = WrapInPanes(depth: 5, leafChildren: [documentNode, WrapInToolbar(vietnameseOmnibox)]);

        var extractedChrome = UiAutomationBrowserUrlProvider.FindAddressBarUrlInChromeTree(
            chromeRoot,
            n => n.GetChildren(),
            n => n.Info,
            n => UiAutomationBrowserUrlProvider.NormalizeAddressBarUrl(n.RawValue));

        extractedChrome.Should().Be("https://meet.google.com/abc-defg-hij");
        domChildrenVisited.Should().Be(0, "ControlType.Document subtrees must be pruned immediately without touching DOM children");

        // 2. Vietnamese Edge localized Name fallback (when ClassName differs)
        var edgeEdit = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: false,
                IsToolBar: false,
                IsEdit: true,
                IsPassword: false,
                ClassName: "TextField",
                AutomationId: null,
                Name: "Thanh địa chỉ và tìm kiếm"),
            RawValue: "https://vio.edu.vn/luyen-tap");
        var edgeRoot = WrapInPanes(depth: 4, leafChildren: [edgeEdit]);

        UiAutomationBrowserUrlProvider.FindAddressBarUrlInChromeTree(
                edgeRoot,
                n => n.GetChildren(),
                n => n.Info,
                n => UiAutomationBrowserUrlProvider.NormalizeAddressBarUrl(n.RawValue))
            .Should()
            .Be("https://vio.edu.vn/luyen-tap");

        // 3. Firefox locale-invariant AutomationId ("urlbar-input") & password exclusion
        var passwordField = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: false,
                IsToolBar: false,
                IsEdit: true,
                IsPassword: true,
                ClassName: "OmniboxViewViews",
                AutomationId: "urlbar-input",
                Name: "Thanh địa chỉ và tìm kiếm"),
            RawValue: "https://secret.example.com");
        var firefoxEdit = new FakeUiNode(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(
                IsDocument: false,
                IsToolBar: false,
                IsEdit: true,
                IsPassword: false,
                ClassName: "moz-input",
                AutomationId: "urlbar-input",
                Name: "Tìm kiếm với Google hoặc nhập địa chỉ"),
            RawValue: "azota.vn/de-thi");
        var firefoxRoot = WrapInPanes(depth: 3, leafChildren: [passwordField, firefoxEdit]);

        UiAutomationBrowserUrlProvider.FindAddressBarUrlInChromeTree(
                firefoxRoot,
                n => n.GetChildren(),
                n => n.Info,
                n => UiAutomationBrowserUrlProvider.NormalizeAddressBarUrl(n.RawValue))
            .Should()
            .Be("https://azota.vn/de-thi");
    }

    private static FakeUiNode WrapInToolbar(FakeUiNode child) =>
        new(
            new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(false, IsToolBar: true, false, false, "ToolbarView", null, null),
            ChildrenFactory: () => [child]);

    private static FakeUiNode WrapInPanes(int depth, IReadOnlyList<FakeUiNode> leafChildren)
    {
        var current = leafChildren;
        for (var i = 0; i < depth; i++)
        {
            var snapshot = current;
            var pane = new FakeUiNode(
                new UiAutomationBrowserUrlProvider.BrowserUiNodeInfo(false, false, false, false, "View", null, null),
                ChildrenFactory: () => snapshot);
            current = [pane];
        }

        return current[0];
    }

    private sealed record FakeUiNode(
        UiAutomationBrowserUrlProvider.BrowserUiNodeInfo Info,
        string? RawValue = null,
        Func<IEnumerable<FakeUiNode>>? ChildrenFactory = null)
    {
        public IEnumerable<FakeUiNode> GetChildren() => ChildrenFactory?.Invoke() ?? [];
    }
}
