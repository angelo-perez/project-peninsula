using System.Globalization;

namespace Peninsula.Core.Updates;

/// <summary>
/// A release version such as <c>1.2.3</c> or <c>1.2.3-beta.1</c> (semantic versioning without the build metadata).
/// A leading <c>v</c> (as in a git tag) and a <c>+build</c> suffix are accepted and dropped.
/// </summary>
public readonly record struct AppVersion(int Major, int Minor, int Patch, string Prerelease)
{
    /// <summary>The version of a build that was not made by the release workflow; it never checks for updates.</summary>
    public static AppVersion Dev { get; } = new(0, 0, 0, "dev");

    /// <summary>True for <c>0.0.0</c> builds, which come from a developer's machine and have no release to compare with.</summary>
    public bool IsDev => Major == 0 && Minor == 0 && Patch == 0;

    public static bool TryParse(string? text, out AppVersion version)
    {
        version = default;
        var span = (text ?? string.Empty).Trim();
        if (span.StartsWith('v') || span.StartsWith('V'))
        {
            span = span[1..];
        }

        var plus = span.IndexOf('+', StringComparison.Ordinal);
        if (plus >= 0)
        {
            span = span[..plus];
        }

        var prerelease = string.Empty;
        var dash = span.IndexOf('-', StringComparison.Ordinal);
        if (dash >= 0)
        {
            prerelease = span[(dash + 1)..];
            span = span[..dash];
            if (prerelease.Length == 0 || prerelease.Split('.').Any(part => part.Length == 0))
            {
                return false;
            }
        }

        var parts = span.Split('.');
        if (parts.Length != 3
            || !TryNumber(parts[0], out var major)
            || !TryNumber(parts[1], out var minor)
            || !TryNumber(parts[2], out var patch))
        {
            return false;
        }

        version = new AppVersion(major, minor, patch, prerelease);
        return true;
    }

    private static bool TryNumber(string text, out int number) =>
        int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out number);

    /// <summary>Orders versions: 1.2.3-beta.1 comes before 1.2.3, and 1.2.3 before 1.2.4.</summary>
    public static int Compare(AppVersion a, AppVersion b)
    {
        var core = a.Major.CompareTo(b.Major);
        if (core != 0)
        {
            return core;
        }

        core = a.Minor.CompareTo(b.Minor);
        if (core != 0)
        {
            return core;
        }

        core = a.Patch.CompareTo(b.Patch);
        if (core != 0)
        {
            return core;
        }

        return (a.Prerelease.Length, b.Prerelease.Length) switch
        {
            (0, 0) => 0,
            (0, _) => 1,
            (_, 0) => -1,
            _ => ComparePrerelease(a.Prerelease, b.Prerelease),
        };
    }

    public bool IsNewerThan(AppVersion other) => Compare(this, other) > 0;

    private static int ComparePrerelease(string a, string b)
    {
        var left = a.Split('.');
        var right = b.Split('.');
        for (var i = 0; i < Math.Min(left.Length, right.Length); i++)
        {
            var leftNumeric = TryNumber(left[i], out var leftNumber);
            var rightNumeric = TryNumber(right[i], out var rightNumber);
            var result = (leftNumeric, rightNumeric) switch
            {
                (true, true) => leftNumber.CompareTo(rightNumber),
                (true, false) => -1, // numbers sort before words
                (false, true) => 1,
                _ => string.CompareOrdinal(left[i], right[i]),
            };
            if (result != 0)
            {
                return Math.Sign(result);
            }
        }

        return left.Length.CompareTo(right.Length);
    }

    public override string ToString() =>
        Prerelease.Length == 0 ? $"{Major}.{Minor}.{Patch}" : $"{Major}.{Minor}.{Patch}-{Prerelease}";
}
