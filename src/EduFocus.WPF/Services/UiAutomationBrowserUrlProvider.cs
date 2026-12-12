using System.Runtime.Versioning;
using System.Windows.Automation;
using EduFocus.Ports.Outbound.Services;

namespace EduFocus.WPF.Services;

/// <summary>
/// Best-effort address-bar read through UI Automation (UC07, architecture §7.2).
/// Only known browsers are queried, password fields are skipped and only
/// http/https values are returned; any failure yields null so the caller falls
/// back to <c>UrlSource = None</c>.
/// </summary>
[SupportedOSPlatform("windows")]
public sealed class UiAutomationBrowserUrlProvider : IBrowserUrlProviderPort
{
    public const int DefaultMaxTreeDepth = 10;
    public const int DefaultMaxVisitedNodes = 256;

    private static readonly HashSet<string> BrowserProcesses =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "brave", "opera", "vivaldi", "iexplore", "librewolf"
        };

    private static readonly HashSet<string> KnownAddressBarClassNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "OmniboxViewViews",
        };

    private static readonly HashSet<string> KnownAddressBarAutomationIds =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "urlbar-input",
            "addressEditBox",
            "omnibox",
        };

    private static readonly HashSet<string> KnownAddressBarNames =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "Address and search bar",
            "Thanh địa chỉ và tìm kiếm",
            "Thanh địa chỉ",
            "Nhập địa chỉ tìm kiếm hoặc địa chỉ web",
            "Search or enter web address",
            "Search with Google or enter address",
        };

    public string? TryGetActiveUrl(ForegroundActivitySnapshot foreground)
    {
        ArgumentNullException.ThrowIfNull(foreground);

        if (foreground.WindowHandle == IntPtr.Zero ||
            !IsBrowser(foreground.ProcessName))
        {
            return null;
        }

        try
        {
            var window = AutomationElement.FromHandle(foreground.WindowHandle);
            if (window is null)
                return null;

            return FindAddressBarUrlInChromeTree(
                window,
                EnumerateControlChildren,
                TryReadNodeInfo,
                ReadUrl,
                DefaultMaxTreeDepth,
                DefaultMaxVisitedNodes);
        }
        catch (ElementNotAvailableException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
        catch (ArgumentException)
        {
            return null;
        }
    }

    public readonly record struct BrowserUiNodeInfo(
        bool IsDocument,
        bool IsToolBar,
        bool IsEdit,
        bool IsPassword,
        string? ClassName,
        string? AutomationId,
        string? Name);

    public static string? FindAddressBarUrlInChromeTree<TNode>(
        TNode root,
        Func<TNode, IEnumerable<TNode>> getChildren,
        Func<TNode, BrowserUiNodeInfo?> getInfo,
        Func<TNode, string?> readNormalizedUrl,
        int maxDepth = DefaultMaxTreeDepth,
        int maxVisitedNodes = DefaultMaxVisitedNodes)
    {
        ArgumentNullException.ThrowIfNull(getChildren);
        ArgumentNullException.ThrowIfNull(getInfo);
        ArgumentNullException.ThrowIfNull(readNormalizedUrl);

        var queue = new Queue<(TNode Node, int Depth, bool InsideToolbar)>();
        queue.Enqueue((root, 0, false));

        var visited = 0;
        string? toolbarEditFallbackUrl = null;

        while (queue.Count > 0 && visited < maxVisitedNodes)
        {
            var (node, depth, insideToolbar) = queue.Dequeue();
            visited++;

            var maybeInfo = getInfo(node);
            if (maybeInfo is not { } info)
                continue;

            // Never enter the rendered web page DOM (ControlType.Document): protects privacy,
            // prevents web-content spoofing, and eliminates O(N) multi-process UIA DOM freezes.
            if (info.IsDocument)
                continue;

            var nowInsideToolbar = insideToolbar || info.IsToolBar;

            if (info.IsEdit && !info.IsPassword)
            {
                var isExactAddressBar =
                    (!string.IsNullOrWhiteSpace(info.ClassName) && KnownAddressBarClassNames.Contains(info.ClassName))
                    || (!string.IsNullOrWhiteSpace(info.AutomationId) && KnownAddressBarAutomationIds.Contains(info.AutomationId))
                    || (!string.IsNullOrWhiteSpace(info.Name) && KnownAddressBarNames.Contains(info.Name));

                if (isExactAddressBar)
                {
                    var exactUrl = readNormalizedUrl(node);
                    if (exactUrl is not null)
                        return exactUrl;
                }
                else if (nowInsideToolbar && toolbarEditFallbackUrl is null)
                {
                    toolbarEditFallbackUrl = readNormalizedUrl(node);
                }
            }

            if (depth >= maxDepth)
                continue;

            foreach (var child in getChildren(node))
            {
                queue.Enqueue((child, depth + 1, nowInsideToolbar));
            }
        }

        return toolbarEditFallbackUrl;
    }

    private static IEnumerable<AutomationElement> EnumerateControlChildren(AutomationElement parent)
    {
        var walker = TreeWalker.ControlViewWalker;
        AutomationElement? child;
        try
        {
            child = walker.GetFirstChild(parent);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            yield break;
        }

        while (child is not null)
        {
            yield return child;

            try
            {
                child = walker.GetNextSibling(child);
            }
            catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
            {
                yield break;
            }
        }
    }

    private static BrowserUiNodeInfo? TryReadNodeInfo(AutomationElement element)
    {
        try
        {
            var current = element.Current;
            var controlType = current.ControlType;
            return new BrowserUiNodeInfo(
                IsDocument: Equals(controlType, ControlType.Document),
                IsToolBar: Equals(controlType, ControlType.ToolBar),
                IsEdit: Equals(controlType, ControlType.Edit),
                IsPassword: current.IsPassword,
                ClassName: current.ClassName,
                AutomationId: current.AutomationId,
                Name: current.Name);
        }
        catch (Exception ex) when (ex is ElementNotAvailableException or InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    private static string? ReadUrl(AutomationElement element)
    {
        try
        {
            if (element.Current.IsPassword)
                return null;

            if (element.GetCurrentPattern(ValuePattern.Pattern) is not ValuePattern value)
                return null;

            var text = value.Current.Value?.Trim();
            if (string.IsNullOrEmpty(text))
                return null;

            return NormalizeAddressBarUrl(text);



        }
        catch (ElementNotAvailableException)
        {
            return null;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
        catch (System.Runtime.InteropServices.COMException)
        {
            return null;
        }
    }

    public static string? NormalizeAddressBarUrl(string? raw)
    {
        var text = raw?.Trim();
        if (string.IsNullOrEmpty(text))
            return null;

        foreach (var ch in text)
        {
            if (char.IsWhiteSpace(ch))
                return null;
        }

        if (Uri.TryCreate(text, UriKind.Absolute, out var uri)
            && (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps)
            && EduFocus.Domain.ValueObjects.DomainName.TryParse(uri.Host, out _))
        {
            return text;
        }

        if (text.Contains("://", StringComparison.Ordinal))
            return null;

        var slashIndex = text.IndexOfAny(['/', '?', '#']);
        var authority = slashIndex >= 0 ? text[..slashIndex] : text;
        var colonIndex = authority.IndexOf(':');
        if (colonIndex >= 0 && !int.TryParse(authority[(colonIndex + 1)..], out _))
            return null;

        var candidate = $"https://{text}";
        return Uri.TryCreate(candidate, UriKind.Absolute, out var httpsUri)
            && EduFocus.Domain.ValueObjects.DomainName.TryParse(httpsUri.Host, out _)
                ? candidate
                : null;
    }

    private static bool IsBrowser(string? processName)
    {
        if (string.IsNullOrWhiteSpace(processName))
            return false;

        var name = processName.Trim().Trim('"');
        var separator = name.LastIndexOfAny(['\\', '/']);
        if (separator >= 0)
            name = name[(separator + 1)..];

        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
            name = name[..^4];

        return BrowserProcesses.Contains(name);
    }
}
