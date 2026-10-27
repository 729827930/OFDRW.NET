namespace Ofdrw.Packaging;

/// <summary>Case-sensitive package paths, independent of host OS and file system.</summary>
public static class PackagePath
{
    public static string Resolve(string baseDirectory, string location)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(location);
        var result = ResolveDirectory(baseDirectory, location);
        if (result.Length == 0) throw new InvalidDataException("A package part must name a file.");
        return result;
    }

    /// <summary>Normalizes a directory reference; the empty result denotes the package root.</summary>
    public static string ResolveDirectory(string baseDirectory, string location)
    {
        ArgumentNullException.ThrowIfNull(baseDirectory);
        ArgumentNullException.ThrowIfNull(location);
        ValidateCharacters(baseDirectory);
        ValidateCharacters(location);
        var parts = new List<string>();
        if (!location.StartsWith('/')) AddSegments(parts, baseDirectory);
        AddSegments(parts, location);
        return string.Join('/', parts);
    }

    public static string Directory(string part)
    {
        var canonical = Resolve("", part);
        var index = canonical.LastIndexOf('/');
        return index < 0 ? "" : canonical[..index];
    }

    internal static string ValidateEntryName(string name)
    {
        if (name.StartsWith('/')) throw new InvalidDataException("Absolute ZIP entry names are forbidden.");
        var canonical = Resolve("", name);
        if (canonical != name) throw new InvalidDataException($"Non-canonical ZIP entry: {name}.");
        return canonical;
    }

    private static void ValidateCharacters(string path)
    {
        if (path.Any(c => char.IsControl(c) || c is '\\' or ':' or '?' or '#'))
            throw new InvalidDataException("Package paths cannot contain backslashes, drive/URI syntax or control characters.");
    }

    private static void AddSegments(List<string> parts, string path)
    {
        foreach (var segment in path.Split('/'))
        {
            if (segment is "" or ".") continue;
            if (segment == "..")
            {
                if (parts.Count == 0) throw new InvalidDataException("Package path escapes the archive root.");
                parts.RemoveAt(parts.Count - 1);
            }
            else parts.Add(segment);
        }
    }
}
