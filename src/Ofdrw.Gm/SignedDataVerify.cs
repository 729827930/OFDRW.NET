using System.Security.Cryptography;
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
    int MaxCertificates = 64,
    bool AllowCompatibilityVariants = false);

/// <summary>Per-signer verification diagnostic. Issuer/Subject are human-readable DNs; SerialNumber is lowercase
/// hex. CertificateFound=false means no embedded certificate matched issuer+serial; SignatureValid is the
/// cryptographic verification outcome. Hit carries the failure reason (null on success).</summary>
public sealed record SignedDataSignerVerifyResult(
    int Index,
    string Issuer,
    string SerialNumber,
    bool CertificateFound,
    string? CertificateSubject,
    bool SignatureValid,
    string? Hit);

/// <summary>Full verification result: the faithful <see cref="VerifyInfo"/> plus diagnostics for reporting and
/// tests. ExpectedDigest is SM3(tbsContent); AttachedContent is the encapsulated content octets.</summary>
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

/// <summary>Bounded GB/T 35275-2017 / GM/T 0099-2020 7.2.2 digital-signature verification container.
/// Default strict mode accepts only the GM signedData OID, attached SM3 digest, sm2Sign, and no attributes.
/// When <see cref="SignedDataVerifyLimits.AllowCompatibilityVariants"/> is enabled, also supports
/// standard CMS pkcs7SignedData OID, BER encoding, detached content, PKCS#9 authenticatedAttributes
/// (contentType/messageDigest/signingTime), SM2 sm2SignWithSm3 / empty distid, RSA PKCS#1 v1.5, and ECDSA.</summary>
public static class SignedDataVerifier
{
    internal const string Sm3 = "1.2.156.10197.1.401";
    internal const string Sm2Sign = "1.2.156.10197.1.301.1";
    internal const string Sm2SignWithSm3 = "1.2.156.10197.1.501";
    internal const string IdEcPublicKey = "1.2.840.10045.2.1";
    internal const string Sm2CurveOid = "1.2.156.10197.1.301";
    internal const string Sha1 = "1.3.14.3.2.26";
    internal const string Sha256 = "2.16.840.1.101.3.4.2.1";
    internal const string Sha384 = "2.16.840.1.101.3.4.2.2";
    internal const string Sha512 = "2.16.840.1.101.3.4.2.3";
    internal const string AttrContentType = "1.2.840.113549.1.9.3";
    internal const string AttrMessageDigest = "1.2.840.113549.1.9.4";

