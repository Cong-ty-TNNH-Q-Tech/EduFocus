using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EduFocus.Cloud.Tests;

public sealed class LandingSiteTests
{
    private static readonly string CloudRoot = ResolveCloudDirectory();
    private static readonly string LandingRoot = Path.Combine(CloudRoot, "landing");
    private static readonly string SiteRoot = Path.Combine(LandingRoot, "site");

    [Fact]
    public void Landing_site_contains_required_static_files_manifests_and_valid_1200x630_og_png()
    {
        var requiredFiles = new[]
        {
            "index.html",
            Path.Combine("en", "index.html"),
            Path.Combine("assets", "styles.css"),
            Path.Combine("assets", "app.js"),
            Path.Combine("assets", "favicon.svg"),
            Path.Combine("assets", "og-card.png"),
            "site.webmanifest",
            Path.Combine("en", "site.webmanifest"),
            "robots.txt",
            "sitemap.xml",
        };

        foreach (var relative in requiredFiles)
        {
            var fullPath = Path.Combine(SiteRoot, relative);
            Assert.True(File.Exists(fullPath), $"Expected static landing asset '{relative}' at '{fullPath}'.");
        }

        using (var viManifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(SiteRoot, "site.webmanifest"))))
        {
            Assert.Equal("vi", viManifest.RootElement.GetProperty("lang").GetString());
            Assert.Equal("/", viManifest.RootElement.GetProperty("start_url").GetString());
        }

        using (var enManifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(SiteRoot, "en", "site.webmanifest"))))
        {
            Assert.Equal("en", enManifest.RootElement.GetProperty("lang").GetString());
            Assert.Equal("/en/", enManifest.RootElement.GetProperty("start_url").GetString());
        }

        var css = File.ReadAllText(Path.Combine(SiteRoot, "assets", "styles.css"));
        Assert.Contains("scroll-padding-top:", css, StringComparison.Ordinal);

        var pngBytes = File.ReadAllBytes(Path.Combine(SiteRoot, "assets", "og-card.png"));
        Assert.True(pngBytes.Length > 1024, "OG image PNG should not be empty.");
        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A }, pngBytes[..8]);

        var width = BinaryPrimitives.ReadUInt32BigEndian(pngBytes.AsSpan(16, 4));
        var height = BinaryPrimitives.ReadUInt32BigEndian(pngBytes.AsSpan(20, 4));
        Assert.Equal(1200u, width);
        Assert.Equal(630u, height);
    }

    [Theory]
    [InlineData("index.html", "vi", "/site.webmanifest")]
    [InlineData("en/index.html", "en", "/en/site.webmanifest")]
    public void Landing_html_has_seo_metadata_valid_json_ld_strict_csp_compliance_and_zero_trackers(
        string relativeHtmlPath,
        string expectedLang,
        string expectedManifestHref)
    {
        var htmlPath = Path.Combine(SiteRoot, relativeHtmlPath.Replace('/', Path.DirectorySeparatorChar));
        Assert.True(File.Exists(htmlPath), $"Missing HTML file: {htmlPath}");
        var html = File.ReadAllText(htmlPath);

        Assert.Contains($"<html lang=\"{expectedLang}\"", html, StringComparison.Ordinal);
        Assert.Contains("href=\"#main-content\"", html, StringComparison.Ordinal);
        Assert.Contains("id=\"main-content\"", html, StringComparison.Ordinal);
        Assert.Contains($"rel=\"manifest\" href=\"{expectedManifestHref}\"", html, StringComparison.Ordinal);

        // Strict CSP (style-src 'self'; script-src 'self'): zero inline style="" attributes or executable inline scripts.
        Assert.DoesNotMatch("\\sstyle\\s*=", html);
        Assert.Contains("/assets/styles.css?v=", html, StringComparison.Ordinal);
        Assert.Contains("/assets/app.js?v=", html, StringComparison.Ordinal);

        var h1Matches = Regex.Matches(html, "<h1\\b", RegexOptions.IgnoreCase);
        Assert.Single(h1Matches);

        Assert.Matches("<title>[^<]{25,80}</title>", html);
        Assert.Contains("name=\"description\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:title\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:description\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:image\"", html, StringComparison.Ordinal);
        Assert.Contains("og-card.png", html, StringComparison.Ordinal);
        Assert.Contains("rel=\"canonical\"", html, StringComparison.Ordinal);
        Assert.Contains("hreflang=\"vi\"", html, StringComparison.Ordinal);
        Assert.Contains("hreflang=\"en\"", html, StringComparison.Ordinal);

        // Every <img> tag must carry a non-empty alt attribute.
        var imgTags = Regex.Matches(html, "<img\\b[^>]*>", RegexOptions.IgnoreCase);
        foreach (Match img in imgTags)
        {
            Assert.Matches("\\balt=\"[^\"]+\"", img.Value);
        }

        // Structured data blocks must parse cleanly as JSON.
        var jsonLdBlocks = Regex.Matches(
            html,
            "<script\\s+type=\"application/ld\\+json\"\\s*>(?<json>[\\s\\S]*?)</script>",
            RegexOptions.IgnoreCase);
        Assert.NotEmpty(jsonLdBlocks);
        foreach (Match block in jsonLdBlocks)
        {
            using var doc = JsonDocument.Parse(block.Groups["json"].Value);
            Assert.Equal(JsonValueKind.Object, doc.RootElement.ValueKind);
        }

        // Privacy guarantee: no third-party fonts, CDN scripts, or tracking snippets.
        Assert.DoesNotContain("fonts.googleapis.com", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("fonts.gstatic.com", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("googletagmanager", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("google-analytics", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("hotjar", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("connect.facebook.net", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotMatch("<script[^>]+src=\"https?://", html);
        Assert.DoesNotMatch("<link[^>]+stylesheet[^>]+href=\"https?://", html);
    }

    [Fact]
    public void Vietnamese_content_accurately_reflects_product_scope_privacy_and_synthetic_mockup_disclaimer()
    {
        var html = File.ReadAllText(Path.Combine(SiteRoot, "index.html"));

        Assert.Contains("SQLCipher", html, StringComparison.Ordinal);
        Assert.Contains("Local-first", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WSS", html, StringComparison.Ordinal);
        Assert.Contains("Windows 11", html, StringComparison.Ordinal);
        Assert.Contains("MIT", html, StringComparison.Ordinal);
        Assert.Contains("github.com/Cong-ty-TNNH-Q-Tech/EduFocus", html, StringComparison.Ordinal);
        Assert.Contains("privacy-notice.md", html, StringComparison.Ordinal);
        Assert.Contains("THIRD-PARTY-NOTICES.md", html, StringComparison.Ordinal);
        Assert.Contains("ước lượng", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("best-effort", html, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dữ liệu mẫu", html, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Docker_compose_caddy_nginx_and_entrypoint_are_hardened()
    {
        var compose = File.ReadAllText(Path.Combine(CloudRoot, "docker-compose.yml"));
        Assert.Contains("landing:", compose, StringComparison.Ordinal);
        Assert.Contains("LANDING_PORT:-8081", compose, StringComparison.Ordinal);
        Assert.Contains("CLOUD_TRUST_FORWARDED_HEADERS:-true", compose, StringComparison.Ordinal);
        Assert.Contains("Jobs__CommandDays:", compose, StringComparison.Ordinal);
        Assert.Contains("RateLimiting__CommandCreatePerHour:", compose, StringComparison.Ordinal);
        Assert.Contains("Push__MaxWebSocketConnectionsPerFamily:", compose, StringComparison.Ordinal);
        Assert.Contains("Push__WebSocketIdleTimeoutSeconds:", compose, StringComparison.Ordinal);
        Assert.DoesNotContain("container_name:", compose, StringComparison.Ordinal);

        var caddyfile = File.ReadAllText(Path.Combine(CloudRoot, "Caddyfile"));
        Assert.Contains("Strict-Transport-Security", caddyfile, StringComparison.Ordinal);
        Assert.Contains("/v1/*", caddyfile, StringComparison.Ordinal);
        Assert.Contains("/healthz", caddyfile, StringComparison.Ordinal);
        Assert.Contains("api:8080", caddyfile, StringComparison.Ordinal);
        Assert.Contains("landing:8080", caddyfile, StringComparison.Ordinal);

        var nginxConf = File.ReadAllText(Path.Combine(LandingRoot, "nginx.conf"));
        Assert.Contains("root /tmp/site;", nginxConf, StringComparison.Ordinal);
        Assert.Contains("absolute_redirect off;", nginxConf, StringComparison.Ordinal);
        Assert.Contains("port_in_redirect off;", nginxConf, StringComparison.Ordinal);
        Assert.Contains("gzip on;", nginxConf, StringComparison.Ordinal);
        Assert.Contains("application/manifest+json", nginxConf, StringComparison.Ordinal);
        Assert.Contains("add_header Cache-Control \"public, max-age=31536000, immutable\";", nginxConf, StringComparison.Ordinal);
        Assert.DoesNotContain("max-age=31536000, immutable\" always", nginxConf, StringComparison.Ordinal);

        var locationCount = Regex.Count(nginxConf, "\\blocation\\b");
        var securityIncludeCount = Regex.Count(nginxConf, "include\\s+/etc/nginx/security-headers\\.conf;");
        Assert.Equal(locationCount, securityIncludeCount);

        var securityHeaders = File.ReadAllText(Path.Combine(LandingRoot, "security-headers.conf"));
        Assert.Contains("Content-Security-Policy", securityHeaders, StringComparison.Ordinal);
        Assert.Contains("style-src 'self'", securityHeaders, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", securityHeaders, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", securityHeaders, StringComparison.OrdinalIgnoreCase);

        var entrypoint = File.ReadAllText(Path.Combine(LandingRoot, "docker-entrypoint.sh"));
        Assert.Contains("EDUFOCUS_CLOUD_PUBLIC_URL", entrypoint, StringComparison.Ordinal);
        Assert.Contains("/tmp/site", entrypoint, StringComparison.Ordinal);

        var envExample = File.ReadAllText(Path.Combine(CloudRoot, ".env.example"));
        Assert.Contains("LANDING_PORT=8081", envExample, StringComparison.Ordinal);
        Assert.Contains("JOBS_COMMAND_DAYS=30", envExample, StringComparison.Ordinal);
        Assert.Contains("RATE_LIMIT_COMMAND_CREATE_PER_HOUR=10", envExample, StringComparison.Ordinal);
    }

    private static string ResolveCloudDirectory()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            var candidate = Path.Combine(dir.FullName, "cloud");
            if (Directory.Exists(candidate) && File.Exists(Path.Combine(candidate, "docker-compose.yml")))
            {
                return candidate;
            }

            dir = dir.Parent;
        }

        throw new DirectoryNotFoundException("Could not locate cloud/ directory from test base directory.");
    }
}
