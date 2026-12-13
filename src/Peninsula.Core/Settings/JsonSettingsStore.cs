using System.Text.Json;
using Peninsula.Core.Bridge;

namespace Peninsula.Core.Settings;

/// <summary>Persists <see cref="AppSettings"/> to a JSON file. Writes are atomic so a crash cannot corrupt the file.</summary>
public sealed class JsonSettingsStore(string filePath) : ISettingsStore, IDisposable
{
    private static readonly JsonSerializerOptions IndentedOptions = new(BridgeJson.Options) { WriteIndented = true };

    private readonly SemaphoreSlim _gate = new(1, 1);

    public void Dispose() => _gate.Dispose();

    public async Task<AppSettings> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (!File.Exists(filePath))
            {
                return new AppSettings();
            }

            await using var stream = File.OpenRead(filePath);
            using var document = await JsonDocument
                .ParseAsync(stream, cancellationToken: cancellationToken)
                .ConfigureAwait(false);
            var root = document.RootElement;
            var loaded = root.Deserialize<AppSettings>(BridgeJson.Options) ?? new AppSettings();

            // A file with no version predates versioning: it is version 1. Older files may need newer widgets added
            // and their layout brought up to date (see AppSettings.MigratedFrom).
            var versioned = root.ValueKind == JsonValueKind.Object && root.TryGetProperty("settingsVersion", out _);
            return loaded.MigratedFrom(versioned ? loaded.SettingsVersion : 1).Normalized();
        }
        catch (JsonException)
        {
            // A hand-edited or damaged file should never stop the app from starting.
            return new AppSettings();
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(AppSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var directory = Path.GetDirectoryName(Path.GetFullPath(filePath))!;
            Directory.CreateDirectory(directory);

            var temp = filePath + ".tmp";
            await using (var stream = File.Create(temp))
            {
                await JsonSerializer
                    .SerializeAsync(stream, settings.Normalized(), IndentedOptions, cancellationToken)
                    .ConfigureAwait(false);
            }

            File.Move(temp, filePath, overwrite: true);
        }
        finally
        {
            _gate.Release();
        }
    }
}
