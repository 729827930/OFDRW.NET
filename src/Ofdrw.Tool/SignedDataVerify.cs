using System.Text;

namespace Ofdrw.Tool;

/// <summary>Verification outcome mirroring upstream org.ofdrw.gm.sm2strut.VerifyInfo: Result=true with an
/// empty Hit on success, Result=false with a diagnostic on failure. This is a signature/digest consistency
/// result only — it asserts NOTHING about certificate chain, trust, revocation or validity time.</summary>
public sealed record VerifyInfo(bool Result, string Hit)
{
    public static VerifyInfo Ok() => new(true, "");
    public static VerifyInfo Err(string hit) => new(false, hit);
}

/// <summary>Budgets for the GB/T 35275 SignedData verification container; every limit refuses explicitly.</summary>
public sealed record SignedDataVerifyLimits(
    int MaxOriginalBytes = 1024 * 1024,
    int MaxSignedValueBytes = 1024 * 1024,
    int MaxCertificateBytes = 1024 * 1024,
    int MaxSignerInfos = 16,
    int MaxCertificates = 64);

/// <summary>Per-signer verification diagnostic. Issuer/Subject are human-readable DNs; SerialNumber is lowercase
/// hex. CertificateFound=false means no embedded certificate matched issuer+serial; SignatureValid is the SM2
/// verification outcome over the attached content. Hit carries the failure reason (null on success).</summary>
public sealed record SignedDataSignerVerifyResult(
    int Index,
    string Issuer,
    string SerialNumber,
    bool CertificateFound,
    string? CertificateSubject,
    bool SignatureValid,
    string? Hit);

/// <summary>Full verification result: the faithful <see cref="VerifyInfo"/> plus diagnostics for reporting and
/// tests. ExpectedDigest is SM3(tbsContent); AttachedContent is the encapsulated content octets. The signature is
/// verified over AttachedContent verbatim (raw digest, or its Base64 text in the compatible variant);
/// ContentMatchesDigest/ContentIsBase64Digest record which form matched.</summary>
public sealed record SignedDataVerifyResult(
    VerifyInfo Info,
    string ContentType,
    bool IsGmOid,
    string ExpectedDigest,
    string AttachedContent,
    bool ContentMatchesDigest,
    bool ContentIsBase64Digest,
    int SignerCount,
    IReadOnlyList<SignedDataSignerVerifyResult> Signers);

/// <summary>Bounded GB/T 35275-2017 / GM/T 0099-2020 7.2.2 digital-signature verification container, mirroring
/// upstream org.ofdrw.gm.sm2strut.GBT35275Validate.validate for the primary GBT35275DSContainer convention:
/// the encapsulated content is the SM3 digest of the original (optionally its Base64 text), and each
/// encryptedDigest is an SM2-with-SM3 signature (DER SEQUENCE { r, s }) over that attached content. Composes the
/// read-only <see cref="SignedDataStructure"/> parser, <see cref="Sm3ReferenceDigest"/>, <see cref="Sm2Signature"/>
/// and <see cref="X509Structure"/>; the signing certificate is located by issuer Name + serialNumber among the
/// embedded certificates and its SM2 public key verifies the signature. NO certificate chain/trust/CRL/OCSP or
/// validity-time check is performed, NO private key is read, and nothing is decrypted, executed or fetched.
/// Stricter/narrower than upstream: requires the GM signedData OID, attached content (refuses detached), SM3
/// digestAlgorithm and sm2Sign digestEncryptionAlgorithm, an uncompressed SM2 public key, and NO
/// authenticated/unauthenticated attributes (the PKCS#9/detached variant is out of scope). Every count and byte
/// budget refuses explicitly. A successful result means the digest and SM2 signatures are consistent
/// (NOT_VERIFIED for trust).</summary>
public static class SignedDataVerifier
{
    internal const string Sm3 = "1.2.156.10197.1.401";
    internal const string Sm2Sign = "1.2.156.10197.1.301.1";
    internal const string IdEcPublicKey = "1.2.840.10045.2.1";
    internal const string Sm2CurveOid = "1.2.156.10197.1.301";

