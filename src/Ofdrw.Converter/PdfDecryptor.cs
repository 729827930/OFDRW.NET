using System.Security.Cryptography;
using System.Text;

namespace Ofdrw.Converter;

/// <summary>PDF 1.7 Standard Security Handler decryptor supporting /V 1, 2, 4 and /R 2, 3, 4
/// (RC4-40/128 and AES-128-CBC). Explicitly rejects /V 5+ (AES-256) and non-Standard handlers.</summary>
internal sealed class PdfStandardDecryptor
{
    private static readonly byte[] PasswordPadding =
    [
        0x28, 0xBF, 0x4E, 0x5E, 0x4E, 0x75, 0x8A, 0x41,
        0x64, 0x00, 0x4E, 0x56, 0xFF, 0xFA, 0x01, 0x08,
        0x2E, 0x2E, 0x00, 0xB6, 0xD0, 0x68, 0x3E, 0x80,
        0x2F, 0x0C, 0xA9, 0xFE, 0x64, 0x53, 0x69, 0x7A
    ];

    private enum CryptMethod { None, Rc4, AesV2 }

    private readonly byte[] fileKey;
    private readonly CryptMethod streamMethod;
    private readonly CryptMethod stringMethod;
    internal bool EncryptMetadata { get; }

    private PdfStandardDecryptor(byte[] fileKey, CryptMethod streamMethod, CryptMethod stringMethod, bool encryptMetadata)
    {
        this.fileKey = fileKey;
        this.streamMethod = streamMethod;
        this.stringMethod = stringMethod;
        EncryptMetadata = encryptMetadata;
    }

    internal static PdfStandardDecryptor Create(PdfDict encryptDict, PdfReader reader, byte[] fileId0, string? password)
    {
        if (!encryptDict.TryGetValue("Filter", out var filterObj) || reader.Resolve(filterObj) is not PdfName { Value: "Standard" })
            throw new NotSupportedException("Only PDF /Filter /Standard encryption is supported.");

        var v = encryptDict.TryGetValue("V", out var vObj) && reader.Resolve(vObj) is PdfNumber vn ? (int)vn.Value : 0;
        var r = encryptDict.TryGetValue("R", out var rObj) && reader.Resolve(rObj) is PdfNumber rn ? (int)rn.Value : 0;
        if (v is not (1 or 2 or 4) || r is not (2 or 3 or 4))
            throw new NotSupportedException($"Unsupported PDF encryption /V {v} /R {r} (supported: V=1,2,4 R=2,3,4).");

        var lengthBits = v == 1
            ? 40
            : (encryptDict.TryGetValue("Length", out var lObj) && reader.Resolve(lObj) is PdfNumber ln ? (int)ln.Value : 40);
        if (lengthBits is < 40 or > 128 || lengthBits % 8 != 0)
            throw new InvalidDataException($"Invalid PDF encryption key length: {lengthBits} bits.");
        var keyLen = lengthBits / 8;

        if (!encryptDict.TryGetValue("O", out var oObj) || reader.Resolve(oObj) is not PdfString oStr || oStr.Bytes.Length < 32)
            throw new InvalidDataException("PDF /Encrypt missing valid /O entry.");
        if (!encryptDict.TryGetValue("U", out var uObj) || reader.Resolve(uObj) is not PdfString uStr || uStr.Bytes.Length < 32)
            throw new InvalidDataException("PDF /Encrypt missing valid /U entry.");
        if (!encryptDict.TryGetValue("P", out var pObj) || reader.Resolve(pObj) is not PdfNumber pn)
            throw new InvalidDataException("PDF /Encrypt missing valid /P entry.");

        var oBytes = oStr.Bytes[..32];
        var uBytes = uStr.Bytes[..32];
        var pVal = (int)pn.Value;
        var encryptMetadata = !encryptDict.TryGetValue("EncryptMetadata", out var emObj) || reader.Resolve(emObj) is not PdfBool { Value: false };

        var stmMethod = CryptMethod.Rc4;
        var strMethod = CryptMethod.Rc4;
        if (v == 4)
        {
            var cfDict = encryptDict.TryGetValue("CF", out var cfObj) ? reader.Resolve(cfObj) as PdfDict : null;
            var stmF = encryptDict.TryGetValue("StmF", out var sfObj) && reader.Resolve(sfObj) is PdfName sfn ? sfn.Value : "Identity";
            var strF = encryptDict.TryGetValue("StrF", out var trObj) && reader.Resolve(trObj) is PdfName trn ? trn.Value : "Identity";
            stmMethod = ResolveCryptFilter(cfDict, stmF, reader);
            strMethod = ResolveCryptFilter(cfDict, strF, reader);
        }

        var pwBytes = Encoding.Latin1.GetBytes(password ?? string.Empty);
        var key = DeriveFileKey(pwBytes, oBytes, pVal, fileId0, r, keyLen, encryptMetadata);
        if (VerifyUserKey(key, uBytes, fileId0, r))
            return new PdfStandardDecryptor(key, stmMethod, strMethod, encryptMetadata);

        // Try as owner password (Algorithm 3 -> recover user password -> Algorithm 2).
        var recoveredUser = RecoverUserPasswordFromOwner(pwBytes, oBytes, r, keyLen);
        var ownerDerivedKey = DeriveFileKey(recoveredUser, oBytes, pVal, fileId0, r, keyLen, encryptMetadata);
        if (VerifyUserKey(ownerDerivedKey, uBytes, fileId0, r))
            return new PdfStandardDecryptor(ownerDerivedKey, stmMethod, strMethod, encryptMetadata);

        throw new InvalidDataException("Invalid PDF password.");
    }

