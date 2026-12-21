using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Ofdrw.Tool;

/// <summary>Bounded managed OFD file-encryption-key (FEK) wrap/unwrap primitive (GM/T 0099-2020
/// 附录 C / GB/T 32918.3-2016 5.4.3 KDF). Independently composed from the delivered SM3/SM4/SM2
/// primitives; no native provider. Two protection cases mirror upstream ofdrw-crypto:
/// <list type="bullet">
/// <item>Password (1.1.1): KEK = SM3-KDF(password_UTF8, 16); EncryptedWK = SM4-CBC-PKCS7(KEK, IV, FEK[16]) → 32 bytes.</item>
/// <item>Certificate (1.1.2): EncryptedWK = SM2Cipher DER (GB/T 35276-2017 7.2) of SM2-encrypt(publicKey, FEK[16])
/// in raw C1C3C2 layout; only the 16-byte FEK is encrypted, the IV is carried separately in plaintext.</item>
/// </list>
/// This is ONLY the per-user FEK wrap/unwrap crypto step. It is NOT the OFD document encryption
/// container (OFDEncryptor/OFDDecryptor, EncryptInfo/DecyptSeed/UserInfo XML serialization, package
/// integration, integrity protection or key management) — those are later increments. Callers supply
/// their own synthetic keys; nothing here reads real private keys or certificates. <c>userCert</c> is
/// carried as an opaque DER blob: this primitive does NOT parse it, does NOT extract a public key from
/// it, and does NOT verify that <c>publicKey</c> corresponds to it (caller responsibility). No network.
/// Composes <see cref="Sm3ReferenceDigest"/>, <see cref="Sm4BlockCipher"/>, <see cref="Sm2Encryption"/>
/// and <see cref="Sm2CipherStructure"/> unchanged.</summary>
public static class OfdFekProtection
{
    public const int FekSize = 16;
    public const int IvSize = 16;
    public const int KekSize = 16;

    /// <summary>GM/T 0099-2020 A.1 password protection case (SM4-CBC, PKCS#7, 16-byte block).</summary>
    public const string PasswordCaseId = "1.1.1";

    /// <summary>GM/T 0099-2020 A.1 certificate protection case (SM4-CBC content, SM2 FEK wrap).</summary>
    public const string CertCaseId = "1.1.2";

    /// <summary>Derive the 16-byte key-encryption key (KEK) from a password via the GB/T 32918.3-2016
    /// 5.4.3 KDF over Z = password_UTF8: KEK = SM3(Z || 0x00000001)[0..16]. Mirrors upstream
    /// UserPasswordEncryptor.extendKey (KDF.extend(SM3, password_UTF8, 16)). Throws on an empty or
    /// over-budget password.</summary>
    public static byte[] DeriveKek(string password, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidatePassword(password, l);
        var pwBytes = Encoding.UTF8.GetBytes(password);
        try { return Kdf(pwBytes, KekSize); }
        finally { CryptographicOperations.ZeroMemory(pwBytes); }
    }

