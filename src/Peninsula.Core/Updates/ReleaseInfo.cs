using System.Text.Json;
using System.Text.RegularExpressions;

namespace Peninsula.Core.Updates;

/// <summary>A published release that has everything an update needs.</summary>
/// <param name="Version">The release's version, from its tag.</param>
/// <param name="NotesUrl">The release page, where the notes are.</param>
/// <param name="InstallerUrl">The <c>Peninsula-Setup-&lt;version&gt;-win-x64.exe</c> download.</param>
/// <param name="InstallerName">The installer's file name, which is the key in the checksums file.</param>
/// <param name="ChecksumsUrl">The <c>SHA256SUMS</c> download.</param>
public sealed record ReleaseInfo(AppVersion Version, Uri NotesUrl, Uri InstallerUrl, string InstallerName, Uri ChecksumsUrl);

/// <summary>Reads GitHub's "latest release" JSON and the checksums file, accepting only what this project publishes.</summary>
public static partial class GitHubReleaseParser
{
    public const string ChecksumsAssetName = "SHA256SUMS";

    [GeneratedRegex(@"^Peninsula-Setup-[0-9A-Za-z.\-]+-win-x64\.exe$", RegexOptions.CultureInvariant)]
    private static partial Regex InstallerName();

    /// <summary>
    /// The release described by <paramref name="json"/>, or null when it is a draft or pre-release, has no usable
    /// version, lacks the installer or the checksums file, or links to anything but this repository's release downloads.
    /// </summary>
    /// <param name="repository">Owner and name, for example <c>angelo-perez/project-peninsula</c>.</param>
    public static ReleaseInfo? Parse(string json, string repository)
    {
        ArgumentNullException.ThrowIfNull(json);
        ArgumentException.ThrowIfNullOrWhiteSpace(repository);

        JsonDocument document;
        try
        {
            document = JsonDocument.Parse(json);
        }
        catch (JsonException)
        {
            return null;
        }

        using (document)
        {
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || Flag(root, "draft")
                || Flag(root, "prerelease")
                || !AppVersion.TryParse(Text(root, "tag_name"), out var version)
                || version.Prerelease.Length > 0
                || !Uri.TryCreate(Text(root, "html_url"), UriKind.Absolute, out var notes)
                || notes.Scheme != Uri.UriSchemeHttps
                || !root.TryGetProperty("assets", out var assets)
                || assets.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            string? installerName = null;
            Uri? installer = null;
            Uri? checksums = null;
            foreach (var asset in assets.EnumerateArray())
            {
                var name = Text(asset, "name");
                var url = DownloadUrl(asset, repository);
                if (name is null || url is null)
                {
                    continue;
                }

                if (installer is null && InstallerName().IsMatch(name))
                {
                    installerName = name;
                    installer = url;
                }
                else if (name == ChecksumsAssetName)
                {
                    checksums = url;
                }
            }

            return installer is null || installerName is null || checksums is null
                ? null
                : new ReleaseInfo(version, notes, installer, installerName, checksums);
        }
    }

    /// <summary>The SHA-256 (lower-case hex) listed for <paramref name="fileName"/> in a <c>sha256sum</c>-style file, or null.</summary>
    public static string? FindChecksum(string checksumsFile, string fileName)
    {
        ArgumentNullException.ThrowIfNull(checksumsFile);
        foreach (var line in checksumsFile.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            var split = line.IndexOfAny([' ', '\t']);
            if (split != 64)
            {
                continue;
            }

            var hash = line[..split];
            var name = line[split..].TrimStart(' ', '\t', '*');
            if (name == fileName && hash.All(Uri.IsHexDigit))
            {
                return hash.ToLowerInvariant();
            }
        }

        return null;
    }

    private static Uri? DownloadUrl(JsonElement asset, string repository)
    {
        if (!Uri.TryCreate(Text(asset, "browser_download_url"), UriKind.Absolute, out var url)
            || url.Scheme != Uri.UriSchemeHttps
            || !url.Host.Equals("github.com", StringComparison.OrdinalIgnoreCase)
            || !url.AbsolutePath.StartsWith($"/{repository}/releases/download/", StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        return url;
    }

    private static string? Text(JsonElement element, string name) =>
        element.ValueKind == JsonValueKind.Object
        && element.TryGetProperty(name, out var value)
        && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static bool Flag(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;
}
