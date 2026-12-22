using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;
using Microsoft.Extensions.Configuration;

namespace WaterWorks.Infrastructure;

/// <summary>Design time only (<c>dotnet ef migrations add</c>): no tenant, connection from config or env.</summary>
public class WaterWorksContextFactory : IDesignTimeDbContextFactory<WaterWorksContext>
{
    private const string ApiUserSecretsId = "6b525b09-2ece-468f-a0ef-1e6c7d01728d";

    public WaterWorksContext CreateDbContext(string[] args)
    {
        var configuration = new ConfigurationBuilder()
            .SetBasePath(ApiFolder())
            .AddJsonFile("appsettings.json", optional: true)
            .AddJsonFile("appsettings.Development.json", optional: true)
            // The API project's UserSecretsId (WaterWorks.Api.csproj); the factory lives in another assembly, so pass it explicitly.
            .AddUserSecrets(ApiUserSecretsId)
            .AddEnvironmentVariables()
            .Build();
        var connection = configuration.GetConnectionString("WaterWorksConnection")
            ?? "server=127.0.0.1;port=3315;database=waterworks;user=root;pwd=design-time-only";

        var options = new DbContextOptionsBuilder<WaterWorksContext>()
            .UseWaterWorksMySql(connection)
            .Options;
        return new WaterWorksContext(options);
    }

    // dotnet ef runs from the build output: walk up to the solution folder and use the API project's settings.
    private static string ApiFolder()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var api = Path.Combine(dir.FullName, "WaterWorks.Api");
            if (Directory.Exists(api)) return api;
        }
        return Directory.GetCurrentDirectory();
    }
}
