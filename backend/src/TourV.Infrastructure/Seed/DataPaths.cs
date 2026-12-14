using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Hosting;

namespace TourV.Infrastructure.Seed;

/// <summary>Locates the repository's /data folder (seed files and OSM data).</summary>
public static class DataPaths
{
    /// <summary>data/seed: Seed:DataPath, otherwise walk up from the content root until data/seed exists.</summary>
    public static string? FindSeedDirectory(IConfiguration config, IHostEnvironment env)
    {
        var configured = config["Seed:DataPath"];
        if (!string.IsNullOrWhiteSpace(configured))
            return Directory.Exists(configured) ? configured : null;

        for (var d = new DirectoryInfo(env.ContentRootPath); d is not null; d = d.Parent)
        {
            var candidate = Path.Combine(d.FullName, "data", "seed");
            if (Directory.Exists(candidate)) return candidate;
        }
        return null;
    }

    /// <summary>The /data folder (parent of data/seed).</summary>
    public static string? FindDataRoot(IConfiguration config, IHostEnvironment env) =>
        FindSeedDirectory(config, env) is { } seed ? Path.GetDirectoryName(Path.GetFullPath(seed).TrimEnd(Path.DirectorySeparatorChar)) : null;
}
