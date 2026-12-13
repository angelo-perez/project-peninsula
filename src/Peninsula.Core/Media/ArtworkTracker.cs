using System.Security.Cryptography;

namespace Peninsula.Core.Media;

/// <summary>An image as the platform handed it over: the encoded bytes and their MIME type (may be empty).</summary>
public sealed record ArtworkImage(byte[] Bytes, string? ContentType)
{
    /// <summary>The image as a <c>data:</c> URL the page can show.</summary>
    public string ToDataUrl() => $"data:{MediaType()};base64,{Convert.ToBase64String(Bytes)}";

    /// <summary>
    /// The MIME type to put in the URL. The file's own header wins: players report types badly (LastWave says
    /// <c>image/jpeg,image/jpe,image/jpg</c>, and a comma ends a data URL's header, so the page could not decode
    /// the picture). Otherwise the declared type is used if it is a single plain <c>image/*</c> type, else PNG.
    /// </summary>
    public string MediaType()
    {
        var b = Bytes;
        if (b.Length >= 8 && b[0] == 0x89 && b[1] == 0x50 && b[2] == 0x4E && b[3] == 0x47)
        {
            return "image/png";
        }

        if (b.Length >= 3 && b[0] == 0xFF && b[1] == 0xD8 && b[2] == 0xFF)
        {
            return "image/jpeg";
        }

        if (b.Length >= 6 && b[0] == 'G' && b[1] == 'I' && b[2] == 'F' && b[3] == '8')
        {
            return "image/gif";
        }

        if (b.Length >= 12 && b[0] == 'R' && b[1] == 'I' && b[2] == 'F' && b[3] == 'F'
            && b[8] == 'W' && b[9] == 'E' && b[10] == 'B' && b[11] == 'P')
        {
            return "image/webp";
        }

        if (b.Length >= 2 && b[0] == 'B' && b[1] == 'M')
        {
            return "image/bmp";
        }

        // Not a format we recognise: trust the declared type only when it is one clean image type.
        var declared = (ContentType ?? string.Empty).Split(',', ';')[0].Trim().ToLowerInvariant();
        return declared.StartsWith("image/", StringComparison.Ordinal)
            && declared.Length > 6
            && declared.All(c => char.IsAsciiLetterOrDigit(c) || c is '/' or '.' or '+' or '-')
                ? declared
                : "image/png";
    }

    /// <summary>A short fingerprint of the bytes, for comparing images and for logs (never the image itself).</summary>
    public string Fingerprint() => Convert.ToHexString(SHA256.HashData(Bytes))[..16];
}

/// <summary>
/// Decides which cover the island shows for the current track. Players publish the title first and the real cover a
/// moment later (or a placeholder first), so reading the cover once, when the title changes, captures the previous
/// track's art or a placeholder and keeps it. This tracker is fed every read and replaces the cover whenever the
/// image really changes, also under the same track key. Platform-neutral: the Windows service only supplies reads.
/// </summary>
public sealed class ArtworkTracker
{
    /// <summary>
    /// When to look again after a track changed: the real cover usually arrives within a couple of seconds. Each
    /// delay is measured from the track change.
    /// </summary>
    public static IReadOnlyList<TimeSpan> RetryDelays { get; } =
    [
        TimeSpan.FromMilliseconds(400),
        TimeSpan.FromMilliseconds(1200),
        TimeSpan.FromSeconds(3),
        TimeSpan.FromSeconds(6),
    ];

    private string? _key;
    private string? _fingerprint;

    /// <summary>The cover to show now, or null for none.</summary>
    public string? Url { get; private set; }

    /// <summary>
    /// Takes a read of the thumbnail for the track <paramref name="trackKey"/>. A new track takes whatever was read,
    /// so an unrelated track never keeps the old cover (null clears it). Under the same track a different image
    /// replaces the cover (the late, real one), an identical image changes nothing, and a null read keeps what
    /// we have, because a failed read must not blank a good cover. Returns whether <see cref="Url"/> changed.
    /// </summary>
    public bool Apply(string trackKey, ArtworkImage? image)
    {
        ArgumentNullException.ThrowIfNull(trackKey);

        var newTrack = !string.Equals(trackKey, _key, StringComparison.Ordinal);
        _key = trackKey;

        if (image is null)
        {
            if (!newTrack || Url is null)
            {
                return false;
            }

            Url = null;
            _fingerprint = null;
            return true;
        }

        var fingerprint = image.Fingerprint();
        if (fingerprint == _fingerprint)
        {
            return false;
        }

        _fingerprint = fingerprint;
        Url = image.ToDataUrl();
        return true;
    }
}
