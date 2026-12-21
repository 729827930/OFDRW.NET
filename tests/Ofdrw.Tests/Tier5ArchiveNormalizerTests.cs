using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class Tier5ArchiveNormalizerTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OfdAStrict repairs document metadata, actions, attachments, audio/video, extensions, and resource placement", StrictRepairsDocumentAndResources),
        ("OfdAStrict repairs annotations, PageBlock depth 4+, text size/HScale, ImageObject Interpolate, and zero-area clips", StrictRepairsPageGraphicsAndAnnotations),
        ("OfdAStrict converts BMP/GIF image resources to PNG and keeps REFERENCE_CLOSURE valid", StrictConvertsBmpAndGifToPng),
        ("OfdAStrict subsets embedded TrueType font when unused glyphs exist", StrictSubsetsEmbeddedTrueTypeFont),
        ("OfdAStrict refuses signed OFD packages with NotSupportedException", StrictRefusesSignedOfd)
    ];

    static readonly XNamespace Ofd = OfdXml.Namespace;
    static readonly XNamespace Ext = "http://example.com/ext";

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static byte[] FontBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static void Refuse(Action action)
    {
        try { action(); }
        catch (NotSupportedException) { return; }
        throw new Exception("Expected NotSupportedException.");
    }

    static byte[] BuildDirtyDocumentOfd()
    {
        var pkg = new OfdPackageBuilder();
        var ofdXml = OfdXml.Document(OfdXml.Element("OFD",
            new XAttribute("Version", "1.1"),
            new XAttribute("DocType", "OFD"),
            OfdXml.Element("DocBody",
                OfdXml.Element("DocInfo", OfdXml.Element("DocID", "dirty-1")),
                OfdXml.Element("DocRoot", "Doc_0/Document.xml")),
            OfdXml.Element("DocBody",
                OfdXml.Element("DocInfo", OfdXml.Element("DocID", "extra-2")),
                OfdXml.Element("DocRoot", "Doc_1/Document.xml"))));
        pkg.AddPart("OFD.xml", OfdXml.Serialize(ofdXml));

        var docXml = OfdXml.Document(OfdXml.Element("Document",
            OfdXml.Element("CommonData",
                OfdXml.Element("MaxUnitID", "50"),
                OfdXml.Element("PageArea", OfdXml.Element("PhysicalBox", "0 0 100 100")),
                OfdXml.Element("PublicRes", "PublicRes.xml")),
            OfdXml.Element("Pages", OfdXml.Element("Page", new XAttribute("ID", "1"), new XAttribute("BaseLoc", "Pages/Page_0/Content.xml"))),
            OfdXml.Element("Permissions", OfdXml.Element("Edit", "false")),
            OfdXml.Element("Extensions", "Extensions.xml"),
            OfdXml.Element("Actions",
                OfdXml.Element("Action", new XAttribute("Event", "DO"), OfdXml.Element("URI", new XAttribute("URI", "https://example.com"))),
                OfdXml.Element("Action", new XAttribute("Event", "DO"), OfdXml.Element("Goto", OfdXml.Element("Dest", new XAttribute("Type", "Fit"), new XAttribute("PageID", "1"))))),
            OfdXml.Element("Outlines",
                OfdXml.Element("OutlineElem", new XAttribute("Title", "Bad"),
                    OfdXml.Element("Actions",
                        OfdXml.Element("Action", new XAttribute("Event", "CLICK"), OfdXml.Element("URI", new XAttribute("URI", "https://example.com")))))),
            OfdXml.Element("Attachments", "Attachments.xml")));
        pkg.AddPart("Doc_0/Document.xml", OfdXml.Serialize(docXml));

        var bmp = BmpEncoder.EncodeRgb(2, 2, [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0]);
        pkg.AddPart("Doc_0/Res/pic.bmp", bmp);
        pkg.AddPart("Doc_0/Res/clip.wav", [1, 2, 3, 4]);
        pkg.AddPart("Doc_0/Res/font.ttf", FontBytes());

        var pubRes = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res"),
            OfdXml.Element("Fonts",
                OfdXml.Element("Font", new XAttribute("ID", "2"), new XAttribute("FontName", "F"), OfdXml.Element("FontFile", "font.ttf"))),
            OfdXml.Element("ColorSpaces",
                OfdXml.Element("ColorSpace", new XAttribute("ID", "3"), new XAttribute("Type", "rgb"))),
            OfdXml.Element("MultiMedias",
                OfdXml.Element("MultiMedia", new XAttribute("ID", "4"), new XAttribute("Type", "Image"), new XAttribute("Format", "BMP"),
                    OfdXml.Element("MediaFile", "pic.bmp"),
                    new XElement(Ext + "VendorNote", "x")),
                OfdXml.Element("MultiMedia", new XAttribute("ID", "5"), new XAttribute("Type", "Audio"),
                    OfdXml.Element("MediaFile", "clip.wav")))));
        pkg.AddPart("Doc_0/PublicRes.xml", OfdXml.Serialize(pubRes));

        pkg.AddPart("Doc_0/Attachments.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Attachments",
            OfdXml.Element("Attachment", new XAttribute("ID", "10"), new XAttribute("Name", "bad.bin"), new XAttribute("Format", "BIN"),
                OfdXml.Element("FileLoc", "Attachs/bad.bin")),
            OfdXml.Element("Attachment", new XAttribute("ID", "11"), new XAttribute("Name", "ok.txt"), new XAttribute("Format", "TXT"),
                OfdXml.Element("FileLoc", "Attachs/ok.txt"))))));
        pkg.AddPart("Doc_0/Attachs/bad.bin", [9, 8, 7]);
        pkg.AddPart("Doc_0/Attachs/ok.txt", Encoding.UTF8.GetBytes("hello"));
        pkg.AddPart("Doc_0/Extensions.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Extensions"))));

        var page = OfdXml.Document(OfdXml.Element("Page",
            OfdXml.Element("Content",
                OfdXml.Element("Layer", new XAttribute("ID", "6"),
                    OfdXml.Element("TextObject", new XAttribute("ID", "7"), new XAttribute("Boundary", "10 10 40 10"),
                        new XAttribute("Font", "2"), new XAttribute("Size", "5"),
                        OfdXml.Element("TextCode", new XAttribute("X", "0"), new XAttribute("Y", "5"), "AV")),
                    OfdXml.Element("ImageObject", new XAttribute("ID", "8"), new XAttribute("Boundary", "10 30 10 10"),
                        new XAttribute("ResourceID", "4"))))));
        pkg.AddPart("Doc_0/Pages/Page_0/Content.xml", OfdXml.Serialize(page));

        // Second doc stub (to trigger SINGLE_DOC)
        pkg.AddPart("Doc_1/Document.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Document",
            OfdXml.Element("CommonData", OfdXml.Element("MaxUnitID", "1"), OfdXml.Element("PageArea", OfdXml.Element("PhysicalBox", "0 0 10 10"))),
            OfdXml.Element("Pages")))));

        // Orphan XML part
        pkg.AddPart("Doc_0/Orphan.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Orphan"))));

        using var ms = new MemoryStream();
        pkg.Write(ms);
        return ms.ToArray();
    }

    static void StrictRepairsDocumentAndResources()
    {
        var dirty = BuildDirtyDocumentOfd();
        var res = OfdToolkit.NormalizeArchiveStrict(dirty);
        Yes(!res.BeforeReport.SelectedRulesPassed, "Before report should fail OFD-A preflight.");
        foreach (var rule in new[]
        {
            "DOC_TYPE", "SINGLE_DOC", "PERMISSION", "EXTENSION", "NON_GOTO_ACTION",
            "OUTLINE_ACTION", "AUDIO_VIDEO", "ATTACHMENT", "IMAGE_EXTENSION",
            "RESOURCE_PLACEMENT", "REFERENCE_CLOSURE", "COLOR_SPACE", "IMAGE_FORMAT"
        })
        {
            var r = res.AfterReport.Rules.First(x => x.Rule == rule);
            Eq(ArchiveRuleStatus.Passed, r.Status);
        }
        Yes(res.AfterReport.SelectedRulesPassed, $"Expected SelectedRulesPassed=true, got violations: {string.Join(", ", res.AfterReport.Rules.Where(r => r.Status is ArchiveRuleStatus.Violated or ArchiveRuleStatus.Failed).Select(r => r.Rule))}");
        using var checkReader = OfdReader.Open(new MemoryStream(res.PackageBytes));
        Yes(!checkReader.Parts.Contains("Doc_0/Orphan.xml"), "Orphan part should be pruned.");
        Yes(!checkReader.Parts.Contains("Doc_0/Attachs/bad.bin"), "Unsupported attachment payload should be removed.");
        Yes(!checkReader.Parts.Contains("Doc_0/Res/clip.wav"), "Audio payload should be removed.");
        Yes(checkReader.Parts.Contains("Doc_0/DocumentRes.xml"), "DocumentRes.xml should be created when moving resources from PublicRes.xml.");
    }

    static void StrictRepairsPageGraphicsAndAnnotations()
    {
        var pkg = new OfdPackageBuilder();
        pkg.AddPart("OFD.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("OFD",
            new XAttribute("Version", "1.1"), new XAttribute("DocType", "OFD-A"),
            OfdXml.Element("DocBody",
                OfdXml.Element("DocInfo", OfdXml.Element("DocID", "gfx-1")),
                OfdXml.Element("DocRoot", "Doc_0/Document.xml"))))));
        pkg.AddPart("Doc_0/Document.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Document",
            OfdXml.Element("CommonData",
                OfdXml.Element("MaxUnitID", "50"),
                OfdXml.Element("PageArea", OfdXml.Element("PhysicalBox", "0 0 100 100")),
                OfdXml.Element("PublicRes", "PublicRes.xml")),
            OfdXml.Element("Pages", OfdXml.Element("Page", new XAttribute("ID", "1"), new XAttribute("BaseLoc", "Pages/Page_0/Content.xml"))),
            OfdXml.Element("Annotations", "Annotations.xml")))));
        pkg.AddPart("Doc_0/Res/font.ttf", FontBytes());
        pkg.AddPart("Doc_0/PublicRes.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res"),
            OfdXml.Element("Fonts", OfdXml.Element("Font", new XAttribute("ID", "2"), new XAttribute("FontName", "F"), OfdXml.Element("FontFile", "font.ttf")))))));
        pkg.AddPart("Doc_0/Annotations.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Annotations",
            OfdXml.Element("Page", new XAttribute("PageID", "1"), OfdXml.Element("FileLoc", "Pages/Page_0/Annots/Annotation.xml"))))));
        pkg.AddPart("Doc_0/Pages/Page_0/Annots/Annotation.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("PageAnnot",
            OfdXml.Element("Annot", new XAttribute("ID", "30"), new XAttribute("Type", "Stamp"),
                new XAttribute("ReadOnly", "false"), new XAttribute("NoZoom", "false"), new XAttribute("NoRotate", "false"),
                OfdXml.Element("Appearance", new XAttribute("Boundary", "10 10 20 20"),
                    OfdXml.Element("PageBlock", new XAttribute("ID", "31"),
                        OfdXml.Element("TextObject", new XAttribute("ID", "32"), new XAttribute("Boundary", "0 0 10 10"),
                            new XAttribute("Font", "2"), new XAttribute("Size", "4"),
                            OfdXml.Element("TextCode", new XAttribute("X", "0"), new XAttribute("Y", "4"), "A")))))))));
        // 5-level nested PageBlock + missing Size + horizontal-scale CTM + Interpolate=true + zero-area clip
        var page = OfdXml.Document(OfdXml.Element("Page",
            OfdXml.Element("Content",
                OfdXml.Element("Layer", new XAttribute("ID", "3"),
                    OfdXml.Element("PageBlock", new XAttribute("ID", "10"),
                        OfdXml.Element("PageBlock", new XAttribute("ID", "11"),
                            OfdXml.Element("PageBlock", new XAttribute("ID", "12"),
                                OfdXml.Element("PageBlock", new XAttribute("ID", "13"),
                                    OfdXml.Element("PageBlock", new XAttribute("ID", "14"),
                                        OfdXml.Element("TextObject", new XAttribute("ID", "15"),
                                            new XAttribute("Boundary", "5 5 20 10"),
                                            new XAttribute("Font", "2"),
                                            new XAttribute("CTM", "1.5 0 0 1 2 3"),
                                            OfdXml.Element("Clips",
                                                OfdXml.Element("Clip",
                                                    OfdXml.Element("Area",
                                                        OfdXml.Element("Path", new XAttribute("ID", "16"), new XAttribute("Boundary", "0 0 10 10"),
                                                            OfdXml.Element("AbbreviatedData", "M 0 0 L 10 0 L 10 0 L 0 0 C"))))),
                                            OfdXml.Element("TextCode", new XAttribute("X", "0"), new XAttribute("Y", "5"), "AV"))))))),
                    OfdXml.Element("ImageObject", new XAttribute("ID", "20"),
                        new XAttribute("Boundary", "0 0 5 5"), new XAttribute("ResourceID", "99"),
                        new XAttribute("Interpolate", "true"))))));
        pkg.AddPart("Doc_0/Pages/Page_0/Content.xml", OfdXml.Serialize(page));

        using var ms = new MemoryStream();
        pkg.Write(ms);
        var res = OfdArchiveNormalizer.Normalize(ms.ToArray(), ArchiveNormalizationOptions.OfdAStrict);
        foreach (var rule in new[] { "ANNOTATION", "PAGEBLOCK_DEPTH", "TEXT_SIZE", "TEXT_HSCALE", "IMAGE_INTERPOLATE", "CLIP_AREA" })
        {
            var r = res.AfterReport.Rules.First(x => x.Rule == rule);
            Eq(ArchiveRuleStatus.Passed, r.Status);
        }
        using var r2 = OfdReader.Open(new MemoryStream(res.PackageBytes));
        var txt = r2.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").Descendants(Ofd + "TextObject").First();
        Yes(txt.Attribute("Size") != null, "Missing TextObject Size should be filled.");
        Yes(txt.Attribute("HScale") != null && txt.Attribute("HScale")!.Value == "1.5", "CTM horizontal scale should become HScale=1.5.");
        Yes(txt.Element(Ofd + "Clips") is null, "Zero-area clip should be removed.");
    }

    static void StrictConvertsBmpAndGifToPng()
    {
        var bmp = BmpEncoder.EncodeRgb(3, 2, [255, 0, 0, 0, 255, 0, 0, 0, 255, 10, 20, 30, 40, 50, 60, 70, 80, 90]);
        // Valid GIF89a 1x1 with explicit LZW codes: clear(4), pixel(0), EOI(5)
        byte[] gif = [
            0x47, 0x49, 0x46, 0x38, 0x39, 0x61, 0x01, 0x00, 0x01, 0x00, 0x80, 0x00, 0x00,
            0x00, 0x00, 0x00, 0xFF, 0xFF, 0xFF,
            0x2C, 0x00, 0x00, 0x00, 0x00, 0x01, 0x00, 0x01, 0x00, 0x00,
            0x02, 0x02, 0x44, 0x01, 0x00, 0x3B
        ];
        var pkg = new OfdPackageBuilder();
        pkg.AddPart("OFD.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("OFD",
            new XAttribute("Version", "1.1"), new XAttribute("DocType", "OFD"),
            OfdXml.Element("DocBody", OfdXml.Element("DocInfo", OfdXml.Element("DocID", "img-1")), OfdXml.Element("DocRoot", "Doc_0/Document.xml"))))));
        pkg.AddPart("Doc_0/Document.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Document",
            OfdXml.Element("CommonData", OfdXml.Element("MaxUnitID", "20"), OfdXml.Element("PageArea", OfdXml.Element("PhysicalBox", "0 0 50 50")), OfdXml.Element("DocumentRes", "DocumentRes.xml")),
            OfdXml.Element("Pages", OfdXml.Element("Page", new XAttribute("ID", "1"), new XAttribute("BaseLoc", "Pages/Page_0/Content.xml")))))));
        pkg.AddPart("Doc_0/DocumentRes.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res"),
            OfdXml.Element("MultiMedias",
                OfdXml.Element("MultiMedia", new XAttribute("ID", "2"), new XAttribute("Type", "Image"), new XAttribute("Format", "BMP"), OfdXml.Element("MediaFile", "a.bmp")),
                OfdXml.Element("MultiMedia", new XAttribute("ID", "3"), new XAttribute("Type", "Image"), new XAttribute("Format", "GIF"), OfdXml.Element("MediaFile", "b.gif")))))));
        pkg.AddPart("Doc_0/Res/a.bmp", bmp);
        pkg.AddPart("Doc_0/Res/b.gif", gif);
        pkg.AddPart("Doc_0/Pages/Page_0/Content.xml", OfdXml.Serialize(OfdXml.Document(OfdXml.Element("Page",
            OfdXml.Element("Content", OfdXml.Element("Layer", new XAttribute("ID", "4"),
                OfdXml.Element("ImageObject", new XAttribute("ID", "5"), new XAttribute("Boundary", "0 0 10 10"), new XAttribute("ResourceID", "2")),
                OfdXml.Element("ImageObject", new XAttribute("ID", "6"), new XAttribute("Boundary", "10 0 10 10"), new XAttribute("ResourceID", "3"))))))));
        using var ms = new MemoryStream();
        pkg.Write(ms);

        var res = OfdArchiveNormalizer.Normalize(ms.ToArray(), new ArchiveNormalizationOptions { ConvertUnsupportedImagesToPng = true });
        Eq(ArchiveRuleStatus.Passed, res.AfterReport.Rules.First(r => r.Rule == "IMAGE_FORMAT").Status);
        Eq(ArchiveRuleStatus.Passed, res.AfterReport.Rules.First(r => r.Rule == "REFERENCE_CLOSURE").Status);
        using var outR = OfdReader.Open(new MemoryStream(res.PackageBytes));
        Yes(outR.Parts.Contains("Doc_0/Res/a.png") && outR.Parts.Contains("Doc_0/Res/b.png"), "Converted PNG parts should exist.");
        Yes(!outR.Parts.Contains("Doc_0/Res/a.bmp") && !outR.Parts.Contains("Doc_0/Res/b.gif"), "Original BMP/GIF parts should be replaced.");
        var aPng = Ofdrw.Imaging.PngImage.Decode(outR.ReadPart("Doc_0/Res/a.png"));
        Eq(3, aPng.Width);
        Eq(2, aPng.Height);
    }

    static void StrictSubsetsEmbeddedTrueTypeFont()
    {
        var origFont = FontBytes();
        var builder = new FixedDocumentBuilder(new DocumentInfo("sub-1"), new Box(0, 0, 80, 60));
        var fid = builder.AddEmbeddedFont("overlap-wide", origFont);
        builder.AddPage().AddText("A", new Box(10, 10, 20, 10), fid, 6);
        using var ms = new MemoryStream();
        builder.Write(ms);

        var res = OfdArchiveNormalizer.Normalize(ms.ToArray(), new ArchiveNormalizationOptions { SubsetEmbeddedFonts = true });
        Eq(ArchiveRuleStatus.Passed, res.AfterReport.Rules.First(r => r.Rule == "FONT_SUBSET").Status);
        using var outR = OfdReader.Open(new MemoryStream(res.PackageBytes));
        var fontPart = outR.Parts.First(p => p.EndsWith(".ttf", StringComparison.Ordinal));
        var subsetBytes = outR.ReadPart(fontPart);
        Yes(subsetBytes.Length <= origFont.Length, "Subsetted font must not grow.");
        Eq("A", string.Concat(outR.ExtractText()).Trim());
    }

    static void StrictRefusesSignedOfd()
    {
        var priv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
        var pub = Sm2Signature.DerivePublicKey(priv);
        var k = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
        var t0 = new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Test", pub, [0x01], t0, t0.AddYears(5)), priv, null, k);
        var b = new FixedDocumentBuilder(new DocumentInfo("sig-refuse"), new Box(0, 0, 80, 60));
        var f = b.AddEmbeddedFont("f", FontBytes());
        b.AddPage().AddText("A", new Box(10, 10, 20, 10), f, 5);
        using var ms = new MemoryStream();
        b.Write(ms);
        using var pkg = OfdPackage.Open(new MemoryStream(ms.ToArray(), writable: false));
        var signed = OfdDocumentSigning.Sign(pkg, new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(priv, cert, FixedK: k)));
        Refuse(() => OfdToolkit.NormalizeArchiveStrict(signed.PackageBytes));
    }
}
