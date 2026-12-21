using Ofdrw.Net;
using Ofdrw.Tool;

// Independent consumer smoke test referencing Ofdrw.Net strictly via local NuGet package.
var fontPath = args.Length > 0
    ? args[0]
    : Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../../tests/Ofdrw.Tests/Fixtures/Composition/overlap-wide.ttf"));

var font = OfdFontLoader.FromFile(fontPath);
Console.WriteLine($"Ofdrw.Net {OfdrwVersion.InformationalVersion} ({OfdrwVersion.OfdStandard}) on {OfdrwVersion.RuntimeDescription}");

// Create -> Merge -> Rotate -> Read -> Keywords -> Export PDF/PNG/SVG/HTML -> Encrypt/Decrypt -> Sign/Validate -> Archive Normalize
var doc1 = OfdToolkit.FromTextToBytes("AV AV", font.Bytes, title: "SmokeDoc1");
var doc2 = OfdToolkit.FromTextToBytes("AV", font.Bytes, title: "SmokeDoc2");
var merged = OfdToolkit.MergeBytes([doc1, doc2]);
if (OfdToolkit.GetPageCount(merged) != 2) throw new Exception("Expected 2 merged pages.");
var rotated = OfdToolkit.RotatePages(merged, 90, [2]);
var hits = OfdToolkit.FindKeywordPositions(rotated, ["AV"]);
if (hits.Count < 2) throw new Exception("Expected >=2 keyword positions.");

var pdf = OfdToolkit.ToPdfBytes(rotated);
if (pdf.Length < 100) throw new Exception("PDF output unexpectedly small.");
var pngs = OfdToolkit.ToPngPages(rotated, new OfdImageOptions(Dpi: 72));
if (pngs.Count != 2) throw new Exception("Expected 2 PNG pages.");
var svgs = OfdToolkit.ToSvgPages(rotated, new OfdSvgOptions(Dpi: 72));
if (svgs.Count != 2) throw new Exception("Expected 2 SVG pages.");
var html = OfdToolkit.ToHtmlBytes(rotated, new OfdHtmlOptions(WidthPixels: 300));
if (html.Length < 100) throw new Exception("HTML output unexpectedly small.");

var enc = OfdToolkit.EncryptWithPassword(rotated, "SmokePass!");
var dec = OfdToolkit.DecryptWithPassword(enc, "SmokePass!");
if (!OfdToolkit.ReadText(dec).Contains("AV", StringComparison.Ordinal))
    throw new Exception("Decrypted text mismatch.");

var (priv, pub) = Sm2Signature.GenerateKeyPair();
var root = OfdCertificateTrust.CreateSignedCertificate(
    new OfdCertificateSpec("Smoke Root", pub, [0x01],
        DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(30),
        IsCa: true, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign | OfdCertificateTrust.KeyUsageDigitalSignature),
    priv);
var signed = OfdToolkit.SignWithExternalSigner(dec, new OfdExternalSm2SignContainerOptions(
    root,
    digest => Sm2Signature.Sign(priv, digest, Sm2Signature.DefaultUserId)));
var val = OfdToolkit.ValidateSignatures(signed.PackageBytes, new OfdTrustVerificationOptions([root], ValidationTimeUtc: DateTimeOffset.UtcNow));
if (!val.AllValid || val.CertificateTrustStatus != "VERIFIED")
    throw new Exception($"Signature validation failed: {val.CertificateTrustStatus}");

var normalized = OfdToolkit.NormalizeArchive(dec);
Console.WriteLine($"OK: pages={OfdToolkit.GetPageCount(rotated)}, pdf={pdf.Length}B, png={pngs[0].Bytes.Length}B, svg={svgs[0].Bytes.Length}B, html={html.Length}B, trust={val.CertificateTrustStatus}, archiveActions={normalized.AppliedActions.Count}");
