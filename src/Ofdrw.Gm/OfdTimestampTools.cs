using System.Globalization;
using System.Security.Cryptography;

namespace Ofdrw.Tool;

/// <summary>Parsed and verified RFC 3161 / GM/T 0033 Time-Stamp Token summary.</summary>
public sealed record OfdTimestampInfo(
    int Version,
    string PolicyOid,
    string HashAlgorithmOid,
    byte[] MessageImprint,
    byte[] SerialNumber,
    DateTimeOffset GenTimeUtc,
    byte[]? Nonce,
    string? TsaSignerSubject,
    bool ImprintMatches,
    bool SignatureValid,
    string CertificateTrustStatus,
    string Hit);

/// <summary>Pure managed RFC 3161 / GM/T 0033 Time-Stamp Protocol (TSP) helper.
/// Builds DER <c>TimeStampReq</c>, extracts tokens from <c>TimeStampResp</c>, creates deterministic
/// SM2 <c>TimeStampToken</c> envelopes for testing/local TSA, and verifies tokens (messageImprint,
/// CMS signature via SM2/RSA/ECDSA, and optional X.509 certificate trust chain). Performs no network I/O.</summary>
public static class OfdTimestampTools
{
    public const string DefaultSm2TsaPolicyOid = "1.2.156.10197.6.1.4.2.100";
    internal const string TstInfoOid = SignedDataStructure.TstInfoContentType;

    /// <summary>Build a DER-encoded RFC 3161 <c>TimeStampReq</c> for <paramref name="data"/>.</summary>
    public static byte[] CreateTimeStampRequest(
        byte[] data,
        string hashAlgorithmOid = SignedDataVerifier.Sm3,
        byte[]? nonce = null,
        bool certReq = true)
    {
        ArgumentNullException.ThrowIfNull(data);
        var digest = SignedDataVerifier.ComputeHash(hashAlgorithmOid, data);
        var algId = DerWriter.Sequence(DerWriter.Oid(hashAlgorithmOid), DerWriter.Null());
        var imprint = DerWriter.Sequence(algId, DerWriter.OctetString(digest));

        var fields = new List<byte[]>
        {
            DerWriter.Integer([0x01]), // version = 1
            imprint
        };
        if (nonce is { Length: > 0 })
            fields.Add(DerWriter.Integer(EnsurePositiveInt(nonce)));
        if (certReq)
            fields.Add(DerWriter.Boolean(true));
        return DerWriter.Sequence(fields.ToArray());
    }

    /// <summary>Wrap a DER <c>TimeStampToken</c> in an RFC 3161 <c>TimeStampResp</c> with status <c>granted (0)</c>.</summary>
    public static byte[] WrapTimeStampResponse(byte[] tokenDer)
    {
        ArgumentNullException.ThrowIfNull(tokenDer);
        var statusInfo = DerWriter.Sequence(DerWriter.Integer([0x00]));
        return DerWriter.Sequence(statusInfo, tokenDer);
    }

    /// <summary>Parse a DER <c>TimeStampResp</c>, verify PKIStatus is granted (0 or 1), and return the raw <c>TimeStampToken</c> DER.</summary>
    public static byte[] ExtractTokenFromResponse(byte[] tsrDer)
    {
        ArgumentNullException.ThrowIfNull(tsrDer);
        var root = DerReader.ParseBer(tsrDer, new DerLimits(1024 * 1024, 24, 128, 10000));
        if (root.Tag != 0x30 || root.Children is null || root.Children.Length < 1)
            throw new InvalidDataException("Malformed TimeStampResp SEQUENCE.");
        var statusInfo = root.Children[0];
        if (statusInfo.Tag != 0x30 || statusInfo.Children is null || statusInfo.Children.Length < 1 || statusInfo.Children[0].Tag != 0x02)
            throw new InvalidDataException("Malformed PKIStatusInfo in TimeStampResp.");
        var status = X509Structure.Integer(statusInfo.Children[0]);
        if (status is not (0 or 1))
            throw new InvalidDataException($"TSA rejected timestamp request with PKIStatus={status}.");
        if (root.Children.Length < 2)
            throw new InvalidDataException("TimeStampResp missing timeStampToken.");
        return root.Children[1].Encoded.ToArray();
    }