    /// <summary>Verify a GB/T 35275 SignedData (signedValue DER) against the original bytes (tbsContent, NOT
    /// pre-hashed). Returns the faithful VerifyInfo plus diagnostics. Throws on malformed structure, unsupported
    /// algorithms/attributes/detached content or budget violations; a digest mismatch, missing certificate or
    /// invalid signature is returned as VerifyInfo.Err, not thrown.</summary>
    public static SignedDataVerifyResult Verify(byte[] tbsContent, byte[] signedValue, SignedDataVerifyLimits? limits = null)
    {
        var l = limits ?? new SignedDataVerifyLimits();
        if (tbsContent is null) throw new ArgumentNullException(nameof(tbsContent));
        if (tbsContent.Length > l.MaxOriginalBytes) throw new InvalidDataException("SignedData original byte limit exceeded.");
        if (signedValue is null || signedValue.Length == 0) throw new ArgumentException("SignedData signedValue must be non-empty.");
        if (signedValue.Length > l.MaxSignedValueBytes) throw new InvalidDataException("SignedData signedValue byte limit exceeded.");

        var envelope = SignedDataStructure.Parse(signedValue, new SignedDataLimits(
            MaxInputBytes: l.MaxSignedValueBytes,
            MaxSignerInfos: l.MaxSignerInfos,
            MaxCertificates: l.MaxCertificates));
        if (!envelope.IsGmOid) throw new InvalidDataException("SignedData verification requires the GM/T 35275 signedData OID (1.2.156.10197.6.1.4.2.2).");
        var body = envelope.SignedData;
        foreach (var signer in body.SignerInfos)
        {
            if (signer.HasAuthenticatedAttributes || signer.HasUnauthenticatedAttributes)
                throw new InvalidDataException("SignedData verification does not support authenticated/unauthenticated attributes (PKCS#9/detached variant is out of scope).");
            if (signer.DigestAlgorithm.Algorithm != Sm3) throw new InvalidDataException("SignedData verification requires the SM3 digestAlgorithm (1.2.156.10197.1.401).");
            if (signer.DigestEncryptionAlgorithm.Algorithm != Sm2Sign) throw new InvalidDataException("SignedData verification requires the sm2Sign digestEncryptionAlgorithm (1.2.156.10197.1.301.1).");
        }

        var digestAct = Sm3ReferenceDigest.HashData(tbsContent);
        var attached = body.ContentInfo.Content;
        var rawMatch = attached.AsSpan().SequenceEqual(digestAct);
        var base64Match = !rawMatch && TryDecodeBase64(attached, out var decoded) && decoded.AsSpan().SequenceEqual(digestAct);
        var expectedHex = Hex(digestAct);
        var attachedHex = Hex(attached);
        if (!rawMatch && !base64Match)
            return new SignedDataVerifyResult(VerifyInfo.Err("待签名原文不符"), envelope.ContentType, envelope.IsGmOid,
                expectedHex, attachedHex, false, false, body.SignerInfos.Count, []);

        var certs = new List<(string IssuerDn, byte[] Serial, X509Certificate Cert)>();
        foreach (var certDer in body.Certificates)
        {
            var cert = X509Structure.ParseCertificate(certDer, new X509Limits(MaxInputBytes: l.MaxCertificateBytes));
            certs.Add((CanonicalDn(cert.Tbs.Issuer), cert.Tbs.SerialNumber, cert));
        }

        var signerResults = new List<SignedDataSignerVerifyResult>();
        var info = VerifyInfo.Ok();
        for (var i = 0; i < body.SignerInfos.Count; i++)
        {
            var signer = body.SignerInfos[i];
            var issuerDn = Dn(signer.Issuer);
            var serialHex = Hex(signer.SerialNumber);
            var canonicalIssuer = CanonicalDn(signer.Issuer);
            X509Certificate? found = null;
            foreach (var c in certs)
                if (c.IssuerDn == canonicalIssuer && c.Serial.AsSpan().SequenceEqual(signer.SerialNumber)) { found = c.Cert; break; }
            if (found is null)
            {
                signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, false, null, false, "没有找到匹配的证书无法验证签名"));
                if (info.Result) info = VerifyInfo.Err("没有找到匹配的证书无法验证签名");
                continue;
            }

