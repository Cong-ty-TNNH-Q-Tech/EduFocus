using System.Buffers.Binary;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace EduFocus.Cloud.Tests;

public sealed class LandingSiteTests
{
    private static readonly string CloudRoot = ResolveCloudDirectory();
    private static readonly string LandingRoot = Path.Combine(CloudRoot, "landing");
    private static readonly string PublicRoot = Path.Combine(LandingRoot, "public");
    private static readonly string DistRoot = Path.Combine(LandingRoot, "dist");

    [Fact]
    public void Landing_project_uses_react_and_tailwind_with_required_public_assets_and_valid_1200x630_og_png()
    {
        var packageJsonPath = Path.Combine(LandingRoot, "package.json");
        Assert.True(File.Exists(packageJsonPath), $"Expected React landing package.json at '{packageJsonPath}'.");

        using (var pkg = JsonDocument.Parse(File.ReadAllText(packageJsonPath)))
        {
            var deps = pkg.RootElement.GetProperty("dependencies");
            var devDeps = pkg.RootElement.GetProperty("devDependencies");
            Assert.True(deps.TryGetProperty("react", out _), "Expected react in dependencies.");
            Assert.True(deps.TryGetProperty("react-dom", out _), "Expected react-dom in dependencies.");
            Assert.True(devDeps.TryGetProperty("tailwindcss", out _), "Expected tailwindcss in devDependencies.");
        }

        var requiredPublicFiles = new[]
        {
            Path.Combine("assets", "favicon.svg"),
            Path.Combine("assets", "og-card.png"),
            "theme-init.js",
            "site.webmanifest",
            Path.Combine("en", "site.webmanifest"),
            "robots.txt",
            "sitemap.xml",
        };

        foreach (var relative in requiredPublicFiles)
        {
            var fullPath = Path.Combine(PublicRoot, relative);
            Assert.True(File.Exists(fullPath), $"Expected public landing asset '{relative}' at '{fullPath}'.");
        }

        using (var viManifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(PublicRoot, "site.webmanifest"))))
        {
            Assert.Equal("vi", viManifest.RootElement.GetProperty("lang").GetString());
            Assert.Equal("/", viManifest.RootElement.GetProperty("start_url").GetString());
            Assert.DoesNotContain("thanhtrung", viManifest.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        using (var enManifest = JsonDocument.Parse(File.ReadAllText(Path.Combine(PublicRoot, "en", "site.webmanifest"))))
        {
            Assert.Equal("en", enManifest.RootElement.GetProperty("lang").GetString());
            Assert.Equal("/en/", enManifest.RootElement.GetProperty("start_url").GetString());
            Assert.DoesNotContain("thanhtrung", enManifest.RootElement.GetRawText(), StringComparison.OrdinalIgnoreCase);
        }

        var sitemapXml = File.ReadAllText(Path.Combine(PublicRoot, "sitemap.xml"));
        var sitemapDoc = System.Xml.Linq.XDocument.Parse(sitemapXml);
        System.Xml.Linq.XNamespace smNs = "http://www.sitemaps.org/schemas/sitemap/0.9";
        System.Xml.Linq.XNamespace xhtmlNs = "http://www.w3.org/1999/xhtml";
        Assert.Equal("http://www.w3.org/1999/xhtml", sitemapDoc.Root?.GetNamespaceOfPrefix("xhtml")?.NamespaceName);
        var urlElements = sitemapDoc.Descendants(smNs + "url").ToList();
        Assert.Equal(18, urlElements.Count);
        Assert.All(urlElements, urlEl => Assert.Equal(3, urlEl.Elements(xhtmlNs + "link").Count()));

        var cssSource = File.ReadAllText(Path.Combine(LandingRoot, "src", "styles", "index.css"));
        Assert.Contains("scroll-padding-top:", cssSource, StringComparison.Ordinal);
        Assert.Contains("@import \"tailwindcss\";", cssSource, StringComparison.Ordinal);
        Assert.Contains("[data-theme=\"light\"]", cssSource, StringComparison.Ordinal);
        Assert.Contains("color-scheme: light;", cssSource, StringComparison.Ordinal);

        if (IsCiEnvironment() || Directory.Exists(DistRoot))
        {
            Assert.True(File.Exists(Path.Combine(DistRoot, "index.html")), "Expected built dist/index.html.");
            Assert.True(File.Exists(Path.Combine(DistRoot, "en", "index.html")), "Expected built dist/en/index.html.");
            Assert.True(File.Exists(Path.Combine(DistRoot, "theme-init.js")), "Expected built dist/theme-init.js.");
            Assert.False(File.Exists(Path.Combine(DistRoot, "assets", "styles.css")), "Unhashed dist/assets/styles.css must not be emitted.");
            Assert.Contains(
                Directory.EnumerateFiles(Path.Combine(DistRoot, "assets"), "*.css"),
                file => Regex.IsMatch(Path.GetFileName(file), @"^.+\.[A-Za-z0-9_-]{8,}\.css$"));
            Assert.Contains(
                Directory.EnumerateFiles(Path.Combine(DistRoot, "assets"), "*.js"),
                file => Regex.IsMatch(Path.GetFileName(file), @"^.+\.[A-Za-z0-9_-]{8,}\.js$"));
        }

        var pngBytes = File.ReadAllBytes(Path.Combine(PublicRoot, "assets", "og-card.png"));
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
        var normalizedRelative = relativeHtmlPath.Replace('/', Path.DirectorySeparatorChar);
        var distHtmlPath = Path.Combine(DistRoot, normalizedRelative);
        var useDist = File.Exists(distHtmlPath);
        if (IsCiEnvironment())
        {
            Assert.True(useDist, $"Expected pre-rendered HTML in CI at '{distHtmlPath}'.");
        }

        var htmlPath = useDist ? distHtmlPath : Path.Combine(LandingRoot, normalizedRelative);
        Assert.True(File.Exists(htmlPath), $"Missing HTML file: {htmlPath}");
        var html = File.ReadAllText(htmlPath);

        Assert.Contains($"<html lang=\"{expectedLang}\"", html, StringComparison.Ordinal);
        Assert.Contains($"rel=\"manifest\" href=\"{expectedManifestHref}\"", html, StringComparison.Ordinal);
        Assert.DoesNotContain("thanhtrung", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("mã nguồn mở", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("open source", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("open-source", html, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("opensource.org", html, StringComparison.OrdinalIgnoreCase);

        // Strict CSP (style-src 'self'; script-src 'self'): zero inline style="" attributes, external same-origin theme init.
        Assert.DoesNotMatch("\\sstyle\\s*=", html);
        Assert.Contains("src=\"/theme-init.js\"", html, StringComparison.Ordinal);
        Assert.Contains("name=\"theme-color\"", html, StringComparison.Ordinal);

        if (useDist)
        {
            Assert.Contains("href=\"#main-content\"", html, StringComparison.Ordinal);
            Assert.Contains("id=\"main-content\"", html, StringComparison.Ordinal);
            Assert.DoesNotContain("/assets/styles.css", html, StringComparison.Ordinal);
            Assert.Matches(@"/assets/[^""]+\.[A-Za-z0-9_-]{8,}\.css", html);
            Assert.Matches(@"/assets/[^""]+\.[A-Za-z0-9_-]{8,}\.js", html);
            Assert.Contains("rel=\"canonical\"", html, StringComparison.Ordinal);
            Assert.Contains("hreflang=\"vi\"", html, StringComparison.Ordinal);
            Assert.Contains("hreflang=\"en\"", html, StringComparison.Ordinal);

            var h1Matches = Regex.Matches(html, "<h1\\b", RegexOptions.IgnoreCase);
            Assert.Single(h1Matches);
        }

        Assert.Matches("<title>[^<]{25,80}</title>", html);
        Assert.Contains("name=\"description\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:title\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:description\"", html, StringComparison.Ordinal);
        Assert.Contains("property=\"og:image\"", html, StringComparison.Ordinal);
        Assert.Contains("og-card.png", html, StringComparison.Ordinal);

        var imgTags = Regex.Matches(html, "<img\\b[^>]*>", RegexOptions.IgnoreCase);
        foreach (Match img in imgTags)
        {
            Assert.Matches("\\balt=\"[^\"]+\"", img.Value);
        }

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
    public void Vietnamese_content_features_two_student_authors_competition_scope_and_privacy_disclosures()
    {
        var distViPath = Path.Combine(DistRoot, "index.html");
        var dataSource = File.ReadAllText(Path.Combine(LandingRoot, "src", "data", "macDesktopData.ts"));
        var contentSource = File.Exists(distViPath)
            ? File.ReadAllText(distViPath)
            : dataSource;

        // Must feature the two student authors and never include legacy Thanhtrungdev or open-source claims.
        Assert.Contains("Đào Duy Hưng", contentSource, StringComparison.Ordinal);
        Assert.Contains("11B5", contentSource, StringComparison.Ordinal);
        Assert.Contains("10/03/2010", contentSource, StringComparison.Ordinal);
        Assert.Contains("Nguyễn Trường Giang", contentSource, StringComparison.Ordinal);
        Assert.Contains("10C1", contentSource, StringComparison.Ordinal);
        Assert.Contains("04/12/2011", contentSource, StringComparison.Ordinal);
        Assert.DoesNotContain("thanhtrung", contentSource, StringComparison.OrdinalIgnoreCase);

        foreach (var source in new[] { contentSource, dataSource })
        {
            Assert.DoesNotContain("thanhtrung", source, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("mã nguồn mở", source, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("open source", source, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("open-source", source, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("opensource.org", source, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("MIT License", source, StringComparison.OrdinalIgnoreCase);
        }

        Assert.Contains("SQLCipher", contentSource, StringComparison.Ordinal);
        Assert.Contains("Local-first", contentSource, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("WSS", contentSource, StringComparison.Ordinal);
        Assert.Contains("Windows 11", contentSource, StringComparison.Ordinal);
        Assert.Contains("ước lượng", contentSource, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("best-effort", contentSource, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("dữ liệu mẫu", contentSource, StringComparison.OrdinalIgnoreCase);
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
        Assert.Contains("location ~* \"^/assets/.+\\.[A-Za-z0-9_-]{8,}\\.(?:css|js|mjs|woff2?)$\"", nginxConf, StringComparison.Ordinal);
        Assert.Contains("add_header Cache-Control \"public, max-age=31536000, immutable\";", nginxConf, StringComparison.Ordinal);
        Assert.Contains("add_header Cache-Control \"public, max-age=3600, must-revalidate\";", nginxConf, StringComparison.Ordinal);
        Assert.Contains("add_header Cache-Control \"public, max-age=60, must-revalidate\";", nginxConf, StringComparison.Ordinal);
        Assert.Contains("location = /theme-init.js", nginxConf, StringComparison.Ordinal);
        Assert.DoesNotContain("location ^~ /assets/", nginxConf, StringComparison.Ordinal);
        Assert.DoesNotContain("max-age=31536000, immutable\" always", nginxConf, StringComparison.Ordinal);

        var locationCount = Regex.Count(nginxConf, "\\blocation\\b");
        var securityIncludeCount = Regex.Count(nginxConf, "include\\s+/etc/nginx/security-headers\\.conf;");
        Assert.Equal(locationCount, securityIncludeCount);

        var securityHeaders = File.ReadAllText(Path.Combine(LandingRoot, "security-headers.conf"));
        Assert.Contains("Content-Security-Policy", securityHeaders, StringComparison.Ordinal);
        Assert.Contains("style-src 'self'", securityHeaders, StringComparison.Ordinal);
        Assert.Contains("script-src 'self'", securityHeaders, StringComparison.Ordinal);
        Assert.Contains("font-src 'self'", securityHeaders, StringComparison.Ordinal);
        Assert.DoesNotContain("unsafe-inline", securityHeaders, StringComparison.OrdinalIgnoreCase);

        var entrypoint = File.ReadAllText(Path.Combine(LandingRoot, "docker-entrypoint.sh"));
        Assert.Contains("EDUFOCUS_CLOUD_PUBLIC_URL", entrypoint, StringComparison.Ordinal);
        Assert.Contains("/tmp/site", entrypoint, StringComparison.Ordinal);
        Assert.Contains("find \"$SITE_DST\" -type f -name '*.html'", entrypoint, StringComparison.Ordinal);

        var envExample = File.ReadAllText(Path.Combine(CloudRoot, ".env.example"));
        Assert.Contains("LANDING_PORT=8081", envExample, StringComparison.Ordinal);
        Assert.Contains("JOBS_COMMAND_DAYS=30", envExample, StringComparison.Ordinal);
        Assert.Contains("JOBS_PENDING_PAYMENT_DAYS=7", envExample, StringComparison.Ordinal);
        Assert.Contains("RATE_LIMIT_COMMAND_CREATE_PER_HOUR=10", envExample, StringComparison.Ordinal);
        Assert.Contains("BILLING_VIETQR_ACCOUNT_NAME=\"CONG TY TNHH Q TECH\"", envExample, StringComparison.Ordinal);

        var backupSh = File.ReadAllText(Path.Combine(CloudRoot, "scripts", "backup.sh"));
        var restoreSh = File.ReadAllText(Path.Combine(CloudRoot, "scripts", "restore.sh"));
        Assert.Contains("load_dotenv .env", backupSh, StringComparison.Ordinal);
        Assert.DoesNotContain(". ./.env", backupSh, StringComparison.Ordinal);
        Assert.Contains("--exclude=\"*.pre-restore-*\"", backupSh, StringComparison.Ordinal);
        Assert.Contains("load_dotenv .env", restoreSh, StringComparison.Ordinal);
        Assert.DoesNotContain(". ./.env", restoreSh, StringComparison.Ordinal);
    }

    [Fact]
    public void Product_surfaces_landing_installer_release_notes_and_bundled_docs_never_leak_repo_url_or_open_source_claims()
    {
        var repoRoot = Directory.GetParent(CloudRoot)!.FullName;

        // 1. Scan all landing source files, HTML templates, manifests, and built prerendered HTML (excluding test files themselves).
        var landingFilesToScan = new List<string>
        {
            Path.Combine(LandingRoot, "index.html"),
            Path.Combine(LandingRoot, "en", "index.html"),
        };
        landingFilesToScan.AddRange(
            Directory.EnumerateFiles(Path.Combine(LandingRoot, "src"), "*.*", SearchOption.AllDirectories)
                .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}__tests__{Path.DirectorySeparatorChar}", StringComparison.OrdinalIgnoreCase)));
        landingFilesToScan.AddRange(
            Directory.EnumerateFiles(PublicRoot, "*.*", SearchOption.AllDirectories)
                .Where(path => path.EndsWith(".webmanifest", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".xml", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".txt", StringComparison.OrdinalIgnoreCase)
                    || path.EndsWith(".svg", StringComparison.OrdinalIgnoreCase)));

        if (Directory.Exists(DistRoot))
        {
            var requiredSlugs = new[]
            {
                "privacy",
                "dpia",
                "security",
                "architecture",
                "plans",
                "features",
                "authors",
                "faq",
            };
            foreach (var slug in requiredSlugs)
            {
                var viRouteHtmlPath = Path.Combine(DistRoot, slug, "index.html");
                var enRouteHtmlPath = Path.Combine(DistRoot, "en", slug, "index.html");
                Assert.True(File.Exists(viRouteHtmlPath), $"Expected pre-rendered VI landing route '{viRouteHtmlPath}'.");
                Assert.True(File.Exists(enRouteHtmlPath), $"Expected pre-rendered EN landing route '{enRouteHtmlPath}'.");

                var viRouteHtml = File.ReadAllText(viRouteHtmlPath);
                var enRouteHtml = File.ReadAllText(enRouteHtmlPath);
                Assert.Contains($"rel=\"canonical\" href=\"/{slug}/\"", viRouteHtml, StringComparison.Ordinal);
                Assert.Contains($"hreflang=\"en\" href=\"/en/{slug}/\"", viRouteHtml, StringComparison.Ordinal);
                Assert.Contains($"property=\"og:url\" content=\"/{slug}/\"", viRouteHtml, StringComparison.Ordinal);
                Assert.Contains($"rel=\"canonical\" href=\"/en/{slug}/\"", enRouteHtml, StringComparison.Ordinal);
                Assert.Contains($"hreflang=\"vi\" href=\"/{slug}/\"", enRouteHtml, StringComparison.Ordinal);
                Assert.Contains($"property=\"og:url\" content=\"/en/{slug}/\"", enRouteHtml, StringComparison.Ordinal);
            }

            landingFilesToScan.AddRange(
                Directory.EnumerateFiles(DistRoot, "*.html", SearchOption.AllDirectories));
        }

        var forbiddenLandingTokens = new[]
        {
            "github.com/Cong-ty-TNNH-Q-Tech",
            "github.com",
            "mã nguồn mở",
            "open-source",
            "open source",
            "opensource.org",
            "MIT source",
            "MIT repository",
            "MIT License",
        };

        foreach (var filePath in landingFilesToScan)
        {
            var text = File.ReadAllText(filePath);
            foreach (var forbidden in forbiddenLandingTokens)
            {
                Assert.DoesNotContain(forbidden, text, StringComparison.OrdinalIgnoreCase);
            }
        }

        // 2. Scan MSI privacy dialog, release notes footer, install guide, bundled docs, and Desktop Parent Mode UI.
        var shippedSurfaces = new[]
        {
            Path.Combine(repoRoot, "installer", "Product.wxs"),
            Path.Combine(repoRoot, "installer", "release-notes-footer.md"),
            Path.Combine(repoRoot, "docs", "installer.md"),
            Path.Combine(repoRoot, "docs", "privacy-notice.md"),
            Path.Combine(repoRoot, "THIRD-PARTY-NOTICES.md"),
            Path.Combine(repoRoot, "src", "EduFocus.WPF", "ParentModeWindow.xaml"),
        };

        foreach (var surfacePath in shippedSurfaces)
        {
            Assert.True(File.Exists(surfacePath), $"Expected shipped product surface '{surfacePath}'.");
            var content = File.ReadAllText(surfacePath);
            Assert.DoesNotContain("github.com/Cong-ty-TNNH-Q-Tech", content, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("GitHub Releases", content, StringComparison.OrdinalIgnoreCase);
        }

        var releaseChecklist = File.ReadAllText(Path.Combine(repoRoot, "docs", "release-checklist.md"));
        Assert.Contains("#211", releaseChecklist, StringComparison.Ordinal);

        var cloudCi = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "cloud-ci.yml"));
        foreach (var trackedPath in new[]
                 {
                     "\"installer/Product.wxs\"",
                     "\"installer/release-notes-footer.md\"",
                     "\"docs/installer.md\"",
                     "\"docs/privacy-notice.md\"",
                     "\"docs/release-checklist.md\"",
                     "\"THIRD-PARTY-NOTICES.md\"",
                     "\"src/EduFocus.WPF/ParentModeWindow.xaml\"",
                 })
        {
            Assert.Contains(trackedPath, cloudCi, StringComparison.Ordinal);
        }

        Assert.Contains(
            "if: startsWith(github.ref, 'refs/tags/v') || (github.event_name == 'workflow_dispatch' && inputs.publish_images == true)",
            cloudCi,
            StringComparison.Ordinal);
        Assert.DoesNotContain(
            "if: github.event_name == 'workflow_dispatch' || startsWith(github.ref, 'refs/tags/v')",
            cloudCi,
            StringComparison.Ordinal);
        Assert.Contains("GIT_REF_NAME: ${{ github.ref_name }}", cloudCi, StringComparison.Ordinal);
        Assert.DoesNotContain("edufocus-cloud-api:${{ github.ref_name }}", cloudCi, StringComparison.Ordinal);
        Assert.Contains("oci_tag=\"${GIT_REF_NAME//+/_}\"", cloudCi, StringComparison.Ordinal);

        var restoreScript = File.ReadAllText(Path.Combine(repoRoot, "cloud", "scripts", "restore.sh"));
        Assert.Contains("up -d --no-deps api", restoreScript, StringComparison.Ordinal);

        var mobileRelease = File.ReadAllText(Path.Combine(repoRoot, ".github", "workflows", "mobile-release.yml"));
        Assert.Contains("tr -d '[:space:]' | base64 --decode", mobileRelease, StringComparison.Ordinal);
    }

    private static bool IsCiEnvironment() =>
        string.Equals(Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "true", StringComparison.OrdinalIgnoreCase);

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
