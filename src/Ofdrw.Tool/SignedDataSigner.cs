using System.Text;

namespace Ofdrw.Tool;

/// <summary>Budgets for the GB/T 35275 SignedData signature production container; every limit refuses explicitly.</summary>
public sealed record SignedDataSignerLimits(
    int MaxOriginalBytes = 1024 * 1024,
    int MaxCertificateBytes = 1024 * 1024);

/// <summary>Bounded GB/T 35275-2017 / GM/T 0099-2020 7.2.2 digital-signature PRODUCTION container, mirroring
/// upstream org.ofdrw.sign.signContainer.GBT35275DSContainer.sign: the attached content is SM3(original) (or its
/// Base64 text when enableFileHashBase64 is set), the encryptedDigest is a real SM2-with-SM3 signature over that
/// attached content, and the result is wrapped in the GM ContentInfo envelope by <see cref="SignedDataBuilder"/>.
/// Composes <see cref="Sm3ReferenceDigest"/>, the managed <see cref="Sm2Signature"/> sign primitive and the
/// SignedData write path; the raw 64-byte r||s signature is bridged to the GB/T 35276-2017 7.3 DER
/// SEQUENCE { r INTEGER, s INTEGER } that the builder embeds verbatim and <see cref="SignedDataVerifier"/> expects.
/// The caller supplies a synthetic private scalar and a certificate whose SM2 public key corresponds to it (as
/// upstream trusts the caller to provide a matching pair); the certificate is copied verbatim and its issuer Name
/// and serialNumber are extracted by the builder. NO certificate chain/trust/CRL/OCSP or validity-time check is
/// performed, no real private key/certificate/SignedValue is read from any store or file, and nothing is decrypted,
/// executed or fetched. The produced envelope is signature/digest-consistent (verifiable by SignedDataVerifier);
/// certificate trust remains NOT_VERIFIED. This is the signature-production primitive container, NOT the full OFD
/// document signing flow (SignedValue/SignedInfo XML, seal appearance, package write). Every byte budget refuses
/// explicitly.</summary>
public static class SignedDataSigner
{
    /// <summary>Sign <paramref name="original"/> with a fresh random nonce (GB/T 32918.2) and return the full GM
    /// ContentInfo envelope DER. <paramref name="enableFileHashBase64"/> selects the compatible variant whose
    /// attached content (and signed message) is the Base64 TEXT of SM3(original) rather than the raw digest.</summary>
    public static byte[] Sign(byte[] original, byte[] privateKey, byte[] certificateDer, bool enableFileHashBase64 = false, SignedDataSignerLimits? limits = null)
        => Produce(original, privateKey, certificateDer, enableFileHashBase64, limits, null);

    /// <summary>Sign with a caller-fixed nonce <paramref name="k"/>. For standard known-answer tests ONLY: a fixed
    /// or reused k leaks the private key, so never use this with real keys. Returns the same envelope as Sign.</summary>
    public static byte[] SignWithFixedK(byte[] original, byte[] privateKey, byte[] certificateDer, byte[] k, bool enableFileHashBase64 = false, SignedDataSignerLimits? limits = null)
        => Produce(original, privateKey, certificateDer, enableFileHashBase64, limits, k);

    private static byte[] Produce(byte[] original, byte[] privateKey, byte[] certificateDer, bool enableFileHashBase64, SignedDataSignerLimits? limits, byte[]? k)
    {
        var l = limits ?? new SignedDataSignerLimits();
        if (original is null) throw new ArgumentNullException(nameof(original));
        if (original.Length > l.MaxOriginalBytes) throw new InvalidDataException("SignedData original byte limit exceeded.");
        if (privateKey is null) throw new ArgumentNullException(nameof(privateKey));
        if (certificateDer is null) throw new ArgumentNullException(nameof(certificateDer));

        var digest = Sm3ReferenceDigest.HashData(original);
        var attached = enableFileHashBase64 ? Encoding.ASCII.GetBytes(Convert.ToBase64String(digest)) : digest;
        var raw = k is null
            ? Sm2Signature.Sign(privateKey, attached, Sm2Signature.DefaultUserId)
            : Sm2Signature.SignWithFixedK(privateKey, attached, Sm2Signature.DefaultUserId, k);
        var signatureDer = DerWriter.Sequence(
            DerWriter.Integer(raw.AsSpan(0, Sm2Signature.FieldSize)),
            DerWriter.Integer(raw.AsSpan(Sm2Signature.FieldSize)));
        return SignedDataBuilder.Build(attached, signatureDer, certificateDer, new SignedDataBuilderLimits(MaxCertificateBytes: l.MaxCertificateBytes));
    }
}