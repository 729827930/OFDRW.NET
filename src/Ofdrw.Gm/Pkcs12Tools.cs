using System.Security.Cryptography;
using System.Text;

namespace Ofdrw.Tool;

/// <summary>Budgets for pure managed SM2 PKCS#12 (.p12/.pfx) export and inspection; every limit refuses explicitly.</summary>
public sealed record Pkcs12Limits(
    int MaxInputBytes = 4 * 1024 * 1024,
    int MaxPasswordChars = 1024,
    int MaxIterations = 1_000_000,
    int MaxCertificates = 64);

/// <summary>Options controlling deterministic or random-salt pure managed SM2 PKCS#12 export.</summary>
public sealed record Pkcs12ExportOptions(
    string? FriendlyName = null,
    int Pbkdf2Iterations = 2048,
    int MacIterations = 2048,
    byte[]? FixedKeySalt = null,
    byte[]? FixedKeyIv = null,
    byte[]? FixedCertSalt = null,
    byte[]? FixedCertIv = null,
    byte[]? FixedMacSalt = null);

/// <summary>Decoded private key scalar, leaf certificate DER, chain certificates, and optional bag attributes from PKCS#12.</summary>
public sealed record Pkcs12LoadedIdentity(
    byte[] PrivateKey,
    byte[] CertificateDer,
    IReadOnlyList<byte[]> CertificateChainDer,
    string? FriendlyName,
    byte[]? LocalKeyId);

/// <summary>Pure managed RFC 7292 PKCS#12 (.p12 / .pfx) exporter and loader for SM2 private keys and X.509
/// certificates (OpenSSL 3.x / Java PKCS12 PBES2 AES-CBC + PBKDF2-HMAC-SHA256 + HMAC-SHA256 MacData compatible,
/// plus legacy PKCS#12 3DES-CBC read support). Operates strictly in memory on caller-supplied DER bytes/files
/// without touching Windows CNG or OS certificate stores.</summary>
public static class Pkcs12Tools
{
    private const string Pkcs7DataOid = "1.2.840.113549.1.7.1";
    private const string Pkcs7EncryptedDataOid = "1.2.840.113549.1.7.6";
    private const string Pkcs5Pbes2Oid = "1.2.840.113549.1.5.13";
    private const string Pkcs5Pbkdf2Oid = "1.2.840.113549.1.5.12";
    private const string HmacSha1Oid = "1.2.840.113549.2.7";
    private const string HmacSha256Oid = "1.2.840.113549.2.9";
    private const string HmacSha384Oid = "1.2.840.113549.2.10";
    private const string HmacSha512Oid = "1.2.840.113549.2.11";
    private const string Aes128CbcOid = "2.16.840.1.101.3.4.1.2";
    private const string Aes192CbcOid = "2.16.840.1.101.3.4.1.22";
    private const string Aes256CbcOid = "2.16.840.1.101.3.4.1.42";
    private const string Sm4CbcOid = "1.2.156.10197.1.104.2";
    private const string PbeWithShaAnd3DesCbcOid = "1.2.840.113549.1.12.1.3";
    private const string PbeWithShaAnd128BitRc2CbcOid = "1.2.840.113549.1.12.1.5";
    private const string PbeWithShaAnd40BitRc2CbcOid = "1.2.840.113549.1.12.1.6";
    private const string Pbmac1Oid = "1.2.840.113549.1.5.14";
    private const string Sm3Oid = "1.2.156.10197.1.401";
    private const string HmacSm3Oid = "1.2.156.10197.1.401.2";
    private const string Sha1Oid = "1.3.14.3.2.26";
    private const string Sha256Oid = "2.16.840.1.101.3.4.2.1";
    private const string Sha384Oid = "2.16.840.1.101.3.4.2.2";
    private const string Sha512Oid = "2.16.840.1.101.3.4.2.3";
    private const string KeyBagOid = "1.2.840.113549.1.12.10.1.1";
    private const string Pkcs8ShroudedKeyBagOid = "1.2.840.113549.1.12.10.1.2";
    private const string CertBagOid = "1.2.840.113549.1.12.10.1.3";
    private const string X509CertTypeOid = "1.2.840.113549.1.9.22.1";
    private const string FriendlyNameOid = "1.2.840.113549.1.9.20";
    private const string LocalKeyIdOid = "1.2.840.113549.1.9.21";

    public static byte[] ExportSm2Pkcs12(
        byte[] privateKey32,
        byte[] leafCertificateDer,
        string password,
        IReadOnlyList<byte[]>? extraChainCerts = null,
        Pkcs12ExportOptions? options = null,
        Pkcs12Limits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(privateKey32);
        ArgumentNullException.ThrowIfNull(leafCertificateDer);
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length > l.MaxPasswordChars)
            throw new ArgumentOutOfRangeException(nameof(password), $"Password exceeds MaxPasswordChars ({l.MaxPasswordChars}).");

