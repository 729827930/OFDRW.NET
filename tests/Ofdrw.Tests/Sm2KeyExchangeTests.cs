using System.Text;
using Ofdrw.Tool;

internal static class Sm2KeyExchangeTests
{
    internal static readonly (string, Action)[] Cases =
    [
        ("SM2 KX deterministic Known-Answer Test (shared point U, ZA, ZB, K, S1/SB, S2/SA)", DeterministicKnownAnswerTest),
        ("SM2 KX random Initiator <-> Responder multi-size agreement (16, 32, 47, 64 bytes)", RandomAgreementMultiSizeTest),
        ("SM2 KX confirmation verification and mismatch/role-swap rejection", ConfirmationAndRoleSwapTest),
        ("SM2 KX UserID modes (default, custom UTF-8, explicit empty)", UserIdModesTest),
        ("SM2 KDF & RFC 2104 HMAC-SM3 OpenSSL KATs (including >64B key)", KdfAndHmacSm3Test),
        ("SM2 KX rejects invalid scalars, off-curve peer points, bad lengths and budgets", InvalidInputRefusalTest)
    ];

    static void Eq<T>(T expected, T actual) { if (!Equals(expected, actual)) throw new Exception($"Expected {expected}; actual {actual}"); }
    static void True(bool cond, string msg) { if (!cond) throw new Exception(msg); }
    static void Refuse<TEx>(Action action) where TEx : Exception { try { action(); } catch (TEx) { return; } throw new Exception($"Expected {typeof(TEx).Name}."); }

    private static void DeterministicKnownAnswerTest()
    {
        var aPriv = Convert.FromHexString("81eb26e941bb5af16df116495f90695272ae2cd63d6c4ae1678418be48230029");
        var aEph = Convert.FromHexString("d4de15474db74d06491c440d305e012400990f3e390c7e87153c12db2ea60bb3");
        var bPriv = Convert.FromHexString("785129917d45a9ea5437a7935f636a388c219d23d730a2b76e8353988bf7bc93");
        var bEph = Convert.FromHexString("7e07124814b309489125eaed101113164ebbf0c0f952c1557a7e29a3b644a428");

        var aPub = Sm2Signature.DerivePublicKey(aPriv);
        var aEphPub = Sm2Signature.DerivePublicKey(aEph);
        var bPub = Sm2Signature.DerivePublicKey(bPriv);
        var bEphPub = Sm2Signature.DerivePublicKey(bEph);
        Eq("04160e12897df4edb61dd812feb96748fbd3ccf4ffe26aa6f6db9540af49c942324a7dad08bb9a459531694beb20aa489d6649975e1bfcf8c4741b78b4b223007f",
            Convert.ToHexString(aPub).ToLowerInvariant());
        Eq("0494688a1eed80d64fa6bba4b809f8e0b4d732959eda935aaf23b9c7b7f0cc46da313626d950699835447f3d3e432b075367495ac9f855c3cd439a2d47b1ebed76",
            Convert.ToHexString(bPub).ToLowerInvariant());

        var aId = Encoding.ASCII.GetBytes("ALICE123@YAHOO.COM");
        var bId = Encoding.ASCII.GetBytes("BILL456@YAHOO.COM");

        var init = Sm2KeyExchange.ComputeSharedSecret(aPriv, bPub, aEph, bEphPub, isInitiator: true, keyBytes: 16, ownUserId: aId, peerUserId: bId);
        var resp = Sm2KeyExchange.ComputeSharedSecret(bPriv, aPub, bEph, aEphPub, isInitiator: false, keyBytes: 16, ownUserId: bId, peerUserId: aId);

        Eq("ef4da2e6770f94e4ce229333e3814685b80dce79cad69176c3aa15a446e97961dc0eacac589bc108d774031e8ed8e0a001bdcc5670c6f38b15b6bf858848e892",
            Convert.ToHexString(init.SharedPointU.AsSpan(1)).ToLowerInvariant());
        Eq("dd302b546d31a872ad6bbe778e3683929ac79580635b48fb9f55fe2858fdd286", Convert.ToHexString(init.Za).ToLowerInvariant());
        Eq("631dae82877676be0281aa630eb22f30a6ffc7d07ec525dccf03082a380aee0d", Convert.ToHexString(init.Zb).ToLowerInvariant());
        Eq("72ca4bdf49960c01a37ce689d92e0887", Convert.ToHexString(init.SharedKey).ToLowerInvariant());
        Eq("ceb1fef146ad1c4c8cb948c6eb118b42a2a95b7a32a1eecc11b828f3910ec752", Convert.ToHexString(init.ConfirmationS1OrSb).ToLowerInvariant());
        Eq("ba2847cf4f5169b52db7d8cf8a80306640255c997b4bf363ff236bb2199de129", Convert.ToHexString(init.ConfirmationS2OrSa).ToLowerInvariant());

        True(init.SharedKey.AsSpan().SequenceEqual(resp.SharedKey), "Initiator and responder shared keys differ.");
        True(init.SharedPointU.AsSpan().SequenceEqual(resp.SharedPointU), "SharedPointU mismatch.");
        True(init.ConfirmationS1OrSb.AsSpan().SequenceEqual(resp.ConfirmationS1OrSb), "S1/SB mismatch.");
        True(init.ConfirmationS2OrSa.AsSpan().SequenceEqual(resp.ConfirmationS2OrSa), "S2/SA mismatch.");
    }

