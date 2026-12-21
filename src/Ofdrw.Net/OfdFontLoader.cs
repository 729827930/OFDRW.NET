using Ofdrw.Font;

namespace Ofdrw.Net;

/// <summary>
/// Represents a validated embedded font payload ready for OFD writing, layout, or conversion.
/// </summary>
/// <param name="Name">Logical font name.</param>
/// <param name="Bytes">Raw standalone SFNT (TTF/OTF) bytes.</param>
/// <param name="FamilyName">Optional font family name.</param>
public sealed record OfdFontAsset(string Name, byte[] Bytes, string? FamilyName = null);

/// <summary>
/// Explicit font loader helpers that read and validate caller-supplied font files without scanning system directories.
/// </summary>
public static class OfdFontLoader
{
    /// <summary>
    /// Loads and validates a standalone TrueType/OpenType (<c>.ttf</c> / <c>.otf</c>) or WOFF 1.0 (<c>.woff</c>) font file.
    /// </summary>
    /// <param name="fontPath">Path to the font file.</param>
    /// <param name="fontName">Optional logical font name; defaults to the file name without extension.</param>
    /// <returns>A validated <see cref="OfdFontAsset"/>.</returns>
    public static OfdFontAsset FromFile(string fontPath, string? fontName = null)
    {
        if (string.IsNullOrWhiteSpace(fontPath))
            throw new ArgumentException("Font file path is required.", nameof(fontPath));
        var bytes = File.ReadAllBytes(fontPath);
        var name = string.IsNullOrWhiteSpace(fontName) ? Path.GetFileNameWithoutExtension(fontPath) : fontName.Trim();
        return FromBytes(bytes, name);
    }

    /// <summary>
    /// Validates standalone SFNT (TTF/OTF) or decodes WOFF 1.0 bytes into a validated <see cref="OfdFontAsset"/>.
    /// </summary>
    /// <param name="fontBytes">Raw TTF, OTF, or WOFF 1.0 font bytes.</param>
    /// <param name="fontName">Logical font name.</param>
    /// <returns>A validated <see cref="OfdFontAsset"/>.</returns>
    public static OfdFontAsset FromBytes(byte[] fontBytes, string fontName = "font")
    {
        ArgumentNullException.ThrowIfNull(fontBytes);
        var normalized = WoffFontDecoder.IsWoff1(fontBytes) ? WoffFontDecoder.Decode(fontBytes) : fontBytes;
        _ = SfntFont.Load(normalized);
        var name = string.IsNullOrWhiteSpace(fontName) ? "font" : fontName.Trim();
        return new OfdFontAsset(name, normalized, name);
    }

    /// <summary>
    /// Extracts and validates a single face by 0-based index from a TrueType/OpenType collection (<c>.ttc</c> / <c>.otc</c>).
    /// </summary>
    /// <param name="collectionPath">Path to the font collection file.</param>
    /// <param name="faceIndex">0-based face index within the collection.</param>
    /// <param name="fontName">Optional logical font name; defaults to the file name with face index.</param>
    /// <returns>A standalone extracted <see cref="OfdFontAsset"/>.</returns>
    public static OfdFontAsset FromCollectionFile(string collectionPath, int faceIndex = 0, string? fontName = null)
    {
        if (string.IsNullOrWhiteSpace(collectionPath))
            throw new ArgumentException("Font collection path is required.", nameof(collectionPath));
        var bytes = File.ReadAllBytes(collectionPath);
        var collection = SfntFontCollection.Load(bytes);
        if (faceIndex < 0 || faceIndex >= collection.Count)
            throw new ArgumentOutOfRangeException(nameof(faceIndex), $"Face index must be 0..{collection.Count - 1}.");
        var faceBytes = collection.ExtractFace(faceIndex);
        _ = SfntFont.Load(faceBytes);
        var name = string.IsNullOrWhiteSpace(fontName)
            ? $"{Path.GetFileNameWithoutExtension(collectionPath)}#{faceIndex}"
            : fontName.Trim();
        return new OfdFontAsset(name, faceBytes, name);
    }
}
