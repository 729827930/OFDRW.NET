using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SignedDataVerifyTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SignedData verifier accepts a real SM2 signature over the attached digest", VerifyAttachedDigest),
        ("SignedData verifier accepts the Base64-digest compatible variant", VerifyBase64Digest),
        ("SignedData verifier rejects a mismatched original", WrongOriginal),
        ("SignedData verifier rejects a tampered signature", TamperedSignature),
        ("SignedData verifier rejects a malformed signature value", MalformedSignature),
        ("SignedData verifier reports a missing certificate", MissingCertificate),
        ("SignedData verifier verifies every signer in a multi-signer container", MultiSigner),
        ("SignedData verifier refuses unsupported structures and algorithms", Refusals),
        ("SignedData verifier budgets refuse oversized input", Budgets),
        ("SignedData verifier samples and reports are deterministic", Samples)
    ];

    const string GmSigned = "1.2.156.10197.6.1.4.2.2";
    const string GmData = "1.2.156.10197.6.1.4.2.1";
    const string Pkcs7Signed = "1.2.840.113549.1.7.2";
    const string Sm3 = "1.2.156.10197.1.401";
    const string Sm2Sign = "1.2.156.10197.1.301.1";
    const string Sm2WithSm3 = "1.2.156.10197.1.501";
    const string IdEcPublicKey = "1.2.840.10045.2.1";
    const string Sm2Curve = "1.2.156.10197.1.301";
    const string RsaEncryption = "1.2.840.113549.1.1.1";

    // Published GB/T 32918.5 Appendix A.2 synthetic test-vector key (NOT a real key); fixed k makes the
    // fixtures deterministic. Everything here is synthetic: no real SignedValue, certificate or private key.
    const string PrivHex = "3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8";
    const string KHex = "59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21";
    static readonly byte[] Priv = Convert.FromHexString(PrivHex);
    static readonly byte[] K = Convert.FromHexString(KHex);
    static readonly byte[] Pub = Sm2Signature.DerivePublicKey(Priv);
    static readonly byte[] Uid = Sm2Signature.DefaultUserId.ToArray();
    static readonly byte[] Serial = [0x01, 0x02, 0x03, 0x04, 0x05];
    static readonly byte[] OtherSerial = [0x09, 0x09, 0x09];
    static readonly byte[] Original = Encoding.UTF8.GetBytes("GB/T 35275 verification container synthetic original");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SignedData verifier refusal"); }
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string Sha(byte[] data) => ToHex(System.Security.Cryptography.SHA256.HashData(data));

    // Test-local DER helpers (independent of the product DerWriter) for synthetic certificates and the
    // custom envelopes needed to exercise structural refusals.
    static byte[] SetOf(params byte[][] children) => Tlv(0x31, children.SelectMany(c => c).ToArray());
    static byte[] ImplicitSet(int no, params byte[][] children) => Tlv((byte)(0xA0 | no), children.SelectMany(c => c).ToArray());
    static byte[] Explicit(int no, byte[] child) => Tlv((byte)(0xA0 | no), child);
    static byte[] Printable(string text) => Tlv(0x13, Encoding.ASCII.GetBytes(text));
    static byte[] Generalized(string text) => Tlv(0x18, Encoding.ASCII.GetBytes(text));
    static byte[] Alg(string oid) => Seq(Oid(oid));
    static byte[] Name(string cn) => Seq(Tlv(0x31, Seq(Oid("2.5.4.3"), Printable(cn))));
    static byte[] MinInt(byte[] magnitude)
    {
        var start = 0;
        while (start < magnitude.Length - 1 && magnitude[start] == 0) start++;
        var m = magnitude[start..];
        if ((m[0] & 0x80) != 0) m = [0, .. m];
        return Tlv(0x02, m);
    }
    static byte[] SigDer(byte[] raw64) => Seq(MinInt(raw64[..32]), MinInt(raw64[32..]));

    // A synthetic v1 X.509 certificate carrying a REAL 65-byte SM2 public key. The certificate signature is
    // an opaque placeholder: the verifier extracts the public key but performs NO chain/trust/signature check.
    static byte[] Cert(byte[] pub, byte[] serial, string issuerCn, string subjectCn)
    {
        var sigAlg = Alg(Sm2WithSm3);
        var spki = Seq(Seq(Oid(IdEcPublicKey), Oid(Sm2Curve)), Bit(pub));
        var tbs = Seq(Tlv(0x02, serial), sigAlg, Name(issuerCn), Seq(Utc("260101000000Z"), Generalized("20360101000000Z")), Name(subjectCn), spki);
        return Seq(tbs, sigAlg, Bit([0xde, 0xad, 0xbe, 0xef]));
    }
    static byte[] Sign(byte[] message) => SigDer(Sm2Signature.SignWithFixedK(Priv, message, Uid, K));

    static byte[] InnerAttached(byte[] content) => Seq(Oid(GmData), Explicit(0, Oct(content)));
    static byte[] SignerInfo(byte[] issuerTlv, byte[] serialTlv, byte[] sig, string digestAlg = Sm3, string encAlg = Sm2Sign, byte[]? authAttrs = null)
    {
        var fields = new List<byte[]> { Int(1), Seq(issuerTlv, serialTlv), Alg(digestAlg) };
        if (authAttrs != null) fields.Add(ImplicitSet(0, authAttrs));
        fields.Add(Alg(encAlg));
        fields.Add(Oct(sig));
        return Seq(fields.ToArray());
    }
    static byte[] Envelope(string outerOid, byte[] innerCi, byte[][] certs, byte[][] signers) =>
        Seq(Oid(outerOid), Explicit(0, Seq(Int(1), SetOf(Alg(Sm3)), innerCi, ImplicitSet(0, certs), SetOf(signers))));

    static void VerifyAttachedDigest()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        Eq(32, digest.Length);
        var signedValue = SignedDataBuilder.Build(digest, Sign(digest), cert);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        Eq(true, result.Info.Result);
        Eq("", result.Info.Hit);
        Eq(true, result.IsGmOid);
        Eq(GmSigned, result.ContentType);
        Eq(true, result.ContentMatchesDigest);
        Eq(false, result.ContentIsBase64Digest);
        Eq(ToHex(digest), result.ExpectedDigest);
        Eq(ToHex(digest), result.AttachedContent);
        Eq(1, result.SignerCount);
        Eq(1, result.Signers.Count);
        Eq(true, result.Signers[0].CertificateFound);
        Eq(true, result.Signers[0].SignatureValid);
        Eq(null, result.Signers[0].Hit);
        Eq("CN=Test CA", result.Signers[0].Issuer);
        Eq("CN=SM2 Signer", result.Signers[0].CertificateSubject);
        Eq("0102030405", result.Signers[0].SerialNumber);
    }

    static void VerifyBase64Digest()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        // GBT35275DSContainer enableFileHashBase64=true: the attached content (and signed message) is the
        // Base64 TEXT of the digest, not the raw digest.
        var base64Text = Encoding.ASCII.GetBytes(Convert.ToBase64String(digest));
        var signedValue = SignedDataBuilder.Build(base64Text, Sign(base64Text), cert);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        Eq(true, result.Info.Result);
        Eq(false, result.ContentMatchesDigest);
        Eq(true, result.ContentIsBase64Digest);
        Eq(ToHex(digest), result.ExpectedDigest);
        Eq(ToHex(base64Text), result.AttachedContent);
        Eq(true, result.Signers[0].SignatureValid);
    }

    static void WrongOriginal()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var signedValue = SignedDataBuilder.Build(digest, Sign(digest), cert);
        var result = SignedDataVerifier.Verify(Encoding.UTF8.GetBytes("a different original"), signedValue);
        Eq(false, result.Info.Result);
        Eq("待签名原文不符", result.Info.Hit);
        Eq(false, result.ContentMatchesDigest);
        Eq(false, result.ContentIsBase64Digest);
        Eq(0, result.Signers.Count);
    }

    static void TamperedSignature()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var raw = Sm2Signature.SignWithFixedK(Priv, digest, Uid, K);
        raw[10] ^= 0x01; // flip a bit inside r: still a well-formed SEQUENCE{r,s}, but invalid
        var signedValue = SignedDataBuilder.Build(digest, SigDer(raw), cert);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        Eq(false, result.Info.Result);
        Eq("签名值不一致", result.Info.Hit);
        Eq(true, result.ContentMatchesDigest);
        Eq(true, result.Signers[0].CertificateFound);
        Eq(false, result.Signers[0].SignatureValid);
        Eq("签名值不一致", result.Signers[0].Hit);
    }

    static void MalformedSignature()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        // encryptedDigest is not a DER SEQUENCE{r,s}: treated as an inconsistent signature value, not a throw.
        var signedValue = SignedDataBuilder.Build(digest, Oct([0x01, 0x02, 0x03]), cert);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        Eq(false, result.Info.Result);
        Eq("签名值不一致", result.Info.Hit);
        Eq(false, result.Signers[0].SignatureValid);
    }

    static void MissingCertificate()
    {
        var cert = Cert(Pub, OtherSerial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        // The signer references Serial, but the only embedded certificate carries OtherSerial.
        var signer = SignerInfo(Name("Test CA"), Tlv(0x02, Serial), Sign(digest));
        var signedValue = Envelope(GmSigned, InnerAttached(digest), [cert], [signer]);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        Eq(false, result.Info.Result);
        Eq("没有找到匹配的证书无法验证签名", result.Info.Hit);
        Eq(true, result.ContentMatchesDigest);
        Eq(false, result.Signers[0].CertificateFound);
        Eq(null, result.Signers[0].CertificateSubject);
        Eq(false, result.Signers[0].SignatureValid);
    }

    static void MultiSigner()
    {
        var certA = Cert(Pub, Serial, "Test CA", "SM2 Signer A");
        var certB = Cert(Pub, OtherSerial, "Test CA", "SM2 Signer B");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var sig = Sign(digest);
        var both = SignedDataBuilder.Build(digest, [new CertSig(sig, certA), new CertSig(sig, certB)], null);
        var ok = SignedDataVerifier.Verify(Original, both);
        Eq(true, ok.Info.Result);
        Eq(2, ok.SignerCount);
        Eq(true, ok.Signers[0].SignatureValid);
        Eq(true, ok.Signers[1].SignatureValid);
        Eq("CN=SM2 Signer A", ok.Signers[0].CertificateSubject);
        Eq("CN=SM2 Signer B", ok.Signers[1].CertificateSubject);
        // One valid signer plus one whose certificate is absent -> overall failure with the missing-cert hit.
        var signerB = SignerInfo(Name("Test CA"), Tlv(0x02, [0x0A, 0xBB]), sig);
        var partial = Envelope(GmSigned, InnerAttached(digest), [certA], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig), signerB]);
        var bad = SignedDataVerifier.Verify(Original, partial);
        Eq(false, bad.Info.Result);
        Eq("没有找到匹配的证书无法验证签名", bad.Info.Hit);
        Eq(true, bad.Signers[0].SignatureValid);
        Eq(false, bad.Signers[1].CertificateFound);
    }

    static void Refusals()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var sig = Sign(digest);
        var good = SignedDataBuilder.Build(digest, sig, cert);
        // Non-GM (PKCS#7) signedData envelope is refused.
        var pkcs7 = Envelope(Pkcs7Signed, InnerAttached(digest), [cert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig)]);
        Refuse(() => SignedDataVerifier.Verify(Original, pkcs7));
        // Detached content (no [0] EXPLICIT content) is refused by the structure parser.
        var detached = Envelope(GmSigned, Seq(Oid(GmData)), [cert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig)]);
        Refuse(() => SignedDataVerifier.Verify(Original, detached));
        // Authenticated attributes (PKCS#9 variant) are out of scope.
        var attr = Seq(Oid("1.2.840.113549.1.9.4"), SetOf(Oct(digest)));
        var withAttrs = Envelope(GmSigned, InnerAttached(digest), [cert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig, Sm3, Sm2Sign, attr)]);
        Refuse(() => SignedDataVerifier.Verify(Original, withAttrs));
        // Non-SM2 digestEncryptionAlgorithm is refused.
        var rsa = Envelope(GmSigned, InnerAttached(digest), [cert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig, Sm3, RsaEncryption)]);
        Refuse(() => SignedDataVerifier.Verify(Original, rsa));
        // Non-SM3 digestAlgorithm is refused.
        var sha = Envelope(GmSigned, InnerAttached(digest), [cert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig, "2.16.840.1.101.3.4.2.1", Sm2Sign)]);
        Refuse(() => SignedDataVerifier.Verify(Original, sha));
        // Empty / null inputs.
        Refuse(() => SignedDataVerifier.Verify(Original, Array.Empty<byte>()));
        Refuse(() => SignedDataVerifier.Verify(Original, null!));
        Refuse(() => SignedDataVerifier.Verify(null!, good));
        // A non-SM2/EC certificate public key algorithm is refused (certificate still found by issuer/serial).
        var rsaSpkiCert = CertWithRsaSpki();
        var rsaSigned = Envelope(GmSigned, InnerAttached(digest), [rsaSpkiCert], [SignerInfo(Name("Test CA"), Tlv(0x02, Serial), sig)]);
        Refuse(() => SignedDataVerifier.Verify(Original, rsaSigned));
        // The valid container still verifies.
        Eq(true, SignedDataVerifier.Verify(Original, good).Info.Result);
    }

    // Rebuild a synthetic certificate whose SPKI algorithm OID is rsaEncryption instead of id-ecPublicKey,
    // keeping the same issuer/serial so the certificate is still found before the algorithm check refuses.
    static byte[] CertWithRsaSpki()
    {
        var sigAlg = Alg(Sm2WithSm3);
        var spki = Seq(Seq(Oid(RsaEncryption), Oid(Sm2Curve)), Bit(Pub));
        var tbs = Seq(Tlv(0x02, Serial), sigAlg, Name("Test CA"), Seq(Utc("260101000000Z"), Generalized("20360101000000Z")), Name("SM2 Signer"), spki);
        return Seq(tbs, sigAlg, Bit([0xde, 0xad, 0xbe, 0xef]));
    }

    static void Budgets()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var good = SignedDataBuilder.Build(digest, Sign(digest), cert);
        Refuse(() => SignedDataVerifier.Verify(Original, good, new SignedDataVerifyLimits(MaxOriginalBytes: 4)));
        Refuse(() => SignedDataVerifier.Verify(Original, good, new SignedDataVerifyLimits(MaxSignedValueBytes: 16)));
        Refuse(() => SignedDataVerifier.Verify(Original, good, new SignedDataVerifyLimits(MaxCertificateBytes: 50)));
        var two = SignedDataBuilder.Build(digest, [new CertSig(Sign(digest), cert), new CertSig(Sign(digest), Cert(Pub, OtherSerial, "Test CA", "B"))], null);
        Refuse(() => SignedDataVerifier.Verify(Original, two, new SignedDataVerifyLimits(MaxSignerInfos: 1)));
        Refuse(() => SignedDataVerifier.Verify(Original, two, new SignedDataVerifyLimits(MaxCertificates: 1)));
        // Exactly at the budget is accepted.
        Eq(true, SignedDataVerifier.Verify(Original, good, new SignedDataVerifyLimits(MaxOriginalBytes: Original.Length, MaxSignedValueBytes: good.Length, MaxCertificateBytes: cert.Length)).Info.Result);
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "signed-data-verify"); Directory.CreateDirectory(folder);
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var signedValue = SignedDataBuilder.Build(digest, Sign(digest), cert);
        var base64Text = Encoding.ASCII.GetBytes(Convert.ToBase64String(digest));
        var base64Value = SignedDataBuilder.Build(base64Text, Sign(base64Text), cert);
        File.WriteAllBytes(Path.Combine(folder, "verify-original.bin"), Original);
        File.WriteAllBytes(Path.Combine(folder, "verify-cert.der"), cert);
        File.WriteAllBytes(Path.Combine(folder, "verify-signed-data.der"), signedValue);
        File.WriteAllBytes(Path.Combine(folder, "verify-signed-data-base64.der"), base64Value);
        var result = SignedDataVerifier.Verify(Original, signedValue);
        var model = new
        {
            Kind = "SignedDataVerifyKnownAnswer",
            Standard = "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 (SignedData verification container)",
            OriginalBytes = Original.Length,
            OriginalSha256 = Sha(Original),
            CertificateSha256 = Sha(cert),
            PublicKey = ToHex(Pub),
            ExpectedDigest = ToHex(digest),
            SignedData = Block(signedValue),
            Base64SignedData = Block(base64Value),
            result.Info.Result,
            result.Info.Hit,
            result.ContentMatchesDigest,
            result.ContentIsBase64Digest,
            CertificateTrustStatus = "NOT_VERIFIED",
            Synthetic = true
        };
        File.WriteAllText(Path.Combine(folder, "signed-data-verify-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }

    static object Block(byte[] der)
    {
        var e = SignedDataStructure.Parse(der);
        return new
        {
            DerBytes = der.Length,
            DerSha256 = Sha(der),
            e.ContentType,
            e.IsGmOid,
            CertificateCount = e.SignedData.Certificates.Count,
            SignerCount = e.SignedData.SignerInfos.Count,
            ContentHex = ToHex(e.SignedData.ContentInfo.Content)
        };
    }
}