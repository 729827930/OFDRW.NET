using System.Text;
using System.Text.Json;
using Ofdrw.Tool;
using static SesStructureTests;

internal static class SignedDataSignerTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SignedData signer produces an envelope the verifier accepts", SignVerifiable),
        ("SignedData signer fixed-k known answer is deterministic and byte-exact", FixedKKnownAnswer),
        ("SignedData signer Base64-digest variant is verifiable", Base64Variant),
        ("SignedData signer bridges raw r||s to a minimal DER SEQUENCE{r,s}", RawToDerBridge),
        ("SignedData signer random-k signatures verify but differ", RandomKVaries),
        ("SignedData signer refuses malformed inputs", Refusals),
        ("SignedData signer budgets refuse oversized input", Budgets),
        ("SignedData signer samples and reports are deterministic", Samples)
    ];

    const string Sm2WithSm3 = "1.2.156.10197.1.501";
    const string IdEcPublicKey = "1.2.840.10045.2.1";
    const string Sm2Curve = "1.2.156.10197.1.301";

    // Published GB/T 32918.5 Appendix A.2 synthetic test-vector key (NOT a real key); fixed k makes the
    // fixtures deterministic. Everything here is synthetic: no real SignedValue, certificate or private key.
    const string PrivHex = "3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8";
    const string KHex = "59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21";
    static readonly byte[] Priv = Convert.FromHexString(PrivHex);
    static readonly byte[] K = Convert.FromHexString(KHex);
    static readonly byte[] Pub = Sm2Signature.DerivePublicKey(Priv);
    static readonly byte[] Uid = Sm2Signature.DefaultUserId.ToArray();
    static readonly byte[] Serial = [0x01, 0x02, 0x03, 0x04, 0x05];
    static readonly byte[] Original = Encoding.UTF8.GetBytes("GB/T 35275 signature production container synthetic original");

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SignedData signer refusal"); }
    static string ToHex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
    static string Sha(byte[] data) => ToHex(System.Security.Cryptography.SHA256.HashData(data));

    // Test-local DER helpers (independent of the product DerWriter) for synthetic certificates and the
    // independent minimal SEQUENCE{r,s} signature encoding used to cross-check the signer's raw->DER bridge.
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
    // an opaque placeholder: the signer copies the certificate verbatim and performs NO chain/trust check.
    static byte[] Cert(byte[] pub, byte[] serial, string issuerCn, string subjectCn)
    {
        var sigAlg = Alg(Sm2WithSm3);
        var spki = Seq(Seq(Oid(IdEcPublicKey), Oid(Sm2Curve)), Bit(pub));
        var tbs = Seq(Tlv(0x02, serial), sigAlg, Name(issuerCn), Seq(Utc("260101000000Z"), Generalized("20360101000000Z")), Name(subjectCn), spki);
        return Seq(tbs, sigAlg, Bit([0xde, 0xad, 0xbe, 0xef]));
    }

    static void SignVerifiable()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var der = SignedDataSigner.Sign(Original, Priv, cert);
        var result = SignedDataVerifier.Verify(Original, der);
        Eq(true, result.Info.Result);
        Eq("", result.Info.Hit);
        Eq(true, result.IsGmOid);
        Eq("1.2.156.10197.6.1.4.2.2", result.ContentType);
        Eq(true, result.ContentMatchesDigest);
        Eq(false, result.ContentIsBase64Digest);
        Eq(ToHex(Sm3ReferenceDigest.HashData(Original)), result.ExpectedDigest);
        Eq(ToHex(Sm3ReferenceDigest.HashData(Original)), result.AttachedContent);
        Eq(1, result.SignerCount);
        Eq(true, result.Signers[0].CertificateFound);
        Eq(true, result.Signers[0].SignatureValid);
        Eq("CN=Test CA", result.Signers[0].Issuer);
        Eq("CN=SM2 Signer", result.Signers[0].CertificateSubject);
        Eq("0102030405", result.Signers[0].SerialNumber);
    }

    static void FixedKKnownAnswer()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var der1 = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K);
        var der2 = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K);
        Eq(ToHex(der1), ToHex(der2)); // deterministic under a fixed nonce
        Eq(true, SignedDataVerifier.Verify(Original, der1).Info.Result);
        // Byte-exact composition: SM3(original) -> primitive fixed-k raw signature -> independent minimal DER
        // bridge -> builder write path. The signer must reproduce exactly these bytes.
        var digest = Sm3ReferenceDigest.HashData(Original);
        var raw = Sm2Signature.SignWithFixedK(Priv, digest, Uid, K);
        var expected = SignedDataBuilder.Build(digest, SigDer(raw), cert);
        Eq(ToHex(expected), ToHex(der1));
    }

    static void Base64Variant()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var der = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K, enableFileHashBase64: true);
        var result = SignedDataVerifier.Verify(Original, der);
        Eq(true, result.Info.Result);
        Eq(false, result.ContentMatchesDigest);
        Eq(true, result.ContentIsBase64Digest);
        var digest = Sm3ReferenceDigest.HashData(Original);
        var b64 = Encoding.ASCII.GetBytes(Convert.ToBase64String(digest));
        Eq(ToHex(b64), result.AttachedContent);
        Eq(true, result.Signers[0].SignatureValid);
        // The Base64 variant signs the Base64 TEXT, not the decoded digest.
        var rawB = Sm2Signature.SignWithFixedK(Priv, b64, Uid, K);
        Eq(ToHex(SignedDataBuilder.Build(b64, SigDer(rawB), cert)), ToHex(der));
    }

    static void RawToDerBridge()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var raw = Sm2Signature.SignWithFixedK(Priv, digest, Uid, K);
        var der = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K);
        var envelope = SignedDataStructure.Parse(der);
        var encDigest = envelope.SignedData.SignerInfos[0].EncryptedDigest;
        // The embedded encryptedDigest is exactly the independent minimal non-negative DER SEQUENCE{r,s}.
        // The published-vector r (f5a0..) and s (b1b6..) both have the high bit set, exercising 0x00 padding.
        Eq(ToHex(SigDer(raw)), ToHex(encDigest));
        Eq(0x30, encDigest[0]); // SEQUENCE
        // A leading-zero magnitude must be stripped to minimal encoding: craft r=1 and s=128 (big-endian).
        var small = new byte[64];
        small[31] = 0x01; // r = 1
        small[63] = 0x80; // s = 128 (high bit set -> needs 0x00 pad)
        var min = SigDer(small);
        Eq(ToHex(Seq(Tlv(0x02, [0x01]), Tlv(0x02, [0x00, 0x80]))), ToHex(min));
    }

    static void RandomKVaries()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var a = SignedDataSigner.Sign(Original, Priv, cert);
        var b = SignedDataSigner.Sign(Original, Priv, cert);
        // Fresh random nonces produce different signature bytes (overwhelmingly likely) but both verify.
        Eq(true, SignedDataVerifier.Verify(Original, a).Info.Result);
        Eq(true, SignedDataVerifier.Verify(Original, b).Info.Result);
        if (ToHex(a) == ToHex(b)) throw new Exception("Two random-k signatures unexpectedly identical");
    }

    static void Refusals()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        Refuse(() => SignedDataSigner.Sign(null!, Priv, cert));
        Refuse(() => SignedDataSigner.Sign(Original, null!, cert));
        Refuse(() => SignedDataSigner.Sign(Original, Priv, null!));
        Refuse(() => SignedDataSigner.Sign(Original, new byte[31], cert)); // bad private key length
        Refuse(() => SignedDataSigner.Sign(Original, new byte[32], cert)); // zero scalar out of [1,n-2]
        Refuse(() => SignedDataSigner.Sign(Original, Priv, Array.Empty<byte>())); // empty certificate
        Refuse(() => SignedDataSigner.Sign(Original, Priv, [0x30, 0x00])); // malformed certificate
        Refuse(() => SignedDataSigner.SignWithFixedK(Original, Priv, cert, new byte[31])); // bad nonce length
        Refuse(() => SignedDataSigner.SignWithFixedK(Original, Priv, cert, new byte[32])); // zero nonce
        // The valid path still works.
        Eq(true, SignedDataVerifier.Verify(Original, SignedDataSigner.Sign(Original, Priv, cert)).Info.Result);
    }

    static void Budgets()
    {
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        Refuse(() => SignedDataSigner.Sign(Original, Priv, cert, false, new SignedDataSignerLimits(MaxOriginalBytes: 4)));
        Refuse(() => SignedDataSigner.Sign(Original, Priv, cert, false, new SignedDataSignerLimits(MaxCertificateBytes: 50)));
        // Exactly at the budget is accepted.
        var der = SignedDataSigner.Sign(Original, Priv, cert, false, new SignedDataSignerLimits(MaxOriginalBytes: Original.Length, MaxCertificateBytes: cert.Length));
        Eq(true, SignedDataVerifier.Verify(Original, der).Info.Result);
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "signed-data-sign"); Directory.CreateDirectory(folder);
        var cert = Cert(Pub, Serial, "Test CA", "SM2 Signer");
        var digest = Sm3ReferenceDigest.HashData(Original);
        var der = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K);
        var base64Text = Encoding.ASCII.GetBytes(Convert.ToBase64String(digest));
        var base64Der = SignedDataSigner.SignWithFixedK(Original, Priv, cert, K, enableFileHashBase64: true);
        File.WriteAllBytes(Path.Combine(folder, "sign-original.bin"), Original);
        File.WriteAllBytes(Path.Combine(folder, "sign-cert.der"), cert);
        File.WriteAllBytes(Path.Combine(folder, "sign-signed-data.der"), der);
        File.WriteAllBytes(Path.Combine(folder, "sign-signed-data-base64.der"), base64Der);
        var result = SignedDataVerifier.Verify(Original, der);
        var model = new
        {
            Kind = "SignedDataSignKnownAnswer",
            Standard = "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 (SignedData signature production container)",
            OriginalBytes = Original.Length,
            OriginalSha256 = Sha(Original),
            CertificateSha256 = Sha(cert),
            PublicKey = ToHex(Pub),
            ExpectedDigest = ToHex(digest),
            SignedData = Block(der),
            Base64SignedData = Block(base64Der),
            result.Info.Result,
            result.Info.Hit,
            result.ContentMatchesDigest,
            result.ContentIsBase64Digest,
            CertificateTrustStatus = "NOT_VERIFIED",
            Synthetic = true
        };
        File.WriteAllText(Path.Combine(folder, "signed-data-sign-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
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
            ContentHex = ToHex(e.SignedData.ContentInfo.Content),
            EncryptedDigestHex = ToHex(e.SignedData.SignerInfos[0].EncryptedDigest)
        };
    }
}