    /// <summary>Create a deterministic SM2-with-SM3 RFC 3161 / GM/T 0033 <c>TimeStampToken</c> (CMS SignedData v3 wrapping <c>TSTInfo</c>).</summary>
    public static byte[] CreateSm2TimeStampToken(
        byte[] data,
        byte[] tsaPrivateKey,
        byte[] tsaCertDer,
        DateTimeOffset genTimeUtc,
        string policyOid = DefaultSm2TsaPolicyOid,
        byte[]? serial = null,
        byte[]? nonce = null,
        byte[]? fixedK = null)
    {
        ArgumentNullException.ThrowIfNull(data);
        ArgumentNullException.ThrowIfNull(tsaPrivateKey);
        ArgumentNullException.ThrowIfNull(tsaCertDer);

        var digest = Sm3ReferenceDigest.HashData(data);
        var ser = serial is { Length: > 0 } ? EnsurePositiveInt(serial) : [0x01];
        var genTimeStr = genTimeUtc.ToUniversalTime().ToString("yyyyMMddHHmmss'Z'", CultureInfo.InvariantCulture);

        var tstFields = new List<byte[]>
        {
            DerWriter.Integer([0x01]), // version = 1
            DerWriter.Oid(policyOid),
            DerWriter.Sequence(DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.Sm3), DerWriter.Null()), DerWriter.OctetString(digest)),
            DerWriter.Integer(ser),
            DerWriter.Tlv(0x18, System.Text.Encoding.ASCII.GetBytes(genTimeStr)) // GeneralizedTime
        };
        if (nonce is { Length: > 0 })
            tstFields.Add(DerWriter.Integer(EnsurePositiveInt(nonce)));
        var tstInfoDer = DerWriter.Sequence(tstFields.ToArray());

        // Build CMS SignerInfo with authenticatedAttributes (contentType + messageDigest + signingTime)
        var tstDigest = Sm3ReferenceDigest.HashData(tstInfoDer);
        var attrCt = DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.AttrContentType), DerWriter.Set(DerWriter.Oid(TstInfoOid)));
        var attrMd = DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.AttrMessageDigest), DerWriter.Set(DerWriter.OctetString(tstDigest)));
        var attrSetDer = DerWriter.Set(attrCt, attrMd);

        var rawSig = fixedK is null
            ? Sm2Signature.Sign(tsaPrivateKey, attrSetDer, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(tsaPrivateKey, attrSetDer, Sm2Signature.DefaultUserId, fixedK);
        var derSig = DerWriter.Sequence(
            DerWriter.Integer(rawSig.AsSpan(0, Sm2Signature.FieldSize)),
            DerWriter.Integer(rawSig.AsSpan(Sm2Signature.FieldSize)));

        var certParsed = X509Structure.ParseCertificate(tsaCertDer);
        var issuerDer = ExtractIssuerDer(tsaCertDer);
        var authImplicit = DerWriter.Tlv(0xA0, [.. attrCt, .. attrMd]);
        var signerInfo = DerWriter.Sequence(
            DerWriter.Integer([0x01]),
            DerWriter.Sequence(issuerDer, DerWriter.Integer(EnsurePositiveInt(certParsed.Tbs.SerialNumber))),
            DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.Sm3), DerWriter.Null()),
            authImplicit,
            DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.Sm2SignWithSm3), DerWriter.Null()),
            DerWriter.OctetString(derSig));

        var contentInfo = DerWriter.Sequence(
            DerWriter.Oid(TstInfoOid),
            DerWriter.ExplicitTag(0, DerWriter.OctetString(tstInfoDer)));
        var signedData = DerWriter.Sequence(
            DerWriter.Integer([0x03]), // RFC 3161 SignedData v3
            DerWriter.Set(DerWriter.Sequence(DerWriter.Oid(SignedDataVerifier.Sm3), DerWriter.Null())),
            contentInfo,
            DerWriter.ExplicitTag(0, tsaCertDer),
            DerWriter.Set(signerInfo));

        return DerWriter.Sequence(
            DerWriter.Oid(SignedDataStructure.Pkcs7SignedData),
            DerWriter.ExplicitTag(0, signedData));
    }

    /// <summary>Verify an RFC 3161 / GM/T 0033 <c>TimeStampToken</c> against <paramref name="originalData"/>
    /// and optionally validate the TSA signer certificate against <paramref name="trust"/>.</summary>
    public static OfdTimestampInfo VerifyTimeStampToken(
        byte[] tokenDer,
        byte[] originalData,
        OfdTrustVerificationOptions? trust = null)
    {
        ArgumentNullException.ThrowIfNull(tokenDer);
        ArgumentNullException.ThrowIfNull(originalData);

        var env = SignedDataStructure.Parse(tokenDer, new SignedDataLimits
        {
            AllowDetachedContent = true,
            AllowBer = true
        });
        if (env.SignedData.ContentInfo.ContentType != TstInfoOid)
            throw new InvalidDataException($"TimeStampToken contentType must be id-ct-TSTInfo ({TstInfoOid}).");

        var tstBytes = env.SignedData.ContentInfo.Content;
        var tstNode = DerReader.ParseBer(tstBytes, new DerLimits(1024 * 1024, 16, 64, 1024));
        if (tstNode.Tag != 0x30 || tstNode.Children is null || tstNode.Children.Length < 5)
            throw new InvalidDataException("Malformed TSTInfo SEQUENCE.");

        var kids = tstNode.Children;
        var version = (int)X509Structure.Integer(kids[0]);
        var policyOid = X509Structure.Oid(kids[1]);
        var miSeq = X509Structure.Sequence(kids[2]);
        if (miSeq.Length != 2) throw new InvalidDataException("Malformed TSTInfo messageImprint.");
        var hashAlg = X509Structure.ParseAlgorithmIdentifier(miSeq[0], new X509Limits());
        var imprint = miSeq[1].Tag == 0x04 ? miSeq[1].Content.ToArray() : throw new InvalidDataException("Malformed messageImprint hash.");
        var serial = kids[3].Tag == 0x02 ? kids[3].Content.ToArray() : throw new InvalidDataException("Malformed TSTInfo serialNumber.");
        var genTime = OfdCertificateTrust.ParseValidityTime(
            System.Text.Encoding.ASCII.GetString(kids[4].Content),
            kids[4].Tag == 0x18 ? "GeneralizedTime" : "UTCTime");

        byte[]? nonce = null;
        for (var i = 5; i < kids.Length; i++)
        {
            if (kids[i].Tag == 0x02) { nonce = kids[i].Content.ToArray(); break; }
        }

        var expectedImprint = SignedDataVerifier.ComputeHash(hashAlg.Algorithm, originalData);
        var imprintMatches = CryptographicOperations.FixedTimeEquals(expectedImprint, imprint);

        var verifyRes = SignedDataVerifier.Verify(tstBytes, tokenDer, new SignedDataVerifyLimits(AllowCompatibilityVariants: true));
        var sigValid = verifyRes.Info.Result;
        var signerSubject = verifyRes.Signers.FirstOrDefault(s => s.CertificateFound)?.CertificateSubject;

        var trustStatus = "NOT_VERIFIED";
        var hit = !imprintMatches ? "Timestamp messageImprint mismatch."
            : !sigValid ? verifyRes.Info.Hit
            : "";

        if (trust is { TrustAnchors.Count: > 0 })
        {
            var signerCerts = env.SignedData.Certificates;
            if (signerCerts.Count == 0)
            {
                trustStatus = "UNTRUSTED";
                if (string.IsNullOrEmpty(hit)) hit = "No TSA certificate embedded in TimeStampToken.";
            }
            else
            {
                var effectiveTrust = trust with
                {
                    IntermediateCertificates = signerCerts.Count > 1
                        ? (trust.IntermediateCertificates ?? []).Concat(signerCerts.Skip(1)).ToArray()
                        : trust.IntermediateCertificates,
                    ValidationTimeUtc = trust.ValidationTimeUtc ?? genTime
                };
                var tr = OfdCertificateTrust.VerifyChain(signerCerts[0], effectiveTrust);
                trustStatus = tr.Status;
                if (!tr.Trusted && string.IsNullOrEmpty(hit)) hit = tr.Hit;
            }
        }

        return new OfdTimestampInfo(
            version, policyOid, hashAlg.Algorithm, imprint, serial, genTime, nonce,
            signerSubject, imprintMatches, sigValid, trustStatus, hit);
    }

    private static byte[] EnsurePositiveInt(byte[] raw)
    {
        if (raw.Length == 0) return [0x00];
        if ((raw[0] & 0x80) != 0) return [0x00, .. raw];
        return raw;
    }

    private static byte[] ExtractIssuerDer(byte[] certDer)
    {
        var root = DerReader.Parse(certDer, new DerLimits(1024 * 1024, 16, 4096, 100000));
        var tbs = root.Children![0].Children!;
        var off = tbs[0].Tag == 0xA0 ? 1 : 0;
        return tbs[off + 2].Encoded.ToArray();
    }
}