        _ = Sm2Curve.ParsePrivateScalar(privateKey32);
        _ = X509Structure.ParseCertificate(leafCertificateDer);
        var opts = options ?? new Pkcs12ExportOptions();
        if (opts.Pbkdf2Iterations < 1 || opts.Pbkdf2Iterations > l.MaxIterations)
            throw new ArgumentOutOfRangeException(nameof(options), "Pbkdf2Iterations out of range.");
        if (opts.MacIterations < 1 || opts.MacIterations > l.MaxIterations)
            throw new ArgumentOutOfRangeException(nameof(options), "MacIterations out of range.");

        var chain = new List<byte[]> { (byte[])leafCertificateDer.Clone() };
        if (extraChainCerts != null)
        {
            if (1 + extraChainCerts.Count > l.MaxCertificates)
                throw new InvalidDataException("Certificate chain count exceeds MaxCertificates.");
            foreach (var c in extraChainCerts)
            {
                _ = X509Structure.ParseCertificate(c);
                chain.Add((byte[])c.Clone());
            }
        }

        var localKeyId = SHA1.HashData(leafCertificateDer);
        var certBags = new List<byte[]>(chain.Count);
        for (var i = 0; i < chain.Count; i++)
        {
            var attrs = new List<byte[]>();
            if (i == 0)
            {
                if (!string.IsNullOrEmpty(opts.FriendlyName))
                    attrs.Add(BuildBagAttrFriendlyName(opts.FriendlyName));
                attrs.Add(BuildBagAttrLocalKeyId(localKeyId));
            }
            var certVal = DerWriter.Sequence(DerWriter.Oid(X509CertTypeOid), DerWriter.ExplicitTag(0, DerWriter.OctetString(chain[i])));
            var bagChildren = new List<byte[]>
            {
                DerWriter.Oid(CertBagOid),
                DerWriter.ExplicitTag(0, certVal)
            };
            if (attrs.Count > 0) bagChildren.Add(DerWriter.Set(attrs.ToArray()));
            certBags.Add(DerWriter.Sequence(bagChildren.ToArray()));
        }
        var certContents = DerWriter.Sequence(certBags.ToArray());

        var certSalt = GetRandomOrFixed(opts.FixedCertSalt, 16);
        var certIv = GetRandomOrFixed(opts.FixedCertIv, 16);
        var (certAlgDer, certCipher) = EncryptPbes2Aes256Cbc(password, opts.Pbkdf2Iterations, certSalt, certIv, certContents);
        var encryptedCertContentInfo = DerWriter.Sequence(
            DerWriter.Oid(Pkcs7EncryptedDataOid),
            DerWriter.ExplicitTag(0, DerWriter.Sequence(
                DerWriter.Integer([0x00]),
                DerWriter.Sequence(
                    DerWriter.Oid(Pkcs7DataOid),
                    certAlgDer,
                    DerWriter.Tlv(0x80, certCipher)))));

        var pkcs8Der = PemLoader.EncodePkcs8Der(privateKey32);
        var keySalt = GetRandomOrFixed(opts.FixedKeySalt, 16);
        var keyIv = GetRandomOrFixed(opts.FixedKeyIv, 16);
        var (keyAlgDer, keyCipher) = EncryptPbes2Aes256Cbc(password, opts.Pbkdf2Iterations, keySalt, keyIv, pkcs8Der);
        var shroudedBagValue = DerWriter.Sequence(keyAlgDer, DerWriter.OctetString(keyCipher));

        var keyAttrs = new List<byte[]>();
        if (!string.IsNullOrEmpty(opts.FriendlyName))
            keyAttrs.Add(BuildBagAttrFriendlyName(opts.FriendlyName));
        keyAttrs.Add(BuildBagAttrLocalKeyId(localKeyId));
        var keyBag = DerWriter.Sequence(
            DerWriter.Oid(Pkcs8ShroudedKeyBagOid),
            DerWriter.ExplicitTag(0, shroudedBagValue),
            DerWriter.Set(keyAttrs.ToArray()));
        var keyContentInfo = DerWriter.Sequence(
            DerWriter.Oid(Pkcs7DataOid),
            DerWriter.ExplicitTag(0, DerWriter.OctetString(DerWriter.Sequence(keyBag))));

        var authSafeBytes = DerWriter.Sequence(encryptedCertContentInfo, keyContentInfo);
        var authSafeContentInfo = DerWriter.Sequence(
            DerWriter.Oid(Pkcs7DataOid),
            DerWriter.ExplicitTag(0, DerWriter.OctetString(authSafeBytes)));

        var macSalt = GetRandomOrFixed(opts.FixedMacSalt, 8);
        var macKey = Pkcs12Kdf(HashAlgorithmName.SHA256, 3, password, macSalt, opts.MacIterations, 32);
        var macDigest = HMACSHA256.HashData(macKey, authSafeBytes);
        var macData = DerWriter.Sequence(
            DerWriter.Sequence(
                DerWriter.Sequence(DerWriter.Oid(Sha256Oid), DerWriter.Null()),
                DerWriter.OctetString(macDigest)),
            DerWriter.OctetString(macSalt),
            IntPositive(opts.MacIterations));

