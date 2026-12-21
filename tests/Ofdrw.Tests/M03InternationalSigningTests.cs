using System.IO.Compression;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Net;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Writer;

internal static class M03InternationalSigningTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("M03: RSA PKCS#1 v1.5 and PSS (SHA-256/384/512) CMS signing, trust chain, tamper, and expiry checks", RsaPkcs1AndPssSignAndVerify),
        ("M03: ECDSA P-256/P-384/P-521 CMS signing, trust chain, and tamper checks", EcdsaCurvesSignAndVerify),
        ("M03: International PKCS#12 and PEM (plain and encrypted) loading and signing", Pkcs12AndPemLoading),
        ("M03: External CMS callback container (HSM-style) signs RSA-PSS and ECDSA without exposing keys", ExternalCmsCallbackHsmStyle),
        ("M03: Hybrid SM2 + RSA-PSS + ECDSA chained ContinueSign validates cleanly with combined trust roots", HybridGmAndInternationalContinueSign)
    ];

    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2026, 12, 21, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2030, 1, 1, 0, 0, 0, TimeSpan.Zero);

    static readonly byte[] Sm2RootPriv = Convert.FromHexString("1111111111111111111111111111111111111111111111111111111111111111");
    static readonly byte[] Sm2RootPub = Sm2Signature.DerivePublicKey(Sm2RootPriv);
    static readonly byte[] Sm2LeafPriv = Convert.FromHexString("3333333333333333333333333333333333333333333333333333333333333333");
    static readonly byte[] Sm2LeafPub = Sm2Signature.DerivePublicKey(Sm2LeafPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");

    static void Yes(bool ok, string msg) { if (!ok) throw new Exception(msg); }
    static void Eq<T>(T expected, T actual) { if (!EqualityComparer<T>.Default.Equals(expected, actual)) throw new Exception($"Expected '{expected}'; actual '{actual}'"); }

    static byte[] BuildSampleOfd()
    {
        var fontBytes = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "Fixtures/Composition/overlap-wide.ttf"));
        var doc = new FixedDocumentBuilder();
        var fid = doc.AddEmbeddedFont("Wide", fontBytes);
        var page = doc.AddPage(new Box(0, 0, 210, 297));
        page.AddText("M03 CMS TEST", new Box(20, 20, 100, 12), fid, 5);
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static byte[] TamperFirstPageContent(byte[] ofdBytes)
    {
        using var input = new MemoryStream(ofdBytes, writable: false);
        using var src = new ZipArchive(input, ZipArchiveMode.Read, leaveOpen: false);
        using var output = new MemoryStream();
        using (var dst = new ZipArchive(output, ZipArchiveMode.Create, leaveOpen: true))
        {
            foreach (var entry in src.Entries)
            {
                var target = dst.CreateEntry(entry.FullName, CompressionLevel.Optimal);
                using var es = entry.Open();
                using var ts = target.Open();
                if (entry.FullName.EndsWith("Page_0/Content.xml", StringComparison.Ordinal))
                {
                    using var sr = new StreamReader(es, Encoding.UTF8);
                    var xml = sr.ReadToEnd().Replace("M03 CMS TEST", "M03 TAMPERED", StringComparison.Ordinal);
                    var bytes = Encoding.UTF8.GetBytes(xml);
                    ts.Write(bytes);
                }
                else
                {
                    es.CopyTo(ts);
                }
            }
        }
        return output.ToArray();
    }

    static (RSA RootKey, X509Certificate2 RootCert, RSA LeafKey, X509Certificate2 LeafCert) CreateRsaChain(RSASignaturePadding? certPadding = null)
    {
        var pad = certPadding ?? RSASignaturePadding.Pkcs1;
        var rootKey = RSA.Create(2048);
        var rootReq = new CertificateRequest("CN=M03 RSA Root CA", rootKey, HashAlgorithmName.SHA256, pad);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 1, true));
        rootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        var rootCert = rootReq.CreateSelfSigned(T0, T2);

        var leafKey = RSA.Create(2048);
        var leafReq = new CertificateRequest("CN=M03 RSA Signer", leafKey, HashAlgorithmName.SHA256, pad);
        leafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        var leafPublic = leafReq.Create(rootCert, T0, T2, [0x01, 0x02, 0x03]);
        var leafWithKey = leafPublic.CopyWithPrivateKey(leafKey);
        leafPublic.Dispose();
        return (rootKey, rootCert, leafKey, leafWithKey);
    }

    static (ECDsa RootKey, X509Certificate2 RootCert, ECDsa LeafKey, X509Certificate2 LeafCert) CreateEcdsaChain(ECCurve curve, HashAlgorithmName certHash, string cn)
    {
        var rootKey = ECDsa.Create(curve);
        var rootReq = new CertificateRequest($"CN={cn} Root CA", rootKey, certHash);
        rootReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, true, 1, true));
        rootReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.KeyCertSign | X509KeyUsageFlags.CrlSign, true));
        var rootCert = rootReq.CreateSelfSigned(T0, T2);

        var leafKey = ECDsa.Create(curve);
        var leafReq = new CertificateRequest($"CN={cn} Signer", leafKey, certHash);
        leafReq.CertificateExtensions.Add(new X509BasicConstraintsExtension(false, false, 0, true));
        leafReq.CertificateExtensions.Add(new X509KeyUsageExtension(X509KeyUsageFlags.DigitalSignature, true));
        var leafPublic = leafReq.Create(rootCert, T0, T2, [0x04, 0x05, 0x06]);
        var leafWithKey = leafPublic.CopyWithPrivateKey(leafKey);
        leafPublic.Dispose();
        return (rootKey, rootCert, leafKey, leafWithKey);
    }

    static void RsaPkcs1AndPssSignAndVerify()
    {
        var ofd = BuildSampleOfd();
        var (rootKey, rootCert, leafKey, leafCert) = CreateRsaChain(RSASignaturePadding.Pkcs1);
        using (rootKey) using (rootCert) using (leafKey) using (leafCert)
        {
            var trust = new OfdTrustVerificationOptions([rootCert.RawData], ValidationTimeUtc: T1);
            var combos = new (OfdCmsHashAlgorithm Hash, OfdRsaSignaturePaddingMode Pad, string Kind)[]
            {
                (OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pkcs1, "CMS-RSA"),
                (OfdCmsHashAlgorithm.Sha384, OfdRsaSignaturePaddingMode.Pkcs1, "CMS-RSA"),
                (OfdCmsHashAlgorithm.Sha512, OfdRsaSignaturePaddingMode.Pkcs1, "CMS-RSA"),
                (OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pss, "CMS-RSA-PSS"),
                (OfdCmsHashAlgorithm.Sha384, OfdRsaSignaturePaddingMode.Pss, "CMS-RSA-PSS")
            };

            foreach (var (hash, pad, expectedKind) in combos)
            {
                var res = OfdToolkit.SignWithRsa(ofd, leafKey, leafCert.RawData, hash, pad);
                Eq(expectedKind, res.ContainerKind);

                var report = OfdToolkit.ValidateSignatures(res.PackageBytes, trust);
                Yes(report.AllValid, $"Expected valid RSA {hash}/{pad}, got: {report.Signatures[0].Hit}");
                Eq("VERIFIED", report.CertificateTrustStatus);
                Eq(expectedKind, report.Signatures[0].ContainerKind);

                var seals = OfdToolkit.GetSeals(res.PackageBytes);
                Eq(1, seals.Count);
                Eq(expectedKind, seals[0].ContainerKind);
                Yes(seals[0].SignerSubject?.Contains("M03 RSA Signer", StringComparison.Ordinal) == true, "Expected RSA signer subject.");

                // Tampering must fail reference digest validation
                var tampered = TamperFirstPageContent(res.PackageBytes);
                var badReport = OfdToolkit.ValidateSignatures(tampered, trust);
                Yes(!badReport.AllValid, $"Expected tampered RSA {hash}/{pad} to fail.");

                // Expired certificate validation time must fail trust verification
                var expiredTrust = new OfdTrustVerificationOptions([rootCert.RawData], ValidationTimeUtc: T2.AddDays(30));
                var expReport = OfdToolkit.ValidateSignatures(res.PackageBytes, expiredTrust);
                Yes(!expReport.AllValid, $"Expected expired trust validation to fail for RSA {hash}/{pad}.");
                Eq("EXPIRED", expReport.CertificateTrustStatus);
            }
        }
    }

    static void EcdsaCurvesSignAndVerify()
    {
        var ofd = BuildSampleOfd();
        var curves = new (ECCurve Curve, OfdCmsHashAlgorithm Hash, HashAlgorithmName CertHash, string Label)[]
        {
            (ECCurve.NamedCurves.nistP256, OfdCmsHashAlgorithm.Sha256, HashAlgorithmName.SHA256, "P256"),
            (ECCurve.NamedCurves.nistP384, OfdCmsHashAlgorithm.Sha384, HashAlgorithmName.SHA384, "P384"),
            (ECCurve.NamedCurves.nistP521, OfdCmsHashAlgorithm.Sha512, HashAlgorithmName.SHA512, "P521")
        };

        foreach (var (curve, hash, certHash, label) in curves)
        {
            var (rootKey, rootCert, leafKey, leafCert) = CreateEcdsaChain(curve, certHash, $"M03 ECDSA {label}");
            using (rootKey) using (rootCert) using (leafKey) using (leafCert)
            {
                var trust = new OfdTrustVerificationOptions([rootCert.RawData], ValidationTimeUtc: T1);
                var res = OfdToolkit.SignWithEcdsa(ofd, leafKey, leafCert.RawData, hash);
                Eq("CMS-ECDSA", res.ContainerKind);

                var report = OfdToolkit.ValidateSignatures(res.PackageBytes, trust);
                Yes(report.AllValid, $"Expected valid ECDSA {label}, got: {report.Signatures[0].Hit}");
                Eq("VERIFIED", report.CertificateTrustStatus);
                Eq("CMS-ECDSA", report.Signatures[0].ContainerKind);

                var seals = OfdToolkit.GetSeals(res.PackageBytes);
                Eq(1, seals.Count);
                Eq("CMS-ECDSA", seals[0].ContainerKind);

                var tampered = TamperFirstPageContent(res.PackageBytes);
                Yes(!OfdToolkit.ValidateSignatures(tampered, trust).AllValid, $"Expected tampered ECDSA {label} to fail.");
            }
        }
    }

    static void Pkcs12AndPemLoading()
    {
        var ofd = BuildSampleOfd();
        var (rsaRootKey, rsaRootCert, rsaLeafKey, rsaLeafCert) = CreateRsaChain();
        var (ecRootKey, ecRootCert, ecLeafKey, ecLeafCert) = CreateEcdsaChain(ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256, "M03 PFX EC");
        using (rsaRootKey) using (rsaRootCert) using (rsaLeafKey) using (rsaLeafCert)
        using (ecRootKey) using (ecRootCert) using (ecLeafKey) using (ecLeafCert)
        {
            // RSA PKCS#12
            var rsaPfx = rsaLeafCert.Export(X509ContentType.Pfx, "pass123");
            var rsaTrust = new OfdTrustVerificationOptions([rsaRootCert.RawData], ValidationTimeUtc: T1);
            var rsaPfxRes = OfdToolkit.SignWithInternationalPkcs12(ofd, rsaPfx, "pass123", OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pss);
            Eq("CMS-RSA-PSS", rsaPfxRes.ContainerKind);
            var rsaPfxRep = OfdToolkit.ValidateSignatures(rsaPfxRes.PackageBytes, rsaTrust);
            Yes(rsaPfxRep.AllValid && rsaPfxRep.CertificateTrustStatus == "VERIFIED", "Expected valid RSA PFX signature.");

            // ECDSA PKCS#12
            var ecPfx = ecLeafCert.Export(X509ContentType.Pfx, "ecpass");
            var ecTrust = new OfdTrustVerificationOptions([ecRootCert.RawData], ValidationTimeUtc: T1);
            var ecPfxRes = OfdToolkit.SignWithInternationalPkcs12(ofd, ecPfx, "ecpass", OfdCmsHashAlgorithm.Sha256);
            Eq("CMS-ECDSA", ecPfxRes.ContainerKind);
            var ecPfxRep = OfdToolkit.ValidateSignatures(ecPfxRes.PackageBytes, ecTrust);
            Yes(ecPfxRep.AllValid && ecPfxRep.CertificateTrustStatus == "VERIFIED", "Expected valid ECDSA PFX signature.");

            // Plain PEM (RSA) & Encrypted PKCS#8 PEM (ECDSA)
            var rsaKeyPem = rsaLeafKey.ExportPkcs8PrivateKeyPem();
            var rsaCertPem = rsaLeafCert.ExportCertificatePem() + "\n" + rsaRootCert.ExportCertificatePem();
            var rsaPemRes = OfdToolkit.SignWithInternationalPem(ofd, rsaKeyPem, rsaCertPem, OfdCmsHashAlgorithm.Sha384, OfdRsaSignaturePaddingMode.Pkcs1);
            var rsaPemRep = OfdToolkit.ValidateSignatures(rsaPemRes.PackageBytes, rsaTrust);
            Yes(rsaPemRep.AllValid && rsaPemRep.CertificateTrustStatus == "VERIFIED", "Expected valid RSA PEM signature.");

            var pbe = new PbeParameters(PbeEncryptionAlgorithm.Aes256Cbc, HashAlgorithmName.SHA256, 10000);
            var ecEncPem = ecLeafKey.ExportEncryptedPkcs8PrivateKeyPem("secret-pem", pbe);
            var ecCertPem = ecLeafCert.ExportCertificatePem();
            var ecPemRes = OfdToolkit.SignWithInternationalPem(ofd, ecEncPem, ecCertPem, OfdCmsHashAlgorithm.Sha256, privateKeyPassword: "secret-pem");
            var ecPemRep = OfdToolkit.ValidateSignatures(ecPemRes.PackageBytes, ecTrust);
            Yes(ecPemRep.AllValid && ecPemRep.CertificateTrustStatus == "VERIFIED", "Expected valid encrypted ECDSA PEM signature.");
        }
    }

    static void ExternalCmsCallbackHsmStyle()
    {
        var ofd = BuildSampleOfd();
        var (rsaRootKey, rsaRootCert, rsaLeafKey, rsaLeafCert) = CreateRsaChain();
        using (rsaRootKey) using (rsaRootCert) using (rsaLeafKey) using (rsaLeafCert)
        {
            var called = false;
            var trust = new OfdTrustVerificationOptions([rsaRootCert.RawData], ValidationTimeUtc: T1);
            var ext = new OfdExternalCmsSignContainerOptions(
                rsaLeafCert.RawData,
                attachedDigest =>
                {
                    called = true;
                    return rsaLeafKey.SignData(attachedDigest, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                },
                OfdInternationalSigning.RsaSignatureAlgorithmOid(OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pss),
                OfdCmsHashAlgorithm.Sha256);

            var res = OfdToolkit.SignWithExternalSigner(ofd, ext);
            Yes(called, "Expected external CMS signing callback to run.");
            var rep = OfdToolkit.ValidateSignatures(res.PackageBytes, trust);
            Yes(rep.AllValid && rep.CertificateTrustStatus == "VERIFIED", $"Expected valid external RSA-PSS CMS, got: {rep.Signatures[0].Hit}");

            // Tampered signature returned by callback must fail verification
            var badExt = ext with
            {
                SignAttachedDigest = attachedDigest =>
                {
                    var sig = rsaLeafKey.SignData(attachedDigest, HashAlgorithmName.SHA256, RSASignaturePadding.Pss);
                    sig[0] ^= 0xFF;
                    return sig;
                }
            };
            var badRes = OfdToolkit.SignWithExternalSigner(ofd, badExt);
            Yes(!OfdToolkit.ValidateSignatures(badRes.PackageBytes, trust).AllValid, "Expected tampered external CMS signature to fail.");
        }
    }

    static void HybridGmAndInternationalContinueSign()
    {
        var ofd = BuildSampleOfd();
        var sm2Root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("M03 SM2 Root CA", Sm2RootPub, [0x11], T0, T2, IsCa: true, PathLenConstraint: 1,
                KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            Sm2RootPriv, null, FixedK);
        var sm2Leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("M03 SM2 Signer", Sm2LeafPub, [0x12], T0, T2, IsCa: false,
                KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            Sm2RootPriv, sm2Root, FixedK);

        var (rsaRootKey, rsaRootCert, rsaLeafKey, rsaLeafCert) = CreateRsaChain();
        var (ecRootKey, ecRootCert, ecLeafKey, ecLeafCert) = CreateEcdsaChain(ECCurve.NamedCurves.nistP256, HashAlgorithmName.SHA256, "M03 Hybrid EC");
        using (rsaRootKey) using (rsaRootCert) using (rsaLeafKey) using (rsaLeafCert)
        using (ecRootKey) using (ecRootCert) using (ecLeafKey) using (ecLeafCert)
        {
            var s1 = OfdToolkit.SignWithExternalSigner(ofd, new OfdDigitalSignContainerOptions(Sm2LeafPriv, sm2Leaf, FixedK: FixedK), signMode: OfdSignMode.ContinueSign);
            var s2 = OfdToolkit.SignWithRsa(s1.PackageBytes, rsaLeafKey, rsaLeafCert.RawData, OfdCmsHashAlgorithm.Sha256, OfdRsaSignaturePaddingMode.Pss, signMode: OfdSignMode.ContinueSign);
            var s3 = OfdToolkit.SignWithEcdsa(s2.PackageBytes, ecLeafKey, ecLeafCert.RawData, OfdCmsHashAlgorithm.Sha256, signMode: OfdSignMode.ContinueSign);

            var combinedTrust = new OfdTrustVerificationOptions([sm2Root, rsaRootCert.RawData, ecRootCert.RawData], ValidationTimeUtc: T1);
            using var pkg = OfdPackage.Open(new MemoryStream(s3.PackageBytes, writable: false));
            var report = OfdDocumentSigning.Validate(pkg, 0, new OfdDocumentValidateOptions(
                RequireOfdXmlAndDocRootCoverage: false,
                Trust: combinedTrust,
                AllowCompatibilityVariants: true));

            Eq(3, report.SignatureCount);
            Yes(report.AllValid, "Expected all 3 hybrid signatures (SM2 + RSA-PSS + ECDSA) to pass.");
            Eq("VERIFIED", report.CertificateTrustStatus);

            var seals = OfdToolkit.GetSeals(s3.PackageBytes);
            Eq(3, seals.Count);
            Eq("GBT35275", seals[0].ContainerKind);
            Eq("CMS-RSA-PSS", seals[1].ContainerKind);
            Eq("CMS-ECDSA", seals[2].ContainerKind);
        }
    }
}
