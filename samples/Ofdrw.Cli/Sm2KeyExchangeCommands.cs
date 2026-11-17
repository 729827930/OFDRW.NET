using System.Text;
using System.Text.Json;
using Ofdrw.Tool;

internal static class Sm2KeyExchangeCommands
{
    private const int MaxFileBytes = 1024 * 1024;
    private sealed record KxSpec(
        string? Role,
        string? OwnStaticPrivateKeyHex,
        string? PeerStaticPublicKeyHex,
        string? OwnEphemeralPrivateKeyHex,
        string? PeerEphemeralPublicKeyHex,
        int KeyBytes,
        string? OwnUserIdHex = null,
        string? PeerUserIdHex = null,
        string? OwnUserId = null,
        string? PeerUserId = null,
        bool? UseDefaultUserIdWhenEmpty = null);

    internal static int Run(string[] args)
    {
        if (args[0] == "sm2-kx-kat" && args.Length == 1) return RunKat();
        if (args[0] == "sm2-kx") return RunKx(args);
        if (args[0] == "hmac-sm3") return RunHmac(args);
        throw new ArgumentException("sm2-kx-kat | sm2-kx <spec.json> [--out=<path>] | hmac-sm3 <keyHex> <dataHex>");
    }

    private static int RunKat()
    {
        var aPriv = Convert.FromHexString("81eb26e941bb5af16df116495f90695272ae2cd63d6c4ae1678418be48230029");
        var aEph = Convert.FromHexString("d4de15474db74d06491c440d305e012400990f3e390c7e87153c12db2ea60bb3");
        var bPriv = Convert.FromHexString("785129917d45a9ea5437a7935f636a388c219d23d730a2b76e8353988bf7bc93");
        var bEph = Convert.FromHexString("7e07124814b309489125eaed101113164ebbf0c0f952c1557a7e29a3b644a428");
        var aPub = Sm2Signature.DerivePublicKey(aPriv);
        var aEphPub = Sm2Signature.DerivePublicKey(aEph);
        var bPub = Sm2Signature.DerivePublicKey(bPriv);
        var bEphPub = Sm2Signature.DerivePublicKey(bEph);
        var aId = Encoding.ASCII.GetBytes("ALICE123@YAHOO.COM");
        var bId = Encoding.ASCII.GetBytes("BILL456@YAHOO.COM");

        var init = Sm2KeyExchange.ComputeSharedSecret(aPriv, bPub, aEph, bEphPub, isInitiator: true, keyBytes: 16, ownUserId: aId, peerUserId: bId);
        var resp = Sm2KeyExchange.ComputeSharedSecret(bPriv, aPub, bEph, aEphPub, isInitiator: false, keyBytes: 16, ownUserId: bId, peerUserId: aId);

        if (!init.SharedKey.AsSpan().SequenceEqual(resp.SharedKey)
            || !Sm2KeyExchange.VerifyConfirmation(resp.ConfirmationS1OrSb, init.ConfirmationS1OrSb)
            || !Sm2KeyExchange.VerifyConfirmation(init.ConfirmationS2OrSa, resp.ConfirmationS2OrSa))
            throw new InvalidOperationException("SM2 key exchange self-test confirmation mismatch.");

        var mac = Sm2KeyExchange.HmacSm3(init.SharedKey, Encoding.ASCII.GetBytes("OFDRW.NET SM2-KX KAT"));
        var json = JsonSerializer.Serialize(new
        {
            status = "ok",
            sharedKeyHex = Convert.ToHexString(init.SharedKey).ToLowerInvariant(),
            sharedPointUHex = Convert.ToHexString(init.SharedPointU).ToLowerInvariant(),
            zaHex = Convert.ToHexString(init.Za).ToLowerInvariant(),
            zbHex = Convert.ToHexString(init.Zb).ToLowerInvariant(),
            s1Hex = Convert.ToHexString(init.ConfirmationS1OrSb).ToLowerInvariant(),
            s2Hex = Convert.ToHexString(resp.ConfirmationS2OrSa).ToLowerInvariant(),
            hmacSm3Hex = Convert.ToHexString(mac).ToLowerInvariant()
        }, new JsonSerializerOptions { WriteIndented = true });
        Console.WriteLine(json);
        return 0;
    }