            var spki = found.Tbs.SubjectPublicKeyInfo;
            if (spki.Algorithm.Algorithm is not (IdEcPublicKey or Sm2CurveOid))
                throw new InvalidDataException("SignedData signing certificate public key is not an SM2/EC key (id-ecPublicKey or sm2).");
            var pub = spki.PublicKey;
            if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
                throw new InvalidDataException("SignedData signing certificate SM2 public key must be a 65-byte uncompressed point (0x04||X||Y).");

            bool valid;
            string? hit = null;
            if (!TryParseSignature(signer.EncryptedDigest, out var rawSig))
            {
                valid = false;
                hit = "签名值不一致";
            }
            else
            {
                try { valid = Sm2Signature.Verify(pub, attached, rawSig, Sm2Signature.DefaultUserId); }
                catch (Exception e) when (e is ArgumentException or InvalidDataException) { valid = false; }
                if (!valid) hit = "签名值不一致";
            }
            signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Tbs.Subject), valid, hit));
            if (!valid && info.Result) info = VerifyInfo.Err("签名值不一致");
        }
        return new SignedDataVerifyResult(info, envelope.ContentType, envelope.IsGmOid, expectedHex, attachedHex,
            rawMatch, base64Match, body.SignerInfos.Count, signerResults);
    }

    private static bool TryDecodeBase64(byte[] attached, out byte[] decoded)
    {
        decoded = [];
        foreach (var b in attached) if (b >= 0x80) return false;
        try { decoded = Convert.FromBase64String(Encoding.ASCII.GetString(attached)); return true; }
        catch (FormatException) { return false; }
    }

    internal static bool TryParseSignature(byte[] der, out byte[] raw)
    {
        raw = [];
        DerNode root;
        try { root = DerReader.Parse(der, new DerLimits(MaxInputBytes: 1024, MaxDepth: 2, MaxSequenceElements: 4, MaxNodes: 8)); }
        catch (InvalidDataException) { return false; }
        if (root.Tag != 0x30 || root.Children is null || root.Children.Length != 2) return false;
        if (!TryCoordinate(root.Children[0], out var r) || !TryCoordinate(root.Children[1], out var s)) return false;
        raw = new byte[Sm2Signature.SignatureSize];
        r.CopyTo(raw, 0);
        s.CopyTo(raw, Sm2Signature.FieldSize);
        return true;
    }

    private static bool TryCoordinate(DerNode node, out byte[] value)
    {
        value = [];
        if (node.Tag != 0x02) return false;
        var content = node.Content;
        if (content.Length is < 1 or > Sm2Signature.FieldSize + 1) return false;
        if (content.Length > 1 && content[0] == 0 && (content[1] & 0x80) == 0) return false;
        if (content.Length > 1 && content[0] == 0xFF && (content[1] & 0x80) != 0) return false;
        if ((content[0] & 0x80) != 0) return false;
        var start = 0;
        while (start < content.Length - 1 && content[start] == 0) start++;
        var magnitude = content[start..];
        value = new byte[Sm2Signature.FieldSize];
        magnitude.CopyTo(value.AsSpan(Sm2Signature.FieldSize - magnitude.Length));
        return true;
    }

    private static string CanonicalDn(X509Name name)
    {
        var rdns = new List<string>();
        foreach (var rdn in name.Rdns)
        {
            var parts = new List<string>();
            foreach (var attr in rdn.Attributes) parts.Add(attr.Type + "|" + attr.ValueType + "|" + attr.Value);
            rdns.Add(string.Join("+", parts));
        }
        return string.Join(",", rdns);
    }

    private static string Dn(X509Name name)
    {
        var rdns = new List<string>();
        foreach (var rdn in name.Rdns)
        {
            var parts = new List<string>();
            foreach (var attr in rdn.Attributes) parts.Add((attr.Name ?? attr.Type) + "=" + attr.Value);
            rdns.Add(string.Join("+", parts));
        }
        return string.Join(",", rdns);
    }

    private static string Hex(byte[] data) => Convert.ToHexString(data).ToLowerInvariant();
}