    /// <summary>Wrap a 16-byte FEK under a password (case 1.1.1). EncryptedWK = SM4-CBC-PKCS7(KEK, IV, FEK)
    /// (32 bytes); the IV is carried in plaintext. <paramref name="userName"/> is required non-empty
    /// (mirrors upstream). Throws on malformed FEK/IV, an empty username/password or budget violations.</summary>
    public static OfdFekUserInfo PasswordWrap(string password, ReadOnlySpan<byte> fek, ReadOnlySpan<byte> iv, string userName, string? userType = null, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidatePassword(password, l);
        ValidateUserName(userName);
        ValidateFekIv(fek, iv);
        var pwBytes = Encoding.UTF8.GetBytes(password);
        byte[]? kek = null;
        try
        {
            kek = Kdf(pwBytes, KekSize);
            var encryptedWk = Sm4BlockCipher.EncryptCbc(kek, iv, fek);
            return new OfdFekUserInfo(PasswordCaseId, iv.ToArray(), encryptedWk, userName, userType, UserCert: null);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pwBytes);
            if (kek is not null) CryptographicOperations.ZeroMemory(kek);
        }
    }

    /// <summary>Unwrap a password-protected FEK (case 1.1.1). Validates the protection case, derives the
    /// KEK and SM4-CBC-decrypts EncryptedWK; the recovered FEK and the carried IV must both be 16 bytes.
    /// A wrong password or corrupt data surfaces as <see cref="InvalidDataException"/> (mirrors upstream
    /// "口令解密失败：口令错误或数据损坏").</summary>
    public static FekUnwrapResult PasswordUnwrap(string password, OfdFekUserInfo userInfo, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidatePassword(password, l);
        ValidateUserInfo(userInfo, PasswordCaseId, l);
        var pwBytes = Encoding.UTF8.GetBytes(password);
        byte[]? kek = null;
        byte[] fek;
        try
        {
            kek = Kdf(pwBytes, KekSize);
            fek = Sm4BlockCipher.DecryptCbc(kek, userInfo.Iv, userInfo.EncryptedWk);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("OFD password FEK unwrap failed: wrong password or corrupt EncryptedWK.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pwBytes);
            if (kek is not null) CryptographicOperations.ZeroMemory(kek);
        }
        return new FekUnwrapResult(fek, userInfo.Iv);
    }

    /// <summary>Wrap a 16-byte FEK under an SM2 public key (case 1.1.2) with a fresh random nonce.
    /// EncryptedWK = SM2Cipher DER of SM2-encrypt(publicKey, FEK) (C1C3C2); the IV is carried in plaintext.
    /// <paramref name="userCert"/> is a required non-empty opaque DER blob carried into UserInfo.UserCert
    /// (NOT parsed or matched against <paramref name="publicKey"/>). <paramref name="userName"/> is required
    /// non-empty. Throws on malformed key/FEK/IV, an empty username/certificate or budget violations.</summary>
    public static OfdFekUserInfo CertWrap(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> fek, ReadOnlySpan<byte> iv, byte[] userCert, string userName, string? userType = null, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateUserName(userName);
        ValidateUserCert(userCert, l);
        ValidateFekIv(fek, iv);
        var c1c3c2 = Sm2Encryption.Encrypt(publicKey, fek);
        return BuildCertUserInfo(c1c3c2, iv, userCert, userName, userType);
    }

    /// <summary>Certificate wrap with a caller-fixed SM2 nonce k. For standard known-answer tests ONLY:
    /// a fixed or reused k leaks the shared secret, so never use this with real keys. Otherwise identical
    /// to <see cref="CertWrap"/>.</summary>
    public static OfdFekUserInfo CertWrapWithFixedK(ReadOnlySpan<byte> publicKey, ReadOnlySpan<byte> fek, ReadOnlySpan<byte> iv, ReadOnlySpan<byte> k, byte[] userCert, string userName, string? userType = null, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateUserName(userName);
        ValidateUserCert(userCert, l);
        ValidateFekIv(fek, iv);
        var c1c3c2 = Sm2Encryption.EncryptWithFixedK(publicKey, fek, k);
        return BuildCertUserInfo(c1c3c2, iv, userCert, userName, userType);
    }

    /// <summary>Unwrap a certificate-protected FEK (case 1.1.2) with a 32-byte SM2 private scalar.
    /// Parses the EncryptedWK DER, converts to raw C1C3C2 and SM2-decrypts; the recovered FEK and the
    /// carried IV must both be 16 bytes. A malformed DER surfaces as "cannot parse EncryptedWK DER";
    /// a wrong key or tampered data as "key mismatch or corrupt data" (mirrors upstream).</summary>
    public static FekUnwrapResult CertUnwrap(ReadOnlySpan<byte> privateKey, OfdFekUserInfo userInfo, OfdFekLimits? limits = null)
    {
        var l = Resolve(limits);
        ValidateUserInfo(userInfo, CertCaseId, l);
        Sm2Cipher cipher;
        try
        {
            cipher = Sm2CipherStructure.Parse(userInfo.EncryptedWk);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("OFD certificate FEK unwrap failed: cannot parse EncryptedWK DER.", ex);
        }
        var c1c3c2 = Sm2CipherStructure.ToC1C3C2(cipher);
        byte[] fek;
        try
        {
            fek = Sm2Encryption.Decrypt(privateKey, c1c3c2);
        }
        catch (InvalidDataException ex)
        {
            throw new InvalidDataException("OFD certificate FEK unwrap failed: key mismatch or corrupt data.", ex);
        }
        finally
        {
            CryptographicOperations.ZeroMemory(c1c3c2);
        }
        return new FekUnwrapResult(fek, userInfo.Iv);
    }

    private static OfdFekUserInfo BuildCertUserInfo(byte[] c1c3c2, ReadOnlySpan<byte> iv, byte[] userCert, string userName, string? userType)
    {
        var cipher = Sm2CipherStructure.FromC1C3C2(c1c3c2);
        var encryptedWk = Sm2CipherStructure.ToDer(cipher);
        return new OfdFekUserInfo(CertCaseId, iv.ToArray(), encryptedWk, userName, userType, userCert);
    }

    // GB/T 32918.3-2016 5.4.3 KDF over an arbitrary Z: SM3(Z || ct_be32) for ct = 1..ceil(klen/32),
    // concatenated and truncated to klen bytes. Same counter convention as Sm2Encryption.Kdf (which is
    // hard-wired to Z = x2||y2); here Z is the password UTF-8 bytes and klen is always 16.
    private static byte[] Kdf(ReadOnlySpan<byte> z, int klen)
    {
        const int v = 32;
        var blocks = (klen + v - 1) / v;
        var output = new byte[klen];
        var block = new byte[z.Length + 4];
        try
        {
            z.CopyTo(block);
            var off = 0;
            for (var ct = 1; ct <= blocks; ct++)
            {
                BinaryPrimitives.WriteUInt32BigEndian(block.AsSpan(z.Length), (uint)ct);
                var ha = Sm3ReferenceDigest.HashData(block);
                try
                {
                    var take = Math.Min(v, klen - off);
                    ha.AsSpan(0, take).CopyTo(output.AsSpan(off));
                    off += take;
                }
                finally { CryptographicOperations.ZeroMemory(ha); }
            }
            return output;
        }
        finally { CryptographicOperations.ZeroMemory(block); }
    }

    private static OfdFekLimits Resolve(OfdFekLimits? limits)
    {
        var l = limits ?? new OfdFekLimits();
        if (l.MaxPasswordChars is < 1 or > 65536) throw new ArgumentOutOfRangeException(nameof(limits), "OFD FEK password budget must be 1..65536 chars.");
        if (l.MaxEncryptedWkBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "OFD FEK EncryptedWK budget must be 1..64MiB.");
        if (l.MaxCertificateBytes is < 1 or > 64 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits), "OFD FEK certificate budget must be 1..64MiB.");
        return l;
    }

    private static void ValidatePassword(string password, OfdFekLimits l)
    {
        if (string.IsNullOrEmpty(password)) throw new ArgumentException("OFD FEK password must be non-empty.", nameof(password));
        if (password.Length > l.MaxPasswordChars) throw new InvalidDataException("OFD FEK password budget exceeded.");
    }

    private static void ValidateUserName(string userName)
    {
        if (string.IsNullOrEmpty(userName)) throw new ArgumentException("OFD FEK userName must be non-empty.", nameof(userName));
    }

    private static void ValidateFekIv(ReadOnlySpan<byte> fek, ReadOnlySpan<byte> iv)
    {
        if (fek.Length != FekSize) throw new ArgumentException("OFD FEK must be 16 bytes.", nameof(fek));
        if (iv.Length != IvSize) throw new ArgumentException("OFD FEK IV must be 16 bytes.", nameof(iv));
    }

    private static void ValidateUserCert(byte[] userCert, OfdFekLimits l)
    {
        if (userCert is null || userCert.Length == 0) throw new ArgumentException("OFD FEK certificate wrap requires a non-empty userCert DER blob.", nameof(userCert));
        if (userCert.Length > l.MaxCertificateBytes) throw new InvalidDataException("OFD FEK certificate budget exceeded.");
    }

    private static void ValidateUserInfo(OfdFekUserInfo userInfo, string expectedCaseId, OfdFekLimits l)
    {
        if (userInfo is null) throw new ArgumentNullException(nameof(userInfo));
        if (userInfo.EncryptCaseId != expectedCaseId) throw new ArgumentException($"OFD FEK unwrap requires protection case {expectedCaseId}, got '{userInfo.EncryptCaseId}'.", nameof(userInfo));
        if (userInfo.Iv is null || userInfo.Iv.Length != IvSize) throw new ArgumentException("OFD FEK UserInfo IV must be 16 bytes.", nameof(userInfo));
        if (userInfo.EncryptedWk is null || userInfo.EncryptedWk.Length == 0) throw new ArgumentException("OFD FEK UserInfo EncryptedWK must be non-empty.", nameof(userInfo));
        if (userInfo.EncryptedWk.Length > l.MaxEncryptedWkBytes) throw new InvalidDataException("OFD FEK EncryptedWK budget exceeded.");
    }
}

