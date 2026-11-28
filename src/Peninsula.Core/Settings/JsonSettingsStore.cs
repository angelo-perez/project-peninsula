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
            var loaded = await JsonSerializer
                .DeserializeAsync<AppSettings>(stream, BridgeJson.Options, cancellationToken)
                .ConfigureAwait(false);
            return (loaded ?? new AppSettings()).Normalized();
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