    private static CryptMethod ResolveCryptFilter(PdfDict? cfDict, string name, PdfReader reader)
    {
        if (name == "Identity") return CryptMethod.None;
        if (cfDict is null || !cfDict.TryGetValue(name, out var fObj) || reader.Resolve(fObj) is not PdfDict fDict)
            throw new InvalidDataException($"PDF crypt filter /{name} not found in /CF.");
        var cfm = fDict.TryGetValue("CFM", out var cfmObj) && reader.Resolve(cfmObj) is PdfName cn ? cn.Value : "None";
        return cfm switch
        {
            "None" => CryptMethod.None,
            "V2" => CryptMethod.Rc4,
            "AESV2" => CryptMethod.AesV2,
            _ => throw new NotSupportedException($"Unsupported PDF crypt filter method /CFM /{cfm}.")
        };
    }

    private static byte[] PadPassword(byte[] pw)
    {
        var padded = new byte[32];
        var take = Math.Min(pw.Length, 32);
        Buffer.BlockCopy(pw, 0, padded, 0, take);
        if (take < 32) Buffer.BlockCopy(PasswordPadding, 0, padded, take, 32 - take);
        return padded;
    }

    private static byte[] DeriveFileKey(byte[] pw, byte[] oBytes, int pVal, byte[] fileId0, int r, int keyLen, bool encryptMetadata)
    {
        var padded = PadPassword(pw);
        using var ms = new MemoryStream();
        ms.Write(padded);
        ms.Write(oBytes);
        ms.WriteByte((byte)(pVal & 0xFF));
        ms.WriteByte((byte)((pVal >> 8) & 0xFF));
        ms.WriteByte((byte)((pVal >> 16) & 0xFF));
        ms.WriteByte((byte)((pVal >> 24) & 0xFF));
        ms.Write(fileId0);
        if (r >= 4 && !encryptMetadata)
            ms.Write([0xFF, 0xFF, 0xFF, 0xFF]);

        var digest = MD5.HashData(ms.ToArray());
        if (r >= 3)
        {
            for (var i = 0; i < 50; i++)
                digest = MD5.HashData(digest.AsSpan(0, keyLen));
        }
        return digest[..keyLen];
    }

