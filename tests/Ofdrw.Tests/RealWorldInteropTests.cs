using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Xml.Linq;
using Ofdrw.Core;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class RealWorldInteropTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("PDF 1.5+ XRef stream (PNG Up predictor), ObjStm, CropBox, Rotate 90, and W clip convert cleanly", Pdf15XRefObjStmCropRotateAndClip),
        ("PDF Type0 ToUnicode CMap with W* clip and vector fill/stroke converts and renders accurately", Pdf15Type0ToUnicodeAndGraphics),
        ("PKCS#12 loader accepts BER indefinite-length encoding and PBES2-SM4-CBC", Pkcs12BerAndSm4Cbc),
        ("Third-party CMS SignedData compatibility OIDs and empty SM2 distid validate under opt-in only", ThirdPartyCmsCompatValidation),
        ("Java ofdrw-crypto omitted EncryptCaseId and SM4-CBC encrypted entriesmap.dat decrypt under opt-in only", JavaOfdrwCryptoInteropDecrypt)
    ];

    static readonly byte[] LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static byte[] FontBytes() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static byte[] SampleOfd(string text = "AV")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("interop-1", Title: "Interop"), new Box(0, 0, 100, 80));
        var fid = doc.AddEmbeddedFont("overlap-wide", FontBytes());
        doc.AddPage().AddText(text, new Box(10, 15, 30, 10), fid, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static byte[] ZlibCompress(byte[] data)
    {
        using var ms = new MemoryStream();
        using (var zs = new ZLibStream(ms, CompressionLevel.Optimal, leaveOpen: true))
            zs.Write(data);
        return ms.ToArray();
    }

    static byte[] BuildPdf15WithXRefStreamAndObjStm()
    {
        // Objects 1 (Catalog), 2 (Pages), 3 (Page), 5 (Font) packed inside ObjStm (object 6).
        // Object 4 (Content stream) stored standalone; object 7 is the XRef stream itself.
        var content = "0 0 100 60 re W n 0 0 0.8 rg 10 10 40 20 re f BT /F1 12 Tf 20 35 Td (AV) Tj ET";
        var contentBytes = Encoding.ASCII.GetBytes(content);

        var obj1 = "<< /Type /Catalog /Pages 2 0 R >>";
        var obj2 = "<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 200 120] >>";
        var obj3 = "<< /Type /Page /Parent 2 0 R /CropBox [0 0 160 100] /Rotate 90 /Resources << /Font << /F1 5 0 R >> >> /Contents 4 0 R >>";
        var obj5 = "<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica /Encoding /WinAnsiEncoding >>";

        var packedObjs = new (int Num, string Body)[] { (1, obj1), (2, obj2), (3, obj3), (5, obj5) };
        var bodyBuf = new StringBuilder();
        var headerBuf = new StringBuilder();
        foreach (var (num, body) in packedObjs)
        {
            headerBuf.Append($"{num} {bodyBuf.Length} ");
            bodyBuf.Append(body).Append('\n');
        }
        var headerStr = headerBuf.ToString();
        var objStmPlain = Encoding.ASCII.GetBytes(headerStr + bodyBuf.ToString());
        var objStmCompressed = ZlibCompress(objStmPlain);

        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.5\n%\xE2\xE3\xCF\xD3\n");

        var off4 = ms.Position;
        W($"4 0 obj\n<< /Length {contentBytes.Length} >>\nstream\n");
        ms.Write(contentBytes);
        W("\nendstream\nendobj\n");

        var off6 = ms.Position;
        W($"6 0 obj\n<< /Type /ObjStm /N {packedObjs.Length} /First {headerStr.Length} /Filter /FlateDecode /Length {objStmCompressed.Length} >>\nstream\n");
        ms.Write(objStmCompressed);
        W("\nendstream\nendobj\n");

        var off7 = ms.Position;
        // XRef entries 0..7 with /W [1 4 2] (7 bytes/row) and PNG Up predictor (filter byte 2).
        const int rowLen = 7;
        const int count = 8;
        var raw = new byte[count * rowLen];
        void SetEntry(int idx, byte type, uint f2, ushort f3)
        {
            var o = idx * rowLen;
            raw[o] = type;
            raw[o + 1] = (byte)(f2 >> 24);
            raw[o + 2] = (byte)(f2 >> 16);
            raw[o + 3] = (byte)(f2 >> 8);
            raw[o + 4] = (byte)f2;
            raw[o + 5] = (byte)(f3 >> 8);
            raw[o + 6] = (byte)f3;
        }
        SetEntry(0, 0, 0, 65535); // free
        SetEntry(1, 2, 6, 0);     // in ObjStm 6, index 0
        SetEntry(2, 2, 6, 1);     // in ObjStm 6, index 1
        SetEntry(3, 2, 6, 2);     // in ObjStm 6, index 2
        SetEntry(4, 1, (uint)off4, 0);
        SetEntry(5, 2, 6, 3);     // in ObjStm 6, index 3
        SetEntry(6, 1, (uint)off6, 0);
        SetEntry(7, 1, (uint)off7, 0);

        // Apply PNG Up predictor (filter byte = 2)
        var pred = new byte[count * (rowLen + 1)];
        for (var r = 0; r < count; r++)
        {
            pred[r * (rowLen + 1)] = 2; // Up
            for (var c = 0; c < rowLen; c++)
            {
                var cur = raw[r * rowLen + c];
                var up = r == 0 ? (byte)0 : raw[(r - 1) * rowLen + c];
                pred[r * (rowLen + 1) + 1 + c] = unchecked((byte)(cur - up));
            }
        }
        var xrefComp = ZlibCompress(pred);
        W($"7 0 obj\n<< /Type /XRef /Size {count} /Root 1 0 R /W [1 4 2] /Filter /FlateDecode /DecodeParms << /Predictor 12 /Columns {rowLen} >> /Length {xrefComp.Length} >>\nstream\n");
        ms.Write(xrefComp);
        W($"\nendstream\nendobj\nstartxref\n{off7}\n%%EOF\n");
        return ms.ToArray();
    }

    static void Pdf15XRefObjStmCropRotateAndClip()
    {
        var pdf = BuildPdf15WithXRefStreamAndObjStm();
        var ofd = OfdToolkit.FromPdfToBytes(pdf, FontBytes(), includeGraphics: true, includeImages: true);
        Eq(1, OfdToolkit.GetPageCount(ofd));
        Yes(OfdToolkit.ReadText(ofd).Contains("AV", StringComparison.Ordinal), "Expected AV text from PDF 1.5 ObjStm.");
        // CropBox [0 0 160 100] rotated 90° => width ~ 100pt (35.28mm), height ~ 160pt (56.44mm)
        using var reader = OfdReader.Open(new MemoryStream(ofd));
        var box = reader.GetPageBox(1);
        Yes(Math.Abs(box.Width - 100 * 25.4 / 72.0) < 0.2, $"Expected rotated CropBox width ~35.28mm, got {box.Width:F2}mm.");
        Yes(Math.Abs(box.Height - 160 * 25.4 / 72.0) < 0.2, $"Expected rotated CropBox height ~56.44mm, got {box.Height:F2}mm.");
    }

    static void Pdf15Type0ToUnicodeAndGraphics()
    {
        var cmap = "begincmap\n1 begincodespacerange\n<0000> <FFFF>\nendcodespacerange\n2 beginbfchar\n<0001> <0041>\n<0002> <0056>\nendbfchar\nendcmap\n";
        var cmapBytes = Encoding.ASCII.GetBytes(cmap);
        var content = "0 0 120 120 re W* n 0 0.8 0 rg 10 10 60 40 re f 1 0 0 RG 2 w 10 60 m 70 60 l S BT /F0 14 Tf 15 80 Td <00010002> Tj ET";
        var contentBytes = Encoding.ASCII.GetBytes(content);

        using var ms = new MemoryStream();
        void W(string s) => ms.Write(Encoding.ASCII.GetBytes(s));
        W("%PDF-1.5\n");
        var offsets = new List<long> { 0 };
        void Obj(string body, byte[]? stream = null)
        {
            offsets.Add(ms.Position);
            W($"{offsets.Count - 1} 0 obj\n{body}");
            if (stream is not null) { W("\nstream\n"); ms.Write(stream); W("\nendstream"); }
            W("\nendobj\n");
        }
        Obj("<< /Type /Catalog /Pages 2 0 R >>");
        Obj("<< /Type /Pages /Kids [3 0 R] /Count 1 /MediaBox [0 0 120 120] >>");
        Obj("<< /Type /Page /Parent 2 0 R /Resources << /Font << /F0 4 0 R >> >> /Contents 6 0 R >>");
        Obj("<< /Type /Font /Subtype /Type0 /BaseFont /TestCJK /Encoding /Identity-H /ToUnicode 5 0 R >>");
        Obj($"<< /Length {cmapBytes.Length} >>", cmapBytes);
        Obj($"<< /Length {contentBytes.Length} >>", contentBytes);
        var xrefPos = ms.Position;
        W($"xref\n0 {offsets.Count}\n0000000000 65535 f \n");
        for (var i = 1; i < offsets.Count; i++) W($"{offsets[i]:0000000000} 00000 n \n");
        W($"trailer\n<< /Size {offsets.Count} /Root 1 0 R >>\nstartxref\n{xrefPos}\n%%EOF\n");

        var ofd = OfdToolkit.FromPdfToBytes(ms.ToArray(), FontBytes(), includeGraphics: true, includeImages: true);
        Eq(1, OfdToolkit.GetPageCount(ofd));
        Yes(OfdToolkit.ReadText(ofd).Contains("AV", StringComparison.Ordinal), "Expected AV text decoded via Type0 ToUnicode CMap.");

        using var reader = OfdReader.Open(new MemoryStream(ofd));
        var png = Ofdrw.Graphics.PageRasterizer.RenderAtPixelsPerMillimeter(reader, 1, 2);
        var (pw, _) = Ofdrw.Graphics.PageRasterizer.SizeAtPixelsPerMillimeter(reader.GetPageBox(1), 2);
        // Green rect in PDF [10..70, 10..50]pt from bottom -> center (40pt, 90pt from top) = (14.11mm, 31.75mm) -> px (28, 63)
        var idx = (63 * pw + 28) * 3;
        Yes(png[idx + 1] > 180 && png[idx] < 20 && png[idx + 2] < 20,
            $"Expected green vector rect pixel near (28,63), got RGB({png[idx]},{png[idx + 1]},{png[idx + 2]})");
    }

    static void Pkcs12BerAndSm4Cbc()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("BER SM2 User", LeafPub, [0x10], T0, T2,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);

        const string password = "BerSm4Password!";
        const string pbes2Oid = "1.2.840.113549.1.5.13";
        const string pbkdf2Oid = "1.2.840.113549.1.5.12";
        const string sha256Prf = "1.2.840.113549.2.9";
        const string sm4CbcOid = "1.2.156.10197.1.104.2";
        const string pkcs7DataOid = "1.2.840.113549.1.7.1";
        const string pkcs7EncDataOid = "1.2.840.113549.1.7.6";
        const string shroudedKeyBagOid = "1.2.840.113549.1.12.10.1.2";
        const string certBagOid = "1.2.840.113549.1.12.10.1.3";
        const string x509CertOid = "1.2.840.113549.1.9.22.1";
        const string sha256Oid = "2.16.840.1.101.3.4.2.1";

        byte[] salt = [1, 2, 3, 4, 5, 6, 7, 8];
        byte[] iv = [11, 12, 13, 14, 15, 16, 17, 18, 19, 20, 21, 22, 23, 24, 25, 26];
        const int iters = 1000;

        byte[] EncryptPbes2Sm4(byte[] plain)
        {
            var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iters, HashAlgorithmName.SHA256, 16);
            return Sm4BlockCipher.EncryptCbc(key, iv, plain);
        }
        byte[] Sm4AlgId() => TestDer.Sequence(
            TestDer.Oid(pbes2Oid),
            TestDer.Sequence(
                TestDer.Sequence(
                    TestDer.Oid(pbkdf2Oid),
                    TestDer.Sequence(
                        TestDer.OctetString(salt),
                        TestDer.Int(iters),
                        TestDer.Sequence(TestDer.Oid(sha256Prf), TestDer.Null()))),
                TestDer.Sequence(TestDer.Oid(sm4CbcOid), TestDer.OctetString(iv))));

        var pkcs8Pem = PemLoader.ExportPrivateKeyPkcs8Pem(LeafPriv);
        var pkcs8B64 = string.Concat(pkcs8Pem.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal)));
        var pkcs8Der = Convert.FromBase64String(pkcs8B64);
        var encKey = EncryptPbes2Sm4(pkcs8Der);
        var keyBag = TestDer.Sequence(
            TestDer.Oid(shroudedKeyBagOid),
            TestDer.Tlv(0xA0, TestDer.Sequence(Sm4AlgId(), TestDer.OctetString(encKey))));
        var keySafeContents = TestDer.Sequence(keyBag);
        var keyContentInfo = TestDer.Sequence(
            TestDer.Oid(pkcs7DataOid),
            TestDer.BerIndef(0xA0, TestDer.OctetString(keySafeContents)));

        var certBag = TestDer.Sequence(
            TestDer.Oid(certBagOid),
            TestDer.Tlv(0xA0, TestDer.Sequence(
                TestDer.Oid(x509CertOid),
                TestDer.Tlv(0xA0, TestDer.OctetString(cert)))));
        var certSafeContents = TestDer.Sequence(certBag);
        var encCertSafe = EncryptPbes2Sm4(certSafeContents);
        // Split ciphertext into two constructed [0] chunks to exercise BER indefinite EncryptedContentInfo.
        var mid = encCertSafe.Length / 2;
        var encChunked = TestDer.BerIndef(0xA0,
            TestDer.OctetString(encCertSafe.AsSpan(0, mid)),
            TestDer.OctetString(encCertSafe.AsSpan(mid)));
        var certContentInfo = TestDer.Sequence(
            TestDer.Oid(pkcs7EncDataOid),
            TestDer.BerIndef(0xA0, TestDer.Sequence(
                TestDer.Int(0),
                TestDer.Sequence(TestDer.Oid(pkcs7DataOid), Sm4AlgId(), encChunked))));

        // AuthenticatedSafe wrapped inside BER indefinite-length PFX & constructed OCTET STRING.
        var authSafePlain = TestDer.Sequence(keyContentInfo, certContentInfo);
        var authSafeSplit = authSafePlain.Length / 2;
        var authSafeNode = TestDer.BerIndef(0xA0,
            TestDer.BerIndef(0x24,
                TestDer.OctetString(authSafePlain.AsSpan(0, authSafeSplit)),
                TestDer.OctetString(authSafePlain.AsSpan(authSafeSplit))));
        var macSalt = new byte[] { 9, 8, 7, 6, 5, 4, 3, 2 };
        var macKey = TestPkcs12KdfSha256(3, password, macSalt, 1000, 32);
        var macDigest = HMACSHA256.HashData(macKey, authSafePlain);
        var macData = TestDer.Sequence(
            TestDer.Sequence(
                TestDer.Sequence(TestDer.Oid(sha256Oid), TestDer.Null()),
                TestDer.OctetString(macDigest)),
            TestDer.OctetString(macSalt),
            TestDer.Int(1000));

        var pfxBer = TestDer.BerIndef(0x30,
            TestDer.Int(3),
            TestDer.Sequence(TestDer.Oid(pkcs7DataOid), authSafeNode),
            macData);

        var loaded = Pkcs12Tools.LoadSm2Pkcs12(pfxBer, password);
        Yes(loaded.PrivateKey.AsSpan().SequenceEqual(LeafPriv), "Loaded SM2 private key mismatch.");
        Yes(loaded.CertificateDer.AsSpan().SequenceEqual(cert), "Loaded SM2 certificate mismatch.");
    }

    static void ThirdPartyCmsCompatValidation()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Compat User", LeafPub, [0x20], T0, T2,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);
        var baseOfd = SampleOfd();
        var signed = OfdDocumentSigning.Sign(
            OfdPackage.Open(new MemoryStream(baseOfd)),
            new OfdDocumentSignOptions(new OfdDigitalSignContainerOptions(LeafPriv, cert, FixedK: FixedK)));

        // Rewrite Signature.xml CheckMethod to OID "1.2.156.10197.1.401" and SignedValue.dat to:
        //   - non-GM pkcs7SignedData OID (1.2.840.113549.1.7.2)
        //   - sm2SignWithSm3 OID (1.2.156.10197.1.501)
        //   - SM2 signature with EMPTY distid
        using var pkg = OfdPackage.Open(new MemoryStream(signed.PackageBytes));
        var builder = new OfdPackageBuilder();
        var descPath = signed.DescriptionPart.TrimStart('/');
        var svPath = signed.SignedValuePart.TrimStart('/');
        byte[]? newDescBytes = null;
        foreach (var part in pkg.Parts)
        {
            var bytes = pkg.ReadPart(part);
            if (part == descPath)
            {
                var xml = Encoding.UTF8.GetString(bytes).Replace("CheckMethod=\"SM3\"", "CheckMethod=\"1.2.156.10197.1.401\"", StringComparison.Ordinal);
                newDescBytes = Encoding.UTF8.GetBytes(xml);
                builder.AddPart(part, newDescBytes);
            }
            else if (part != svPath)
            {
                builder.AddPart(part, bytes);
            }
        }
        Yes(newDescBytes is not null, "Missing Signature.xml in signed package.");
        var digest = Sm3ReferenceDigest.HashData(newDescBytes!);
        var rawSigEmptyId = Sm2Signature.SignWithFixedK(LeafPriv, digest, ReadOnlySpan<byte>.Empty, FixedK);
        var derSig = TestDer.Sequence(
            TestDer.IntegerUnsigned(rawSigEmptyId.AsSpan(0, 32)),
            TestDer.IntegerUnsigned(rawSigEmptyId.AsSpan(32, 32)));
        var parsedCert = X509Structure.ParseCertificate(cert);
        var issuerRaw = ExtractTbsIssuer(cert);
        var signerInfo = TestDer.Sequence(
            TestDer.Int(1),
            TestDer.Sequence(issuerRaw, TestDer.IntegerUnsigned(parsedCert.Tbs.SerialNumber)),
            TestDer.Sequence(TestDer.Oid("1.2.156.10197.1.401"), TestDer.Null()),
            TestDer.Sequence(TestDer.Oid("1.2.156.10197.1.501"), TestDer.Null()),
            TestDer.OctetString(derSig));
        var contentInfo = TestDer.Sequence(
            TestDer.Oid("1.2.840.113549.1.7.1"),
            TestDer.Tlv(0xA0, TestDer.OctetString(digest)));
        var signedData = TestDer.Sequence(
            TestDer.Int(1),
            TestDer.Set(TestDer.Sequence(TestDer.Oid("1.2.156.10197.1.401"), TestDer.Null())),
            contentInfo,
            TestDer.Tlv(0xA0, cert),
            TestDer.Set(signerInfo));
        var compatSv = TestDer.Sequence(
            TestDer.Oid("1.2.840.113549.1.7.2"),
            TestDer.Tlv(0xA0, signedData));
        builder.AddPart(svPath, compatSv);

        using var ms = new MemoryStream();
        builder.Write(ms);
        var compatOfd = ms.ToArray();

        // Strict mode must refuse the non-standard OIDs.
        var strictThrew = false;
        try { OfdDocumentSigning.Validate(OfdPackage.Open(new MemoryStream(compatOfd)), documentIndex: 0, new OfdDocumentValidateOptions(AllowCompatibilityVariants: false)); }
        catch (Exception e) when (e is NotSupportedException or InvalidDataException) { strictThrew = true; }
        Yes(strictThrew, "Strict validation should reject non-standard CheckMethod/CMS OIDs.");

        // OfdToolkit enables AllowCompatibilityVariants = true by default and verifies cleanly.
        var report = OfdToolkit.ValidateSignatures(compatOfd, new OfdTrustVerificationOptions([cert], ValidationTimeUtc: T1));
        Yes(report.AllValid && report.CertificateTrustStatus == "VERIFIED", $"Expected compat validation VERIFIED, got valid={report.AllValid}, trust={report.CertificateTrustStatus}, msg={report.Signatures.FirstOrDefault()?.Hit}");
    }

    static void JavaOfdrwCryptoInteropDecrypt()
    {
        const string password = "JavaInteropPassword!";
        var plainOfd = SampleOfd("AV");
        using var plainPkg = OfdPackage.Open(new MemoryStream(plainOfd));
        var enc = OfdDocumentCrypto.Encrypt(plainPkg, new OfdEncryptOptions([new OfdPasswordRecipient(password, "owner")]));

        // Transform decryptseed.dat (strip EncryptCaseId) and entriesmap.dat (SM4-CBC encrypt with unwrapped FEK/IV).
        using var encPkg = OfdPackage.Open(new MemoryStream(enc.PackageBytes));
        var encryptions = OfdEncryptions.Parse(encPkg.ReadPart("Encryptions.xml"));
        var info = encryptions.EncryptInfos.Single();
        var seedPart = info.DecryptSeedLoc.TrimStart('/');
        var mapPart = info.EntriesMapLoc.TrimStart('/');

        var seedXml = Encoding.UTF8.GetString(encPkg.ReadPart(seedPart));
        var seedDoc = XDocument.Parse(seedXml);
        var seedRecord = OfdDecryptSeed.Parse(encPkg.ReadPart(seedPart));
        var fekUser = new OfdFekUserInfo(OfdFekProtection.PasswordCaseId, seedRecord.UserInfos[0].Iv!, seedRecord.UserInfos[0].EncryptedWk, seedRecord.UserInfos[0].UserName!, seedRecord.UserInfos[0].UserType, seedRecord.UserInfos[0].UserCert);
        var key = OfdFekProtection.PasswordUnwrap(password, fekUser);
        seedDoc.Root!.Attribute("EncryptCaseId")!.Remove();
        var strippedSeed = Encoding.UTF8.GetBytes(seedDoc.ToString(SaveOptions.DisableFormatting));

        var rawMap = encPkg.ReadPart(mapPart);
        var encMap = Sm4BlockCipher.EncryptCbc(key.Fek, key.Iv, rawMap);

        var builder = new OfdPackageBuilder();
        foreach (var part in encPkg.Parts)
        {
            if (part == seedPart) builder.AddPart(part, strippedSeed);
            else if (part == mapPart) builder.AddPart(part, encMap);
            else builder.AddPart(part, encPkg.ReadPart(part));
        }
        using var ms = new MemoryStream();
        builder.Write(ms);
        var javaOfd = ms.ToArray();

        // Strict mode must reject missing EncryptCaseId / encrypted entriesmap.dat.
        var strictThrew = false;
        try { OfdDocumentCrypto.Decrypt(OfdPackage.Open(new MemoryStream(javaOfd)), [new OfdPasswordCredential(password)]); }
        catch (Exception e) when (e is InvalidDataException or System.Xml.XmlException) { strictThrew = true; }
        Yes(strictThrew, "Strict decryption should reject Java ofdrw-crypto variants.");

        // OfdToolkit enables AllowJavaOfdrwInterop = true and decrypts cleanly.
        var decrypted = OfdToolkit.DecryptWithPassword(javaOfd, password);
        Yes(OfdToolkit.ReadText(decrypted).Contains("AV", StringComparison.Ordinal), "Expected decrypted AV text from Java-style encrypted OFD.");
    }

    static byte[] ExtractTbsIssuer(byte[] certDer)
    {
        static (int Offset, int Length) ReadTlv(byte[] data, int pos)
        {
            var lenByte = data[pos + 1];
            if ((lenByte & 0x80) == 0) return (pos, 2 + lenByte);
            var count = lenByte & 0x7F;
            var len = 0;
            for (var i = 0; i < count; i++) len = (len << 8) | data[pos + 2 + i];
            return (pos, 2 + count + len);
        }
        static int ContentStart(byte[] data, int pos)
        {
            var lenByte = data[pos + 1];
            return (lenByte & 0x80) == 0 ? pos + 2 : pos + 2 + (lenByte & 0x7F);
        }
        var tbsPos = ContentStart(certDer, 0);
        var pos = ContentStart(certDer, tbsPos);
        if (certDer[pos] == 0xA0) pos += ReadTlv(certDer, pos).Length; // [0] version
        pos += ReadTlv(certDer, pos).Length; // serialNumber
        pos += ReadTlv(certDer, pos).Length; // signature alg
        var issuer = ReadTlv(certDer, pos);
        return certDer.AsSpan(issuer.Offset, issuer.Length).ToArray();
    }

    static byte[] TestPkcs12KdfSha256(byte idByte, string password, byte[] salt, int iterations, int keyLen)
    {
        const int v = 64;
        var pwBytes = Encoding.BigEndianUnicode.GetBytes(password);
        var pWithNull = new byte[pwBytes.Length + 2];
        pwBytes.CopyTo(pWithNull, 0);
        var d = new byte[v];
        Array.Fill(d, idByte);
        byte[] Pad(byte[] input)
        {
            var r = new byte[((input.Length + v - 1) / v) * v];
            for (var i = 0; i < r.Length; i++) r[i] = input[i % input.Length];
            return r;
        }
        var iBuf = Pad(salt).Concat(Pad(pWithNull)).ToArray();
        var derived = new byte[keyLen];
        var a = SHA256.HashData(d.Concat(iBuf).ToArray());
        for (var i = 1; i < iterations; i++) a = SHA256.HashData(a);
        Array.Copy(a, derived, keyLen);
        return derived;
    }

    static class TestDer
    {
        public static byte[] Tlv(byte tag, ReadOnlySpan<byte> content)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(tag);
            var len = content.Length;
            if (len < 0x80) ms.WriteByte((byte)len);
            else
            {
                var buf = BitConverter.GetBytes(len);
                if (BitConverter.IsLittleEndian) Array.Reverse(buf);
                var start = 0; while (start < buf.Length - 1 && buf[start] == 0) start++;
                ms.WriteByte((byte)(0x80 | (buf.Length - start)));
                ms.Write(buf, start, buf.Length - start);
            }
            ms.Write(content);
            return ms.ToArray();
        }
        public static byte[] BerIndef(byte tag, params byte[][] items)
        {
            using var ms = new MemoryStream();
            ms.WriteByte(tag);
            ms.WriteByte(0x80);
            foreach (var item in items) ms.Write(item);
            ms.WriteByte(0x00);
            ms.WriteByte(0x00);
            return ms.ToArray();
        }
        public static byte[] Sequence(params byte[][] items)
        {
            using var ms = new MemoryStream();
            foreach (var item in items) ms.Write(item);
            return Tlv(0x30, ms.ToArray());
        }
        public static byte[] Set(params byte[][] items)
        {
            using var ms = new MemoryStream();
            foreach (var item in items) ms.Write(item);
            return Tlv(0x31, ms.ToArray());
        }
        public static byte[] Null() => [0x05, 0x00];
        public static byte[] OctetString(ReadOnlySpan<byte> data) => Tlv(0x04, data);
        public static byte[] Int(int value)
        {
            var buf = BitConverter.GetBytes(value);
            if (BitConverter.IsLittleEndian) Array.Reverse(buf);
            return IntegerUnsigned(buf);
        }
        public static byte[] IntegerUnsigned(ReadOnlySpan<byte> bigEndian)
        {
            var i = 0; while (i < bigEndian.Length - 1 && bigEndian[i] == 0) i++;
            var slice = bigEndian[i..];
            if ((slice[0] & 0x80) != 0)
            {
                var padded = new byte[slice.Length + 1];
                slice.CopyTo(padded.AsSpan(1));
                return Tlv(0x02, padded);
            }
            return Tlv(0x02, slice);
        }
        public static byte[] Oid(string oid)
        {
            var parts = oid.Split('.').Select(ulong.Parse).ToArray();
            using var ms = new MemoryStream();
            ms.WriteByte((byte)(parts[0] * 40 + parts[1]));
            for (var i = 2; i < parts.Length; i++)
            {
                var val = parts[i];
                var tmp = new Stack<byte>();
                tmp.Push((byte)(val & 0x7F));
                val >>= 7;
                while (val > 0) { tmp.Push((byte)((val & 0x7F) | 0x80)); val >>= 7; }
                while (tmp.Count > 0) ms.WriteByte(tmp.Pop());
            }
            return Tlv(0x06, ms.ToArray());
        }
    }
}