    private static void RandomAgreementMultiSizeTest()
    {
        var aStatic = Sm2Signature.GenerateKeyPair();
        var bStatic = Sm2Signature.GenerateKeyPair();
        var aEph = Sm2Signature.GenerateKeyPair();
        var bEph = Sm2Signature.GenerateKeyPair();

        foreach (var len in new[] { 16, 32, 47, 64 })
        {
            var init = Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, isInitiator: true, len);
            var resp = Sm2KeyExchange.ComputeSharedSecret(bStatic.PrivateKey, aStatic.PublicKey, bEph.PrivateKey, aEph.PublicKey, isInitiator: false, len);
            Eq(len, init.SharedKey.Length);
            True(init.SharedKey.AsSpan().SequenceEqual(resp.SharedKey), $"Key length {len} mismatch.");
            True(Sm2KeyExchange.VerifyConfirmation(init.ConfirmationS1OrSb, resp.ConfirmationS1OrSb), "S1 confirmation verify failed.");
            True(Sm2KeyExchange.VerifyConfirmation(resp.ConfirmationS2OrSa, init.ConfirmationS2OrSa), "S2 confirmation verify failed.");
        }
    }

    private static void ConfirmationAndRoleSwapTest()
    {
        var aStatic = Sm2Signature.GenerateKeyPair();
        var bStatic = Sm2Signature.GenerateKeyPair();
        var aEph = Sm2Signature.GenerateKeyPair();
        var bEph = Sm2Signature.GenerateKeyPair();

        var init = Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, isInitiator: true, 32);
        var respWrongRole = Sm2KeyExchange.ComputeSharedSecret(bStatic.PrivateKey, aStatic.PublicKey, bEph.PrivateKey, aEph.PublicKey, isInitiator: true, 32);
        True(!init.SharedKey.AsSpan().SequenceEqual(respWrongRole.SharedKey), "Role swap should yield different key.");

        var flipped = (byte[])init.ConfirmationS1OrSb.Clone();
        flipped[0] ^= 0x01;
        True(!Sm2KeyExchange.VerifyConfirmation(init.ConfirmationS1OrSb, flipped), "Flipped tag should fail.");
        True(!Sm2KeyExchange.VerifyConfirmation(init.ConfirmationS1OrSb, init.ConfirmationS1OrSb.AsSpan(0, 31)), "Short tag should fail.");
        True(!Sm2KeyExchange.VerifyConfirmation(init.ConfirmationS1OrSb, init.ConfirmationS2OrSa), "Swapped confirmation tag should fail.");
    }

    private static void UserIdModesTest()
    {
        var aStatic = Sm2Signature.GenerateKeyPair();
        var bStatic = Sm2Signature.GenerateKeyPair();
        var aEph = Sm2Signature.GenerateKeyPair();
        var bEph = Sm2Signature.GenerateKeyPair();

        var def = Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 32);
        var utf8 = Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 32,
            Encoding.UTF8.GetBytes("签章方@example.cn"), Encoding.UTF8.GetBytes("验章方@example.cn"));
        var empty = Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 32,
            useDefaultUserIdWhenEmpty: false);

        True(!def.SharedKey.AsSpan().SequenceEqual(utf8.SharedKey), "UTF-8 ID key should differ from default.");
        True(!def.SharedKey.AsSpan().SequenceEqual(empty.SharedKey), "Explicit empty ID key should differ from default.");

        var utf8Resp = Sm2KeyExchange.ComputeSharedSecret(bStatic.PrivateKey, aStatic.PublicKey, bEph.PrivateKey, aEph.PublicKey, false, 32,
            Encoding.UTF8.GetBytes("验章方@example.cn"), Encoding.UTF8.GetBytes("签章方@example.cn"));
        True(utf8.SharedKey.AsSpan().SequenceEqual(utf8Resp.SharedKey), "UTF-8 ID initiator/responder keys should match.");
    }

    private static void KdfAndHmacSm3Test()
    {
        var mac1 = Sm2KeyExchange.HmacSm3(Convert.FromHexString("0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b0b"), Encoding.ASCII.GetBytes("Hi There"));
        Eq("51b00d1fb49832bfb01c3ce27848e59f871d9ba938dc563b338ca964755cce70", Convert.ToHexString(mac1).ToLowerInvariant());

        var longKey = Enumerable.Repeat((byte)0xAA, 80).ToArray();
        var hashedLongKey = Sm3ReferenceDigest.HashData(longKey);
        var macLong = Sm2KeyExchange.HmacSm3(longKey, Encoding.ASCII.GetBytes("longer key payload"));
        var macPrehashed = Sm2KeyExchange.HmacSm3(hashedLongKey, Encoding.ASCII.GetBytes("longer key payload"));
        True(macLong.AsSpan().SequenceEqual(macPrehashed), "Long key HMAC should prehash with SM3.");

        var z = Encoding.ASCII.GetBytes("sample-kdf-seed");
        var k16 = Sm2KeyExchange.KdfSm3(z, 16);
        var k48 = Sm2KeyExchange.KdfSm3(z, 48);
        True(k16.AsSpan().SequenceEqual(k48.AsSpan(0, 16)), "KDF prefix property mismatch.");
    }

    private static void InvalidInputRefusalTest()
    {
        var aStatic = Sm2Signature.GenerateKeyPair();
        var bStatic = Sm2Signature.GenerateKeyPair();
        var aEph = Sm2Signature.GenerateKeyPair();
        var bEph = Sm2Signature.GenerateKeyPair();

        Refuse<ArgumentOutOfRangeException>(() =>
            Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 0));
        Refuse<ArgumentOutOfRangeException>(() =>
            Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 4097));

        var badPub = (byte[])bStatic.PublicKey.Clone();
        badPub[64] ^= 0x01;
        Refuse<ArgumentException>(() =>
            Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, badPub, aEph.PrivateKey, bEph.PublicKey, true, 32));

        var zeroPriv = new byte[32];
        Refuse<ArgumentException>(() =>
            Sm2KeyExchange.ComputeSharedSecret(zeroPriv, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 32));

        Refuse<ArgumentException>(() =>
            Sm2KeyExchange.ComputeSharedSecret(aStatic.PrivateKey, bStatic.PublicKey, aEph.PrivateKey, bEph.PublicKey, true, 32,
                ownUserId: new byte[100], limits: new Sm2KeyExchangeLimits(MaxUserIdBytes: 64)));
    }
}
