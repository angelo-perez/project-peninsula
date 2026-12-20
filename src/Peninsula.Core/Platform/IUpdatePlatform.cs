namespace Peninsula.Core.Platform;

/// <summary>
/// The operating-system side of updating: talking to GitHub, downloading, checking a file's signature and starting the
/// installer. Core decides what to do; this does the parts that need the network and the OS.
/// </summary>
public interface IUpdatePlatform
{
    /// <summary>Reads a small text resource over HTTPS (the release JSON, the checksums file).</summary>
    Task<string> GetStringAsync(Uri uri, CancellationToken cancellationToken);

    /// <summary>Downloads a file over HTTPS to a temporary location and returns its path. Progress is 0 to 1.</summary>
    Task<string> DownloadAsync(Uri uri, IProgress<double>? progress, CancellationToken cancellationToken);

    /// <summary>True when the running app's own executable carries a valid digital signature.</summary>
    bool IsAppSigned();

    /// <summary>True when the file at <paramref name="path"/> carries a valid digital signature.</summary>
    bool IsSignatureValid(string path);

    /// <summary>Starts the installer in silent mode and closes the app so it can replace the files.</summary>
    void StartInstallerAndExit(string installerPath);
}
