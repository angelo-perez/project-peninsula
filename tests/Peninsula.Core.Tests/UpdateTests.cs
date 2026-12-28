using System.Security.Cryptography;
using System.Text;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;
using Peninsula.Core.Updates;

namespace Peninsula.Core.Tests;

public sealed class AppVersionTests
{
    [Theory]
    [InlineData("1.2.3", 1, 2, 3, "")]
    [InlineData("v0.3.0", 0, 3, 0, "")]
    [InlineData("V2.0.10", 2, 0, 10, "")]
    [InlineData("1.2.3-beta.1", 1, 2, 3, "beta.1")]
    [InlineData("1.2.3+abc123", 1, 2, 3, "")]
    [InlineData("0.2.0-rc.2+9f8e7d", 0, 2, 0, "rc.2")]
    public void Parses_release_versions(string text, int major, int minor, int patch, string pre)
    {
        Assert.True(AppVersion.TryParse(text, out var version));
        Assert.Equal(new AppVersion(major, minor, patch, pre), version);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("a.b.c")]
    [InlineData("1.2.-3")]
    [InlineData("1.2.3-")]
    [InlineData("latest")]
    public void Rejects_everything_else(string? text) => Assert.False(AppVersion.TryParse(text, out _));

    [Theory]
    [InlineData("0.2.1", "0.2.0", true)]
    [InlineData("0.10.0", "0.9.9", true)]
    [InlineData("1.0.0", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.2", "1.0.0-rc.1", true)]
    [InlineData("1.0.0-rc.10", "1.0.0-rc.9", true)]
    [InlineData("1.0.0-rc.1", "1.0.0-rc.1.1", false)]
    [InlineData("1.0.0-beta", "1.0.0-alpha", true)]
    [InlineData("0.2.0", "0.2.0", false)]
    [InlineData("0.1.9", "0.2.0", false)]
    [InlineData("1.0.0-rc.1", "1.0.0", false)]
    public void Orders_versions(string newer, string older, bool expected)
    {
        Assert.True(AppVersion.TryParse(newer, out var a));
        Assert.True(AppVersion.TryParse(older, out var b));
        Assert.Equal(expected, a.IsNewerThan(b));
    }

    [Fact]
    public void A_dev_build_is_recognised_and_prints_back()
    {
        Assert.True(AppVersion.TryParse("0.0.0-dev", out var dev));
        Assert.True(dev.IsDev);
        Assert.Equal("0.0.0-dev", dev.ToString());
        Assert.Equal("1.2.3", new AppVersion(1, 2, 3, "").ToString());
    }
}

public sealed class GitHubReleaseParserTests
{
    private const string Repo = "angelo-perez/project-peninsula";

    private static string Release(
        string tag = "v0.3.0",
        bool draft = false,
        bool prerelease = false,
        string host = "https://github.com",
        string installer = "Peninsula-Setup-0.3.0-win-x64.exe",
        bool sums = true) =>
        $$"""
        {
          "tag_name": "{{tag}}", "draft": {{draft.ToString().ToLowerInvariant()}}, "prerelease": {{prerelease.ToString().ToLowerInvariant()}},
          "html_url": "https://github.com/{{Repo}}/releases/tag/{{tag}}",
          "assets": [
            {"name": "{{installer}}", "browser_download_url": "{{host}}/{{Repo}}/releases/download/{{tag}}/{{installer}}"},
            {"name": "Peninsula-0.3.0-win-x64.zip", "browser_download_url": "{{host}}/{{Repo}}/releases/download/{{tag}}/Peninsula-0.3.0-win-x64.zip"}
            {{(sums ? $$""", {"name": "SHA256SUMS", "browser_download_url": "{{host}}/{{Repo}}/releases/download/{{tag}}/SHA256SUMS"}""" : "")}}
          ]
        }
        """;

    [Fact]
    public void Reads_the_installer_and_checksums_of_a_normal_release()
    {
        var release = GitHubReleaseParser.Parse(Release(), Repo);

        Assert.NotNull(release);
        Assert.Equal(new AppVersion(0, 3, 0, ""), release.Version);
        Assert.Equal("Peninsula-Setup-0.3.0-win-x64.exe", release.InstallerName);
        Assert.EndsWith("/releases/download/v0.3.0/Peninsula-Setup-0.3.0-win-x64.exe", release.InstallerUrl.AbsolutePath);
        Assert.EndsWith("/SHA256SUMS", release.ChecksumsUrl.AbsolutePath);
        Assert.Equal($"https://github.com/{Repo}/releases/tag/v0.3.0", release.NotesUrl.ToString());
    }

    [Fact]
    public void Ignores_drafts_and_prereleases()
    {
        Assert.Null(GitHubReleaseParser.Parse(Release(draft: true), Repo));
        Assert.Null(GitHubReleaseParser.Parse(Release(prerelease: true), Repo));
        Assert.Null(GitHubReleaseParser.Parse(Release(tag: "v0.3.0-beta.1"), Repo));
    }

    [Fact]
    public void Needs_the_installer_and_the_checksums()
    {
        Assert.Null(GitHubReleaseParser.Parse(Release(sums: false), Repo));
        Assert.Null(GitHubReleaseParser.Parse(Release(installer: "Other-Setup.exe"), Repo));
    }

    [Theory]
    [InlineData("https://evil.example")]
    [InlineData("http://github.com")]
    public void Refuses_downloads_from_anywhere_but_this_repository_over_https(string host) =>
        Assert.Null(GitHubReleaseParser.Parse(Release(host: host), Repo));

    [Fact]
    public void Refuses_another_repositorys_release()
    {
        Assert.Null(GitHubReleaseParser.Parse(Release(), "someone-else/project-peninsula"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("[]")]
    [InlineData("{\"message\":\"Not Found\"}")]
    public void Survives_garbage(string json) => Assert.Null(GitHubReleaseParser.Parse(json, Repo));

    [Fact]
    public void Finds_a_checksum_in_sha256sum_output()
    {
        var hash = new string('A', 64);
        var file = $"{new string('b', 64)} *other.zip\r\n{hash}  Peninsula-Setup-0.3.0-win-x64.exe\r\n";

        Assert.Equal(new string('a', 64), GitHubReleaseParser.FindChecksum(file, "Peninsula-Setup-0.3.0-win-x64.exe"));
        Assert.Equal(new string('b', 64), GitHubReleaseParser.FindChecksum(file, "other.zip"));
        Assert.Null(GitHubReleaseParser.FindChecksum(file, "missing.exe"));
        Assert.Null(GitHubReleaseParser.FindChecksum("short  file.exe", "file.exe"));
    }
}

public sealed class UpdateServiceTests : IDisposable
{
    private const string Repo = UpdateService.DefaultRepository;
    private static readonly byte[] InstallerBytes = Encoding.UTF8.GetBytes("pretend installer");
    private readonly ManualTimeProvider _clock = new();
    private readonly MemoryStore _store = new();
    private readonly FakePlatform _platform = new();
    private readonly List<string> _temp = [];

    private sealed class MemoryStore : ISettingsStore
    {
        public AppSettings Current { get; set; } = new();

        public Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default) => Task.FromResult(Current);

        public Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
        {
            Current = settings;
            return Task.CompletedTask;
        }
    }

    private sealed class FakePlatform : IUpdatePlatform
    {
        public string ReleaseJson { get; set; } = "";
        public string Sums { get; set; } = "";
        public byte[] Download { get; set; } = InstallerBytes;
        public bool AppSigned { get; set; }
        public bool InstallerSigned { get; set; } = true;
        public bool Offline { get; set; }
        public List<string> Requests { get; } = [];
        public string? Started { get; private set; }
        public List<string> Files { get; } = [];

        public Task<string> GetStringAsync(Uri uri, CancellationToken cancellationToken)
        {
            Requests.Add(uri.ToString());
            if (Offline)
            {
                throw new HttpRequestException("offline");
            }

            return Task.FromResult(uri.AbsolutePath.EndsWith("SHA256SUMS", StringComparison.Ordinal) ? Sums : ReleaseJson);
        }

        public Task<string> DownloadAsync(Uri uri, IProgress<double>? progress, CancellationToken cancellationToken)
        {
            Requests.Add(uri.ToString());
            var path = Path.Combine(Path.GetTempPath(), $"peninsula-test-{Guid.NewGuid():N}.exe");
            File.WriteAllBytes(path, Download);
            Files.Add(path);
            progress?.Report(1);
            return Task.FromResult(path);
        }

        public bool IsAppSigned() => AppSigned;

        public bool IsSignatureValid(string path) => InstallerSigned;

        public void StartInstallerAndExit(string installerPath) => Started = installerPath;
    }

    private static string Hash(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Release(string tag) =>
        $$"""
        {"tag_name":"{{tag}}","draft":false,"prerelease":false,"html_url":"https://github.com/{{Repo}}/releases/tag/{{tag}}",
         "assets":[
          {"name":"Peninsula-Setup-{{tag.TrimStart('v')}}-win-x64.exe","browser_download_url":"https://github.com/{{Repo}}/releases/download/{{tag}}/Peninsula-Setup-{{tag.TrimStart('v')}}-win-x64.exe"},
          {"name":"SHA256SUMS","browser_download_url":"https://github.com/{{Repo}}/releases/download/{{tag}}/SHA256SUMS"}]}
        """;

    private UpdateService Create(string current = "0.2.0", string latest = "v0.3.0", bool announce = true)
    {
        Assert.True(AppVersion.TryParse(current, out var version));
        _platform.ReleaseJson = Release(latest);
        if (announce)
        {
            _platform.Sums = $"{Hash(InstallerBytes)}  Peninsula-Setup-{latest.TrimStart('v')}-win-x64.exe\n";
        }

        return new UpdateService(_platform, _store, version, timeProvider: _clock);
    }

    [Fact]
    public async Task A_newer_release_becomes_available_and_the_check_time_is_saved()
    {
        using var updates = Create();

        await updates.CheckAsync();

        Assert.Equal(UpdateStatus.Available, updates.State.Status);
        Assert.Equal("0.3.0", updates.State.LatestVersion);
        Assert.Equal("0.2.0", updates.State.CurrentVersion);
        Assert.Equal(_clock.GetUtcNow(), _store.Current.LastUpdateCheck);
        Assert.Contains("/releases/tag/v0.3.0", updates.State.NotesUrl);
    }

    [Theory]
    [InlineData("0.3.0", "v0.3.0")]
    [InlineData("0.4.0", "v0.3.0")]
    public async Task The_same_or_an_older_release_means_up_to_date(string current, string latest)
    {
        using var updates = Create(current, latest);

        await updates.CheckAsync();

        Assert.Equal(UpdateStatus.Idle, updates.State.Status);
        Assert.Equal(latest.TrimStart('v'), updates.State.LatestVersion);
    }

    [Fact]
    public async Task Developer_builds_never_contact_anyone()
    {
        using var updates = Create("0.0.0-dev");

        await updates.CheckAsync();
        updates.Start();
        _clock.Advance(TimeSpan.FromDays(3));

        Assert.False(updates.Supported);
        Assert.Empty(_platform.Requests);
    }

    [Fact]
    public async Task A_host_without_an_updater_is_unsupported()
    {
        Assert.True(AppVersion.TryParse("0.2.0", out var version));
        using var updates = new UpdateService(null, _store, version, timeProvider: _clock);

        await updates.CheckAsync();

        Assert.False(updates.State.Supported);
        Assert.Equal(UpdateStatus.Idle, updates.State.Status);
    }

    [Fact]
    public async Task Nothing_is_checked_automatically_until_the_user_opts_in()
    {
        using var updates = Create();
        updates.Start();

        _clock.Advance(TimeSpan.FromDays(2));
        await Task.Delay(50);

        Assert.Empty(_platform.Requests);
    }

    [Fact]
    public async Task After_opting_in_it_checks_once_a_day_and_not_on_every_tick()
    {
        _store.Current = new AppSettings { CheckForUpdates = true };
        using var updates = Create();

        await updates.TickAsync();
        Assert.Single(_platform.Requests);

        _clock.Advance(TimeSpan.FromHours(23));
        await updates.TickAsync();
        Assert.Single(_platform.Requests); // not due yet

        _clock.Advance(TimeSpan.FromHours(2));
        await updates.TickAsync();
        Assert.Equal(2, _platform.Requests.Count);
    }

    [Fact]
    public async Task A_check_that_just_happened_before_a_restart_is_not_repeated()
    {
        _store.Current = new AppSettings { CheckForUpdates = true, LastUpdateCheck = _clock.GetUtcNow().AddHours(-1) };
        using var updates = Create();

        await updates.TickAsync();

        Assert.Empty(_platform.Requests);
    }

    [Fact]
    public async Task Being_offline_is_an_error_message_and_the_next_check_recovers()
    {
        using var updates = Create();
        _platform.Offline = true;

        await updates.CheckAsync();
        Assert.Equal(UpdateStatus.Error, updates.State.Status);
        Assert.NotNull(updates.State.Message);

        _platform.Offline = false;
        await updates.CheckAsync();
        Assert.Equal(UpdateStatus.Available, updates.State.Status);
        Assert.Null(updates.State.Message);
    }

    [Fact]
    public async Task Installing_verifies_the_download_then_starts_the_installer()
    {
        using var updates = Create();
        await updates.CheckAsync();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Installing, updates.State.Status);
        Assert.Equal(_platform.Files.Single(), _platform.Started);
        Assert.Equal("checksum", updates.State.Verification);
    }

    /// <summary>Holds everything posted to it until asked, as a busy thread would.</summary>
    private sealed class HoldingContext : SynchronizationContext
    {
        private readonly System.Collections.Concurrent.ConcurrentQueue<(SendOrPostCallback Callback, object? State)> _posts = new();

        public override void Post(SendOrPostCallback d, object? state) => _posts.Enqueue((d, state));

        public void RunAll()
        {
            while (_posts.TryDequeue(out var post))
            {
                post.Callback(post.State);
            }
        }
    }

    [Fact]
    public async Task A_late_progress_report_cannot_bring_downloading_back()
    {
        using var updates = Create();
        await updates.CheckAsync();
        var held = new HoldingContext();
        var previous = SynchronizationContext.Current;
        Task install;
        SynchronizationContext.SetSynchronizationContext(held);
        try
        {
            install = updates.InstallAsync();
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(previous);
        }

        await install;
        held.RunAll();

        Assert.Equal(UpdateStatus.Installing, updates.State.Status);
    }

    [Fact]
    public async Task A_download_that_does_not_match_its_checksum_is_refused_and_deleted()
    {
        using var updates = Create();
        _platform.Download = Encoding.UTF8.GetBytes("tampered");
        await updates.CheckAsync();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Error, updates.State.Status);
        Assert.Contains("checksum", updates.State.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_platform.Started);
        Assert.False(File.Exists(_platform.Files.Single()));
    }

    [Fact]
    public async Task A_release_without_a_checksum_for_its_installer_is_refused()
    {
        using var updates = Create(announce: false);
        _platform.Sums = $"{Hash(InstallerBytes)}  something-else.exe\n";
        await updates.CheckAsync();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Error, updates.State.Status);
        Assert.Null(_platform.Started);
        Assert.Empty(_platform.Files);
    }

    [Fact]
    public async Task Once_the_app_is_signed_an_unsigned_installer_is_refused()
    {
        using var updates = Create();
        _platform.AppSigned = true;
        _platform.InstallerSigned = false;
        await updates.CheckAsync();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Error, updates.State.Status);
        Assert.Contains("signed", updates.State.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Null(_platform.Started);
    }

    [Fact]
    public async Task A_signed_app_accepts_a_signed_installer_and_says_it_checked_the_signature()
    {
        using var updates = Create();
        _platform.AppSigned = true;
        await updates.CheckAsync();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Installing, updates.State.Status);
        Assert.Equal("signature", updates.State.Verification);
    }

