using System.IO.Compression;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Imaging;
using Ofdrw.Medical;
using Ofdrw.Net;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class OfdHMedicalTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("OFD-H converts PDF with metadata, UTF-8 XML CustomTags, JSON attachment, linearization, SM2 sign, and exports cleanly", PdfToOfdHSignedAndRoundTrip),
        ("OFD-H creates double-layer scanned EMR with Background image and invisible Body OCR text", DoubleLayerScannedEmr),
        ("OFD-H validator catches DocType, multi-doc, metadata, permissions, encryption, image format, machine-readable, and tamper violations", NegativeClauseDetection),
        ("OFD-H supports external attachments and version history internal attachments per §7.4 and §7.6", ExternalAndHistoryAttachments),
        ("OFD-H normalizes resources across PublicRes, DocumentRes, and PageRes with zero warnings", ThreeTierResourceNormalization),
        ("OFD-H supports post-sign annotation, keyword search, and ContinueSign without breaking prior signatures", PostSignAnnotationAndContinueSign),
        ("OFD-H combines signed documents for exchange with signature stripping, de-identification, and optional machine-readable removal", CombineForExchangeFlow),
        ("OFD-H integrates SES visual seal, RFC 3161/GM/T 0033 timestamp, and clickable media/external links", SesTimestampAndMediaLinks),
        ("OFD-H supports Versions snapshot, DocInfo revision, and OFDEntries anti-smuggling manifest", VersionsDocInfoAndEntryManifest),
        ("FlowAlignment.Justify distributes extra advance across wrapped lines while keeping final line left-aligned", FlowJustifyAlignment),
        ("Rotated PDF text matrix converts cleanly with AllowTransformedTextMatrix and refuses by default", RotatedPdfTextMatrix),
        ("OfdToolkit supports SplitPages, FromTiff, ToHtml on OFD-H, GetSeals, GetVersions, EmbedTrueTypeFonts, and EmitTextElements", ExtendedToolkitFacades),
        ("M01: Keyword stamp signer places non-overlapping chained SES v4 stamps on multi-page OFD-H and passes validation", M01MultiPageChainedKeywordSigning),
        ("M01: Keyword stamp signer honors all 5 directions, match selection strategies, and page filters", M01DirectionsAndMatchSelection),
        ("M01: Keyword stamp signer handles edge wrapping, page clamping, and explicit failure cases", M01EdgeWrappingClampAndFailures),
        ("M01: Keyword stamp signer uses clipped visible bounds for riding seals without false collisions", M01RidingSealClipAwareObstacles)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly XNamespace Ofd = OfdXml.Namespace;

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }
    static string FontPath() => Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf");

    static OfdHMetadata SampleMetadata(string docId = "emr-001") => new(
        PatientId: "P-20261221-001",
        Author: "张医生",
        CreationDate: new DateOnly(2026, 12, 21),
        Keywords: ["临时医嘱", "电子病历", "OFD-H"],
        RecordType: "临时医嘱单",
        SecurityLevel: "普通",
        DocId: docId)
    {
        PatientName = "测试患者",
        VisitId = "V-0976703",
        OrganizationCode = "491000001",
        OrganizationName = "示范医院",
        Department = "妇科",
        Title = "临时医嘱记录单"
    };

    static OfdHMachineReadableDocument SampleMr(OfdHMachineReadableFormat format, bool storeAsCustomTag = true) => new(
        Format: format,
        Header: new("1.0", T0, T1),
        Metadata: new("电子病历", "OFDRW.NET", ["医嘱", "检验"]),
        Identity: new("临时医嘱单", "普通", "UID-20261221-0001"),
        PayloadContent: format == OfdHMachineReadableFormat.Xml
            ? "<Order><Name>血常规</Name><Dose>1次</Dose></Order>"
            : "{\"order\":\"血常规\",\"dose\":\"1次\"}",
        TagTypeId: "EMR",
        StoreAsCustomTag: storeAsCustomTag);

    static (byte[] RootCert, byte[] LeafCert, OfdTrustVerificationOptions Trust) CreateTrustChain()
    {
        var root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("OFD-H Test Root", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, FixedK);
        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("OFD-H Test Signer", LeafPub, [0x02], T0, T2, IsCa: false,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv, root, FixedK);
        return (root, leaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1));
    }

    static byte[] BuildSimplePdf(string content)
    {
        var objs = new[]
        {
            "<< /Type /Catalog /Pages 2 0 R >>",
            "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>",
            "<< /Type /Page /Parent 2 0 R /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>",
            $"<< /Length {content.Length} >>\nstream\n{content}\nendstream",
            "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"
        };
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objs.Length; i++) { offsets.Add(ms.Position); W($"{i + 1} 0 obj\n{objs[i]}\nendobj\n"); }
        var xref = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static byte[] RewriteZip(byte[] sourceZip, Action<Dictionary<string, byte[]>> mutate, bool preserveOrder = false)
    {
        var order = new List<string>();
        var map = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        using (var ms = new MemoryStream(sourceZip, writable: false))
        using (var zip = new ZipArchive(ms, ZipArchiveMode.Read, leaveOpen: false))
        {
            foreach (var e in zip.Entries)
            {
                if (string.IsNullOrEmpty(e.Name)) continue;
                using var es = e.Open();
                using var buf = new MemoryStream();
                es.CopyTo(buf);
                var name = e.FullName.Replace('\\', '/');
                order.Add(name);
                map[name] = buf.ToArray();
            }
        }
        mutate(map);
        using var outMs = new MemoryStream();
        using (var outZip = new ZipArchive(outMs, ZipArchiveMode.Create, leaveOpen: true))
        {
            IEnumerable<string> keys = preserveOrder
                ? order.Where(map.ContainsKey).Concat(map.Keys.Except(order, StringComparer.Ordinal))
                : map.Keys;
            foreach (var k in keys)
            {
                var entry = outZip.CreateEntry(k, CompressionLevel.Optimal);
                using var s = entry.Open();
                s.Write(map[k]);
            }
        }
        return outMs.ToArray();
    }

    static OfdHClauseResult Clause(OfdHValidationReport report, string ruleId)
        => report.Clauses.First(c => c.RuleId == ruleId);

    static void PdfToOfdHSignedAndRoundTrip()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("0 0 0.8 rg 10 10 40 20 re f BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var (_, leaf, trust) = CreateTrustChain();
        var jsonBytes = SampleMr(OfdHMachineReadableFormat.Json, storeAsCustomTag: false).SerializeUtf8();

        var options = new OfdHPackageOptions(SampleMetadata())
        {
            MachineReadable = SampleMr(OfdHMachineReadableFormat.Xml, storeAsCustomTag: true),
            Attachments = [new OfdHAttachmentSpec("att-json", "record.json", "JSON", jsonBytes, Usage: "MachineReadable")],
            Linearize = true
        };

        var unsignedOfdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, options);
        var exportedPdf = OfdToolkit.ToPdfBytes(unsignedOfdH, new OfdPdfOptions(EmbedAttachments: true, EmbedCustomTags: true));
        Yes(Encoding.ASCII.GetString(exportedPdf, 0, 5) == "%PDF-", "Expected PDF export header.");

        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, options with { SignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf) });
        var info = OfdToolkit.ReadOfdHInfo(ofdH);
        Eq("OFD-H", info.DocType);
        Eq(1, info.PageCount);
        Eq("P-20261221-001", info.Metadata?.PatientId);
        Eq("临时医嘱单", info.Metadata?.RecordType);
        Eq(1, info.CustomTagPaths.Count);
        Eq(1, info.AttachmentNames.Count);
        Eq(1, info.SignatureCount);
        Yes(!info.IsEncrypted, "Signed OFD-H must not be encrypted.");
        Yes(info.IsLinearized, "OFD-H output must be linearized.");

        var report = OfdToolkit.ValidateOfdH(ofdH, trust);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected OFD-H validation pass, failed: " + string.Join("; ", failed));
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_DOC_TYPE").Status);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_LINEARIZATION").Status);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_SIGNATURE_COMPLIANCE").Status);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_MACHINE_READABLE").Status);
        Yes(report.BaseArchiveReport is not null, "Expected BaseArchiveReport to be populated.");

        // Ensure standard OfdToolkit read/export helpers work seamlessly with DocType="OFD-H" + CustomTags
        Yes(OfdToolkit.ReadText(ofdH).Contains("AV", StringComparison.Ordinal), "Expected text AV.");
        var pngs = OfdToolkit.ToPngPages(ofdH, new OfdImageOptions(Dpi: 50.8, FlattenSignatures: true));
        Eq(1, pngs.Count);
        var svgs = OfdToolkit.ToSvgPages(ofdH, new OfdSvgOptions(Dpi: 50.8, FlattenSignatures: true));
        Eq(1, svgs.Count);
        var sigReport = OfdToolkit.ValidateSignatures(ofdH, trust);
        Yes(sigReport.AllValid && sigReport.CertificateTrustStatus == "VERIFIED", $"Expected valid signature after re-linearization, got {sigReport.CertificateTrustStatus}");

        // Ensure default SignatureDateTime uses compact 14-digit yyyyMMddHHmmss format for WPS / 数科 / 福昕 compatibility
        using var sigReader = OfdReader.Open(new MemoryStream(ofdH));
        var sigXml = sigReader.ReadXmlPart("Doc_0/Signs/Sign_1/Signature.xml");
        var sigDateTime = sigXml.Root?.Element(Ofd + "SignedInfo")?.Element(Ofd + "SignatureDateTime")?.Value ?? "";
        Yes(sigDateTime.Length == 14 && sigDateTime.All(char.IsAsciiDigit), $"Expected 14-digit SignatureDateTime, got '{sigDateTime}'");
    }

    static void DoubleLayerScannedEmr()
    {
        var font = File.ReadAllBytes(FontPath());
        var scanPng = PngEncoder.EncodeRgb(8, 8, new byte[8 * 8 * 3]);
        var page = new OfdHDoubleLayerPage(
            scanPng,
            "PNG",
            100,
            140,
            [new OfdHOcrWord("AV", 10, 20, 30, 8, FontSizeMm: 5)]);
        var ofdH = OfdToolkit.CreateDoubleLayerOfdH([page], font, new OfdHPackageOptions(SampleMetadata("dl-001")));

        var report = OfdToolkit.ValidateOfdH(ofdH);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected double-layer OFD-H pass, failed: " + string.Join("; ", failed));
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_DOUBLE_LAYER_CHECK").Status);
        Yes(OfdToolkit.ReadText(ofdH).Contains("AV", StringComparison.Ordinal), "Expected invisible OCR text to be extractable.");

        // Confirm Background image and Body invisible Stroke=false Fill=false TextObject in XML
        using var reader = OfdReader.Open(new MemoryStream(ofdH));
        var content = reader.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml");
        var layers = content.Root!.Element(Ofd + "Content")!.Elements(Ofd + "Layer").ToArray();
        Eq(2, layers.Length);
        Eq("Background", layers[0].Attribute("Type")?.Value);
        Eq("Body", layers[1].Attribute("Type")?.Value);
        var textObj = layers[1].Element(Ofd + "TextObject")!;
        Eq("false", textObj.Attribute("Stroke")?.Value);
        Eq("false", textObj.Attribute("Fill")?.Value);
    }

    static void NegativeClauseDetection()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var (_, leaf, trust) = CreateTrustChain();
        var valid = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata())
        {
            MachineReadable = SampleMr(OfdHMachineReadableFormat.Xml, storeAsCustomTag: true),
            SignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf)
        });

        // 1. Wrong DocType + multi-doc
        var badRoot = RewriteZip(valid, map =>
        {
            var doc = XDocument.Parse(Encoding.UTF8.GetString(map["OFD.xml"]));
            doc.Root!.SetAttributeValue("DocType", "OFD");
            doc.Root!.Add(new XElement(doc.Root.Element(Ofd + "DocBody")!));
            map["OFD.xml"] = OfdXml.Serialize(doc);
        });
        var repRoot = OfdToolkit.ValidateOfdH(badRoot);
        Eq(OfdHClauseStatus.Fail, Clause(repRoot, "OFDH_DOC_TYPE").Status);
        Eq(OfdHClauseStatus.Fail, Clause(repRoot, "OFDH_SINGLE_DOC").Status);

        // 2. Missing required metadata
        var badMeta = RewriteZip(valid, map =>
        {
            var doc = XDocument.Parse(Encoding.UTF8.GetString(map["OFD.xml"]));
            doc.Root!.Element(Ofd + "DocBody")!.Element(Ofd + "DocInfo")!.Element(Ofd + "Author")?.Remove();
            map["OFD.xml"] = OfdXml.Serialize(doc);
        });
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badMeta), "OFDH_METADATA_REQUIRED").Status);

        // 3. Forbidden Permissions (§7.3.g)
        var badPerms = RewriteZip(valid, map =>
        {
            var doc = XDocument.Parse(Encoding.UTF8.GetString(map["Doc_0/Document.xml"]));
            doc.Root!.Add(OfdXml.Element("Permissions",
                OfdXml.Element("Annot", "false"),
                OfdXml.Element("Export", "false"),
                OfdXml.Element("Signature", "false")));
            map["Doc_0/Document.xml"] = OfdXml.Serialize(doc);
        });
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badPerms), "OFDH_PERMISSIONS").Status);

        // 4. Encryptions.xml present (§8.b)
        var badEnc = RewriteZip(valid, map => map["Encryptions.xml"] = Encoding.UTF8.GetBytes("<ofd:Encryptions xmlns:ofd=\"http://www.ofdspec.org/2016\"/>"));
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badEnc), "OFDH_ARCHIVE_DECRYPTED").Status);

        // 5. Disallowed image format (GIF) in DocumentRes (§7.2.d)
        var badImg = RewriteZip(valid, map =>
        {
            XDocument res;
            if (map.TryGetValue("Doc_0/DocumentRes.xml", out var resBytes))
            {
                res = XDocument.Parse(Encoding.UTF8.GetString(resBytes));
            }
            else
            {
                res = OfdXml.Document(OfdXml.Element("Res", new XAttribute("BaseLoc", "Res")));
                var doc = XDocument.Parse(Encoding.UTF8.GetString(map["Doc_0/Document.xml"]));
                doc.Root!.Element(Ofd + "CommonData")!.Add(OfdXml.Element("DocumentRes", "DocumentRes.xml"));
                map["Doc_0/Document.xml"] = OfdXml.Serialize(doc);
            }
            var mm = res.Root!.Element(Ofd + "MultiMedias") ?? new XElement(Ofd + "MultiMedias");
            if (mm.Parent is null) res.Root!.Add(mm);
            mm.Add(OfdXml.Element("MultiMedia",
                new XAttribute("ID", "9999"),
                new XAttribute("Type", "Image"),
                new XAttribute("Format", "GIF"),
                OfdXml.Element("MediaFile", "bad.gif")));
            map["Doc_0/DocumentRes.xml"] = OfdXml.Serialize(res);
            map["Doc_0/Res/bad.gif"] = Encoding.ASCII.GetBytes("GIF89a");
        });
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badImg), "OFDH_IMAGE_FORMAT").Status);

        // 6. Malformed machine-readable XML missing §7.5.c sections
        var badMr = RewriteZip(valid, map =>
        {
            map["Doc_0/Tags/CustomTag_EMR.xml"] = Encoding.UTF8.GetBytes("<MedicalRecordData><OnlyPartial>x</OnlyPartial></MedicalRecordData>");
        });
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badMr), "OFDH_MACHINE_READABLE").Status);

        // 7. Invalid UTF-8 machine-readable bytes
        var badUtf8 = RewriteZip(valid, map =>
        {
            map["Doc_0/Tags/CustomTag_EMR.xml"] = [0xFF, 0xFE, 0x80, 0x81];
        });
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(badUtf8), "OFDH_MACHINE_READABLE").Status);

        // 8. Tampered signed OFD-H
        var tampered = RewriteZip(valid, map =>
        {
            var pagePath = map.Keys.First(k => k.EndsWith("/Content.xml", StringComparison.Ordinal));
            var txt = Encoding.UTF8.GetString(map[pagePath]).Replace("AV", "XX", StringComparison.Ordinal);
            map[pagePath] = Encoding.UTF8.GetBytes(txt);
        }, preserveOrder: true);
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(tampered, trust), "OFDH_SIGNATURE_COMPLIANCE").Status);
    }

    static void ExternalAndHistoryAttachments()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var options = new OfdHPackageOptions(SampleMetadata("hist-001"))
        {
            Attachments =
            [
                new OfdHAttachmentSpec("ext-dicom", "ct-series.dcm", "DICOM", Content: null, ExternalUri: "https://emr.example.invalid/media/ct-series.dcm", Usage: "ExternalMedia")
            ]
        };
        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, options);
        var withHistory = OfdHPackager.AppendHistoryAttachment(ofdH, "v1", Encoding.UTF8.GetBytes("<rev>v1</rev>"), "XML");

        var report = OfdToolkit.ValidateOfdH(withHistory);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected external+history OFD-H pass, failed: " + string.Join("; ", failed));
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_VERSION_HISTORY").Status);

        var info = OfdToolkit.ReadOfdHInfo(withHistory);
        Eq(2, info.AttachmentNames.Count);
        Yes(info.AttachmentNames.Contains("ct-series.dcm"), "Expected external attachment metadata.");
        Yes(info.AttachmentNames.Any(n => n.StartsWith("History_v1", StringComparison.Ordinal)), "Expected history attachment.");
    }

    static byte[] BuildRawPdf(IReadOnlyList<byte[]> objects)
    {
        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.4\n");
        var offsets = new List<long> { 0 };
        for (var i = 0; i < objects.Count; i++) { offsets.Add(ms.Position); W($"{i + 1} 0 obj\n"); ms.Write(objects[i]); W("\nendobj\n"); }
        var xref = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n");
        return ms.ToArray();
    }

    static void ThreeTierResourceNormalization()
    {
        var font = File.ReadAllBytes(FontPath());
        byte[] sharedRgb = [255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0];
        byte[] uniqueRgb = [10, 20, 30, 40, 50, 60, 70, 80, 90, 100, 110, 120];
        byte[] sharedObj = [.. Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length {sharedRgb.Length} >>\nstream\n"), .. sharedRgb, .. Encoding.ASCII.GetBytes("\nendstream")];
        byte[] uniqueObj = [.. Encoding.ASCII.GetBytes($"<< /Type /XObject /Subtype /Image /Width 2 /Height 2 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Length {uniqueRgb.Length} >>\nstream\n"), .. uniqueRgb, .. Encoding.ASCII.GetBytes("\nendstream")];
        var p1 = "q 40 0 0 40 10 100 cm /ImS Do Q q 20 0 0 20 60 100 cm /ImU Do Q BT /F0 12 Tf 10 50 Td (A) Tj ET";
        var p2 = "q 40 0 0 40 10 100 cm /ImS Do Q BT /F0 12 Tf 10 50 Td (V) Tj ET";
        var pdf = BuildRawPdf([
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F0 5 0 R >> /XObject << /ImS 6 0 R /ImU 7 0 R >> >> /Contents 8 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 200] /Resources << /Font << /F0 5 0 R >> /XObject << /ImS 6 0 R >> >> /Contents 9 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            sharedObj,
            uniqueObj,
            Encoding.ASCII.GetBytes($"<< /Length {p1.Length} >>\nstream\n{p1}\nendstream"),
            Encoding.ASCII.GetBytes($"<< /Length {p2.Length} >>\nstream\n{p2}\nendstream")
        ]);
        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("res-3tier")));
        var report = OfdToolkit.ValidateOfdH(ofdH);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_RESOURCE_PLACEMENT").Status);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_REFERENCE_CLOSURE").Status);
        using var r = OfdReader.Open(new MemoryStream(ofdH));
        Yes(r.Parts.Contains("Doc_0/PublicRes.xml", StringComparer.Ordinal), "Expected PublicRes.xml.");
        Yes(r.Parts.Contains("Doc_0/DocumentRes.xml", StringComparer.Ordinal), "Expected DocumentRes.xml for shared image.");
        Yes(r.Parts.Contains("Doc_0/Pages/Page_0/PageRes.xml", StringComparer.Ordinal), "Expected Page_0/PageRes.xml for unique image.");
        var docRes = r.ReadXmlPart("Doc_0/DocumentRes.xml");
        Eq(1, docRes.Descendants(Ofd + "MultiMedia").Count());
        var p0Res = r.ReadXmlPart("Doc_0/Pages/Page_0/PageRes.xml");
        Eq(1, p0Res.Descendants(Ofd + "MultiMedia").Count());
        var pngs = OfdToolkit.ToPngPages(ofdH, new OfdImageOptions(Dpi: 50.8));
        Eq(2, pngs.Count);
    }

    static void PostSignAnnotationAndContinueSign()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var (_, leaf, trust) = CreateTrustChain();

        var signed = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("annot-001"))
        {
            EnablePostSignAnnotations = true,
            SignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf)
        });
        var annotated = OfdToolkit.AddOfdHAnnotation(signed, new OfdHAnnotationRecord(1, new Box(5, 5, 30, 10), "质控医师", "补充说明：检验复核无误"));
        var sigAfterAnnot = OfdToolkit.ValidateSignatures(annotated, trust);
        Yes(sigAfterAnnot.AllValid && sigAfterAnnot.Signatures.Count == 1, "Prior signature must stay valid after post-sign annotation.");

        var hits = OfdToolkit.SearchOfdHAnnotations(annotated, "检验复核");
        Eq(1, hits.Count);
        Eq(1, hits[0].PageNumber);
        Eq("质控医师", hits[0].Creator);

        var reSigned = OfdToolkit.AddOfdHAnnotation(
            annotated,
            new OfdHAnnotationRecord(1, new Box(5, 20, 30, 10), "主任医师", "已阅同意归档"),
            reSignContainer: new OfdDigitalSignContainerOptions(LeafPriv, leaf));
        using var dualPkg = Ofdrw.Packaging.OfdPackage.Open(new MemoryStream(reSigned, writable: false));
        var dualSig = OfdDocumentSigning.Validate(dualPkg, 0, new OfdDocumentValidateOptions(
            RequireOfdXmlAndDocRootCoverage: false,
            Trust: trust));
        Yes(dualSig.AllValid && dualSig.Signatures.Count == 2, $"Expected 2 valid chained signatures, got valid={dualSig.AllValid}, count={dualSig.Signatures.Count}");
        Eq(2, OfdToolkit.ReadOfdHAnnotations(reSigned).Count);
    }

    static void CombineForExchangeFlow()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var (_, leaf, trust) = CreateTrustChain();
        var mr = SampleMr(OfdHMachineReadableFormat.Xml, storeAsCustomTag: true);
        var d1 = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("comb-1")) { MachineReadable = mr, SignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf) });
        var d2 = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("comb-2")) { MachineReadable = mr, SignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf) });

        var combined = OfdToolkit.CombineOfdHForExchange([d1, d2], new OfdHCombineOptions(SampleMetadata("patient-bundle"))
        {
            StripMachineReadable = true,
            DeIdentifyMetadata = true,
            AnonymizedPatientId = "ANON-0001",
            ReSignContainer = new OfdDigitalSignContainerOptions(LeafPriv, leaf)
        });
        var info = OfdToolkit.ReadOfdHInfo(combined);
        Eq(2, info.PageCount);
        Eq("ANON-0001", info.Metadata?.PatientId);
        Eq(null, info.Metadata?.PatientName);
        Eq(0, info.CustomTagPaths.Count);
        Eq(1, info.SignatureCount);
        var report = OfdToolkit.ValidateOfdH(combined, trust);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected combined OFD-H pass, failed: " + string.Join("; ", failed));
    }

    static void SesTimestampAndMediaLinks()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var (_, leaf, trust) = CreateTrustChain();
        var sealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFDRW-H"),
            "ES-OFDH-01",
            new SesV4Property(1, "示范医院电子病历章", 1, [leaf], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("PNG", PngEncoder.EncodeRgb(4, 4, new byte[4 * 4 * 3]), 30, 30),
            []);
        var sealDer = OfdDocumentSigning.CreateSignedSealV4(sealInfo, leaf, LeafPriv, FixedK);
        var tsaCalled = false;
        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("ses-ts-001"))
        {
            SignContainer = new OfdSesSignContainerOptions(sealDer, LeafPriv, leaf, FixedK: FixedK),
            TimestampTokenProvider = tsq =>
            {
                tsaCalled = true;
                return OfdTimestampTools.WrapTimeStampResponse(OfdTimestampTools.CreateSm2TimeStampToken(tsq, RootPriv, leaf, T1, fixedK: FixedK));
            },
            MediaLinks = [new OfdHMediaLinkSpec(1, new Box(5, 5, 25, 10), ExternalUri: "https://emr.example.invalid/video/study.mp4")]
        });
        Yes(tsaCalled, "Expected TimestampTokenProvider callback to execute.");
        var report = OfdToolkit.ValidateOfdH(ofdH, trust);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected SES+TS+Link OFD-H pass, failed: " + string.Join("; ", failed));
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_TIMESTAMP").Status);
        using var r = OfdReader.Open(new MemoryStream(ofdH));
        var extLinks = r.GetPageExternalLinks(1);
        Eq(1, extLinks.Count);
        Eq("https://emr.example.invalid/video/study.mp4", extLinks[0].Uri);
    }

    static void VersionsDocInfoAndEntryManifest()
    {
        var font = File.ReadAllBytes(FontPath());
        var pdf = BuildSimplePdf("BT /F1 12 Tf 20 60 Td (AV) Tj ET");
        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf, font, new OfdHPackageOptions(SampleMetadata("ver-001")));
        var withVer = OfdToolkit.AppendOfdHVersionSnapshot(ofdH, "v1", "初始归档版本");
        var withRev = OfdHPackager.WriteDocInfoRevision(withVer, new OfdHDocInfoRevision("rev-1", SampleMetadata("ver-001") with { Department = "复核科" }, "病案质控修订"));
        var withManifest = OfdToolkit.AttachOfdHEntryManifest(withRev);

        using (var r = OfdReader.Open(new MemoryStream(withManifest)))
        {
            var versions = OfdVersionReader.ListVersions(r);
            Eq(1, versions.Count);
            Eq("v1", versions[0].Id);
            Yes(versions[0].Current, "Expected v1 to be Current.");
        }

        var report = OfdToolkit.ValidateOfdH(withManifest);
        var failed = report.Clauses.Where(c => c.Status == OfdHClauseStatus.Fail).Select(c => $"{c.RuleId}: {c.Summary}").ToArray();
        Yes(report.AllRequiredPassed, "Expected Versions+DocInfo+OFDEntries pass, failed: " + string.Join("; ", failed));
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_VERSION_HISTORY").Status);
        Eq(OfdHClauseStatus.Pass, Clause(report, "OFDH_ENTRY_MANIFEST").Status);

        // Inject an unmanifested smuggled file and ensure OFDH_ENTRY_MANIFEST fails
        var smuggled = RewriteZip(withManifest, map => map["Doc_0/smuggled.txt"] = Encoding.UTF8.GetBytes("bad"));
        Eq(OfdHClauseStatus.Fail, Clause(OfdToolkit.ValidateOfdH(smuggled), "OFDH_ENTRY_MANIFEST").Status);
    }

    static void FlowJustifyAlignment()
    {
        var fontBytes = File.ReadAllBytes(FontPath());
        var flow = new Ofdrw.Layout.FlowDocument(new Ofdrw.Layout.FlowPage(60, 100, 10, 10, 10, 10));
        var fid = flow.AddFont("Wide", fontBytes);
        flow.AddParagraph("AV AV AV AV AV AV AV AV AV AV AV AV AV AV AV", new Ofdrw.Layout.ParagraphStyle(fid, Size: 5, Alignment: Ofdrw.Layout.FlowAlignment.Justify));
        var res = flow.Build();
        Yes(res.Lines.Count >= 2, $"Expected wrapped lines for justify test, got {res.Lines.Count}");
        using var ms = new MemoryStream();
        res.Package.Write(ms);
        ms.Position = 0;
        using var r = OfdReader.Open(ms);
        var texts = r.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").Descendants(Ofd + "TextObject").ToArray();
        Yes(texts.Length >= 2, "Expected >=2 TextObject lines.");
        var dx0 = texts[0].Element(Ofd + "TextCode")!.Attribute("DeltaX")?.Value ?? "";
        Yes(dx0.Length > 0, "Expected DeltaX on justified wrapped line.");
        var measured = Ofdrw.Font.SfntFont.Load(fontBytes).Measure(res.Lines[0].Text, 5).Glyphs;
        var firstDelta = double.Parse(dx0.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0], System.Globalization.CultureInfo.InvariantCulture);
        Yes(firstDelta > measured[0].Advance, $"Expected justified advance ({firstDelta}) > natural advance ({measured[0].Advance}).");
    }

    static void RotatedPdfTextMatrix()
    {
        var font = File.ReadAllBytes(FontPath());
        // 90-degree rotated text matrix: [0 1 -1 0 100 100]
        var pdf = BuildSimplePdf("BT /F1 12 Tf 0 1 -1 0 100 100 Tm (AV) Tj ET");
        var refused = false;
        try { _ = Ofdrw.Converter.PdfOfdConverter.Convert(pdf, font, new Ofdrw.Converter.PdfOfdConversionOptions()); }
        catch (NotSupportedException) { refused = true; }
        Yes(refused, "Expected rotated PDF text matrix to be refused by default.");

        var converted = Ofdrw.Converter.PdfOfdConverter.Convert(pdf, font, new Ofdrw.Converter.PdfOfdConversionOptions { AllowTransformedTextMatrix = true });
        using var ms = new MemoryStream();
        converted.Package.Write(ms);
        ms.Position = 0;
        using var r = OfdReader.Open(ms);
        var textObj = r.ReadXmlPart("Doc_0/Pages/Page_0/Content.xml").Descendants(Ofd + "TextObject").Single();
        var ctmAttr = textObj.Attribute("CTM")?.Value ?? "";
        Yes(ctmAttr.Length > 0, "Expected CTM attribute on rotated TextObject.");
        Yes(string.Concat(r.GetPageText(1)).Contains("AV", StringComparison.Ordinal), "Expected text AV extracted from rotated object.");
    }

    static void ExtendedToolkitFacades()
    {
        var font = File.ReadAllBytes(FontPath());
        const string s1 = "BT /F1 12 Tf 20 60 Td (AV) Tj ET";
        const string s2 = "BT /F1 12 Tf 20 60 Td (VA) Tj ET";
        var pdf2 = BuildRawPdf([
            Encoding.ASCII.GetBytes("<< /Type /Catalog /Pages 2 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Pages /Kids [3 0 R 4 0 R] /Count 2 >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 120] /Resources << /Font << /F1 5 0 R >> >> /Contents 6 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Page /Parent 2 0 R /MediaBox [0 0 200 120] /Resources << /Font << /F1 5 0 R >> >> /Contents 7 0 R >>"),
            Encoding.ASCII.GetBytes("<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>"),
            Encoding.ASCII.GetBytes($"<< /Length {s1.Length} >>\nstream\n{s1}\nendstream"),
            Encoding.ASCII.GetBytes($"<< /Length {s2.Length} >>\nstream\n{s2}\nendstream")
        ]);
        var ofd = OfdToolkit.FromPdfToBytes(pdf2, font);
        var chunks = OfdToolkit.SplitPages(ofd, pagesPerChunk: 1);
        Eq(2, chunks.Count);
        Eq(1, OfdToolkit.GetPageCount(chunks[0]));
        Eq(1, OfdToolkit.GetPageCount(chunks[1]));

        // Searchable embedded TrueType PDF & SVG <text> export options
        var embPdf = OfdToolkit.ToPdfBytes(ofd, new OfdPdfOptions(EmbedTrueTypeFonts: true));
        Yes(Encoding.ASCII.GetString(embPdf, 0, 5) == "%PDF-", "Expected PDF header with EmbedTrueTypeFonts.");
        var txtSvg = OfdToolkit.ToSvgPages(ofd, new OfdSvgOptions(Dpi: 50.8, EmitTextElements: true));
        Yes(Encoding.UTF8.GetString(txtSvg[0].Bytes).Contains("<text", StringComparison.Ordinal), "Expected <text element with EmitTextElements=true.");

        // HTML export on signed OFD-H + GetSeals + GetVersions
        var (_, leaf, _) = CreateTrustChain();
        var ofdH = OfdToolkit.FromPdfToOfdHBytes(pdf2, font, new OfdHPackageOptions(SampleMetadata("ext-fac-1"))
        {
            MachineReadable = SampleMr(OfdHMachineReadableFormat.Xml, storeAsCustomTag: true)
        });
        var withVer = OfdToolkit.AppendOfdHVersionSnapshot(ofdH, "v1", "初始版本");
        Eq(1, OfdToolkit.GetVersions(withVer).Count);
        var signed = OfdToolkit.SignWithExternalSigner(withVer, new OfdDigitalSignContainerOptions(LeafPriv, leaf));
        Eq(1, OfdToolkit.GetSeals(signed.PackageBytes).Count);
        var html = OfdToolkit.ToHtmlBytes(signed.PackageBytes, new OfdHtmlOptions(FlattenSignatures: true));
        Yes(Encoding.UTF8.GetString(html).Contains("data:image/svg+xml;base64,", StringComparison.Ordinal), "Expected HTML preview from signed OFD-H.");

        // Minimal valid 2x2 uncompressed RGB TIFF -> OFD & OFD-H
        var tiff = BuildMinimalRgbTiff();
        var tiffOfd = OfdToolkit.FromTiffToBytes(tiff);
        Eq(1, OfdToolkit.GetPageCount(tiffOfd));
        var tiffOfdH = OfdToolkit.FromTiffToOfdHBytes(tiff, new OfdHPackageOptions(SampleMetadata("tiff-ofdh")));
        Eq("OFD-H", OfdToolkit.ReadOfdHInfo(tiffOfdH).DocType);
    }

    static byte[] BuildMinimalRgbTiff()
    {
        // Little-endian 2x2 RGB uncompressed TIFF (header 8B + IFD 8*12+6=102B + BPS 6B + pixels 12B)
        using var ms = new MemoryStream();
        using var bw = new BinaryWriter(ms);
        bw.Write((byte)'I'); bw.Write((byte)'I');
        bw.Write((ushort)42);
        bw.Write((uint)8);
        const ushort entries = 9;
        const uint bpsOff = 8 + 2 + entries * 12 + 4;
        const uint pixOff = bpsOff + 6;
        void Entry(ushort tag, ushort type, uint count, uint val)
        {
            bw.Write(tag); bw.Write(type); bw.Write(count); bw.Write(val);
        }
        bw.Write(entries);
        Entry(256, 4, 1, 2);       // ImageWidth = 2
        Entry(257, 4, 1, 2);       // ImageLength = 2
        Entry(258, 3, 3, bpsOff);  // BitsPerSample = [8,8,8]
        Entry(259, 3, 1, 1);       // Compression = None
        Entry(262, 3, 1, 2);       // Photometric = RGB
        Entry(273, 4, 1, pixOff);  // StripOffsets
        Entry(277, 3, 1, 3);       // SamplesPerPixel = 3
        Entry(278, 4, 1, 2);       // RowsPerStrip = 2
        Entry(279, 4, 1, 12);      // StripByteCounts = 12
        bw.Write((uint)0);         // Next IFD = 0
        bw.Write((ushort)8); bw.Write((ushort)8); bw.Write((ushort)8);
        bw.Write([255, 0, 0, 0, 255, 0, 0, 0, 255, 255, 255, 0]);
        return ms.ToArray();
    }

    static bool BoxesOverlap(Box a, Box b, double eps = 1e-6)
        => a.X < b.X + b.Width - eps && a.X + a.Width - eps > b.X
           && a.Y < b.Y + b.Height - eps && a.Y + a.Height - eps > b.Y;

    static byte[] BuildTwoPageMedicalOfdH(byte[] font)
    {
        var doc = new FixedDocumentBuilder(SampleMetadata("m01-doc-1").ToDocumentInfo());
        var fontId = doc.AddEmbeddedFont("F1", font);
        for (var p = 0; p < 2; p++)
        {
            var page = doc.AddPage(new Box(0, 0, 210, 297));
            page.AddText($"AV-{p + 1} SIGN:", new Box(20, 220, 45, 12), fontId, 4.0);
            page.AddText("NURSE:", new Box(20, 250, 35, 12), fontId, 4.0);
        }
        using var ms = new MemoryStream();
        doc.Write(ms);
        return OfdToolkit.PackageAsOfdH(ms.ToArray(), new OfdHPackageOptions(SampleMetadata("m01-doc-1"))
        {
            MachineReadable = SampleMr(OfdHMachineReadableFormat.Xml, storeAsCustomTag: true),
            EnablePostSignAnnotations = true,
            IncludeEntryManifest = true
        });
    }

    static byte[] CreateTestSealV4(byte[] certDer, byte[] privKey)
    {
        var sealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFDRW-TEST"),
            "ES-M01-001",
            new SesV4Property(1, "测试医师章", 1, [certDer], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("PNG", PngEncoder.EncodeRgb(4, 4, new byte[4 * 4 * 3]), 20, 20),
            []);
        return OfdDocumentSigning.CreateSignedSealV4(sealInfo, certDer, privKey, FixedK);
    }

    static void M01MultiPageChainedKeywordSigning()
    {
        var font = File.ReadAllBytes(FontPath());
        var (_, leaf, trust) = CreateTrustChain();
        var sealDer = CreateTestSealV4(leaf, LeafPriv);
        var ofdH = BuildTwoPageMedicalOfdH(font);
        var ses = new OfdSesSignContainerOptions(sealDer, LeafPriv, leaf, "20261221174800Z", FixedK);

        // First doctor signs all occurrences of "SIGN:"
        var sign1 = OfdToolkit.SignByKeyword(ofdH, new OfdKeywordSignOptions(
            ses,
            new OfdKeywordStampOptions(["SIGN:"], StampWidthMm: 22, StampHeightMm: 10)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2.0,
                MatchSelection = OfdStampMatchSelection.All
            })
        {
            SignatureDateTime = "20261221174800"
        });
        Eq(2, sign1.Plan.Placements.Count);
        Eq(0, sign1.Plan.ExistingStampCount);
        Yes(sign1.Plan.Placements.All(p => !p.WasShiftedForCollision), "First sign should not shift for collisions.");
        Yes(sign1.Plan.Placements.All(p => p.FinalBoundary.X > p.KeywordBox.X + p.KeywordBox.Width), "Stamp should sit right of keyword.");

        // Second doctor signs the exact same keyword — must shift automatically with zero overlap
        var sign2 = OfdToolkit.SignByKeyword(sign1.PackageBytes, new OfdKeywordSignOptions(
            ses,
            new OfdKeywordStampOptions(["SIGN:"], StampWidthMm: 22, StampHeightMm: 10)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2.0,
                CollisionGapMm = 1.5,
                MatchSelection = OfdStampMatchSelection.All
            })
        {
            SignatureDateTime = "20261221174900"
        });
        Eq(2, sign2.Plan.ExistingStampCount);
        Eq(2, sign2.Plan.Placements.Count);
        Yes(sign2.Plan.Placements.All(p => p.WasShiftedForCollision && p.CollisionShiftCount >= 1), "Second sign must detect collision and shift.");
        for (var i = 0; i < 2; i++)
        {
            var b1 = sign1.Plan.Placements[i].FinalBoundary;
            var b2 = sign2.Plan.Placements[i].FinalBoundary;
            Yes(!BoxesOverlap(b1, b2), $"Stamps on page {i + 1} overlapped: {b1} vs {b2}");
            Yes(b2.X >= b1.X + b1.Width + 1.5 - 1e-4, $"Expected at least 1.5mm clearance on page {i + 1}.");
            Yes(sign1.Plan.Placements[i].StampAnnot.Id != sign2.Plan.Placements[i].StampAnnot.Id, "Expected unique StampAnnot IDs.");
        }

        // Validate signatures, seals, and OFD-H compliance (including linearization)
        var seals = OfdToolkit.GetSeals(sign2.PackageBytes);
        Eq(2, seals.Count);
        Eq(2, seals[0].StampAnnots.Count);
        Eq(2, seals[1].StampAnnots.Count);
        var sigReport = OfdToolkit.ValidateSignatures(sign2.PackageBytes, trust);
        Yes(sigReport.AllValid, "Expected both chained signatures to be valid.");
        Eq("VERIFIED", sigReport.CertificateTrustStatus);
        var ofdHReport = OfdToolkit.ValidateOfdH(sign2.PackageBytes, trust);
        Yes(ofdHReport.AllRequiredPassed, "Expected OFD-H validation to pass after chained SignByKeyword.");
        Yes(OfdToolkit.ReadOfdHInfo(sign2.PackageBytes).IsLinearized, "Expected linearization to be preserved.");

        // Explicit ContinueSign on a different keyword below
        var sign3 = OfdToolkit.SignByKeyword(sign2.PackageBytes, new OfdKeywordSignOptions(
            ses,
            new OfdKeywordStampOptions(["NURSE:"], StampWidthMm: 22, StampHeightMm: 10)
            {
                Direction = OfdStampDirection.Below,
                GapYMm = 1.5,
                MatchSelection = OfdStampMatchSelection.FirstPerPage
            })
        {
            SignMode = OfdSignMode.ContinueSign,
            SignatureDateTime = "20261221175000"
        });
        Eq(3, OfdToolkit.GetSeals(sign3.PackageBytes).Count);
        using (var pkg3 = Ofdrw.Packaging.OfdPackage.Open(new MemoryStream(sign3.PackageBytes, writable: false)))
        {
            var r3 = OfdDocumentSigning.Validate(pkg3, 0, new OfdDocumentValidateOptions(
                RequireOfdXmlAndDocRootCoverage: false, Trust: trust, AllowCompatibilityVariants: true));
            Yes(r3.AllValid, "Expected all 3 signatures valid under ContinueSign.");
        }
    }

    static void M01DirectionsAndMatchSelection()
    {
        var font = File.ReadAllBytes(FontPath());
        var doc = new FixedDocumentBuilder();
        var fontId = doc.AddEmbeddedFont("F1", font);
        var p1 = doc.AddPage(new Box(0, 0, 210, 297));
        p1.AddText("AV", new Box(80, 100, 30, 10), fontId, 4.0);
        p1.AddText("AV", new Box(80, 150, 30, 10), fontId, 4.0);
        var p2 = doc.AddPage(new Box(0, 0, 210, 297));
        p2.AddText("AV", new Box(80, 120, 30, 10), fontId, 4.0);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var bytes = ms.ToArray();

        static bool Near(double a, double b) => Math.Abs(a - b) < 1e-4;

        var right = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { Direction = OfdStampDirection.Right, GapXMm = 3, OffsetYMm = 1 });
        var kw = right.Placements[0].KeywordBox;
        Yes(Near(right.Placements[0].FinalBoundary.X, kw.X + kw.Width + 3), "Right X mismatch.");
        Yes(Near(right.Placements[0].FinalBoundary.Y, kw.Y + (kw.Height - 10) / 2.0 + 1), "Right Y mismatch.");

        var left = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { Direction = OfdStampDirection.Left, GapXMm = 4 });
        Yes(Near(left.Placements[0].FinalBoundary.X, kw.X - 4 - 20), "Left X mismatch.");

        var below = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { Direction = OfdStampDirection.Below, GapYMm = 2, OffsetXMm = 5 });
        Yes(Near(below.Placements[0].FinalBoundary.X, kw.X + 5) && Near(below.Placements[0].FinalBoundary.Y, kw.Y + kw.Height + 2), "Below placement mismatch.");

        var above = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { Direction = OfdStampDirection.Above, GapYMm = 2 });
        Yes(Near(above.Placements[0].FinalBoundary.Y, kw.Y - 2 - 10), "Above Y mismatch.");

        var center = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { Direction = OfdStampDirection.Center });
        Yes(Near(center.Placements[0].FinalBoundary.X, kw.X + (kw.Width - 20) / 2.0) && Near(center.Placements[0].FinalBoundary.Y, kw.Y + (kw.Height - 10) / 2.0), "Center mismatch.");

        Eq(3, OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.All }).Placements.Count);
        Eq(2, OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.Last }).Placements[0].PageNumber);
        Eq(2, OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.FirstPerPage }).Placements.Count);
        var lastPerPage = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.LastPerPage });
        Eq(2, lastPerPage.Placements.Count);
        Yes(lastPerPage.Placements[0].KeywordBox.Y > 140, "LastPerPage should pick second match on page 1.");
        var explicitIdx = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.ExplicitIndexes, MatchIndexes = [1] });
        Eq(1, explicitIdx.Placements.Count);
        Yes(explicitIdx.Placements[0].KeywordBox.Y > 140, "ExplicitIndexes [1] should pick second match.");
        var pageFiltered = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["AV"], 20, 10) { MatchSelection = OfdStampMatchSelection.All, PageNumbers = [2] });
        Eq(1, pageFiltered.Placements.Count);
        Eq(2, pageFiltered.Placements[0].PageNumber);
    }

    static void M01EdgeWrappingClampAndFailures()
    {
        var font = File.ReadAllBytes(FontPath());
        var (_, leaf, _) = CreateTrustChain();
        var doc = new FixedDocumentBuilder();
        var fontId = doc.AddEmbeddedFont("F1", font);
        var page = doc.AddPage(new Box(0, 0, 100, 100));
        // Keyword sits close to right edge so the stamp must clamp and the second stamp must wrap downward.
        page.AddText("A", new Box(76, 30, 12, 10), fontId, 4.0);
        using var ms = new MemoryStream();
        doc.Write(ms);
        var bytes = ms.ToArray();

        // OutOfBoundsPolicy.Throw rejects right-edge overflow
        var threwOob = false;
        try
        {
            OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["A"], 20, 12)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2,
                PageMarginMm = 2,
                OutOfBoundsPolicy = OfdStampOutOfBoundsPolicy.Throw
            });
        }
        catch (InvalidOperationException) { threwOob = true; }
        Yes(threwOob, "Expected InvalidOperationException for OutOfBoundsPolicy.Throw.");

        // ClampToPage clamps to 100 - 2 - 20 = 78mm
        var s1 = OfdToolkit.SignByKeyword(bytes, new OfdKeywordSignOptions(
            new OfdDigitalSignContainerOptions(LeafPriv, leaf, FixedK: FixedK),
            new OfdKeywordStampOptions(["A"], 20, 12)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2,
                PageMarginMm = 2
            }));
        Yes(s1.Plan.Placements[0].WasClampedToPage, "Expected first stamp to be clamped to page.");
        Yes(Math.Abs(s1.Plan.Placements[0].FinalBoundary.X - 78.0) < 1e-4, "Expected clamped X=78mm.");

        // Second stamp wraps downward since rightward space is blocked
        var p2 = OfdToolkit.PlanKeywordStamps(s1.PackageBytes, new OfdKeywordStampOptions(["A"], 20, 12)
        {
            Direction = OfdStampDirection.Right,
            GapXMm = 2,
            CollisionGapMm = 2,
            PageMarginMm = 2
        });
        Yes(p2.Placements[0].WasShiftedForCollision, "Expected second stamp to shift downward.");
        Yes(!BoxesOverlap(s1.Plan.Placements[0].FinalBoundary, p2.Placements[0].FinalBoundary), "Wrapped stamp overlapped first stamp.");
        Yes(p2.Placements[0].FinalBoundary.Y > s1.Plan.Placements[0].FinalBoundary.Y, "Expected downward wrap near right edge.");

        // FailOnOverlap throws
        var threwOverlap = false;
        try
        {
            OfdToolkit.PlanKeywordStamps(s1.PackageBytes, new OfdKeywordStampOptions(["A"], 20, 12)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2,
                CollisionPolicy = OfdStampCollisionPolicy.FailOnOverlap
            });
        }
        catch (InvalidOperationException) { threwOverlap = true; }
        Yes(threwOverlap, "Expected InvalidOperationException for FailOnOverlap.");

        // MaxCollisionSteps = 0 throws when initial slot collides
        var threwExhausted = false;
        try
        {
            OfdToolkit.PlanKeywordStamps(s1.PackageBytes, new OfdKeywordStampOptions(["A"], 20, 12)
            {
                Direction = OfdStampDirection.Right,
                GapXMm = 2,
                MaxCollisionSteps = 0
            });
        }
        catch (InvalidOperationException) { threwExhausted = true; }
        Yes(threwExhausted, "Expected InvalidOperationException when collision steps are exhausted.");

        // Missing keyword: ThrowIfNoMatch=true throws, false returns empty
        var threwMissing = false;
        try
        {
            OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["NOT_PRESENT"], 20, 12));
        }
        catch (InvalidOperationException) { threwMissing = true; }
        Yes(threwMissing, "Expected InvalidOperationException when no keyword matches.");
        var emptyPlan = OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["NOT_PRESENT"], 20, 12) { ThrowIfNoMatch = false });
        Eq(0, emptyPlan.Placements.Count);

        // Stamp exceeding usable page area throws
        var threwTooBig = false;
        try
        {
            OfdToolkit.PlanKeywordStamps(bytes, new OfdKeywordStampOptions(["A"], 98, 20) { PageMarginMm = 2 });
        }
        catch (InvalidOperationException) { threwTooBig = true; }
        Yes(threwTooBig, "Expected InvalidOperationException when stamp exceeds usable page area.");
    }

    static void M01RidingSealClipAwareObstacles()
    {
        var font = File.ReadAllBytes(FontPath());
        var (_, leaf, _) = CreateTrustChain();
        var doc2 = new FixedDocumentBuilder();
        var fid2 = doc2.AddEmbeddedFont("F1", font);
        doc2.AddPage(new Box(0, 0, 210, 297));
        var page2 = doc2.AddPage(new Box(0, 0, 210, 297));
        page2.AddText("AV:", new Box(135, 100, 20, 10), fid2, 4.0);
        using var ms2 = new MemoryStream();
        doc2.Write(ms2);
        var unsigned2 = ms2.ToArray();

        IReadOnlyList<OfdStampAnnotSpec> riding;
        using (var reader2 = OfdReader.Open(new MemoryStream(unsigned2, writable: false)))
            riding = OfdStampPosition.Riding(reader2, widthMm: 40, heightMm: 40, yMm: 85, rightEdge: true);

        var signed = OfdToolkit.SignWithExternalSigner(
            unsigned2,
            new OfdDigitalSignContainerOptions(LeafPriv, leaf, FixedK: FixedK),
            riding);

        // On page 2, riding seal unclipped Boundary is [170..210], while clipped visible slice is [190..210].
        // Keyword stamp sits roughly in [157..182], overlapping unclipped boundary but NOT clipped slice.
        var plan = OfdToolkit.PlanKeywordStamps(signed.PackageBytes, new OfdKeywordStampOptions(["AV:"], 25, 10)
        {
            Direction = OfdStampDirection.Right,
            GapXMm = 2,
            CollisionGapMm = 1.5
        });
        Eq(2, plan.ExistingStampCount);
        Eq(1, plan.Placements.Count);
        Yes(!plan.Placements[0].WasShiftedForCollision, "Clipped riding seal on right edge should not falsely block interior stamp.");
    }
}
