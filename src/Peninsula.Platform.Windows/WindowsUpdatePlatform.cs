using System.Diagnostics;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using Peninsula.Core.Platform;

namespace Peninsula.Platform.Windows;

/// <summary>
/// Windows side of updating: HTTPS to GitHub only, a download into a private temp folder, an Authenticode check with
/// <c>WinVerifyTrust</c>, and launching the Inno Setup installer once the app has closed.
/// </summary>
public sealed class WindowsUpdatePlatform : IUpdatePlatform, IDisposable
{
    private static readonly string[] AllowedHosts = ["api.github.com", "github.com"];

    private readonly HttpClient _http;
    private readonly Action _requestExit;

    /// <param name="requestExit">Closes the app (the host's normal shutdown), called right after the installer is queued.</param>
    public WindowsUpdatePlatform(Action requestExit)
    {
        ArgumentNullException.ThrowIfNull(requestExit);
        _requestExit = requestExit;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("Peninsula-Updater", "1"));
    }

    private static string WorkFolder => Path.Combine(Path.GetTempPath(), "Peninsula-Update");

    public async Task<string> GetStringAsync(Uri uri, CancellationToken cancellationToken)
    {
        RequireGitHub(uri);
        using var request = new HttpRequestMessage(HttpMethod.Get, uri);
        if (uri.Host == "api.github.com")
        {
            request.Headers.Accept.ParseAdd("application/vnd.github+json");
        }

        using var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        return await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<string> DownloadAsync(Uri uri, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        RequireGitHub(uri);
        Directory.CreateDirectory(WorkFolder);
        foreach (var old in Directory.EnumerateFiles(WorkFolder))
        {
            TryDelete(old); // earlier downloads, finished or not
        }

        var path = Path.Combine(WorkFolder, $"Peninsula-Setup-{Guid.NewGuid():N}.exe");
        using var response = await _http.GetAsync(uri, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var total = response.Content.Headers.ContentLength;

        await using (var source = await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false))
        await using (var target = File.Create(path))
        {
            var buffer = new byte[81920];
            long done = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, cancellationToken).ConfigureAwait(false)) > 0)
            {
                await target.WriteAsync(buffer.AsMemory(0, read), cancellationToken).ConfigureAwait(false);
                done += read;
                if (total is > 0)
                {
                    progress?.Report(Math.Min(1.0, (double)done / total.Value));
                }
            }
        }

        return path;
    }

    public bool IsAppSigned() => Environment.ProcessPath is { } own && IsSignatureValid(own);

    public bool IsSignatureValid(string path)
    {
        var file = new WintrustFileInfo { cbStruct = (uint)Marshal.SizeOf<WintrustFileInfo>() };
        var data = new WintrustData { cbStruct = (uint)Marshal.SizeOf<WintrustData>(), dwUIChoice = 2, dwUnionChoice = 1 };
        file.pcwszFilePath = Marshal.StringToCoTaskMemUni(path);
        var filePointer = Marshal.AllocCoTaskMem(Marshal.SizeOf<WintrustFileInfo>());
        try
        {
            Marshal.StructureToPtr(file, filePointer, fDeleteOld: false);
            data.pFile = filePointer;
            var action = new Guid("00AAC56B-CD44-11d0-8CC2-00C04FC295EE"); // WINTRUST_ACTION_GENERIC_VERIFY_V2
            return WinVerifyTrust(IntPtr.Zero, ref action, ref data) == 0;
        }
        finally
        {
            Marshal.FreeCoTaskMem(file.pcwszFilePath);
            Marshal.FreeCoTaskMem(filePointer);
        }
    }

    /// <summary>
    /// Queues the installer behind this process: a hidden PowerShell waits for the app to exit (so its mutex and files
    /// are free), then runs Setup silently, and Setup starts the new version (see the installer script).
    /// </summary>
    public void StartInstallerAndExit(string installerPath)
    {
        var quoted = installerPath.Replace("'", "''", StringComparison.Ordinal);
        var script =
            $"Wait-Process -Id {Environment.ProcessId} -ErrorAction SilentlyContinue; "
            + $"Start-Process -FilePath '{quoted}' -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART','/CLOSEAPPLICATIONS'";

        Process.Start(new ProcessStartInfo
        {
            FileName = "powershell.exe",
            ArgumentList = { "-NoProfile", "-NonInteractive", "-WindowStyle", "Hidden", "-Command", script },
            UseShellExecute = false,
            CreateNoWindow = true,
        });
        _requestExit();
    }

    public void Dispose() => _http.Dispose();

    private static void RequireGitHub(Uri uri)
    {
        if (uri.Scheme != Uri.UriSchemeHttps || !AllowedHosts.Contains(uri.Host, StringComparer.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("Updates are only fetched from GitHub over HTTPS.");
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustFileInfo
    {
        public uint cbStruct;
        public IntPtr pcwszFilePath;
        public IntPtr hFile;
        public IntPtr pgKnownSubject;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct WintrustData
    {
        public uint cbStruct;
        public IntPtr pPolicyCallbackData;
        public IntPtr pSIPClientData;
        public uint dwUIChoice;
        public uint fdwRevocationChecks;
        public uint dwUnionChoice;
        public IntPtr pFile;
        public uint dwStateAction;
        public IntPtr hWVTStateData;
        public IntPtr pwszURLReference;
        public uint dwProvFlags;
        public uint dwUIContext;
        public IntPtr pSignatureSettings;
    }

    [DllImport("wintrust.dll", ExactSpelling = true, SetLastError = false)]
    private static extern int WinVerifyTrust(IntPtr hwnd, ref Guid actionId, ref WintrustData data);
}