    [Fact]
    public async Task Install_without_an_available_update_does_nothing()
    {
        using var updates = Create();

        await updates.InstallAsync();

        Assert.Equal(UpdateStatus.Idle, updates.State.Status);
        Assert.Empty(_platform.Requests);
    }

    [Fact]
    public async Task Changes_are_announced()
    {
        using var updates = Create();
        var seen = new List<UpdateStatus>();
        updates.Changed += (_, state) => seen.Add(state.Status);

        await updates.CheckAsync();

        Assert.Equal([UpdateStatus.Checking, UpdateStatus.Available], seen);
    }

    public void Dispose()
    {
        foreach (var file in _platform.Files.Concat(_temp))
        {
            File.Delete(file);
        }
    }
}

public sealed class UpdateSettingsTests
{
    [Fact]
    public void Update_checks_are_off_by_default_and_never_checked()
    {
        var settings = new AppSettings();

        Assert.False(settings.CheckForUpdates);
        Assert.Null(settings.LastUpdateCheck);
    }

    [Fact]
    public async Task The_choice_and_the_time_survive_a_round_trip()
    {
        var path = Path.Combine(Path.GetTempPath(), $"peninsula-{Guid.NewGuid():N}", "settings.json");
        try
        {
            using var store = new JsonSettingsStore(path);
            var when = new DateTimeOffset(2026, 12, 20, 8, 30, 0, TimeSpan.Zero);

            await store.SaveAsync(new AppSettings { CheckForUpdates = true, LastUpdateCheck = when });
            using var again = new JsonSettingsStore(path);
            var loaded = await again.LoadAsync();

            Assert.True(loaded.CheckForUpdates);
            Assert.Equal(when, loaded.LastUpdateCheck);
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }
}
