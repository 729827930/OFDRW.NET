using System.Security.Cryptography;
using System.Text;
using Ofdrw.Core;
using Ofdrw.Packaging;
using Ofdrw.Tool;
using Ofdrw.Writer;
using static SesStructureTests;

internal static class OfdCertificateTrustTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("PEM loader round-trips PKCS#8, SEC1 short scalar, SPKI, multi-cert and CRL blocks", PemRoundTrip),
        ("X.509 certificate trust verifies 3-tier Root -> Intermediate -> Leaf SM2 chain deterministically", ThreeTierChainVerified),
        ("X.509 certificate trust checks self-signed anchor and returns NOT_VERIFIED without anchors", AnchorAndNotVerified),
        ("X.509 certificate trust enforces UTCTime and GeneralizedTime validity bounds", ValidityBounds),
        ("X.509 offline CRL revocation detects revoked certificates and tampered CRLs", OfflineCrlRevocation),
        ("X.509 CA constraints (BasicConstraints, pathLen, KeyUsage) and tampered signatures fail cleanly", CaConstraintsAndSignatures),
        ("OfdDocumentSigning Validate integrates real SM2 certificate chain, expiration and CRL trust", SigningIntegration),
        ("OfdIntegrityProtection Verify integrates real trust evaluation and PEM/CRL budgets refuse", IntegrityAndRefusals)
    ];

    static readonly byte[] RootPriv = Convert.FromHexString("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0");
    static readonly byte[] RootPub = Sm2Signature.DerivePublicKey(RootPriv);
    static readonly byte[] InterPriv = Convert.FromHexString("3945208f7b2144b13f36e38ac6d39f95889393692860b51a42fb81ef4df7c5b8");
    static readonly byte[] InterPub = Sm2Signature.DerivePublicKey(InterPriv);
    static readonly byte[] LeafPriv = Convert.FromHexString("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899");
    static readonly byte[] LeafPub = Sm2Signature.DerivePublicKey(LeafPriv);
    static readonly byte[] AltPriv = Convert.FromHexString("4b9c2d5ea0812233445566778899aabbccddeeff00112233445566778899aabb");
    static readonly byte[] AltPub = Sm2Signature.DerivePublicKey(AltPriv);
    static readonly byte[] FixedK = Convert.FromHexString("4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f");

    static readonly DateTimeOffset T0 = new(2026, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T1 = new(2026, 11, 17, 12, 0, 0, TimeSpan.Zero);
    static readonly DateTimeOffset T2 = new(2036, 1, 1, 0, 0, 0, TimeSpan.Zero);
    static readonly byte[] TinyPng = Convert.FromBase64String("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or ArgumentOutOfRangeException or InvalidOperationException or FormatException) { return; } throw new Exception("Expected bounded refusal."); }

    static byte[] CreateRoot(byte[]? k = null) =>
        OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic SM2 Root CA", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 1, KeyUsageBits: OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign),
            RootPriv, null, k);

    static byte[] CreateInter(byte[] rootDer, int? pathLen = 0, bool isCa = true, int? keyUsage = OfdCertificateTrust.KeyUsageKeyCertSign | OfdCertificateTrust.KeyUsageCrlSign) =>
        OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Synthetic SM2 Intermediate CA", InterPub, [0x02], T0, T2, IsCa: isCa, PathLenConstraint: pathLen, KeyUsageBits: keyUsage),
            RootPriv, rootDer);

    static byte[] CreateLeaf(byte[] issuerDer, byte[] issuerPriv, string cn = "Synthetic Leaf Signer", byte[]? serial = null) =>
        OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec(cn, LeafPub, serial ?? [0x03, 0x10], T0, T2, IsCa: false, KeyUsageBits: OfdCertificateTrust.KeyUsageDigitalSignature),
            issuerPriv, issuerDer);

    static byte[] CreateSampleOfd()
    {
        var doc = new FixedDocumentBuilder(new DocumentInfo("00000000000000000000000000000305", Title: "Trust Test", CreationDate: new DateOnly(2026, 11, 17)), new Box(0, 0, 120, 80));
        var font = doc.AddFont("Noto Sans CJK SC", "sans-serif");
        doc.AddPage().AddText("Trust Check", new Box(10, 10, 80, 12), font, 5, advances: Enumerable.Repeat(5d, 10).ToArray());
        using var ms = new MemoryStream();
        doc.Write(ms);
        return ms.ToArray();
    }

    static void PemRoundTrip()
    {
        var root = CreateRoot(FixedK);
        var inter = CreateInter(root);

        var certPem = PemLoader.ExportCertificatePem(root) + "\n" + PemLoader.ExportCertificatePem(inter);
        var loadedCerts = PemLoader.LoadCertificatesFromPem(certPem);
        Eq(2, loadedCerts.Count);
        Eq(true, loadedCerts[0].SequenceEqual(root));
        Eq(true, loadedCerts[1].SequenceEqual(inter));

        var privPem = PemLoader.ExportPrivateKeyPkcs8Pem(LeafPriv, LeafPub);
        var loadedPriv = PemLoader.LoadPrivateKeyFromPem(privPem);
        Eq("PKCS8", loadedPriv.Format);
        Eq(true, loadedPriv.PrivateKey.SequenceEqual(LeafPriv));
        Eq(true, loadedPriv.PublicKey != null && loadedPriv.PublicKey.SequenceEqual(LeafPub));

        // SEC1 EC PRIVATE KEY with a short scalar (leading zero trimmed in DER OCTET STRING)
        var shortScalar = new byte[31];
        shortScalar[^1] = 0x2A;
        var sec1Der = Seq(
            Tlv(0x02, [0x01]),
            Tlv(0x04, shortScalar),
            Tlv(0xA0, Oid(PemLoader.Sm2CurveOid)));
        var sec1Pem = PemEncoding.WriteString("EC PRIVATE KEY", sec1Der);
        var parsedSec1 = PemLoader.LoadPrivateKeyFromPem(sec1Pem);
        Eq("SEC1", parsedSec1.Format);
        Eq(32, parsedSec1.PrivateKey.Length);
        Eq((byte)0, parsedSec1.PrivateKey[0]);
        Eq((byte)0x2A, parsedSec1.PrivateKey[^1]);

        var pubPem = PemLoader.ExportPublicKeyPem(LeafPub);
        Eq(true, PemLoader.LoadPublicKeyFromPem(pubPem).SequenceEqual(LeafPub));

        var crlDer = OfdCertificateTrust.CreateSignedCrl(root, [], RootPriv, T0, T2, FixedK);
        var crlPem = PemLoader.ExportCrlPem(crlDer);
        var loadedCrl = PemLoader.LoadCrlsFromPem(crlPem);
        Eq(1, loadedCrl.Count);
        Eq(true, loadedCrl[0].SequenceEqual(crlDer));
    }

    static void ThreeTierChainVerified()
    {
        var r1 = CreateRoot(FixedK);
        var r2 = CreateRoot(FixedK);
        Eq(true, r1.SequenceEqual(r2));

        var inter = CreateInter(r1);
        var leaf = CreateLeaf(inter, InterPriv);

        var rep = OfdCertificateTrust.VerifyChain(
            leaf,
            new OfdTrustVerificationOptions([r1], [inter], ValidationTimeUtc: T1));

        Eq("VERIFIED", rep.Status);
        Eq(true, rep.Trusted);
        Eq("CN=Synthetic SM2 Root CA", rep.TrustAnchorSubject);
        Eq(3, rep.ChainSubjects.Count);
        Eq("CN=Synthetic Leaf Signer", rep.ChainSubjects[0]);
        Eq("CN=Synthetic SM2 Intermediate CA", rep.ChainSubjects[1]);
        Eq("CN=Synthetic SM2 Root CA", rep.ChainSubjects[2]);
    }

    static void AnchorAndNotVerified()
    {
        var root = CreateRoot();
        var untrusted = OfdCertificateTrust.VerifyChain(root, null);
        Eq("NOT_VERIFIED", untrusted.Status);
        Eq(false, untrusted.Trusted);

        var trustedSelf = OfdCertificateTrust.VerifyChain(root, new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1));
        Eq("VERIFIED", trustedSelf.Status);
        Eq(true, trustedSelf.Trusted);

        // Unrelated root returns UNTRUSTED
        var altRoot = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Other Root CA", AltPub, [0x79], T0, T2, IsCa: true), AltPriv);
        var wrongAnchor = OfdCertificateTrust.VerifyChain(root, new OfdTrustVerificationOptions([altRoot], ValidationTimeUtc: T1));
        Eq("UNTRUSTED", wrongAnchor.Status);
        Eq(false, wrongAnchor.Trusted);
    }

    static void ValidityBounds()
    {
        var root = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Long Root CA", RootPub, [0x01], T0, new DateTimeOffset(2055, 6, 1, 0, 0, 0, TimeSpan.Zero), IsCa: true),
            RootPriv);
        var parsedRoot = X509Structure.ParseCertificate(root);
        Eq("generalTime", parsedRoot.Tbs.Validity.NotAfterKind);

        var leaf = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Short Leaf", LeafPub, [0x05], new DateTimeOffset(2026, 5, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2026, 6, 1, 0, 0, 0, TimeSpan.Zero)),
            RootPriv, root);

        var early = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: new DateTimeOffset(2026, 4, 1, 0, 0, 0, TimeSpan.Zero)));
        Eq("NOT_YET_VALID", early.Status);
        Eq(false, early.Trusted);

        var ok = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: new DateTimeOffset(2026, 5, 15, 0, 0, 0, TimeSpan.Zero)));
        Eq("VERIFIED", ok.Status);

        var expired = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: new DateTimeOffset(2026, 7, 1, 0, 0, 0, TimeSpan.Zero)));
        Eq("EXPIRED", expired.Status);
        Eq(false, expired.Trusted);
    }

    static void OfflineCrlRevocation()
    {
        var root = CreateRoot();
        var leaf = CreateLeaf(root, RootPriv, serial: [0x22, 0x33]);
        var revDate = new DateTimeOffset(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);
        var crl = OfdCertificateTrust.CreateSignedCrl(root, [new OfdRevokedEntrySpec([0x22, 0x33], revDate)], RootPriv, T0, T2);

        var parsedCrl = OfdCertificateTrust.ParseCrl(crl);
        Eq(2, parsedCrl.Version);
        Eq(1, parsedCrl.RevokedCertificates.Count);

        // Before revocation date -> VERIFIED
        var beforeRev = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], Crls: [crl], ValidationTimeUtc: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero)));
        Eq("VERIFIED", beforeRev.Status);

        // At/after revocation date -> REVOKED
        var afterRev = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], Crls: [crl], ValidationTimeUtc: T1));
        Eq("REVOKED", afterRev.Status);
        Eq(false, afterRev.Trusted);

        // Tampered CRL signature fails cleanly
        var badCrl = (byte[])crl.Clone();
        badCrl[^1] ^= 0x01;
        var crlErr = OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], Crls: [badCrl], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", crlErr.Status);
        Eq(false, crlErr.Trusted);
    }

    static void CaConstraintsAndSignatures()
    {
        var root = CreateRoot();

        // 1. Intermediate with BasicConstraints cA=false cannot sign leaf
        var nonCaInter = CreateInter(root, pathLen: null, isCa: false);
        var leafFromNonCa = CreateLeaf(nonCaInter, InterPriv);
        var r1 = OfdCertificateTrust.VerifyChain(leafFromNonCa, new OfdTrustVerificationOptions([root], [nonCaInter], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", r1.Status);
        Eq(false, r1.Trusted);

        // 2. Intermediate with KeyUsage lacking keyCertSign cannot sign leaf
        var noSignInter = CreateInter(root, pathLen: 0, isCa: true, keyUsage: OfdCertificateTrust.KeyUsageDigitalSignature);
        var leafNoKeySign = CreateLeaf(noSignInter, InterPriv);
        var r2 = OfdCertificateTrust.VerifyChain(leafNoKeySign, new OfdTrustVerificationOptions([root], [noSignInter], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", r2.Status);

        // 3. PathLenConstraint violation: Root (pathLen=0) -> Inter1 -> Leaf fails because 1 intermediate below Root exceeds pathLen=0
        var tightRoot = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Tight Root", RootPub, [0x01], T0, T2, IsCa: true, PathLenConstraint: 0),
            RootPriv);
        var tightInter = OfdCertificateTrust.CreateSignedCertificate(
            new OfdCertificateSpec("Tight Inter", InterPub, [0x02], T0, T2, IsCa: true),
            RootPriv, tightRoot);
        var tightLeaf = CreateLeaf(tightInter, InterPriv);
        var r3 = OfdCertificateTrust.VerifyChain(tightLeaf, new OfdTrustVerificationOptions([tightRoot], [tightInter], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", r3.Status);

        // 4. Tampered leaf certificate signature fails INVALID_CHAIN
        var goodLeaf = CreateLeaf(root, RootPriv);
        var badLeaf = (byte[])goodLeaf.Clone();
        badLeaf[^1] ^= 0x01;
        var r4 = OfdCertificateTrust.VerifyChain(badLeaf, new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1));
        Eq("INVALID_CHAIN", r4.Status);
    }

    static void SigningIntegration()
    {
        var root = CreateRoot();
        var inter = CreateInter(root);
        var leaf = CreateLeaf(inter, InterPriv, serial: [0x44]);

        var sampleBytes = CreateSampleOfd();
        using var src = OfdPackage.Open(new MemoryStream(sampleBytes, writable: false));

        // Sign with real Root -> Inter -> Leaf chain (plus SES v4 seal whose maker cert is Inter/Root)
        var signedDigital = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            new OfdDigitalSignContainerOptions(LeafPriv, leaf),
            SignatureDateTime: "2026-11-17T12:00:00"));

        var sealInfo = new SesV4SealInfo(
            new SesHeader("ES", 4, "OFDRW"),
            "ES-TRUST-1",
            new SesV4Property(1, "Trusted Seal", 1, [leaf], [], "20260101000000Z", "20260101000000Z", "20360101000000Z"),
            new SesPicture("png", TinyPng, 40, 40),
            []);
        var signedSeal = OfdDocumentSigning.CreateSignedSealV4(sealInfo, inter, InterPriv);
        var signedSes = OfdDocumentSigning.Sign(src, new OfdDocumentSignOptions(
            new OfdSesSignContainerOptions(signedSeal, LeafPriv, leaf, TimeInfo: "20261117120000Z"),
            SignatureDateTime: "2026-11-17T12:00:00"));

        using var pkgDig = OfdPackage.Open(new MemoryStream(signedDigital.PackageBytes, writable: false));
        using var pkgSes = OfdPackage.Open(new MemoryStream(signedSes.PackageBytes, writable: false));

        // Without TrustAnchors: unchanged NOT_VERIFIED
        Eq("NOT_VERIFIED", OfdDocumentSigning.Validate(pkgDig).CertificateTrustStatus);

        // With valid TrustAnchors + Intermediate: VERIFIED!
        var trustOk = new OfdTrustVerificationOptions([root], [inter], ValidationTimeUtc: T1);
        var repDig = OfdDocumentSigning.Validate(pkgDig, 0, new OfdDocumentValidateOptions(Trust: trustOk));
        Eq(true, repDig.AllValid);
        Eq("VERIFIED", repDig.CertificateTrustStatus);

        var repSes = OfdDocumentSigning.Validate(pkgSes, 0, new OfdDocumentValidateOptions(Trust: trustOk));
        Eq(true, repSes.AllValid);
        Eq("VERIFIED", repSes.CertificateTrustStatus);

        // Missing intermediate -> UNTRUSTED, AllValid false
        var untrusted = OfdDocumentSigning.Validate(pkgDig, 0, new OfdDocumentValidateOptions(Trust: new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1)));
        Eq(false, untrusted.AllValid);
        Eq("UNTRUSTED", untrusted.CertificateTrustStatus);

        // Revoked leaf -> REVOKED, AllValid false
        var crl = OfdCertificateTrust.CreateSignedCrl(inter, [new OfdRevokedEntrySpec([0x44], T0)], InterPriv, T0, T2);
        var revoked = OfdDocumentSigning.Validate(pkgSes, 0, new OfdDocumentValidateOptions(Trust: new OfdTrustVerificationOptions([root], [inter], [crl], T1)));
        Eq(false, revoked.AllValid);
        Eq("REVOKED", revoked.CertificateTrustStatus);
    }

    static void IntegrityAndRefusals()
    {
        var root = CreateRoot();
        var leaf = CreateLeaf(root, RootPriv, serial: [0x55]);
        using var src = OfdPackage.Open(new MemoryStream(CreateSampleOfd(), writable: false));
        var prot = OfdIntegrityProtection.Protect(src, new OfdIntegrityProtectOptions(LeafPriv, leaf, CreationDate: "2026-11-17T12:00:00"));
        using var protPkg = OfdPackage.Open(new MemoryStream(prot.PackageBytes, writable: false));

        Eq("NOT_VERIFIED", OfdIntegrityProtection.Verify(protPkg).CertificateTrustStatus);

        var repOk = OfdIntegrityProtection.Verify(protPkg, new OfdTrustVerificationOptions([root], ValidationTimeUtc: T1));
        Eq(true, repOk.AllValid);
        Eq("VERIFIED", repOk.CertificateTrustStatus);

        var repExp = OfdIntegrityProtection.Verify(protPkg, new OfdTrustVerificationOptions([root], ValidationTimeUtc: new DateTimeOffset(2040, 1, 1, 0, 0, 0, TimeSpan.Zero)));
        Eq(false, repExp.AllValid);
        Eq("EXPIRED", repExp.CertificateTrustStatus);

        // PEM & budget refusals
        Refuse(() => PemLoader.LoadPrivateKeyFromPem("-----BEGIN ENCRYPTED PRIVATE KEY-----\nAAAA\n-----END ENCRYPTED PRIVATE KEY-----"));
        Refuse(() => PemLoader.LoadCertificatesFromPem("not a pem"));
        Refuse(() => PemLoader.LoadCertificatesFromPem(PemLoader.ExportCertificatePem(root), new PemLimits(MaxPemBytes: 64)));
        Refuse(() => OfdCertificateTrust.VerifyChain(leaf, new OfdTrustVerificationOptions([root], MaxChainDepth: 0)));
    }
}
