namespace Peninsula.Core.Media;

/// <summary>
/// Turns the identifier an OS gives for a media source (for example <c>Spotify.exe</c> or
/// <c>Microsoft.ZuneMusic_8wekyb3d8bbwe!Microsoft.ZuneMusic</c>) into something readable.
/// </summary>
public static class SourceAppName
{
    public static string? Friendly(string? id)
    {
        if (string.IsNullOrWhiteSpace(id))
        {
            return null;
        }

        var name = id.Trim();

        // Packaged apps look like "PackageFamily!AppId": the app id is the better half.
        var bang = name.LastIndexOf('!');
        if (bang >= 0 && bang < name.Length - 1)
        {
            name = name[(bang + 1)..];
        }

        if (name.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
        {
            name = name[..^4];
        }

        // "Microsoft.ZuneMusic" -> "ZuneMusic"; "Spotify" stays "Spotify".
        var dot = name.LastIndexOf('.');
        if (dot >= 0 && dot < name.Length - 1)
        {
            name = name[(dot + 1)..];
        }

        name = name.Replace('_', ' ').Trim();
        return name.Length == 0 ? null : char.ToUpperInvariant(name[0]) + name[1..];
    }
}