    /// <summary>Verify a GB/T 35275 / CMS SignedData (signedValue DER/BER) against the original bytes.</summary>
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
            MaxCertificates: l.MaxCertificates)
        {
            AllowDetachedContent = l.AllowCompatibilityVariants,
            AllowBer = l.AllowCompatibilityVariants
        });
        if (!envelope.IsGmOid && !l.AllowCompatibilityVariants)
            throw new InvalidDataException("SignedData verification requires the GM/T 35275 signedData OID (1.2.156.10197.6.1.4.2.2).");
        var body = envelope.SignedData;
        var isDetached = body.ContentInfo.IsDetached;
        if (isDetached && !l.AllowCompatibilityVariants)
            throw new InvalidDataException("SignedData verification does not support detached content.");

        foreach (var signer in body.SignerInfos)
        {
            if (!l.AllowCompatibilityVariants)
            {
                if (signer.HasAuthenticatedAttributes || signer.HasUnauthenticatedAttributes)
                    throw new InvalidDataException("SignedData verification does not support authenticated/unauthenticated attributes (PKCS#9/detached variant is out of scope).");
                if (signer.DigestAlgorithm.Algorithm != Sm3)
                    throw new InvalidDataException("SignedData verification requires the SM3 digestAlgorithm (1.2.156.10197.1.401).");
                if (signer.DigestEncryptionAlgorithm.Algorithm != Sm2Sign)
                    throw new InvalidDataException("SignedData verification requires the sm2Sign digestEncryptionAlgorithm (1.2.156.10197.1.301.1).");
            }
            else
            {
                if (signer.DigestAlgorithm.Algorithm is not (Sm3 or Sha1 or Sha256 or Sha384 or Sha512))
                    throw new InvalidDataException($"Unsupported SignedData digestAlgorithm '{signer.DigestAlgorithm.Algorithm}'.");
                if (signer.DigestEncryptionAlgorithm.Algorithm is not (Sm2Sign or Sm2SignWithSm3 or "1.2.840.113549.1.1.1" or OfdCertificateTrust.RsaPssOid or IdEcPublicKey)
                    && OfdCertificateTrust.MapNonSm2SignatureAlgorithm(signer.DigestEncryptionAlgorithm.Algorithm) is null)
                    throw new InvalidDataException($"Unsupported SignedData signature algorithm '{signer.DigestEncryptionAlgorithm.Algorithm}'.");
            }
        }

        var primaryDigestOid = body.SignerInfos[0].DigestAlgorithm.Algorithm;
        var digestAct = ComputeHash(primaryDigestOid, tbsContent);
        var attached = body.ContentInfo.Content;
        var expectedHex = Hex(digestAct);
        var attachedHex = Hex(attached);

        var isTstInfo = body.ContentInfo.ContentType == SignedDataStructure.TstInfoContentType;
        var rawMatch = !isDetached && CryptographicOperations.FixedTimeEquals(attached, digestAct);
        var base64Match = !isDetached && !rawMatch && TryDecodeBase64(attached, out var decoded) && CryptographicOperations.FixedTimeEquals(decoded, digestAct);
        var contentOk = isDetached || isTstInfo || rawMatch || base64Match;
        if (!contentOk)
            return new SignedDataVerifyResult(VerifyInfo.Err("待签名原文不符"), envelope.ContentType, envelope.IsGmOid,
                expectedHex, attachedHex, false, false, body.SignerInfos.Count, []);

        var certs = new List<(string IssuerDn, byte[] Serial, byte[] Der, X509Certificate Cert)>();
        foreach (var certDer in body.Certificates)
        {
            var cert = X509Structure.ParseCertificate(certDer, new X509Limits(MaxInputBytes: l.MaxCertificateBytes));
            certs.Add((CanonicalDn(cert.Tbs.Issuer), cert.Tbs.SerialNumber, certDer, cert));
        }

        var signerResults = new List<SignedDataSignerVerifyResult>();
        var info = VerifyInfo.Ok();
        for (var i = 0; i < body.SignerInfos.Count; i++)
        {
            var signer = body.SignerInfos[i];
            var issuerDn = Dn(signer.Issuer);
            var serialHex = Hex(signer.SerialNumber);
            var canonicalIssuer = CanonicalDn(signer.Issuer);
            (string IssuerDn, byte[] Serial, byte[] Der, X509Certificate Cert)? found = null;
            foreach (var c in certs)
                if (c.IssuerDn == canonicalIssuer && c.Serial.AsSpan().SequenceEqual(signer.SerialNumber)) { found = c; break; }
            if (found is null)
            {
                signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, false, null, false, "没有找到匹配的证书无法验证签名"));
                if (info.Result) info = VerifyInfo.Err("没有找到匹配的证书无法验证签名");
                continue;
            }

            byte[] messageToVerify;
            if (signer.HasAuthenticatedAttributes)
            {
                var attrs = signer.AuthenticatedAttributes;
                if (attrs is null || signer.AuthenticatedAttributesDerSet is null)
                {
                    signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), false, "authenticatedAttributes missing"));
                    if (info.Result) info = VerifyInfo.Err("authenticatedAttributes missing");
                    continue;
                }
                var ctAttr = attrs.FirstOrDefault(a => a.Oid == AttrContentType);
                if (ctAttr is not null)
                {
                    var ctNode = DerReader.Parse(ctAttr.RawValueDer, new DerLimits(256, 2, 2, 4));
                    if (ctNode.Tag != 0x06 || X509Structure.Oid(ctNode) != body.ContentInfo.ContentType)
                    {
                        signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), false, "authenticatedAttributes contentType mismatch"));
                        if (info.Result) info = VerifyInfo.Err("authenticatedAttributes contentType mismatch");
                        continue;
                    }
                }
                var mdAttr = attrs.FirstOrDefault(a => a.Oid == AttrMessageDigest);
                if (mdAttr is null)
                {
                    signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), false, "authenticatedAttributes missing messageDigest"));
                    if (info.Result) info = VerifyInfo.Err("authenticatedAttributes missing messageDigest");
                    continue;
                }
                var mdNode = DerReader.Parse(mdAttr.RawValueDer, new DerLimits(256, 2, 2, 4));
                if (mdNode.Tag != 0x04)
                {
                    signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), false, "authenticatedAttributes messageDigest malformed"));
                    if (info.Result) info = VerifyInfo.Err("authenticatedAttributes messageDigest malformed");
                    continue;
                }
                var expectedMd = ComputeHash(signer.DigestAlgorithm.Algorithm, isDetached ? tbsContent : attached);
                var mdMatch = CryptographicOperations.FixedTimeEquals(mdNode.Content, expectedMd)
                    || (!isDetached && CryptographicOperations.FixedTimeEquals(mdNode.Content, ComputeHash(signer.DigestAlgorithm.Algorithm, tbsContent)));
                if (!mdMatch)
                {
                    signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), false, "待签名原文不符"));
                    if (info.Result) info = VerifyInfo.Err("待签名原文不符");
                    continue;
                }
                messageToVerify = signer.AuthenticatedAttributesDerSet;
            }
            else
            {
                messageToVerify = isDetached ? tbsContent : attached;
            }

            bool valid;
            string? hit = null;
            if (!l.AllowCompatibilityVariants)
            {
                var spki = found.Value.Cert.Tbs.SubjectPublicKeyInfo;
                if (spki.Algorithm.Algorithm is not (IdEcPublicKey or Sm2CurveOid))
                    throw new InvalidDataException("SignedData signing certificate public key is not an SM2/EC key (id-ecPublicKey or sm2).");
                var pub = spki.PublicKey;
                if (pub.Length != Sm2Signature.PublicKeySize || pub[0] != 0x04)
                    throw new InvalidDataException("SignedData signing certificate SM2 public key must be a 65-byte uncompressed point (0x04||X||Y).");
                if (!TryParseSignature(signer.EncryptedDigest, out var rawSig))
                {
                    valid = false;
                    hit = "签名值不一致";
                }
                else
                {
                    try { valid = Sm2Signature.Verify(pub, messageToVerify, rawSig, Sm2Signature.DefaultUserId); }
                    catch (Exception e) when (e is ArgumentException or InvalidDataException) { valid = false; }
                    if (!valid) hit = "签名值不一致";
                }
            }
            else
            {
                valid = OfdCertificateTrust.VerifyMultiAlgSignature(
                    found.Value.Der, found.Value.Cert, messageToVerify, signer.EncryptedDigest,
                    signer.DigestAlgorithm.Algorithm, signer.DigestEncryptionAlgorithm.Algorithm,
                    allowEmptySm2UserId: true, out var err, signer.DigestEncryptionAlgorithm.Parameters);
                if (!valid) hit = string.IsNullOrEmpty(err) ? "签名值不一致" : err;
            }

            signerResults.Add(new SignedDataSignerVerifyResult(i, issuerDn, serialHex, true, Dn(found.Value.Cert.Tbs.Subject), valid, hit));
            if (!valid && info.Result) info = VerifyInfo.Err(hit ?? "签名值不一致");
        }
        return new SignedDataVerifyResult(info, envelope.ContentType, envelope.IsGmOid, expectedHex, attachedHex,
            rawMatch || isDetached || isTstInfo, base64Match, body.SignerInfos.Count, signerResults);
    }

    internal static byte[] ComputeHash(string oid, byte[] data) => oid switch
    {
        Sm3 => Sm3ReferenceDigest.HashData(data),
        Sha1 => SHA1.HashData(data),
        Sha256 => SHA256.HashData(data),
        Sha384 => SHA384.HashData(data),
        Sha512 => SHA512.HashData(data),
        _ => throw new NotSupportedException($"Unsupported digest OID '{oid}'.")
    };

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
        if (root.Tag != 0x30 || root.Children is not { Length: 2 }) return false;
        var r = root.Children[0]; var s = root.Children[1];
        if (r.Tag != 0x02 || s.Tag != 0x02) return false;
        if (!TryUnsigned32(r.Content, out var rBytes) || !TryUnsigned32(s.Content, out var sBytes)) return false;
        raw = new byte[Sm2Signature.SignatureSize];
        Buffer.BlockCopy(rBytes, 0, raw, 0, Sm2Signature.FieldSize);
        Buffer.BlockCopy(sBytes, 0, raw, Sm2Signature.FieldSize, Sm2Signature.FieldSize);
        return true;
    }

    private static bool TryUnsigned32(ReadOnlySpan<byte> value, out byte[] output)
    {
        output = [];
        if (value.Length == 0 || (value[0] & 0x80) != 0) return false;
        if (value.Length > 1 && value[0] == 0 && (value[1] & 0x80) == 0) return false;
        var stripped = value.Length > 1 && value[0] == 0 ? value[1..] : value;
        if (stripped.Length > Sm2Signature.FieldSize) return false;
        output = new byte[Sm2Signature.FieldSize];
        stripped.CopyTo(output.AsSpan(Sm2Signature.FieldSize - stripped.Length));
        return true;
    }

    private static string Hex(ReadOnlySpan<byte> bytes) => Convert.ToHexString(bytes).ToLowerInvariant();
    private static string Dn(X509Name name) => string.Join(",", name.Rdns.Select(r => string.Join("+", r.Attributes.Select(a => $"{a.Name ?? a.Type}={a.Value}"))));
    private static string CanonicalDn(X509Name name) => string.Join("\0", name.Rdns.Select(r => string.Join("\u0001", r.Attributes.Select(a => $"{a.Type}={a.Value}"))));
}
