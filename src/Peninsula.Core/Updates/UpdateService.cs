using System.Security.Cryptography;
using Peninsula.Core.Platform;
using Peninsula.Core.Settings;

namespace Peninsula.Core.Updates;

public enum UpdateStatus
{
    Idle,
    Checking,
    Available,
    Downloading,
    Installing,
    Error,
}

/// <summary>What the UI shows about updates.</summary>
/// <param name="Supported">False for developer builds and hosts without an updater: nothing is ever checked.</param>
/// <param name="Verification">How an installer is verified before it runs: "signature" or "checksum".</param>
public sealed record UpdateState(
    UpdateStatus Status,
    string CurrentVersion,
    string? LatestVersion,
    string? NotesUrl,
    double Progress,
    string? Message,
    bool Supported,
    string Verification);

/// <summary>
/// Looks for a newer release on GitHub and installs it when asked. Nothing is contacted until the user turned
/// <see cref="AppSettings.CheckForUpdates"/> on (an explicit "Check now" also counts), and the installer is only run
/// after its SHA-256 matches the release's <c>SHA256SUMS</c> and, once the app itself is signed, its signature is valid.
/// </summary>
public sealed class UpdateService : IDisposable
{
    public const string DefaultRepository = "angelo-perez/project-peninsula";

    /// <summary>How long after startup the first automatic check waits, so it never competes with the island starting.</summary>
    public static readonly TimeSpan FirstCheckDelay = TimeSpan.FromSeconds(30);

    /// <summary>How often the timer looks at whether a check is due.</summary>
    public static readonly TimeSpan TickInterval = TimeSpan.FromMinutes(30);

    /// <summary>The least time between two automatic checks.</summary>
    public static readonly TimeSpan CheckInterval = TimeSpan.FromHours(24);

    private readonly IUpdatePlatform? _platform;
    private readonly ISettingsStore _settings;
    private readonly AppVersion _current;
    private readonly string _repository;
    private readonly TimeProvider _time;
    private readonly object _gate = new();
    private ITimer? _timer;
    private UpdateState _state;
    private ReleaseInfo? _release;

    public UpdateService(
        IUpdatePlatform? platform,
        ISettingsStore settings,
        AppVersion current,
        string repository = DefaultRepository,
        TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(settings);
        _platform = platform;
        _settings = settings;
        _current = current;
        _repository = repository;
        _time = timeProvider ?? TimeProvider.System;
        _state = new UpdateState(UpdateStatus.Idle, current.ToString(), null, null, 0, null, Supported, "checksum");
    }

    /// <summary>Raised after every change of <see cref="State"/>, on whichever thread caused it.</summary>
    public event EventHandler<UpdateState>? Changed;

    public bool Supported => _platform is not null && !_current.IsDev;

    public UpdateState State
    {
        get
        {
            lock (_gate)
            {
                return _state;
            }
        }
    }

    /// <summary>Starts the timer that makes the automatic checks (when the user switched them on).</summary>
    public void Start()
    {
        if (!Supported || _timer is not null)
        {
            return;
        }

        _timer = _time.CreateTimer(_ => _ = TickAsync(), null, FirstCheckDelay, TickInterval);
    }

