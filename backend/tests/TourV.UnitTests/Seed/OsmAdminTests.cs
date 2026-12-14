using FluentAssertions;
using Hangfire;
using Hangfire.Common;
using Hangfire.States;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.FileProviders;
using Microsoft.Extensions.Hosting;
using TourV.Infrastructure.Osm;

namespace TourV.UnitTests.Seed;

/// <summary>QT06: OSM data from the admin site (dataset list, name checks, jobs enqueued for the API).</summary>
public sealed class OsmAdminTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "tourv-osm-" + Guid.NewGuid().ToString("N"));
    private readonly FakeJobs _jobs = new();
    private readonly OsmAdminService _service;

    public OsmAdminTests()
    {
        var data = Path.Combine(_root, "data");
        Directory.CreateDirectory(Path.Combine(data, "seed"));
        Directory.CreateDirectory(Path.Combine(data, "osm", "raw"));
        File.WriteAllText(Path.Combine(data, "osm", "attractions.overpassql"), "[out:json];");
        File.WriteAllText(Path.Combine(data, "osm", "provinces-boundaries.overpassql"), "[out:json];");
        File.WriteAllText(Path.Combine(data, "osm", "raw", "attractions.json"), "{\"elements\":[]}");
        File.WriteAllText(Path.Combine(data, "osm", "raw", "manual-export.json"), "{\"elements\":[]}");
        File.WriteAllText(Path.Combine(data, "osm", "raw", "boundary-1.geojson"), "{}");
        OsmJobs.WriteStatus(Path.Combine(data, "osm", "raw"), "attractions",
            new OsmRunStatus("import", DateTime.UtcNow, DateTime.UtcNow, true, null, new OsmImportResult(10, 8, 6, 4, 2, 0, 0, 0, 0), true));

        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?> { ["Seed:DataPath"] = Path.Combine(data, "seed") }).Build();
        _service = new OsmAdminService(config, new Env(_root), _jobs);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void List_shows_queries_and_downloaded_files_but_not_boundaries_or_status_files()
    {
        var list = _service.List();

        list.Select(d => d.Name).Should().Equal("attractions", "manual-export");
        var attractions = list[0];
        attractions.HasQuery.Should().BeTrue();
        attractions.DownloadedAt.Should().NotBeNull();
        attractions.LastRun!.Result!.Created.Should().Be(4);
        attractions.LastRun.DryRun.Should().BeTrue();
        list[1].HasQuery.Should().BeFalse();
        list[1].LastRun.Should().BeNull();
    }

    [Theory]
    [InlineData("hcm-detail", true)]
    [InlineData("national2", true)]
    [InlineData("", false)]
    [InlineData("../secrets", false)]
    [InlineData("a/b", false)]
    [InlineData("name.json", false)]
    public void Dataset_names_are_plain_file_names(string name, bool valid) => OsmAdminService.IsValidName(name).Should().Be(valid);

    [Fact]
    public void Fetch_and_import_are_enqueued_for_known_datasets_only()
    {
        _service.StartFetch("attractions");
        _service.StartImport(new OsmImportRequest("attractions", 5, Enrich: false, DryRun: true));

        _jobs.Created.Select(j => j.Method.Name).Should().Equal(nameof(OsmJobs.FetchAsync), nameof(OsmJobs.ImportAsync));
        _jobs.Created[1].Args.Take(4).Should().Equal("attractions", 5, false, true);

        _service.Invoking(s => s.StartFetch("provinces-boundaries")).Should().Throw<ArgumentException>();
        _service.Invoking(s => s.StartFetch("manual-export")).Should().Throw<ArgumentException>(); // no query file
        _service.Invoking(s => s.StartImport(new OsmImportRequest("../attractions", null, false, true))).Should().Throw<ArgumentException>();
        _service.Invoking(s => s.StartImport(new OsmImportRequest("missing", null, false, true))).Should().Throw<ArgumentException>();
        _jobs.Created.Should().HaveCount(2);
    }

    private sealed class FakeJobs : IBackgroundJobClient
    {
        public List<Job> Created { get; } = [];

        public string Create(Job job, IState state)
        {
            Created.Add(job);
            return Created.Count.ToString();
        }

        public bool ChangeState(string jobId, IState state, string expectedState) => true;
    }

    private sealed class Env(string root) : IHostEnvironment
    {
        public string EnvironmentName { get; set; } = "Development";
        public string ApplicationName { get; set; } = "TourV.UnitTests";
        public string ContentRootPath { get; set; } = root;
        public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();
    }
}