    private static byte[] RecoverUserPasswordFromOwner(byte[] ownerPw, byte[] oBytes, int r, int keyLen)
    {
        var digest = MD5.HashData(PadPassword(ownerPw));
        if (r >= 3)
        {
            for (var i = 0; i < 50; i++)
                digest = MD5.HashData(digest);
        }
        var key = digest[..keyLen];
        if (r == 2) return Rc4(key, oBytes);

        var buf = (byte[])oBytes.Clone();
        var iterKey = new byte[key.Length];
        for (var i = 19; i >= 0; i--)
        {
            for (var j = 0; j < key.Length; j++) iterKey[j] = (byte)(key[j] ^ i);
            buf = Rc4(iterKey, buf);
        }
        return buf;
    }

    private static bool VerifyUserKey(byte[] fileKey, byte[] uBytes, byte[] fileId0, int r)
    {
        if (r == 2)
        {
            var computed = Rc4(fileKey, PasswordPadding);
            return CryptographicOperations.FixedTimeEquals(computed, uBytes);
        }
        using var ms = new MemoryStream();
        ms.Write(PasswordPadding);
        ms.Write(fileId0);
        var buf = Rc4(fileKey, MD5.HashData(ms.ToArray()));
        var iterKey = new byte[fileKey.Length];
        for (var i = 1; i <= 19; i++)
        {
            for (var j = 0; j < fileKey.Length; j++) iterKey[j] = (byte)(fileKey[j] ^ i);
            buf = Rc4(iterKey, buf);
        }
        return CryptographicOperations.FixedTimeEquals(buf.AsSpan(0, 16), uBytes.AsSpan(0, 16));
    }

    internal byte[] DecryptBytes(byte[] data, int objNum, int genNum, bool isStream)
    {
        var method = isStream ? streamMethod : stringMethod;
        if (method == CryptMethod.None || data.Length == 0) return data;

        var isAes = method == CryptMethod.AesV2;
        var buf = new byte[fileKey.Length + 5 + (isAes ? 4 : 0)];
        Buffer.BlockCopy(fileKey, 0, buf, 0, fileKey.Length);
        var off = fileKey.Length;
        buf[off++] = (byte)(objNum & 0xFF);
        buf[off++] = (byte)((objNum >> 8) & 0xFF);
        buf[off++] = (byte)((objNum >> 16) & 0xFF);
        buf[off++] = (byte)(genNum & 0xFF);
        buf[off++] = (byte)((genNum >> 8) & 0xFF);
        if (isAes)
        {
            buf[off++] = (byte)'s';
            buf[off++] = (byte)'A';
            buf[off++] = (byte)'l';
            buf[off] = (byte)'T';
        }
        var objKeyLen = Math.Min(fileKey.Length + 5, 16);
        var objKey = MD5.HashData(buf)[..objKeyLen];

        if (!isAes) return Rc4(objKey, data);

        if (data.Length < 16) throw new InvalidDataException("PDF AES-128 encrypted payload is shorter than IV.");
        if (data.Length == 16) return [];
        var iv = data.AsSpan(0, 16);
        var cipher = data.AsSpan(16);
        if (cipher.Length % 16 != 0) throw new InvalidDataException("PDF AES-128 ciphertext length is not a block multiple.");
        using var aes = Aes.Create();
        aes.Key = objKey;
        return aes.DecryptCbc(cipher, iv, PaddingMode.PKCS7);
    }

    internal static byte[] Rc4(byte[] key, byte[] input)
    {
        var s = new byte[256];
        for (var i = 0; i < 256; i++) s[i] = (byte)i;
        var j = 0;
        for (var i = 0; i < 256; i++)
        {
            j = (j + s[i] + key[i % key.Length]) & 0xFF;
            (s[i], s[j]) = (s[j], s[i]);
        }
        var output = new byte[input.Length];
        int x = 0, y = 0;
        for (var k = 0; k < input.Length; k++)
        {
            x = (x + 1) & 0xFF;
            y = (y + s[x]) & 0xFF;
            (s[x], s[y]) = (s[y], s[x]);
            output[k] = (byte)(input[k] ^ s[(s[x] + s[y]) & 0xFF]);
        }
        return output;
    }
}
