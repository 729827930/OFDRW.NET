using Ofdrw.Packaging;

namespace Ofdrw.Reader;

public sealed partial class OfdReader
{
    /// <summary>Detached whole-package draft for unsigned unrestricted OFD (up to128 documents).
    /// All parts, including unreferenced parts and explicit empty directories, are checked/copied.
    /// No OFD graph repair or signature verification; caller changes can invalidate references.</summary>
    public OfdPackageBuilder CreatePackageDraft()
    {
        EnsureOpen();
        RequireNoEntryManifestForEditing();
        if(Root.Documents.Count>128)throw new InvalidDataException("OFD draft import document budget exceeded128.");
        if(package.GetPartLength("OFD.xml")>2*1024*1024)throw new InvalidDataException("OFD draft root XML exceeds2MiB.");
        // Inspect all raw declarations, including empty/duplicate/foreign-namespace markers.
        // No signature target is followed and no cryptographic material is read.
        if(package.ReadXml("OFD.xml").Descendants().Any(e=>e.Name.LocalName=="Signatures"))
            throw new NotSupportedException("OFD draft import refuses all declared signatures; validity is not preserved.");
        var paths=new HashSet<string>(StringComparer.Ordinal);long xmlBytes=0;
        for(var i=0;i<Root.Documents.Count;i++)
        {
            if(Root.Documents[i].DocumentRoot.Length>4096)throw new InvalidDataException("OFD draft document reference exceeds4096 characters.");
            var path=GetDocumentPath(i);
            if(paths.Add(path))
            {
                var size=package.GetPartLength(path);
                if(size>4*1024*1024||size>32*1024*1024-xmlBytes)throw new InvalidDataException("OFD draft document XML budget exceeded.");
                xmlBytes+=size;
            }
        }
        for(var i=0;i<Root.Documents.Count;i++)RequireUnrestrictedPermissions(i,"OFD draft import");
        return OfdPackageBuilder.FromPackage(package);
    }
    /// <summary>Refuse rewriting a package with a root OFDEntries.xml declaration, even if
    /// malformed. This is metadata-only admission, never a signature-validity verdict.</summary>
    public void RequireNoEntryManifestForEditing()
    {
        EnsureOpen();
        if(package.Contains(Ofdrw.Core.OfdEntryManifest.PartName))
            throw new NotSupportedException("Editing refuses OFDEntries.xml protection declarations; no signature validity or protected file set is preserved.");
    }
}
