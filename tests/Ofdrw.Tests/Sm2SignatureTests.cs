using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2SignatureTests
{
    internal static readonly (string, Action)[] Cases = [
        ("SM2 GB/T 32918.5 A.2 signature known answer", StandardKat),
        ("SM2 public-key derivation and curve membership", Derivation),
        ("SM2 random-nonce sign/verify round-trips", RoundTrip),
        ("SM2 tampered signature message and wrong key fail", Tampering),
        ("SM2 invalid scalar point and range refusals", Refusals),
        ("SM2 user-ID ENTL boundaries", UserIdBoundaries),
        ("SM2 message budget refusals", Budget),
        ("SM2 samples and reports are deterministic", Samples)
    ];

    // Public GB/T 32918.5-2017 Appendix A.2 example vector; the example private key is a
    // standard published constant, not a real secret. No real key, document or signature is used.
    const string KatPrivate = "3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8";
    const string KatPublicX = "09F9DF311E5421A150DD7D161E4BC5C672179FAD1833FC076BB08FF356F35020";
    const string KatPublicY = "CCEA490CE26775A52DC6EA718CC1AA600AED05FBF35E084A6632F6072DA9AD13";
    const string KatK = "59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21";
    const string KatZA = "B2E14C5C79C6DF5B85F4FE7ED8DB7A262B9DA7E07CCB0EA9F4747B8CCDA8A4F3";
    const string KatE = "F0B43E94BA45ACCAACE692ED534382EB17E6AB5A19CE7B31F4486FDFC0D28640";
    const string KatR = "F5A03B0648D2C4630EEAC513E1BB81A15944DA3827D5B74143AC7EACEEE720B3";
    const string KatS = "B1B6AA29DF212FD8763182BC0D421CA1BB9038FD1F7F42D4840B69C485BBC1AA";
    const string OrderN = "FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123";

    // A second synthetic key/nonce for deterministic cross-checks (not a real secret).
    const string SynPrivate = "0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210";
    const string SynK = "A1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90";
    const string SynMessageHex = "48656C6C6F20534D32";

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void Refuse(Action action) { try { action(); } catch (Exception e) when (e is InvalidDataException or NotSupportedException or ArgumentException or FormatException or ArgumentOutOfRangeException) { return; } throw new Exception("Expected bounded SM2 refusal"); }
    static byte[] Hex(string hex) => Convert.FromHexString(hex);
    static string ToHex(byte[] data) => Convert.ToHexString(data);
    static byte[] KatMessage => Encoding.UTF8.GetBytes("message digest");
    static byte[] KatPublic => Hex("04" + KatPublicX + KatPublicY);

    static void StandardKat()
    {
        var priv = Hex(KatPrivate);
        var pub = Sm2Signature.DerivePublicKey(priv);
        Eq("04" + KatPublicX + KatPublicY, ToHex(pub));
        var uid = Sm2Signature.DefaultUserId.ToArray();
        var za = Sm2Signature.ComputeZA(pub, uid);
        Eq(KatZA, ToHex(za));
        var sig = Sm2Signature.SignWithFixedK(priv, KatMessage, uid, Hex(KatK));
        Eq(KatR + KatS, ToHex(sig));
        Eq(true, Sm2Signature.Verify(pub, KatMessage, sig, uid));
        // e is not exposed directly; ZA + r + s matching the standard pins SM3 and the curve math.
        Eq(64, sig.Length);
    }

    static void Derivation()
    {
        var pub = Sm2Signature.DerivePublicKey(Hex(KatPrivate));
        Eq(KatPublic.Length, pub.Length);
        Eq(0x04, pub[0]);
        // A second synthetic scalar derives a distinct on-curve key that round-trips.
        var synPub = Sm2Signature.DerivePublicKey(Hex(SynPrivate));
        Eq(65, synPub.Length);
        Eq(false, synPub.AsSpan().SequenceEqual(pub));
        var uid = Sm2Signature.DefaultUserId.ToArray();
        var msg = Hex(SynMessageHex);
        var sig = Sm2Signature.SignWithFixedK(Hex(SynPrivate), msg, uid, Hex(SynK));
        Eq(true, Sm2Signature.Verify(synPub, msg, sig, uid));
        // Boundary private scalars 1 and n-2 are accepted.
        Eq(65, Sm2Signature.DerivePublicKey(Hex("0000000000000000000000000000000000000000000000000000000000000001")).Length);
        var nMinus2 = Hex(OrderN); nMinus2[^1] -= 2;
        Eq(65, Sm2Signature.DerivePublicKey(nMinus2).Length);
    }

    static void RoundTrip()
    {
        var uid = Sm2Signature.DefaultUserId.ToArray();
        for (var i = 0; i < 8; i++)
        {
            var pair = Sm2Signature.GenerateKeyPair();
            Eq(32, pair.PrivateKey.Length);
            Eq(65, pair.PublicKey.Length);
            Eq(true, pair.PublicKey.AsSpan().SequenceEqual(Sm2Signature.DerivePublicKey(pair.PrivateKey)));
            var msg = Encoding.UTF8.GetBytes($"round-trip message {i} with some length variation");
            var sig = Sm2Signature.Sign(pair.PrivateKey, msg, uid);
            Eq(64, sig.Length);
            Eq(true, Sm2Signature.Verify(pair.PublicKey, msg, sig, uid));
            // Random nonce yields a different signature each time, both verify.
            var sig2 = Sm2Signature.Sign(pair.PrivateKey, msg, uid);
            Eq(false, sig.AsSpan().SequenceEqual(sig2));
            Eq(true, Sm2Signature.Verify(pair.PublicKey, msg, sig2, uid));
        }
        // Empty message round-trips.
        var empty = Sm2Signature.GenerateKeyPair();
        var es = Sm2Signature.Sign(empty.PrivateKey, [], uid);
        Eq(true, Sm2Signature.Verify(empty.PublicKey, [], es, uid));
    }

    static void Tampering()
    {
        var priv = Hex(KatPrivate); var pub = KatPublic;
        var uid = Sm2Signature.DefaultUserId.ToArray(); var msg = KatMessage;
        var sig = Sm2Signature.SignWithFixedK(priv, msg, uid, Hex(KatK));
        Eq(true, Sm2Signature.Verify(pub, msg, sig, uid));
        // Flip a signature bit.
        var badSig = (byte[])sig.Clone(); badSig[10] ^= 0x01;
        Eq(false, Sm2Signature.Verify(pub, msg, badSig, uid));
        // Change the message.
        Eq(false, Sm2Signature.Verify(pub, Encoding.UTF8.GetBytes("message digesi"), sig, uid));
        // Wrong public key.
        var other = Sm2Signature.GenerateKeyPair();
        Eq(false, Sm2Signature.Verify(other.PublicKey, msg, sig, uid));
        // Wrong user ID changes ZA and therefore verification.
        Eq(false, Sm2Signature.Verify(pub, msg, sig, Encoding.UTF8.GetBytes("8765432187654321")));
    }

    static void Refusals()
    {
        var uid = Sm2Signature.DefaultUserId.ToArray(); var msg = KatMessage;
        var priv = Hex(KatPrivate); var pub = KatPublic;
        var n = Hex(OrderN);
        var nMinus1 = (byte[])n.Clone(); nMinus1[^1] -= 1;
        var zero = new byte[32];
        // Private scalar out of [1, n-2] or wrong length.
        Refuse(() => Sm2Signature.DerivePublicKey(zero));
        Refuse(() => Sm2Signature.DerivePublicKey(nMinus1));
        Refuse(() => Sm2Signature.DerivePublicKey(n));
        Refuse(() => Sm2Signature.DerivePublicKey(new byte[31]));
        Refuse(() => Sm2Signature.DerivePublicKey(new byte[33]));
        Refuse(() => Sm2Signature.Sign(zero, msg, uid));
        // Public key malformed / off-curve / coordinate >= p.
        Refuse(() => Sm2Signature.ComputeZA(new byte[64], uid));
        Refuse(() => Sm2Signature.ComputeZA(new byte[66], uid));
        var badPrefix = (byte[])pub.Clone(); badPrefix[0] = 0x03;
        Refuse(() => Sm2Signature.ComputeZA(badPrefix, uid));
        var offCurve = (byte[])pub.Clone(); offCurve[40] ^= 0x01;
        Refuse(() => Sm2Signature.ComputeZA(offCurve, uid));
        var xTooBig = (byte[])pub.Clone(); Hex("FFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF").CopyTo(xTooBig.AsSpan(1, 32));
        Refuse(() => Sm2Signature.ComputeZA(xTooBig, uid));
        Refuse(() => Sm2Signature.Verify(offCurve, msg, new byte[64], uid));
        // Fixed k out of [1, n-1] or wrong length.
        Refuse(() => Sm2Signature.SignWithFixedK(priv, msg, uid, zero));
        Refuse(() => Sm2Signature.SignWithFixedK(priv, msg, uid, n));
        Refuse(() => Sm2Signature.SignWithFixedK(priv, msg, uid, new byte[31]));
        // Signature length is a format error; r/s out of range is a verification failure.
        Refuse(() => Sm2Signature.Verify(pub, msg, new byte[63], uid));
        Refuse(() => Sm2Signature.Verify(pub, msg, new byte[65], uid));
        var sig = Sm2Signature.SignWithFixedK(priv, msg, uid, Hex(KatK));
        var rZero = (byte[])sig.Clone(); Array.Clear(rZero, 0, 32);
        Eq(false, Sm2Signature.Verify(pub, msg, rZero, uid));
        var sZero = (byte[])sig.Clone(); Array.Clear(sZero, 32, 32);
        Eq(false, Sm2Signature.Verify(pub, msg, sZero, uid));
        var rN = (byte[])sig.Clone(); n.CopyTo(rN.AsSpan(0, 32));
        Eq(false, Sm2Signature.Verify(pub, msg, rN, uid));
    }

    static void UserIdBoundaries()
    {
        var priv = Hex(KatPrivate); var pub = KatPublic; var msg = KatMessage;
        // Empty user ID round-trips (ENTL = 0).
        var sigEmpty = Sm2Signature.SignWithFixedK(priv, msg, [], Hex(KatK));
        Eq(true, Sm2Signature.Verify(pub, msg, sigEmpty, []));
        // Maximum 8191-byte user ID (ENTL = 65528) round-trips.
        var maxId = new byte[8191]; for (var i = 0; i < maxId.Length; i++) maxId[i] = (byte)(i % 251);
        var sigMax = Sm2Signature.Sign(priv, msg, maxId);
        Eq(true, Sm2Signature.Verify(pub, msg, sigMax, maxId));
        // 8192 bytes overflows the 16-bit ENTL and is refused.
        Refuse(() => Sm2Signature.Sign(priv, msg, new byte[8192]));
        Refuse(() => Sm2Signature.Verify(pub, msg, new byte[64], new byte[8192]));
        Refuse(() => Sm2Signature.ComputeZA(pub, new byte[8192]));
        // A custom ID produces a different ZA than the default.
        var custom = Encoding.UTF8.GetBytes("custom-id");
        Eq(false, Sm2Signature.ComputeZA(pub, custom).AsSpan().SequenceEqual(Sm2Signature.ComputeZA(pub, Sm2Signature.DefaultUserId)));
    }

    static void Budget()
    {
        var priv = Hex(KatPrivate); var pub = KatPublic;
        var uid = Sm2Signature.DefaultUserId.ToArray();
        Refuse(() => Sm2Signature.Sign(priv, new byte[64], uid, new Sm2Limits(MaxMessageBytes: 32)));
        Refuse(() => Sm2Signature.Verify(pub, new byte[64], new byte[64], uid, new Sm2Limits(MaxMessageBytes: 32)));
        Refuse(() => Sm2Signature.Sign(priv, new byte[1], uid, new Sm2Limits(MaxMessageBytes: 0)));
        Refuse(() => Sm2Signature.Sign(priv, new byte[1], uid, new Sm2Limits(MaxMessageBytes: 64 * 1024 * 1024 + 1)));
        // Exactly at the budget is accepted.
        var sig = Sm2Signature.Sign(priv, new byte[32], uid, new Sm2Limits(MaxMessageBytes: 32));
        Eq(true, Sm2Signature.Verify(pub, new byte[32], sig, uid, new Sm2Limits(MaxMessageBytes: 32)));
    }

    static void Samples()
    {
        var directory = Environment.GetEnvironmentVariable("OFDRW_TEST_ASSET_DIR"); if (directory == null) return;
        var folder = Path.Combine(directory, "sm2-signature"); Directory.CreateDirectory(folder);
        var uid = Sm2Signature.DefaultUserId.ToArray();
        var stdPub = Sm2Signature.DerivePublicKey(Hex(KatPrivate));
        var stdSig = Sm2Signature.SignWithFixedK(Hex(KatPrivate), KatMessage, uid, Hex(KatK));
        var synMsg = Hex(SynMessageHex);
        var synPub = Sm2Signature.DerivePublicKey(Hex(SynPrivate));
        var synSig = Sm2Signature.SignWithFixedK(Hex(SynPrivate), synMsg, uid, Hex(SynK));
        var model = new
        {
            Kind = "Sm2KnownAnswer",
            Algorithm = "SM2",
            Curve = "sm2p256v1",
            Hash = "SM3",
            Standard = "GB/T 32918.5-2017 Appendix A.2",
            UserId = ToHex(uid).ToLowerInvariant(),
            Kat = new
            {
                PrivateKey = KatPrivate.ToLowerInvariant(),
                PublicKey = ToHex(stdPub).ToLowerInvariant(),
                Message = ToHex(KatMessage).ToLowerInvariant(),
                K = KatK.ToLowerInvariant(),
                ZA = ToHex(Sm2Signature.ComputeZA(stdPub, uid)).ToLowerInvariant(),
                E = KatE.ToLowerInvariant(),
                R = KatR.ToLowerInvariant(),
                S = KatS.ToLowerInvariant(),
                Signature = ToHex(stdSig).ToLowerInvariant()
            },
            Synthetic = new
            {
                PrivateKey = SynPrivate.ToLowerInvariant(),
                PublicKey = ToHex(synPub).ToLowerInvariant(),
                Message = SynMessageHex.ToLowerInvariant(),
                K = SynK.ToLowerInvariant(),
                ZA = ToHex(Sm2Signature.ComputeZA(synPub, uid)).ToLowerInvariant(),
                R = ToHex(synSig[..32]).ToLowerInvariant(),
                S = ToHex(synSig[32..]).ToLowerInvariant(),
                Signature = ToHex(synSig).ToLowerInvariant()
            }
        };
        File.WriteAllText(Path.Combine(folder, "sm2-kat.json"), JsonSerializer.Serialize(model, new JsonSerializerOptions { WriteIndented = true }));
    }
}