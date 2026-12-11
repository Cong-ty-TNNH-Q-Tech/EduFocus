using System.Net;
using System.Net.Sockets;

namespace EduFocus.Parent.Core.Pairing;

/// <summary>
/// Validates the cloud relay base URL used by pairing. HTTPS is mandatory for
/// real use; plain HTTP is accepted only in development builds and only for
/// localhost, loopback or private LAN addresses (issue #90).
/// </summary>
public static class CloudServerUrl
{
    public static bool TryNormalize(
        string? value,
        bool allowInsecureDevelopmentEndpoints,
        out Uri? cloudBaseUrl,
        out string? error)
    {
        cloudBaseUrl = null;
        error = null;

        var trimmed = value?.Trim();
        if (string.IsNullOrWhiteSpace(trimmed))
        {
            error = "Nhập địa chỉ máy chủ cloud.";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var uri))
        {
            error = "Địa chỉ cloud không hợp lệ. Ví dụ: https://cloud.example.com";
            return false;
        }

        if (!string.IsNullOrEmpty(uri.UserInfo))
        {
            error = "Địa chỉ cloud không được chứa tên đăng nhập hoặc mật khẩu.";
            return false;
        }

        if (uri.Scheme != Uri.UriSchemeHttps && uri.Scheme != Uri.UriSchemeHttp)
        {
            error = "Địa chỉ cloud chỉ hỗ trợ http hoặc https.";
            return false;
        }

        if (uri.Scheme == Uri.UriSchemeHttp)
        {
            if (!allowInsecureDevelopmentEndpoints)
            {
                error = "Cloud bắt buộc dùng HTTPS. Địa chỉ http chỉ dùng được trong bản phát triển.";
                return false;
            }

            if (!IsLocalOrPrivateHost(uri.DnsSafeHost))
            {
                error = "Bản phát triển chỉ cho phép http với localhost hoặc địa chỉ IP mạng LAN.";
                return false;
            }
        }

        if (!string.IsNullOrEmpty(uri.Query)
            || !string.IsNullOrEmpty(uri.Fragment)
            || !TryNormalizeBasePath(uri.AbsolutePath, out var normalizedBasePath))
        {
            error = "Chỉ nhập địa chỉ gốc hoặc subpath của cloud (ví dụ https://cloud.example.com hoặc https://cloud.example.com/edufocus), không kèm tham số hay đường dẫn /v1.";
            return false;
        }

        cloudBaseUrl = new Uri(uri.GetLeftPart(UriPartial.Authority) + normalizedBasePath);
        return true;
    }

    private static bool TryNormalizeBasePath(string absolutePath, out string normalizedBasePath)
    {
        normalizedBasePath = string.Empty;
        if (string.IsNullOrEmpty(absolutePath) || absolutePath == "/")
            return true;

        if (absolutePath.Contains('\\') || absolutePath.Contains("//", StringComparison.Ordinal))
            return false;

        var segments = absolutePath.Trim('/').Split('/', StringSplitOptions.RemoveEmptyEntries);
        foreach (var segment in segments)
        {
            if (segment is "." or ".."
                || segment.Equals("v1", StringComparison.OrdinalIgnoreCase)
                || segment.Any(char.IsControl))
            {
                return false;
            }
        }

        normalizedBasePath = "/" + string.Join("/", segments);
        return true;
    }

    private static bool IsLocalOrPrivateHost(string host)
    {
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
            return true;

        if (!IPAddress.TryParse(host, out var address))
            return false;

        if (IPAddress.IsLoopback(address))
            return true;

        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var bytes = address.GetAddressBytes();
            return bytes[0] == 10
                || (bytes[0] == 172 && bytes[1] is >= 16 and <= 31)
                || (bytes[0] == 192 && bytes[1] == 168);
        }

        return address.IsIPv6LinkLocal || address.IsIPv6UniqueLocal;
    }
}