/// <summary>Input budgets for the bounded OFD FEK wrap/unwrap primitive; each over-limit input is
/// explicitly refused. Password length is in UTF-16 chars; EncryptedWK/certificate budgets are bytes.</summary>
public sealed record OfdFekLimits(int MaxPasswordChars = 4096, int MaxEncryptedWkBytes = 1024 * 1024, int MaxCertificateBytes = 1024 * 1024);

/// <summary>The recovered file-encryption key and initialization vector, mirroring upstream DecryptResult:
/// both are validated to be exactly 16 bytes and defensively cloned. Used for SM4-CBC content decryption.</summary>
public sealed record FekUnwrapResult
{
    public byte[] Fek { get; }
    public byte[] Iv { get; }

    public FekUnwrapResult(byte[] fek, byte[] iv)
    {
        if (fek is null || fek.Length != OfdFekProtection.FekSize) throw new ArgumentException("OFD FEK unwrap result FEK must be 16 bytes.", nameof(fek));
        if (iv is null || iv.Length != OfdFekProtection.IvSize) throw new ArgumentException("OFD FEK unwrap result IV must be 16 bytes.", nameof(iv));
        Fek = (byte[])fek.Clone();
        Iv = (byte[])iv.Clone();
    }
}

/// <summary>Typed carrier mirroring the upstream UserInfo element (GM/T 0099-2020 附录 C.1) fields:
/// EncryptCaseId (1.1.1/1.1.2), IVValue (plaintext, 16 bytes), EncryptedWK (required), and the optional
/// UserName/UserType/UserCert. This is ONLY an in-memory carrier — XML (de)serialization into the OFD
/// decryptseed.dat container is a later increment. UserType defaults to "User" on read upstream; here it
/// is carried verbatim (null when absent). UserCert is null for password mode and an opaque DER blob for
/// certificate mode.</summary>
public sealed record OfdFekUserInfo(
    string EncryptCaseId,
    byte[] Iv,
    byte[] EncryptedWk,
    string? UserName = null,
    string? UserType = null,
    byte[]? UserCert = null);