    private static int RunKx(string[] args)
    {
        if (args.Length is < 2 or > 3) throw new ArgumentException("sm2-kx <spec.json> [--out=<path>]");
        string? outPath = null;
        if (args.Length == 3)
        {
            if (!args[2].StartsWith("--out=", StringComparison.Ordinal)) throw new ArgumentException($"Unknown option: {args[2]}");
            outPath = args[2][6..];
        }

        using var input = File.OpenRead(args[1]);
        if (input.Length > MaxFileBytes) throw new InvalidDataException("SM2 key exchange spec exceeds 1 MiB limit.");
        var raw = new byte[(int)input.Length];
        input.ReadExactly(raw);
        if (input.ReadByte() != -1) throw new InvalidDataException("SM2 key exchange spec grew while reading.");

        var spec = JsonSerializer.Deserialize<KxSpec>(raw, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })
            ?? throw new InvalidDataException("Empty SM2 key exchange spec.");

        var isInitiator = spec.Role?.ToLowerInvariant() switch
        {
            "initiator" or "a" => true,
            "responder" or "b" => false,
            _ => throw new ArgumentException("Role must be 'initiator' or 'responder'.")
        };
        var ownId = ResolveId(spec.OwnUserIdHex, spec.OwnUserId);
        var peerId = ResolveId(spec.PeerUserIdHex, spec.PeerUserId);
        var result = Sm2KeyExchange.ComputeSharedSecret(
            Convert.FromHexString(Require(spec.OwnStaticPrivateKeyHex, nameof(spec.OwnStaticPrivateKeyHex))),
            Convert.FromHexString(Require(spec.PeerStaticPublicKeyHex, nameof(spec.PeerStaticPublicKeyHex))),
            Convert.FromHexString(Require(spec.OwnEphemeralPrivateKeyHex, nameof(spec.OwnEphemeralPrivateKeyHex))),
            Convert.FromHexString(Require(spec.PeerEphemeralPublicKeyHex, nameof(spec.PeerEphemeralPublicKeyHex))),
            isInitiator,
            spec.KeyBytes,
            ownId,
            peerId,
            spec.UseDefaultUserIdWhenEmpty ?? true);

        var json = JsonSerializer.Serialize(new
        {
            role = isInitiator ? "initiator" : "responder",
            keyBytes = result.SharedKey.Length,
            sharedKeyHex = Convert.ToHexString(result.SharedKey).ToLowerInvariant(),
            sharedPointUHex = Convert.ToHexString(result.SharedPointU).ToLowerInvariant(),
            zaHex = Convert.ToHexString(result.Za).ToLowerInvariant(),
            zbHex = Convert.ToHexString(result.Zb).ToLowerInvariant(),
            confirmationS1OrSbHex = Convert.ToHexString(result.ConfirmationS1OrSb).ToLowerInvariant(),
            confirmationS2OrSaHex = Convert.ToHexString(result.ConfirmationS2OrSa).ToLowerInvariant()
        }, new JsonSerializerOptions { WriteIndented = true });

        if (outPath != null)
        {
            using var fs = new FileStream(outPath, FileMode.CreateNew, FileAccess.Write);
            fs.Write(Encoding.UTF8.GetBytes(json + "\n"));
        }
        Console.WriteLine(json);
        return 0;
    }

    private static int RunHmac(string[] args)
    {
        if (args.Length != 3) throw new ArgumentException("hmac-sm3 <keyHex> <dataHex>");
        var key = Convert.FromHexString(args[1]);
        var data = Convert.FromHexString(args[2]);
        if (key.Length > MaxFileBytes || data.Length > MaxFileBytes) throw new InvalidDataException("HMAC input exceeds 1 MiB limit.");
        Console.WriteLine(Convert.ToHexString(Sm2KeyExchange.HmacSm3(key, data)).ToLowerInvariant());
        return 0;
    }

    private static byte[] ResolveId(string? hex, string? utf8)
    {
        if (hex != null && utf8 != null) throw new ArgumentException("Specify either userId hex or utf8 text, not both.");
        if (hex != null) return Convert.FromHexString(hex);
        return utf8 != null ? Encoding.UTF8.GetBytes(utf8) : [];
    }

    private static string Require(string? value, string field)
        => string.IsNullOrWhiteSpace(value) ? throw new ArgumentException($"Missing required field: {field}") : value;
}
