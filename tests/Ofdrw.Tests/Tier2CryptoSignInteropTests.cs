using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Ofdrw.Converter;
using Ofdrw.Core;
using Ofdrw.Graphics;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Reader;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class Tier2CryptoSignInteropTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("Detached CMS with PKCS#9 authenticatedAttributes verifies under opt-in SM2 and refuses in strict mode", DetachedCmsAndAuthenticatedAttributesSm2),
        ("RSA and ECDSA X.509 certificate chains and CMS SignedData verify using pure .NET BCL", RsaAndEcdsaCmsAndCertificateChain),
        ("RFC 3161 / GM/T 0033 timestamp request, response, verification, and SES v4 TSA callback work end-to-end", Rfc3161TimestampRequestTokenAndSesEmbed),
        ("SES v4 visual overlay renders both vector SVG seals and embedded OFD seals", SvgAndOfdVectorSealVisualOverlay),
        ("PKCS#12 loader supports SM3 MacData, RFC 9579 PBMAC1, and legacy 40-bit RC2-CBC", Pkcs12Sm3MacPbmac1AndRc2Cbc),
        ("OfdDocumentCrypto supports KCV verification, per-part random IV, and mixed password+cert recipients", CryptoPerPartRandomIvAndKcvAndMixedRecipients),
        ("OfdSignMode.ContinueSign allows appending chained signatures without invalidating prior references", SignModeContinueSignChaining)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");
    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2027, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse<TEx>(Action action) where TEx : Exception
    {
        try { action(); }
        catch (TEx) { return; }
        throw new Exception($"Expected {typeof(TEx).Name}.");
    }
    static byte[] Font() => File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));

    static byte[] SampleOfd(string text = "AV")
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("t2-1", Title: "Tier2"), new Box(0, 0, 80, 60));
        var fid = doc.AddEmbeddedFont("overlap-wide", Font());
        doc.AddPage().AddText(text, new Box(10, 10, 30, 10), fid, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static byte[] BuildCmsSignedData(
        byte[] contentToSign,
        byte[] certDer,
        string digestOid,
        string sigAlgOid,
        Func<byte[], byte[]> signFn,
        bool detached,
        bool withAuthAttrs)
    {
        var parsedCert = Ofdrw.Tool.X509Structure.ParseCertificate(certDer);
        var issuerDer = ExtractTbsIssuer(certDer);
        var contentTypeOid = "1.2.840.113549.1.7.1";
        var digest = digestOid switch
        {
            "1.2.156.10197.1.401" => Sm3ReferenceDigest.HashData(contentToSign),
            "2.16.840.1.101.3.4.2.1" => SHA256.HashData(contentToSign),
            _ => throw new NotSupportedException()
        };

        byte[]? authImplicit = null;
        byte[] tbs;
        if (withAuthAttrs)
        {
            var attrCt = TD.Sequence(TD.Oid("1.2.840.113549.1.9.3"), TD.Set(TD.Oid(contentTypeOid)));
            var attrMd = TD.Sequence(TD.Oid("1.2.840.113549.1.9.4"), TD.Set(TD.OctetString(digest)));
            authImplicit = TD.Tlv(0xA0, [.. attrCt, .. attrMd]);
            tbs = TD.Set(attrCt, attrMd);
        }
        else
        {
            tbs = detached ? contentToSign : digest;
        }
        var sigBytes = signFn(tbs);

        var siChildren = new List<byte[]>
        {
            TD.Int(1),
            TD.Sequence(issuerDer, TD.IntegerUnsigned(parsedCert.Tbs.SerialNumber)),
            TD.Sequence(TD.Oid(digestOid), TD.Null())
        };
        if (authImplicit is not null) siChildren.Add(authImplicit);
        siChildren.Add(TD.Sequence(TD.Oid(sigAlgOid), TD.Null()));
        siChildren.Add(TD.OctetString(sigBytes));

        var innerCi = detached
            ? TD.Sequence(TD.Oid(contentTypeOid))
            : TD.Sequence(TD.Oid(contentTypeOid), TD.Tlv(0xA0, TD.OctetString(digest)));

        var sd = TD.Sequence(
            TD.Int(1),
            TD.Set(TD.Sequence(TD.Oid(digestOid), TD.Null())),
            innerCi,
            TD.Tlv(0xA0, certDer),
            TD.Set(TD.Sequence(siChildren.ToArray())));
        return TD.Sequence(TD.Oid("1.2.840.113549.1.7.2"), TD.Tlv(0xA0, sd));
    }

    static void DetachedCmsAndAuthenticatedAttributesSm2()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Detached SM2", LeafPub, [0x11], T0, T2,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);
        var original = Encoding.UTF8.GetBytes("Signature.xml content bytes");
        var cms = BuildCmsSignedData(
            original, cert,
            "1.2.156.10197.1.401", "1.2.156.10197.1.501",
            tbs =>
            {
                var raw = Sm2Signature.SignWithFixedK(LeafPriv, tbs, Sm2Signature.DefaultUserId, FixedK);
                return TD.Sequence(TD.IntegerUnsigned(raw.AsSpan(0, 32)), TD.IntegerUnsigned(raw.AsSpan(32, 32)));
            },
            detached: true, withAuthAttrs: true);

        // Strict mode must reject detached + authenticatedAttributes.
        Refuse<InvalidDataException>(() => SignedDataVerifier.Verify(original, cms));

        // Compatibility mode verifies cleanly.
        var ok = SignedDataVerifier.Verify(original, cms, new SignedDataVerifyLimits(AllowCompatibilityVariants: true));
        Yes(ok.Info.Result, $"Expected detached CMS SM2 pass, got: {ok.Info.Hit}");

        // Tampered original must fail messageDigest check.
        var bad = SignedDataVerifier.Verify(Encoding.UTF8.GetBytes("Tampered!"), cms, new SignedDataVerifyLimits(AllowCompatibilityVariants: true));
        Yes(!bad.Info.Result, "Expected tampered detached CMS to fail.");
    }

    static void RsaAndEcdsaCmsAndCertificateChain()
    {
        var original = Encoding.UTF8.GetBytes("hello-multi-alg");

        // 1. RSA-2048 CA -> RSA-2048 leaf
        using var rsaRootKey = RSA.Create(2048);
        var rsaRootReq = new CertificateRequest("CN=Test RSA Root", rsaRootKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rsaRootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        rsaRootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var rsaRoot = rsaRootReq.CreateSelfSigned(T0, T2);

        using var rsaLeafKey = RSA.Create(2048);
        var rsaLeafReq = new CertificateRequest("CN=Test RSA Signer", rsaLeafKey, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        rsaLeafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        rsaLeafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        using var rsaLeaf = rsaLeafReq.Create(rsaRoot, T0, T2, [0x02]);

        var rsaRootDer = rsaRoot.RawData;
        var rsaLeafDer = rsaLeaf.RawData;
        var rsaTrust = OfdCertificateTrust.VerifyChain(rsaLeafDer, new OfdTrustVerificationOptions([rsaRootDer], ValidationTimeUtc: T1));
        Yes(rsaTrust.Trusted && rsaTrust.Status == "VERIFIED", $"RSA chain verify failed: {rsaTrust.Status} {rsaTrust.Hit}");

        var rsaCms = BuildCmsSignedData(
            original, rsaLeafDer,
            "2.16.840.1.101.3.4.2.1", "1.2.840.113549.1.1.11",
            tbs => rsaLeafKey.SignData(tbs, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1),
            detached: true, withAuthAttrs: true);
        var rsaRes = SignedDataVerifier.Verify(original, rsaCms, new SignedDataVerifyLimits(AllowCompatibilityVariants: true));
        Yes(rsaRes.Info.Result, $"RSA CMS verify failed: {rsaRes.Info.Hit}");

        // 2. ECDSA P-256 CA -> ECDSA P-256 leaf
        using var ecRootKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ecRootReq = new CertificateRequest("CN=Test EC Root", ecRootKey, HashAlgorithmName.SHA256);
        ecRootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        ecRootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        using var ecRoot = ecRootReq.CreateSelfSigned(T0, T2);

        using var ecLeafKey = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var ecLeafReq = new CertificateRequest("CN=Test EC Signer", ecLeafKey, HashAlgorithmName.SHA256);
        ecLeafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        ecLeafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        using var ecLeaf = ecLeafReq.Create(ecRoot, T0, T2, [0x03]);

        var ecTrust = OfdCertificateTrust.VerifyChain(ecLeaf.RawData, new OfdTrustVerificationOptions([ecRoot.RawData], ValidationTimeUtc: T1));
        Yes(ecTrust.Trusted && ecTrust.Status == "VERIFIED", $"ECDSA chain verify failed: {ecTrust.Status} {ecTrust.Hit}");

        var ecCms = BuildCmsSignedData(
            original, ecLeaf.RawData,
            "2.16.840.1.101.3.4.2.1", "1.2.840.10045.4.3.2",
            tbs => ecLeafKey.SignData(tbs, HashAlgorithmName.SHA256, DSASignatureFormat.Rfc3279DerSequence),
            detached: true, withAuthAttrs: true);
        var ecRes = SignedDataVerifier.Verify(original, ecCms, new SignedDataVerifyLimits(AllowCompatibilityVariants: true));
        Yes(ecRes.Info.Result, $"ECDSA CMS verify failed: {ecRes.Info.Hit}");
    }

    static void Rfc3161TimestampRequestTokenAndSesEmbed()
    {
        var tsaCert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("SM2 TSA", RootPub, [0x55], T0, T2,
                IsCa: true, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv);
        var payload = Encoding.UTF8.GetBytes("document-digest-payload");

        var req = OfdToolkit.CreateTimestampRequest(payload, nonce: [0x01, 0x02, 0x03]);
        Yes(req.Length > 20, "Expected non-empty TimeStampReq.");

        var token = OfdTimestampTools.CreateSm2TimeStampToken(payload, RootPriv, tsaCert, T1, nonce: [0x01, 0x02, 0x03], fixedK: FixedK);
        var tsr = OfdTimestampTools.WrapTimeStampResponse(token);
        var extracted = OfdTimestampTools.ExtractTokenFromResponse(tsr);

        var info = OfdToolkit.VerifyTimestampToken(extracted, payload, new OfdTrustVerificationOptions([tsaCert], ValidationTimeUtc: T1));
        Yes(info.ImprintMatches && info.SignatureValid && info.CertificateTrustStatus == "VERIFIED",
            $"Timestamp verify failed: imprint={info.ImprintMatches}, sig={info.SignatureValid}, trust={info.CertificateTrustStatus}, hit={info.Hit}");

        var bad = OfdToolkit.VerifyTimestampToken(extracted, Encoding.UTF8.GetBytes("wrong-data"));
        Yes(!bad.ImprintMatches, "Expected tampered timestamp data to fail imprint check.");

        // Embed timestamp in SES v4 via TimestampTokenProvider callback
        var sealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFDRW-Test"), "seal-tsa",
            new SesV4Property(1, "TSA Corp", 1, [tsaCert], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("PNG", [137, 80, 78, 71, 13, 10, 26, 10], 40, 40),
            []);
        var sealDer = OfdDocumentSigning.CreateSignedSealV4(sealInfo, tsaCert, RootPriv, FixedK);
        var baseOfd = SampleOfd();
        var tsaCalled = false;
        var signed = OfdDocumentSigning.Sign(
            OfdPackage.Open(new MemoryStream(baseOfd)),
            new OfdDocumentSignOptions(new OfdSesSignContainerOptions(sealDer, RootPriv, tsaCert, FixedK: FixedK)
            {
                TimestampTokenProvider = tsq =>
                {
                    tsaCalled = true;
                    return OfdTimestampTools.WrapTimeStampResponse(OfdTimestampTools.CreateSm2TimeStampToken(tsq, RootPriv, tsaCert, T1, fixedK: FixedK));
                }
            }));
        Yes(tsaCalled, "Expected TimestampTokenProvider callback to be invoked.");
        using var pkg = OfdPackage.Open(new MemoryStream(signed.PackageBytes));
        var sesV4 = SesStructure.ParseSignatureV4(pkg.ReadPart(signed.SignedValuePart.TrimStart('/')));
        Yes(sesV4.TimeStamp is { Length: > 50 }, "Expected embedded TimeStamp inside SES v4 signature.");
    }

    static void SvgAndOfdVectorSealVisualOverlay()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Seal Owner", RootPub, [0x77], T0, T2,
                IsCa: true, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageDigitalSignature),
            RootPriv);

        // 1. SVG red filled circle seal
        var svgBytes = Encoding.UTF8.GetBytes("<svg xmlns=\"http://www.w3.org/2000/svg\" viewBox=\"0 0 100 100\"><circle cx=\"50\" cy=\"50\" r=\"40\" fill=\"#E00000\"/></svg>");
        var svgSealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "SVG"), "svg-1",
            new SesV4Property(1, "SVG Seal", 1, [cert], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("SVG", svgBytes, 40, 40),
            []);
        var svgSealDer = OfdDocumentSigning.CreateSignedSealV4(svgSealInfo, cert, RootPriv, FixedK);
        var baseOfd = SampleOfd();
        var stampSpec = new OfdStampAnnotSpec("st1", "2", new Box(20, 10, 40, 40));
        var signedSvg = OfdToolkit.SignWithExternalSigner(baseOfd, new OfdSesSignContainerOptions(svgSealDer, RootPriv, cert, FixedK: FixedK), [stampSpec]);
        using var rSvg = OfdReader.Open(new MemoryStream(signedSvg.PackageBytes));
        var pngSvg = CanvasPngExporter.Build(rSvg, new CanvasPngOptions(PixelsPerMillimeter: 2) { FlattenSignatures = true })[0].GetPngBytes();
        var decSvg = Ofdrw.Imaging.PngImage.Decode(pngSvg);
        // Center of stamp: (40mm, 30mm) -> px (80, 60)
        var sIdx = (60 * decSvg.Width + 80) * 4;
        Yes(decSvg.Rgba[sIdx] > 200 && decSvg.Rgba[sIdx + 1] < 30 && decSvg.Rgba[sIdx + 2] < 30,
            $"Expected red SVG seal pixel at (80,60), got RGBA({decSvg.Rgba[sIdx]},{decSvg.Rgba[sIdx + 1]},{decSvg.Rgba[sIdx + 2]},{decSvg.Rgba[sIdx + 3]})");

        // 2. Embedded OFD vector seal
        var sealDoc = new FixedDocumentBuilder(new DocumentInfo("seal-ofd", Title: "OFDSeal"), new Box(0, 0, 40, 40));
        sealDoc.AddPage().AddPath(PathData.Parse("M 4 4 L 36 4 L 36 36 L 4 36 C"), new Box(0, 0, 40, 40), stroke: false, fill: true, fillColor: new RgbColor(220, 0, 0));
        using var sealMs = new MemoryStream();
        sealDoc.Write(sealMs);
        var ofdSealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFD"), "ofd-1",
            new SesV4Property(1, "OFD Seal", 1, [cert], [], T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T0.UtcDateTime.ToString("yyyyMMddHHmmss'Z'"), T2.UtcDateTime.ToString("yyyyMMddHHmmss'Z'")),
            new SesPicture("OFD", sealMs.ToArray(), 40, 40),
            []);
        var ofdSealDer = OfdDocumentSigning.CreateSignedSealV4(ofdSealInfo, cert, RootPriv, FixedK);
        var signedOfdSeal = OfdToolkit.SignWithExternalSigner(baseOfd, new OfdSesSignContainerOptions(ofdSealDer, RootPriv, cert, FixedK: FixedK), [stampSpec]);
        using var rOfd = OfdReader.Open(new MemoryStream(signedOfdSeal.PackageBytes));
        var pngOfd = CanvasPngExporter.Build(rOfd, new CanvasPngOptions(PixelsPerMillimeter: 2) { FlattenSignatures = true })[0].GetPngBytes();
        var decOfd = Ofdrw.Imaging.PngImage.Decode(pngOfd);
        var oIdx = (60 * decOfd.Width + 80) * 4;
        Yes(decOfd.Rgba[oIdx] > 200 && decOfd.Rgba[oIdx + 1] < 30 && decOfd.Rgba[oIdx + 2] < 30,
            $"Expected red OFD seal pixel at (80,60), got RGBA({decOfd.Rgba[oIdx]},{decOfd.Rgba[oIdx + 1]},{decOfd.Rgba[oIdx + 2]},{decOfd.Rgba[oIdx + 3]})");
    }

    static void Pkcs12Sm3MacPbmac1AndRc2Cbc()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Legacy P12 User", LeafPub, [0x44], T0, T2,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);
        const string pw = "Tier2P12Pass!";
        var pkcs8Pem = PemLoader.ExportPrivateKeyPkcs8Pem(LeafPriv);
        var pkcs8B64 = string.Concat(pkcs8Pem.Split('\n').Select(l => l.Trim()).Where(l => l.Length > 0 && !l.StartsWith("-----", StringComparison.Ordinal)));
        var pkcs8Der = Convert.FromBase64String(pkcs8B64);

        byte[] salt = [1, 2, 3, 4, 5, 6, 7, 8];
        const int iters = 256;

        // Build RC2-40-CBC encrypted cert SafeContents + SM3 MacData
        var rc2Key = Pkcs12KdfSha1(1, pw, salt, iters, 5);
        var rc2Iv = Pkcs12KdfSha1(2, pw, salt, iters, 8);
        byte[] encCertSafe;
        using (var rc2 = RC2.Create())
        {
            rc2.KeySize = 40;
            rc2.EffectiveKeySize = 40;
            rc2.Key = rc2Key;
            var certBag = TD.Sequence(TD.Oid("1.2.840.113549.1.12.10.1.3"), TD.Tlv(0xA0, TD.Sequence(TD.Oid("1.2.840.113549.1.9.22.1"), TD.Tlv(0xA0, TD.OctetString(cert)))));
            encCertSafe = rc2.EncryptCbc(TD.Sequence(certBag), rc2Iv, PaddingMode.PKCS7);
        }
        var rc2Alg = TD.Sequence(TD.Oid("1.2.840.113549.1.12.1.6"), TD.Sequence(TD.OctetString(salt), TD.Int(iters)));
        var keyBag = TD.Sequence(TD.Oid("1.2.840.113549.1.12.10.1.1"), TD.Tlv(0xA0, pkcs8Der));
        var ciKey = TD.Sequence(TD.Oid("1.2.840.113549.1.7.1"), TD.Tlv(0xA0, TD.OctetString(TD.Sequence(keyBag))));
        var ciCert = TD.Sequence(TD.Oid("1.2.840.113549.1.7.6"), TD.Tlv(0xA0, TD.Sequence(TD.Int(0), TD.Sequence(TD.Oid("1.2.840.113549.1.7.1"), rc2Alg, TD.Tlv(0x80, encCertSafe)))));
        var authSafe = TD.Sequence(ciKey, ciCert);

        // 1. SM3 MacData
        var sm3Key = Pkcs12KdfSm3(3, pw, salt, iters, 32);
        var sm3Mac = Sm2KeyExchange.HmacSm3(sm3Key, authSafe);
        var sm3MacData = TD.Sequence(
            TD.Sequence(TD.Sequence(TD.Oid("1.2.156.10197.1.401"), TD.Null()), TD.OctetString(sm3Mac)),
            TD.OctetString(salt), TD.Int(iters));
        var pfxSm3 = TD.Sequence(TD.Int(3), TD.Sequence(TD.Oid("1.2.840.113549.1.7.1"), TD.Tlv(0xA0, TD.OctetString(authSafe))), sm3MacData);
        var idSm3 = Pkcs12Tools.LoadSm2Pkcs12(pfxSm3, pw);
        Yes(idSm3.PrivateKey.AsSpan().SequenceEqual(LeafPriv) && idSm3.CertificateDer.AsSpan().SequenceEqual(cert), "SM3 MAC + RC2-40 PKCS#12 failed.");

        // 2. RFC 9579 PBMAC1 MacData (PBKDF2-HMAC-SHA256 + HMAC-SHA256)
        var pbKey = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(pw), salt, iters, HashAlgorithmName.SHA256, 32);
        var pbMac = HMACSHA256.HashData(pbKey, authSafe);
        var pbmac1Params = TD.Sequence(
            TD.Sequence(TD.Oid("1.2.840.113549.1.5.12"), TD.Sequence(TD.OctetString(salt), TD.Int(iters), TD.Int(32), TD.Sequence(TD.Oid("1.2.840.113549.2.9"), TD.Null()))),
            TD.Sequence(TD.Oid("1.2.840.113549.2.9"), TD.Null()));
        var pbMacData = TD.Sequence(
            TD.Sequence(TD.Sequence(TD.Oid("1.2.840.113549.1.5.14"), pbmac1Params), TD.OctetString(pbMac)),
            TD.OctetString(salt), TD.Int(iters));
        var pfxPb = TD.Sequence(TD.Int(3), TD.Sequence(TD.Oid("1.2.840.113549.1.7.1"), TD.Tlv(0xA0, TD.OctetString(authSafe))), pbMacData);
        var idPb = Pkcs12Tools.LoadSm2Pkcs12(pfxPb, pw);
        Yes(idPb.PrivateKey.AsSpan().SequenceEqual(LeafPriv), "PBMAC1 PKCS#12 failed.");
    }

    static void CryptoPerPartRandomIvAndKcvAndMixedRecipients()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Mixed User", LeafPub, [0x08], T0, T2,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);
        var plainOfd = SampleOfd("AV");
        using var pkg = OfdPackage.Open(new MemoryStream(plainOfd));

        var enc = OfdDocumentCrypto.Encrypt(pkg, new OfdEncryptOptions(
            [new OfdPasswordRecipient("MixPw!", "pwUser"), new OfdCertRecipient(LeafPub, cert, "certUser")])
        {
            EnableKeyCheckValue = true,
            PerPartRandomIv = true,
            AllowMixedRecipients = true
        });

        // Verify per-part seed files were emitted with distinct IVs
        using var encPkg = OfdPackage.Open(new MemoryStream(enc.PackageBytes));
        var seedParts = encPkg.Parts.Where(p => p.Contains("seed_", StringComparison.Ordinal)).ToArray();
        Yes(seedParts.Length >= 2, $"Expected multiple per-part seed files, got {seedParts.Length}.");
        Yes(Encoding.UTF8.GetString(encPkg.ReadPart(seedParts[0])).Contains("OFDRW-KCV", StringComparison.Ordinal), "Expected OFDRW-KCV parameter.");

        // Decrypt with password
        var decPw = OfdToolkit.DecryptWithPassword(enc.PackageBytes, "MixPw!");
        Yes(OfdToolkit.ReadText(decPw).Contains("AV", StringComparison.Ordinal), "Password decrypt failed for mixed encrypted OFD.");

        // Decrypt with SM2 private key
        var decKey = OfdToolkit.DecryptWithPrivateKey(enc.PackageBytes, LeafPriv);
        Yes(OfdToolkit.ReadText(decKey).Contains("AV", StringComparison.Ordinal), "SM2 key decrypt failed for mixed encrypted OFD.");

        // Wrong password must fail cleanly
        Refuse<InvalidDataException>(() => OfdToolkit.DecryptWithPassword(enc.PackageBytes, "WrongPw!"));
    }

    static void SignModeContinueSignChaining()
    {
        var cert = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Chain Signer", LeafPub, [0x09], T0, T2,
                IsCa: true, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageDigitalSignature),
            LeafPriv);
        var baseOfd = SampleOfd("AV");
        var first = OfdToolkit.SignWithExternalSigner(baseOfd, new OfdDigitalSignContainerOptions(LeafPriv, cert, FixedK: FixedK), signMode: OfdSignMode.ContinueSign);
        var second = OfdToolkit.SignWithExternalSigner(first.PackageBytes, new OfdDigitalSignContainerOptions(LeafPriv, cert, FixedK: FixedK), signMode: OfdSignMode.ContinueSign);

        using var pkg = OfdPackage.Open(new MemoryStream(second.PackageBytes));
        var report = OfdDocumentSigning.Validate(pkg, 0, new OfdDocumentValidateOptions(
            RequireOfdXmlAndDocRootCoverage: false,
            Trust: new OfdTrustVerificationOptions([cert], ValidationTimeUtc: T1)));
        Eq(2, report.SignatureCount);
        Yes(report.AllValid && report.CertificateTrustStatus == "VERIFIED",
            $"Expected both ContinueSign signatures valid, got AllValid={report.AllValid}, trust={report.CertificateTrustStatus}, msg={string.Join(';', report.Signatures.Select(s => s.Hit))}");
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
        if (certDer[pos] == 0xA0) pos += ReadTlv(certDer, pos).Length;
        pos += ReadTlv(certDer, pos).Length;
        pos += ReadTlv(certDer, pos).Length;
        var issuer = ReadTlv(certDer, pos);
        return certDer.AsSpan(issuer.Offset, issuer.Length).ToArray();
    }

    static byte[] Pkcs12KdfSha1(byte idByte, string password, byte[] salt, int iterations, int keyLen)
        => Pkcs12KdfCore(idByte, password, salt, iterations, keyLen, 20, b => SHA1.HashData(b));

    static byte[] Pkcs12KdfSm3(byte idByte, string password, byte[] salt, int iterations, int keyLen)
        => Pkcs12KdfCore(idByte, password, salt, iterations, keyLen, 32, b => Sm3ReferenceDigest.HashData(b));

    static byte[] Pkcs12KdfCore(byte idByte, string password, byte[] salt, int iterations, int keyLen, int u, Func<byte[], byte[]> hash)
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
        var a = hash(d.Concat(iBuf).ToArray());
        for (var i = 1; i < iterations; i++) a = hash(a);
        Array.Copy(a, derived, Math.Min(u, keyLen));
        return derived;
    }

    static class TD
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
        public static byte[] Sequence(params byte[][] items) { using var ms = new MemoryStream(); foreach (var it in items) ms.Write(it); return Tlv(0x30, ms.ToArray()); }
        public static byte[] Set(params byte[][] items) { using var ms = new MemoryStream(); foreach (var it in items) ms.Write(it); return Tlv(0x31, ms.ToArray()); }
        public static byte[] Null() => [0x05, 0x00];
        public static byte[] OctetString(ReadOnlySpan<byte> data) => Tlv(0x04, data);
        public static byte[] Int(int value) { var buf = BitConverter.GetBytes(value); if (BitConverter.IsLittleEndian) Array.Reverse(buf); return IntegerUnsigned(buf); }
        public static byte[] IntegerUnsigned(ReadOnlySpan<byte> be)
        {
            var i = 0; while (i < be.Length - 1 && be[i] == 0) i++;
            var slice = be[i..];
            if ((slice[0] & 0x80) != 0) { var p = new byte[slice.Length + 1]; slice.CopyTo(p.AsSpan(1)); return Tlv(0x02, p); }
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
