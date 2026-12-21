using System.Xml.Linq;
using Ofdrw.Core;

namespace Ofdrw.Packaging;

/// <summary>
/// Dirty-tracked mutable DOM editing session over an unsigned OFD package.
/// Refuses signed packages by default to protect signature integrity.
/// Only modified (<see cref="OfdMutableXmlPart.IsDirty"/>) XML parts are re-serialized on <see cref="ToBytes"/>.
/// </summary>
public sealed class OfdMutablePackageSession : IDisposable
{
    private readonly OfdPackage package;
    private readonly Dictionary<string, OfdMutableXmlPart> loaded = new(StringComparer.Ordinal);
    private bool disposed;

    private OfdMutablePackageSession(OfdPackage package)
    {
        this.package = package;
        var root = package.ReadXml("OFD.xml").Root ?? throw new InvalidDataException("OFD.xml missing root.");
        if (root.Elements(OfdXml.Namespace + "DocBody").Any(d => !string.IsNullOrWhiteSpace(d.Element(OfdXml.Namespace + "Signatures")?.Value)))
            throw new NotSupportedException("Mutable DOM editing is refused on signed OFD packages.");
        if (package.Parts.Any(p => p.EndsWith("Signatures.xml", StringComparison.OrdinalIgnoreCase)))
            throw new NotSupportedException("Mutable DOM editing is refused on signed OFD packages.");
    }

    public static OfdMutablePackageSession Open(byte[] ofdBytes, PackageLimits? limits = null)
    {
        ArgumentNullException.ThrowIfNull(ofdBytes);
        var pkg = OfdPackage.Open(new MemoryStream(ofdBytes, writable: false), limits, leaveOpen: false);
        try { return new OfdMutablePackageSession(pkg); }
        catch { pkg.Dispose(); throw; }
    }

    public static OfdMutablePackageSession Open(string ofdPath, PackageLimits? limits = null)
        => Open(File.ReadAllBytes(ofdPath), limits);

    public IReadOnlyList<string> PartNames
    {
        get { EnsureOpen(); return package.Parts; }
    }

    public OfdMutableXmlPart GetPartDom(string partPath)
    {
        EnsureOpen();
        var canonical = PackagePath.ValidateEntryName(partPath);
        if (loaded.TryGetValue(canonical, out var cached)) return cached;
        var bytes = package.ReadPart(canonical);
        var dom = OfdMutableXmlPart.Parse(canonical, bytes);
        loaded[canonical] = dom;
        return dom;
    }

    public IReadOnlyList<string> DirtyParts
    {
        get
        {
            EnsureOpen();
            return loaded.Values.Where(v => v.IsDirty).Select(v => v.PartPath).OrderBy(p => p, StringComparer.Ordinal).ToArray();
        }
    }

    public OfdPackageBuilder ToPackageBuilder()
    {
        EnsureOpen();
        var builder = new OfdPackageBuilder();
        foreach (var part in package.Parts)
        {
            if (loaded.TryGetValue(part, out var dom) && dom.IsDirty)
                builder.AddPart(part, dom.ToXmlBytes());
            else
                builder.AddPart(part, package.ReadPart(part));
        }
        return builder;
    }

    public byte[] ToBytes()
    {
        using var ms = new MemoryStream();
        ToPackageBuilder().Write(ms);
        return ms.ToArray();
    }

    private void EnsureOpen() => ObjectDisposedException.ThrowIf(disposed, this);

    public void Dispose()
    {
        if (disposed) return;
        disposed = true;
        loaded.Clear();
        package.Dispose();
    }
}
