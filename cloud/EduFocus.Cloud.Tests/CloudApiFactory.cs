using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace EduFocus.Cloud.Tests;

internal sealed class CloudApiFactory(
    string connectionString,
    IReadOnlyDictionary<string, string>? settings = null,
    Action<IServiceCollection>? configureServices = null)
    : WebApplicationFactory<Program>
{
    protected override IHost CreateHost(IHostBuilder builder)
    {
        builder.ConfigureHostConfiguration(config =>
        {
            config.AddInMemoryCollection(BuildOverrides());
        });

        return base.CreateHost(builder);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");

        foreach (var (key, value) in BuildOverrides())
        {
            builder.UseSetting(key, value);
        }

        if (configureServices is not null)
        {
            builder.ConfigureTestServices(configureServices);
        }
    }

    private Dictionary<string, string?> BuildOverrides()
    {
        var overrides = new Dictionary<string, string?>
        {
            ["ConnectionStrings:Sqlite"] = connectionString,
            ["Cloud:PublicBaseUrl"] = "https://cloud.test",
            ["Cloud:TrustForwardedHeaders"] = "false",
            ["Cloud:ForwardLimit"] = "1",
            ["EDUFOCUS_CLOUD_PUBLIC_URL"] = "",
            ["EDUFOCUS_CLOUD_AUTO_MIGRATE"] = "false",
            ["Jobs:Enabled"] = "false",
            ["Push:Enabled"] = "false",
            ["Push:WebSocketEnabled"] = "false",
        };

        if (settings is not null)
        {
            foreach (var (key, value) in settings)
            {
                overrides[key] = value;
            }
        }

        return overrides;
    }
}