        var pfx = DerWriter.Sequence(DerWriter.Integer([0x03]), authSafeContentInfo, macData);
        if (pfx.Length > l.MaxInputBytes)
            throw new InvalidDataException("Exported PKCS#12 exceeds MaxInputBytes limit.");
        return pfx;
    }

    public static Pkcs12LoadedIdentity LoadSm2Pkcs12(byte[] pfxDer, string password, Pkcs12Limits? limits = null)
    {
        var l = ResolveLimits(limits);
        ArgumentNullException.ThrowIfNull(pfxDer);
        ArgumentNullException.ThrowIfNull(password);
        if (password.Length > l.MaxPasswordChars)
            throw new ArgumentOutOfRangeException(nameof(password), $"Password exceeds MaxPasswordChars ({l.MaxPasswordChars}).");

        var root = DerReader.ParseBer(pfxDer, new DerLimits(l.MaxInputBytes, 24, 256, 10000));
        if (root.Tag != 0x30 || root.Children is null || root.Children.Length < 2)
            throw new InvalidDataException("Malformed PKCS#12 PFX sequence.");
        if (root.Children[0].Tag != 0x02 || root.Children[0].Content.Length != 1 || root.Children[0].Content[0] != 0x03)
            throw new InvalidDataException("Unsupported PKCS#12 PFX version (expected 3).");

        var authSafeCi = ExpectSeq(root.Children[1], 2, "authSafe ContentInfo");
        if (Oid(authSafeCi[0]) != Pkcs7DataOid)
            throw new NotSupportedException("PKCS#12 authSafe must use pkcs7-data ContentInfo.");
        var authSafeTag = ExpectTag(authSafeCi[1], 0xA0, 1, "authSafe content");
        var authSafeOctet = DerReader.FlattenOctetString(authSafeTag[0], "authSafe OCTET STRING");

        if (root.Children.Length < 3)
            throw new InvalidDataException("PKCS#12 MacData is missing.");
        VerifyMacData(root.Children[2], authSafeOctet, password, l);

        var authSafeNode = DerReader.ParseBer(authSafeOctet, new DerLimits(l.MaxInputBytes, 24, 256, 10000));
        var safeContentInfos = authSafeNode.Tag == 0x30 && authSafeNode.Children != null
            ? authSafeNode.Children
            : throw new InvalidDataException("AuthenticatedSafe must be a SEQUENCE.");

        byte[]? privKey = null;
        string? keyFriendlyName = null;
        byte[]? keyLocalId = null;
        var certs = new List<(byte[] Der, string? FriendlyName, byte[]? LocalKeyId)>();

        foreach (var ciNode in safeContentInfos)
        {
            var ci = ExpectSeq(ciNode, 2, "AuthenticatedSafe ContentInfo");
            var cType = Oid(ci[0]);
            var innerWrap = ExpectTag(ci[1], 0xA0, 1, "ContentInfo content")[0];
            byte[] safeContentsBytes;
            if (cType == Pkcs7DataOid)
            {
                safeContentsBytes = DerReader.FlattenOctetString(innerWrap, "pkcs7-data OCTET STRING");
            }
            else if (cType == Pkcs7EncryptedDataOid)
            {
                var ed = ExpectSeq(innerWrap, 2, "EncryptedData");
                var eci = ExpectSeq(ed[1], 3, "EncryptedContentInfo");
                if (Oid(eci[0]) != Pkcs7DataOid)
                    throw new NotSupportedException("PKCS#12 EncryptedContentInfo must carry pkcs7-data.");
                byte[] encBytes;
                if (eci[2].Tag == 0x80) encBytes = eci[2].Content.ToArray();
                else if (eci[2].Tag == 0xA0 && eci[2].Children is not null)
                {
                    using var msEnc = new MemoryStream();
                    foreach (var chunk in eci[2].Children!) msEnc.Write(DerReader.FlattenOctetString(chunk, "EncryptedContent chunk"));
                    encBytes = msEnc.ToArray();
                }
                else throw new InvalidDataException("EncryptedContentInfo missing [0] IMPLICIT ciphertext.");
                safeContentsBytes = DecryptAlg(eci[1], encBytes, password, l);
            }
            else
            {
                continue;
            }

            var safeContentsNode = DerReader.ParseBer(safeContentsBytes, new DerLimits(l.MaxInputBytes, 20, 256, 10000));
            if (safeContentsNode.Tag != 0x30 || safeContentsNode.Children is null)
                throw new InvalidDataException("SafeContents must be a SEQUENCE.");

            foreach (var bagNode in safeContentsNode.Children)
            {
                var bag = ExpectSeq(bagNode, 2, "SafeBag");
                var bagId = Oid(bag[0]);
                var bagVal = ExpectTag(bag[1], 0xA0, 1, "SafeBag value")[0];
                var (fname, lkid) = bag.Length >= 3 ? ParseBagAttrs(bag[2]) : (null, null);

                if (bagId == Pkcs8ShroudedKeyBagOid)
                {
                    if (privKey != null) throw new NotSupportedException("Multiple SM2 private keys in PKCS#12 are not supported.");
                    var epki = ExpectSeq(bagVal, 2, "EncryptedPrivateKeyInfo");
                    var encKey = ExpectPrim(epki[1], 0x04, "encryptedData OCTET STRING");
                    var pkcs8Bytes = DecryptAlg(epki[0], encKey, password, l);
                    privKey = PemLoader.ParsePkcs8Der(pkcs8Bytes).PrivateKey;
                    keyFriendlyName = fname;
                    keyLocalId = lkid;
                }
                else if (bagId == KeyBagOid)
                {
                    if (privKey != null) throw new NotSupportedException("Multiple SM2 private keys in PKCS#12 are not supported.");
                    privKey = PemLoader.ParsePkcs8Der(bagVal.Encoded.ToArray()).PrivateKey;
                    keyFriendlyName = fname;
                    keyLocalId = lkid;
                }
                else if (bagId == CertBagOid)
                {
                    if (certs.Count >= l.MaxCertificates)
                        throw new InvalidDataException("PKCS#12 certificate count exceeds MaxCertificates.");
                    var cb = ExpectSeq(bagVal, 2, "CertBag");
                    if (Oid(cb[0]) != X509CertTypeOid) continue;
                    var certDer = ExpectPrim(ExpectTag(cb[1], 0xA0, 1, "x509Certificate")[0], 0x04, "cert OCTET STRING");
                    _ = X509Structure.ParseCertificate(certDer);
                    certs.Add((certDer, fname, lkid));
                }
            }
        }

        if (privKey is null) throw new InvalidDataException("PKCS#12 contains no SM2 private key bag.");
        if (certs.Count == 0) throw new InvalidDataException("PKCS#12 contains no X.509 certificate bag.");

        var pub = Sm2Signature.DerivePublicKey(privKey);
        byte[]? leafCert = null;
        string? leafName = keyFriendlyName;
        byte[]? leafId = keyLocalId;

        if (keyLocalId != null)
        {
            foreach (var c in certs)
            {
                if (c.LocalKeyId != null && c.LocalKeyId.AsSpan().SequenceEqual(keyLocalId))
                {
                    var parsed = X509Structure.ParseCertificate(c.Der);
                    if (parsed.Tbs.SubjectPublicKeyInfo.PublicKey.AsSpan().SequenceEqual(pub))
                    {
                        leafCert = c.Der;
                        leafName ??= c.FriendlyName;
                        break;
                    }
                }
            }
        }
        if (leafCert is null)
        {
            foreach (var c in certs)
            {
                var parsed = X509Structure.ParseCertificate(c.Der);
                if (parsed.Tbs.SubjectPublicKeyInfo.PublicKey.AsSpan().SequenceEqual(pub))
                {
                    leafCert = c.Der;
                    leafName ??= c.FriendlyName;
                    leafId ??= c.LocalKeyId;
                    break;
                }
            }
        }
        if (leafCert is null)
            throw new InvalidDataException("PKCS#12 archive contains no certificate matching the private key.");

        var allCerts = certs.Select(x => x.Der).ToArray();
        return new Pkcs12LoadedIdentity(privKey, leafCert, Array.AsReadOnly(allCerts), leafName, leafId);
    }

    private static (byte[] AlgDer, byte[] Ciphertext) EncryptPbes2Aes256Cbc(
        string password, int iterations, byte[] salt, byte[] iv, byte[] plaintext)
    {
        var pwBytes = Encoding.UTF8.GetBytes(password);
        var key = Rfc2898DeriveBytes.Pbkdf2(pwBytes, salt, iterations, HashAlgorithmName.SHA256, 32);
        using var aes = Aes.Create();
        aes.Key = key;
        aes.IV = iv;
        aes.Mode = CipherMode.CBC;
        aes.Padding = PaddingMode.PKCS7;
        var cipher = aes.EncryptCbc(plaintext, iv, PaddingMode.PKCS7);

        var kdfParams = DerWriter.Sequence(
            DerWriter.OctetString(salt),
            IntPositive(iterations),
            DerWriter.Sequence(DerWriter.Oid(HmacSha256Oid), DerWriter.Null()));
        var pbes2Params = DerWriter.Sequence(
            DerWriter.Sequence(DerWriter.Oid(Pkcs5Pbkdf2Oid), kdfParams),
            DerWriter.Sequence(DerWriter.Oid(Aes256CbcOid), DerWriter.OctetString(iv)));
        var algDer = DerWriter.Sequence(DerWriter.Oid(Pkcs5Pbes2Oid), pbes2Params);
        return (algDer, cipher);
    }

    private static byte[] DecryptAlg(DerNode algNode, byte[] ciphertext, string password, Pkcs12Limits l)
    {
        var alg = ExpectSeq(algNode, 2, "AlgorithmIdentifier");
        var oid = Oid(alg[0]);
        if (oid == Pkcs5Pbes2Oid)
        {
            var p2 = ExpectSeq(alg[1], 2, "PBES2-params");
            var kdf = ExpectSeq(p2[0], 2, "PBES2 keyDerivationFunc");
            if (Oid(kdf[0]) != Pkcs5Pbkdf2Oid)
                throw new NotSupportedException($"Unsupported PBES2 KDF '{Oid(kdf[0])}'.");
            var kdfParams = ExpectSeq(kdf[1], 2, "PBKDF2-params");
            var salt = ExpectPrim(kdfParams[0], 0x04, "PBKDF2 salt");
            var iterations = ReadPositiveInt(kdfParams[1], l.MaxIterations, "PBKDF2 iterations");
            var idx = 2;
            if (idx < kdfParams.Length && kdfParams[idx].Tag == 0x02) idx++; // skip optional keyLength
            var prfAlg = HashAlgorithmName.SHA1;
            if (idx < kdfParams.Length)
            {
                var prfSeq = ExpectSeq(kdfParams[idx], 1, "PBKDF2 prf");
                prfAlg = Oid(prfSeq[0]) switch
                {
                    HmacSha1Oid => HashAlgorithmName.SHA1,
                    HmacSha256Oid => HashAlgorithmName.SHA256,
                    HmacSha384Oid => HashAlgorithmName.SHA384,
                    HmacSha512Oid => HashAlgorithmName.SHA512,
                    var u => throw new NotSupportedException($"Unsupported PBKDF2 PRF '{u}'.")
                };
            }

            var enc = ExpectSeq(p2[1], 2, "PBES2 encryptionScheme");
            var encOid = Oid(enc[0]);
            if (encOid == Sm4CbcOid)
            {
                var sm4Iv = ExpectPrim(enc[1], 0x04, "SM4 IV");
                if (sm4Iv.Length != 16) throw new InvalidDataException("SM4-CBC IV must be 16 bytes.");
                var sm4Key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, prfAlg, 16);
                try { return Sm4BlockCipher.DecryptCbc(sm4Key, sm4Iv, ciphertext); }
                catch (Exception ex) when (ex is InvalidDataException or CryptographicException)
                { throw new InvalidDataException("PKCS#12 SM4-CBC decryption failed (wrong password or corrupt archive).", ex); }
            }
            var keyBytes = encOid switch
            {
                Aes128CbcOid => 16,
                Aes192CbcOid => 24,
                Aes256CbcOid => 32,
                _ => throw new NotSupportedException($"Unsupported PBES2 encryption scheme '{encOid}'.")
            };
            var iv = ExpectPrim(enc[1], 0x04, "AES IV");
            if (iv.Length != 16) throw new InvalidDataException("AES-CBC IV must be 16 bytes.");

            var key = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), salt, iterations, prfAlg, keyBytes);
            using var aes = Aes.Create();
            aes.Key = key;
            return aes.DecryptCbc(ciphertext, iv, PaddingMode.PKCS7);
        }

        if (oid == PbeWithShaAnd3DesCbcOid)
        {
            var pbe = ExpectSeq(alg[1], 2, "pkcs-12PbeParams");
            var salt = ExpectPrim(pbe[0], 0x04, "pkcs-12PbeParams salt");
            var iterations = ReadPositiveInt(pbe[1], l.MaxIterations, "pkcs-12PbeParams iterations");
            var key = Pkcs12Kdf(HashAlgorithmName.SHA1, 1, password, salt, iterations, 24);
            var iv = Pkcs12Kdf(HashAlgorithmName.SHA1, 2, password, salt, iterations, 8);
            using var des = TripleDES.Create();
            des.Key = key;
            return des.DecryptCbc(ciphertext, iv, PaddingMode.PKCS7);
        }

        if (oid is PbeWithShaAnd40BitRc2CbcOid or PbeWithShaAnd128BitRc2CbcOid)
        {
            var pbe = ExpectSeq(alg[1], 2, "pkcs-12PbeParams");
            var salt = ExpectPrim(pbe[0], 0x04, "pkcs-12PbeParams salt");
            var iterations = ReadPositiveInt(pbe[1], l.MaxIterations, "pkcs-12PbeParams iterations");
            var keyBits = oid == PbeWithShaAnd40BitRc2CbcOid ? 40 : 128;
            var keyLen = keyBits / 8;
            var key = Pkcs12Kdf(HashAlgorithmName.SHA1, 1, password, salt, iterations, keyLen);
            var iv = Pkcs12Kdf(HashAlgorithmName.SHA1, 2, password, salt, iterations, 8);
            using var rc2 = RC2.Create();
            rc2.KeySize = keyBits;
            rc2.EffectiveKeySize = keyBits;
            rc2.Key = key;
            return rc2.DecryptCbc(ciphertext, iv, PaddingMode.PKCS7);
        }

        throw new NotSupportedException($"Unsupported PKCS#12 encryption algorithm '{oid}'.");
    }

    private static void VerifyMacData(DerNode macNode, byte[] authSafeOctet, string password, Pkcs12Limits l)
    {
        var macSeq = ExpectSeq(macNode, 2, "MacData");
        var digestInfo = ExpectSeq(macSeq[0], 2, "DigestInfo");
        var algSeq = ExpectSeq(digestInfo[0], 1, "DigestAlgorithm");
        var expectedDigest = ExpectPrim(digestInfo[1], 0x04, "MAC digest");
        var algOid = Oid(algSeq[0]);

        // RFC 9579 / OpenSSL 3.x PBMAC1
        if (algOid == Pbmac1Oid)
        {
            if (algSeq.Length < 2) throw new InvalidDataException("PBMAC1 missing parameters.");
            var p = ExpectSeq(algSeq[1], 2, "PBMAC1-params");
            var kdf = ExpectSeq(p[0], 2, "PBMAC1 keyDerivationFunc");
            if (Oid(kdf[0]) != Pkcs5Pbkdf2Oid)
                throw new NotSupportedException($"Unsupported PBMAC1 KDF '{Oid(kdf[0])}'.");
            var kdfParams = ExpectSeq(kdf[1], 2, "PBKDF2-params");
            var pbSalt = ExpectPrim(kdfParams[0], 0x04, "PBKDF2 salt");
            var pbIters = ReadPositiveInt(kdfParams[1], l.MaxIterations, "PBKDF2 iterations");
            var keyLen = 32;
            var idx = 2;
            if (idx < kdfParams.Length && kdfParams[idx].Tag == 0x02)
                keyLen = ReadPositiveInt(kdfParams[idx++], 128, "PBKDF2 keyLength");
            var prfAlg = HashAlgorithmName.SHA256;
            if (idx < kdfParams.Length)
            {
                var prfSeq = ExpectSeq(kdfParams[idx], 1, "PBKDF2 prf");
                prfAlg = Oid(prfSeq[0]) switch
                {
                    HmacSha1Oid => HashAlgorithmName.SHA1,
                    HmacSha256Oid => HashAlgorithmName.SHA256,
                    HmacSha384Oid => HashAlgorithmName.SHA384,
                    HmacSha512Oid => HashAlgorithmName.SHA512,
                    var u => throw new NotSupportedException($"Unsupported PBMAC1 PRF '{u}'.")
                };
            }
            var macAlg = ExpectSeq(p[1], 1, "PBMAC1 messageAuthScheme");
            var macOid = Oid(macAlg[0]);
            var derivedKey = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(password), pbSalt, pbIters, prfAlg, keyLen);
            var actualPbMac = macOid switch
            {
                HmacSm3Oid or Sm3Oid => Sm2KeyExchange.HmacSm3(derivedKey, authSafeOctet),
                HmacSha1Oid => HMACSHA1.HashData(derivedKey, authSafeOctet),
                HmacSha256Oid => HMACSHA256.HashData(derivedKey, authSafeOctet),
                HmacSha384Oid => HMACSHA384.HashData(derivedKey, authSafeOctet),
                HmacSha512Oid => HMACSHA512.HashData(derivedKey, authSafeOctet),
                var u => throw new NotSupportedException($"Unsupported PBMAC1 messageAuthScheme '{u}'.")
            };
            if (!CryptographicOperations.FixedTimeEquals(expectedDigest, actualPbMac))
                throw new InvalidDataException("PKCS#12 PBMAC1 verification failed (wrong password or corrupted file).");
            return;
        }

        var salt = ExpectPrim(macSeq[1], 0x04, "MAC salt");
        var iterations = macSeq.Length >= 3 ? ReadPositiveInt(macSeq[2], l.MaxIterations, "MAC iterations") : 1;

        if (algOid is Sm3Oid or HmacSm3Oid)
        {
            var sm3MacKey = Pkcs12KdfSm3(3, password, salt, iterations, 32);
            var actualSm3 = Sm2KeyExchange.HmacSm3(sm3MacKey, authSafeOctet);
            if (!CryptographicOperations.FixedTimeEquals(expectedDigest, actualSm3))
                throw new InvalidDataException("PKCS#12 SM3 MAC verification failed (wrong password or corrupted file).");
            return;
        }

        var (hashName, digestLen) = algOid switch
        {
            Sha1Oid => (HashAlgorithmName.SHA1, 20),
            Sha256Oid => (HashAlgorithmName.SHA256, 32),
            Sha384Oid => (HashAlgorithmName.SHA384, 48),
            Sha512Oid => (HashAlgorithmName.SHA512, 64),
            var u => throw new NotSupportedException($"Unsupported PKCS#12 MAC hash '{u}'.")
        };

        var macKey = Pkcs12Kdf(hashName, 3, password, salt, iterations, digestLen);
        var actualDigest = ComputeHmac(hashName, macKey, authSafeOctet);
        if (!CryptographicOperations.FixedTimeEquals(expectedDigest, actualDigest))
            throw new InvalidDataException("PKCS#12 MAC verification failed (wrong password or corrupted file).");
    }

    private static byte[] Pkcs12KdfSm3(byte idByte, string password, byte[] salt, int iterations, int keyLen)
    {
        const int v = 64, u = 32;
        var pwBytes = Encoding.BigEndianUnicode.GetBytes(password);
        var pWithNull = new byte[pwBytes.Length + 2];
        var d = new byte[v];
        var sPadded = PadBlock(salt, v);
        var pPadded = PadBlock(pWithNull, v);
        var iBuf = Array.Empty<byte>();
        try
        {
            pwBytes.CopyTo(pWithNull, 0);
            pPadded = PadBlock(pWithNull, v);
            Array.Fill(d, idByte);
            iBuf = new byte[sPadded.Length + pPadded.Length];
            sPadded.CopyTo(iBuf, 0);
            pPadded.CopyTo(iBuf, sPadded.Length);

            var derived = new byte[keyLen];
            var c = (keyLen + u - 1) / u;
            var outOff = 0;
            for (var block = 1; block <= c; block++)
            {
                var concat = new byte[d.Length + iBuf.Length];
                byte[]? a = null;
                try
                {
                    d.CopyTo(concat, 0);
                    iBuf.CopyTo(concat, d.Length);
                    a = Sm3ReferenceDigest.HashData(concat);
                    for (var iter = 1; iter < iterations; iter++)
                    {
                        var next = Sm3ReferenceDigest.HashData(a);
                        CryptographicOperations.ZeroMemory(a);
                        a = next;
                    }
                    var take = Math.Min(u, keyLen - outOff);
                    a.AsSpan(0, take).CopyTo(derived.AsSpan(outOff));
                    outOff += take;
                    if (block == c) break;
                    var b = new byte[v];
                    try
                    {
                        for (var k = 0; k < v; k++) b[k] = a[k % u];
                        for (var j = 0; j < iBuf.Length; j += v) AddModOne(iBuf.AsSpan(j, v), b);
                    }
                    finally { CryptographicOperations.ZeroMemory(b); }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(concat);
                    if (a is not null) CryptographicOperations.ZeroMemory(a);
                }
            }
            return derived;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pwBytes);
            CryptographicOperations.ZeroMemory(pWithNull);
            CryptographicOperations.ZeroMemory(pPadded);
            CryptographicOperations.ZeroMemory(iBuf);
        }
    }

    /// <summary>RFC 7292 Appendix B general PKCS#12 key derivation method.</summary>
    private static byte[] Pkcs12Kdf(HashAlgorithmName hashAlg, byte idByte, string password, byte[] salt, int iterations, int keyLen)
    {
        var (v, u) = hashAlg.Name switch
        {
            "SHA1" => (64, 20),
            "SHA256" => (64, 32),
            "SHA384" => (128, 48),
            "SHA512" => (128, 64),
            _ => throw new NotSupportedException($"Unsupported PKCS#12 KDF hash {hashAlg.Name}.")
        };

        var pwBytes = Encoding.BigEndianUnicode.GetBytes(password);
        var pWithNull = new byte[pwBytes.Length + 2];
        var d = new byte[v];
        var sPadded = PadBlock(salt, v);
        var pPadded = Array.Empty<byte>();
        var iBuf = Array.Empty<byte>();
        try
        {
            pwBytes.CopyTo(pWithNull, 0);
            Array.Fill(d, idByte);
            pPadded = PadBlock(pWithNull, v);
            iBuf = new byte[sPadded.Length + pPadded.Length];
            sPadded.CopyTo(iBuf, 0);
            pPadded.CopyTo(iBuf, sPadded.Length);

            var derived = new byte[keyLen];
            var c = (keyLen + u - 1) / u;
            var outOff = 0;

            for (var block = 1; block <= c; block++)
            {
                var concat = new byte[d.Length + iBuf.Length];
                byte[]? a = null;
                try
                {
                    d.CopyTo(concat, 0);
                    iBuf.CopyTo(concat, d.Length);
                    a = HashBytes(hashAlg, concat);
                    for (var iter = 1; iter < iterations; iter++)
                    {
                        var next = HashBytes(hashAlg, a);
                        CryptographicOperations.ZeroMemory(a);
                        a = next;
                    }

                    var take = Math.Min(u, keyLen - outOff);
                    a.AsSpan(0, take).CopyTo(derived.AsSpan(outOff));
                    outOff += take;
                    if (block == c) break;

                    var b = new byte[v];
                    try
                    {
                        for (var k = 0; k < v; k++) b[k] = a[k % u];
                        for (var j = 0; j < iBuf.Length; j += v)
                            AddModOne(iBuf.AsSpan(j, v), b);
                    }
                    finally { CryptographicOperations.ZeroMemory(b); }
                }
                finally
                {
                    CryptographicOperations.ZeroMemory(concat);
                    if (a is not null) CryptographicOperations.ZeroMemory(a);
                }
            }
            return derived;
        }
        finally
        {
            CryptographicOperations.ZeroMemory(pwBytes);
            CryptographicOperations.ZeroMemory(pWithNull);
            CryptographicOperations.ZeroMemory(pPadded);
            CryptographicOperations.ZeroMemory(iBuf);
        }
    }

    private static byte[] PadBlock(byte[] input, int v)
    {
        if (input.Length == 0) return Array.Empty<byte>();
        var blocks = (input.Length + v - 1) / v;
        var res = new byte[blocks * v];
        for (var i = 0; i < res.Length; i++) res[i] = input[i % input.Length];
        return res;
    }

    private static void AddModOne(Span<byte> target, byte[] b)
    {
        var carry = 1;
        for (var i = target.Length - 1; i >= 0; i--)
        {
            var sum = target[i] + b[i] + carry;
            target[i] = (byte)sum;
            carry = sum >> 8;
        }
    }

    private static byte[] HashBytes(HashAlgorithmName alg, byte[] data) => alg.Name switch
    {
        "SHA1" => SHA1.HashData(data),
        "SHA256" => SHA256.HashData(data),
        "SHA384" => SHA384.HashData(data),
        "SHA512" => SHA512.HashData(data),
        _ => throw new NotSupportedException()
    };

    private static byte[] ComputeHmac(HashAlgorithmName alg, byte[] key, byte[] data) => alg.Name switch
    {
        "SHA1" => HMACSHA1.HashData(key, data),
        "SHA256" => HMACSHA256.HashData(key, data),
        "SHA384" => HMACSHA384.HashData(key, data),
        "SHA512" => HMACSHA512.HashData(key, data),
        _ => throw new NotSupportedException()
    };

    private static (string? FriendlyName, byte[]? LocalKeyId) ParseBagAttrs(DerNode setNode)
    {
        if (setNode.Tag != 0x31 || setNode.Children is null) return (null, null);
        string? name = null;
        byte[]? id = null;
        foreach (var attrNode in setNode.Children)
        {
            if (attrNode.Tag != 0x30 || attrNode.Children is not { Length: >= 2 }) continue;
            if (attrNode.Children[0].Tag != 0x06) continue;
            var attrOid = Oid(attrNode.Children[0]);
            var valSet = attrNode.Children[1];
            if (valSet.Tag != 0x31 || valSet.Children is not { Length: >= 1 }) continue;
            if (attrOid == FriendlyNameOid && valSet.Children[0].Tag == 0x1E)
                name = Encoding.BigEndianUnicode.GetString(valSet.Children[0].Content);
            else if (attrOid == LocalKeyIdOid && valSet.Children[0].Tag == 0x04)
                id = valSet.Children[0].Content.ToArray();
        }
        return (name, id);
    }

    private static byte[] BuildBagAttrFriendlyName(string name) =>
        DerWriter.Sequence(DerWriter.Oid(FriendlyNameOid), DerWriter.Set(DerWriter.BmpString(name)));

    private static byte[] BuildBagAttrLocalKeyId(byte[] id) =>
        DerWriter.Sequence(DerWriter.Oid(LocalKeyIdOid), DerWriter.Set(DerWriter.OctetString(id)));

    private static byte[] GetRandomOrFixed(byte[]? fixedBytes, int expectedLen)
    {
        if (fixedBytes != null)
        {
            if (fixedBytes.Length != expectedLen)
                throw new ArgumentException($"Fixed random value must be {expectedLen} bytes.");
            return (byte[])fixedBytes.Clone();
        }
        return RandomNumberGenerator.GetBytes(expectedLen);
    }

    private static byte[] IntPositive(int value)
    {
        Span<byte> be = stackalloc byte[4];
        be[0] = (byte)(value >> 24);
        be[1] = (byte)(value >> 16);
        be[2] = (byte)(value >> 8);
        be[3] = (byte)value;
        return DerWriter.Integer(be);
    }

    private static DerNode[] ExpectSeq(DerNode node, int minChildren, string name)
    {
        if (node.Tag != 0x30 || node.Children is null || node.Children.Length < minChildren)
            throw new InvalidDataException($"Malformed {name} SEQUENCE.");
        return node.Children;
    }

    private static DerNode[] ExpectTag(DerNode node, byte tag, int minChildren, string name)
    {
        if (node.Tag != tag || node.Children is null || node.Children.Length < minChildren)
            throw new InvalidDataException($"Expected tag 0x{tag:X2} in {name}.");
        return node.Children;
    }

    private static byte[] ExpectPrim(DerNode node, byte tag, string name)
    {
        if (node.Tag != tag) throw new InvalidDataException($"Expected tag 0x{tag:X2} for {name}.");
        return node.Content.ToArray();
    }

    private static string Oid(DerNode node)
    {
        if (node.Tag != 0x06) throw new InvalidDataException("Expected OID.");
        return PemLoader.DecodeOid(node.Content);
    }

    private static int ReadPositiveInt(DerNode node, int max, string field)
    {
        if (node.Tag != 0x02 || node.Content.Length is < 1 or > 4)
            throw new InvalidDataException($"Invalid {field} integer.");
        var val = 0;
        foreach (var b in node.Content) val = (val << 8) | b;
        if (val < 1 || val > max) throw new InvalidDataException($"{field} out of range (1..{max}).");
        return val;
    }

    private static Pkcs12Limits ResolveLimits(Pkcs12Limits? limits)
    {
        var l = limits ?? new Pkcs12Limits();
        if (l.MaxInputBytes is < 128 or > 16 * 1024 * 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxPasswordChars is < 1 or > 8192) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxIterations is < 1 or > 10_000_000) throw new ArgumentOutOfRangeException(nameof(limits));
        if (l.MaxCertificates is < 1 or > 1024) throw new ArgumentOutOfRangeException(nameof(limits));
        return l;
    }
}