    /// <summary>One look at the clock: checks if the user opted in and the last check is over a day old.</summary>
    public async Task TickAsync()
    {
        try
        {
            var settings = await _settings.LoadAsync().ConfigureAwait(false);
            var due = settings.LastUpdateCheck is not { } last || _time.GetUtcNow() - last >= CheckInterval;
            if (settings.CheckForUpdates && due)
            {
                await CheckAsync().ConfigureAwait(false);
            }
        }
#pragma warning disable CA1031 // A failed background check must never reach the user or crash the island.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            System.Diagnostics.Debug.WriteLine($"Update tick failed: {ex}");
        }
    }

    /// <summary>Asks GitHub for the latest release. Does nothing while a check, download or install is running.</summary>
    public async Task CheckAsync(CancellationToken cancellationToken = default)
    {
        if (!Supported || !TryEnter(UpdateStatus.Checking, from: [UpdateStatus.Idle, UpdateStatus.Available, UpdateStatus.Error]))
        {
            return;
        }

        try
        {
            var json = await _platform!.GetStringAsync(
                new Uri($"https://api.github.com/repos/{_repository}/releases/latest"), cancellationToken).ConfigureAwait(false);
            var release = GitHubReleaseParser.Parse(json, _repository);

            var settings = await _settings.LoadAsync(cancellationToken).ConfigureAwait(false);
            await _settings.SaveAsync(settings with { LastUpdateCheck = _time.GetUtcNow() }, cancellationToken).ConfigureAwait(false);

            if (release is not null && release.Version.IsNewerThan(_current))
            {
                lock (_gate)
                {
                    _release = release;
                }

                Set(UpdateStatus.Available, latest: release.Version.ToString(), notes: release.NotesUrl.ToString());
            }
            else
            {
                lock (_gate)
                {
                    _release = null;
                }

                Set(UpdateStatus.Idle, latest: release?.Version.ToString());
            }
        }
#pragma warning disable CA1031 // Offline, rate limited, bad JSON: all just "could not check".
        catch (Exception ex)
#pragma warning restore CA1031
        {
            Set(UpdateStatus.Error, message: $"Couldn't check for updates ({ex.GetType().Name}).");
        }
    }

    /// <summary>Downloads the available release, verifies it and starts its installer (which closes the app).</summary>
    public async Task InstallAsync(CancellationToken cancellationToken = default)
    {
        ReleaseInfo? release;
        lock (_gate)
        {
            release = _release;
        }

        if (!Supported || release is null || !TryEnter(UpdateStatus.Downloading, from: [UpdateStatus.Available, UpdateStatus.Error]))
        {
            return;
        }

        string? path = null;
        try
        {
            var requireSignature = _platform!.IsAppSigned();
            var sums = await _platform.GetStringAsync(release.ChecksumsUrl, cancellationToken).ConfigureAwait(false);
            var expected = GitHubReleaseParser.FindChecksum(sums, release.InstallerName)
                           ?? throw new InvalidOperationException("The release has no checksum for its installer.");

            var progress = new InlineProgress(value => Set(UpdateStatus.Downloading, progress: value, keep: true));
            path = await _platform.DownloadAsync(release.InstallerUrl, progress, cancellationToken).ConfigureAwait(false);

            if (!string.Equals(await Sha256Async(path, cancellationToken).ConfigureAwait(false), expected, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("The download does not match its checksum.");
            }

            if (requireSignature && !_platform.IsSignatureValid(path))
            {
                throw new InvalidOperationException("The installer is not signed correctly.");
            }

            Set(UpdateStatus.Installing, keep: true);
            _platform.StartInstallerAndExit(path);
        }
#pragma warning disable CA1031 // Any failure leaves the app running on its current version, with a message.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            DeleteQuietly(path);
            var message = ex is InvalidOperationException ? ex.Message : $"The update failed ({ex.GetType().Name}).";
            Set(UpdateStatus.Error, message: message, keep: true);
        }
    }

    public void Dispose() => _timer?.Dispose();

    private bool TryEnter(UpdateStatus next, UpdateStatus[] from)
    {
        lock (_gate)
        {
            if (!from.Contains(_state.Status))
            {
                return false;
            }

            _state = _state with { Status = next, Progress = 0, Message = null };
        }

        Changed?.Invoke(this, State);
        return true;
    }

    /// <summary>Changes the state; <paramref name="keep"/> leaves the version fields as they are.</summary>
    private void Set(
        UpdateStatus status,
        string? latest = null,
        string? notes = null,
        double progress = 0,
        string? message = null,
        bool keep = false)
    {
        UpdateState next;
        lock (_gate)
        {
            next = _state with
            {
                Status = status,
                Progress = progress,
                Message = message,
                LatestVersion = keep ? _state.LatestVersion : latest,
                NotesUrl = keep ? _state.NotesUrl : notes,
                Verification = _platform?.IsAppSigned() == true ? "signature" : "checksum",
            };
            _state = next;
        }

        Changed?.Invoke(this, next);
    }

    /// <summary>
    /// Applies each report at once. <see cref="Progress{T}"/> would queue it, and a queued report can arrive after the
    /// download ended and put "Downloading" back over "Installing" or an error.
    /// </summary>
    private sealed class InlineProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }

    private static async Task<string> Sha256Async(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return Convert.ToHexStringLower(await SHA256.HashDataAsync(stream, cancellationToken).ConfigureAwait(false));
    }

    private static void DeleteQuietly(string? path)
    {
        try
        {
            if (path is not null)
            {
                File.Delete(path);
            }
        }
        catch (IOException)
        {
            // A leftover file in the temp folder is harmless.
        }
        catch (UnauthorizedAccessException)
        {
        }
    }
}
