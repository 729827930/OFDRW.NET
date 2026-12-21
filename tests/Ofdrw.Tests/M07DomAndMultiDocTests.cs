using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Medical;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class M07DomAndMultiDocTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M07: Mutable DOM supports fluent query/modify/add/remove while preserving unknown extension nodes", MutableDomFluentAndUnknownPreservation),
        ("M07: Mutable DOM refuses DTD, excessive depth, and signed OFD packages", MutableDomSecurityAndSignedGuards),
        ("M07: Dirty-tracked package session re-serializes only modified XML parts", DirtyTrackedMinimalSerialization),
        ("M07: Multi-document combine, append, read, split, and OFDH_SINGLE_DOC refusal", MultiDocumentRoundTripAndOfdHRefusal)
    ];

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static void Refuse(Action action, string msg)
    {
        try { action(); }
        catch (Exception ex) when (ex is InvalidDataException or NotSupportedException or System.Xml.XmlException or InvalidOperationException) { return; }
        throw new Exception(msg);
    }

    static byte[] SimpleDoc(string text, string title, string? customExt = null)
    {
        var font = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));
        var doc = new FixedDocumentBuilder(new DocumentInfo(Guid.NewGuid().ToString("N"), Title: title), Box.A4);
        var fid = doc.AddEmbeddedFont("F", font);
        doc.AddPage().AddText(text, new Box(20, 20, 100, 10), fid, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var bytes = ms.ToArray();
        if (customExt is null) return bytes;

        using var session = OfdMutablePackageSession.Open(bytes);
        var ofdDom = session.GetPartDom("OFD.xml");
        var extNs = XNamespace.Get("http://example.com/ext");
        ofdDom.Root.Element("DocBody")!.AddChild("VendorMeta", customExt, extNs)
            .SetAttribute("Version", "2");
        return session.ToBytes();
    }

    static void MutableDomFluentAndUnknownPreservation()
    {
        var extNs = XNamespace.Get("http://example.com/ext");
        var bytes = SimpleDoc("AV", "Original", customExt: "keep-me");
        using var session = OfdMutablePackageSession.Open(bytes);
        var dom = session.GetPartDom("OFD.xml");
        Eq(false, dom.IsDirty);

        var body = dom.Root.Element("DocBody")!;
        var vendor = body.Element("VendorMeta", extNs);
        Yes(vendor != null && vendor.Text == "keep-me" && vendor.GetAttribute("Version") == "2", "Unknown extension node lost.");

        var info = body.Element("DocInfo")!;
        var titleEl = info.Element("Title") ?? info.AddChild("Title");
        titleEl.SetText("Updated Title");
        info.AddChild("Subject", "M07 Test").SetAttribute("Tag", "dom");
        info.RemoveAttribute("Obsolete");
        Yes(dom.IsDirty, "Expected IsDirty=true after mutation.");

        var outBytes = session.ToBytes();
        using var reopened = OfdMutablePackageSession.Open(outBytes);
        var rBody = reopened.GetPartDom("OFD.xml").Root.Element("DocBody")!;
        Eq("Updated Title", rBody.Element("DocInfo")!.Element("Title")!.Text);
        Eq("M07 Test", rBody.Element("DocInfo")!.Element("Subject")!.Text);
        Eq("dom", rBody.Element("DocInfo")!.Element("Subject")!.GetAttribute("Tag"));
        Eq("keep-me", rBody.Element("VendorMeta", extNs)!.Text);
    }

    static void MutableDomSecurityAndSignedGuards()
    {
        var dtdXml = "<!DOCTYPE OFD [<!ENTITY xxe 'boom'>]><OFD xmlns='http://www.ofdspec.org/2016'>&xxe;</OFD>";
        Refuse(() => OfdMutableXmlPart.Parse("OFD.xml", dtdXml), "DTD/XXE must be refused.");

        var deepOpen = string.Concat(Enumerable.Repeat("<a>", 300));
        var deepClose = string.Concat(Enumerable.Repeat("</a>", 300));
        Refuse(() => OfdMutableXmlPart.Parse("deep.xml", deepOpen + deepClose, maxDepth: 64), "Excessive XML depth must be refused.");

        // Signed OFD package (contains Signatures.xml) must be refused by mutable session and multi-doc combine.
        var baseDoc = SimpleDoc("AA", "SignedMock");
        var signedBuilder = new OfdPackageBuilder();
        using (var pkg = OfdPackage.Open(new MemoryStream(baseDoc, writable: false)))
        {
            foreach (var part in pkg.Parts) signedBuilder.AddPart(part, pkg.ReadPart(part));
        }
        signedBuilder.AddXml("Doc_0/Signs/Signatures.xml", OfdXml.Document(OfdXml.Element("Signatures")));
        using var ms = new MemoryStream();
        signedBuilder.Write(ms);
        var signedBytes = ms.ToArray();

        Refuse(() => OfdMutablePackageSession.Open(signedBytes), "Mutable DOM must refuse signed OFD.");
        Refuse(() => OfdMultiDocumentTool.CombineAsMultiDocument([baseDoc, signedBytes]), "Multi-doc combine must refuse signed OFD.");
    }

    static void DirtyTrackedMinimalSerialization()
    {
        var bytes = SimpleDoc("VV", "DirtyCheck");
        byte[] originalPageBytes;
        using (var pkg = OfdPackage.Open(new MemoryStream(bytes, writable: false)))
            originalPageBytes = pkg.ReadPart("Doc_0/Pages/Page_0/Content.xml");

        using var session = OfdMutablePackageSession.Open(bytes);
        _ = session.GetPartDom("Doc_0/Pages/Page_0/Content.xml"); // read-only, NOT mutated
        var docDom = session.GetPartDom("Doc_0/Document.xml");
        docDom.Root.Element("CommonData")!.Element("MaxUnitID")!.SetText("999");

        Eq(1, session.DirtyParts.Count);
        Eq("Doc_0/Document.xml", session.DirtyParts[0]);

        var updated = session.ToBytes();
        using var outPkg = OfdPackage.Open(new MemoryStream(updated, writable: false));
        var newPageBytes = outPkg.ReadPart("Doc_0/Pages/Page_0/Content.xml");
        Yes(originalPageBytes.AsSpan().SequenceEqual(newPageBytes), "Untouched XML part bytes must remain verbatim.");
    }

    static void MultiDocumentRoundTripAndOfdHRefusal()
    {
        var d0 = SimpleDoc("AA", "Doc Zero");
        var d1 = SimpleDoc("AV", "Doc One");
        var d2 = SimpleDoc("VV", "Doc Two");

        var combined2 = OfdToolkit.CombineAsMultiDocument([d0, d1]);
        Eq(2, OfdToolkit.GetDocumentCount(combined2));

        var combined3 = OfdToolkit.AppendDocument(combined2, d2);
        Eq(3, OfdToolkit.GetDocumentCount(combined3));
        Eq("AA", OfdToolkit.ReadText(combined3, documentIndex: 0).Trim());
        Eq("AV", OfdToolkit.ReadText(combined3, documentIndex: 1).Trim());
        Eq("VV", OfdToolkit.ReadText(combined3, documentIndex: 2).Trim());
        Eq("Doc Zero", OfdToolkit.GetDocumentInfo(combined3, 0).Title);
        Eq("Doc One", OfdToolkit.GetDocumentInfo(combined3, 1).Title);
        Eq("Doc Two", OfdToolkit.GetDocumentInfo(combined3, 2).Title);

        // Verify DocIDs are unique across all DocBodies.
        using (var r = OfdReader.Open(new MemoryStream(combined3, writable: false)))
        {
            var ids = r.Root.Documents.Select(d => d.Info.DocId).Distinct(StringComparer.Ordinal).Count();
            Eq(3, ids);
        }

        // Split back into 3 standalone single-doc OFDs.
        var split = OfdToolkit.SplitDocuments(combined3);
        Eq(3, split.Count);
        for (var i = 0; i < 3; i++) Eq(1, OfdToolkit.GetDocumentCount(split[i]));
        Eq("AA", OfdToolkit.ReadText(split[0]).Trim());
        Eq("AV", OfdToolkit.ReadText(split[1]).Trim());
        Eq("VV", OfdToolkit.ReadText(split[2]).Trim());

        // OFD-H validator MUST strictly reject multi-document packages!
        var report = OfdHValidator.Validate(combined3);
        var singleDocClause = report.Clauses.First(c => c.RuleId == "OFDH_SINGLE_DOC");
        Eq(OfdHClauseStatus.Fail, singleDocClause.Status);
    }
}
