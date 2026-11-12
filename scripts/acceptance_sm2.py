#!/usr/bin/env python3
"""Independent acceptance for the bounded managed SM2 signature primitive (GB/T 32918, sm2p256v1).
Re-derive every published-CLI report field with an independent pure-Python SM2 + SM3 implementation
written from the specification, require exact JSON equality, re-check the committed synthetic model,
cross-check a second independent key, and (when OpenSSL 3.x with SM2/SM3 is available) cross-verify
bidirectionally against OpenSSL. Malformed/oversized/out-of-range inputs must refuse with exit 1.
No product code is reused; no OFD document signature is verified and no certificate trust is evaluated.
All keys are public standard example constants or invented synthetic placeholders, never real secrets."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

parser = argparse.ArgumentParser()
parser.add_argument("--published", required=True)
parser.add_argument("--work-dir", required=True)
parser.add_argument("--dotnet-root", required=True)
args = parser.parse_args()
root = Path(__file__).resolve().parent.parent
published = Path(args.published).resolve()
work = Path(args.work_dir).resolve()
if work.exists():
    parser.error("--work-dir must not already exist")
work.mkdir(parents=True)
clean, empty = work / "clean", work / "empty-path"
clean.mkdir(); empty.mkdir()
samples = root / "samples" / "documents" / "sm2-signature"
report = {"platform": sys.platform, "checks": []}
app_env = {"DOTNET_ROOT": str(Path(args.dotnet_root).resolve()), "PATH": str(empty),
           "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
if os.name == "nt":
    app_env["SystemRoot"] = os.environ["SystemRoot"]
executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")


def run(command, expected=0):
    result = subprocess.run([str(x) for x in command], cwd=clean, env=app_env, capture_output=True, text=True, encoding="utf-8", errors="replace")
    report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                             "expectedExitCode": expected, "passed": result.returncode == expected})
    if result.returncode != expected:
        raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
    return result


# --- Independent SM3 (GB/T 32905-2016), written from the specification, not from product code. ---
_SM3_IV = [0x7380166f, 0x4914b2b9, 0x172442d7, 0xda8a0600, 0xa96f30bc, 0x163138aa, 0xe38dee4d, 0xb0fb0e4e]
_M32 = 0xffffffff


def _rotl(x, n):
    n %= 32
    return ((x << n) | (x >> (32 - n))) & _M32


def _p0(x):
    return x ^ _rotl(x, 9) ^ _rotl(x, 17)


def _p1(x):
    return x ^ _rotl(x, 15) ^ _rotl(x, 23)


def _sm3_cf(v, block):
    w = [int.from_bytes(block[j * 4:j * 4 + 4], "big") for j in range(16)]
    for j in range(16, 68):
        w.append(_p1(w[j - 16] ^ w[j - 9] ^ _rotl(w[j - 3], 15)) ^ _rotl(w[j - 13], 7) ^ w[j - 6])
    a, b, c, d, e, f, g, h = v
    for j in range(64):
        t = 0x79cc4519 if j < 16 else 0x7a879d8a
        ss1 = _rotl((_rotl(a, 12) + e + _rotl(t, j)) & _M32, 7)
        ss2 = ss1 ^ _rotl(a, 12)
        ff = (a ^ b ^ c) if j < 16 else ((a & b) | (a & c) | (b & c))
        gg = (e ^ f ^ g) if j < 16 else ((e & f) | (~e & g))
        tt1 = (ff + d + ss2 + (w[j] ^ w[j + 4])) & _M32
        tt2 = (gg + h + ss1 + w[j]) & _M32
        d, c, b, a = c, _rotl(b, 9), a, tt1
        h, g, f, e = g, _rotl(f, 19), e, _p0(tt2)
    return [x ^ y for x, y in zip(v, [a, b, c, d, e, f, g, h])]


def sm3(data):
    msg = bytearray(data)
    bitlen = len(msg) * 8
    msg.append(0x80)
    while len(msg) % 64 != 56:
        msg.append(0)
    msg += bitlen.to_bytes(8, "big")
    v = _SM3_IV[:]
    for off in range(0, len(msg), 64):
        v = _sm3_cf(v, msg[off:off + 64])
    return b"".join(x.to_bytes(4, "big") for x in v)


# --- Independent SM2 curve sm2p256v1 (GB/T 32918.5), affine arithmetic. ---
P = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF
A = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC
B = 0x28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93
N = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123
GX = 0x32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7
GY = 0xBC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0
G = (GX, GY)


def _inv(a, m):
    return pow(a % m, -1, m)


def point_add(p1, p2):
    if p1 is None:
        return p2
    if p2 is None:
        return p1
    x1, y1 = p1
    x2, y2 = p2
    if x1 == x2 and (y1 + y2) % P == 0:
        return None
    if p1 == p2:
        lam = (3 * x1 * x1 + A) * _inv(2 * y1, P) % P
    else:
        lam = (y2 - y1) * _inv(x2 - x1, P) % P
    x3 = (lam * lam - x1 - x2) % P
    y3 = (lam * (x1 - x3) - y1) % P
    return (x3, y3)


def scalar_mult(k, point):
    k %= N
    result = None
    addend = point
    while k:
        if k & 1:
            result = point_add(result, addend)
        addend = point_add(addend, addend)
        k >>= 1
    return result


def derive_public(da):
    return scalar_mult(da, G)


def _za(pub, uid):
    entl = (len(uid) * 8).to_bytes(2, "big")
    xa, ya = pub
    data = entl + uid + A.to_bytes(32, "big") + B.to_bytes(32, "big") + GX.to_bytes(32, "big") + GY.to_bytes(32, "big") + xa.to_bytes(32, "big") + ya.to_bytes(32, "big")
    return sm3(data)


def sm2_sign(da, msg, uid, k):
    pub = derive_public(da)
    za = _za(pub, uid)
    e = int.from_bytes(sm3(za + msg), "big")
    x1, _ = scalar_mult(k, G)
    r = (e + x1) % N
    if r == 0 or r + k == N:
        raise ValueError("degenerate fixed k")
    s = _inv(1 + da, N) * (k - r * da) % N
    if s == 0:
        raise ValueError("degenerate fixed k")
    return r, s, za, e


def sm2_verify(pub, msg, r, s, uid):
    if not (1 <= r < N and 1 <= s < N):
        return False
    t = (r + s) % N
    if t == 0:
        return False
    za = _za(pub, uid)
    e = int.from_bytes(sm3(za + msg), "big")
    point = point_add(scalar_mult(s, G), scalar_mult(t, pub))
    if point is None:
        return False
    x1, _ = point
    return (e + x1) % N == r


def pub_bytes(pub):
    return b"\x04" + pub[0].to_bytes(32, "big") + pub[1].to_bytes(32, "big")


def sha(data):
    return hashlib.sha256(data).hexdigest()


SCOPE = ("Raw SM2-with-SM3 signature primitive (GB/T 32918, sm2p256v1) over caller-supplied synthetic keys; "
         "not OFD document signature verification, certificate-chain/trust validation, SM2 encryption or key exchange.")
UID = b"1234567812345678"
KAT_DA = 0x3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8
KAT_MSG = b"message digest"
KAT_K = 0x59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21
KAT_ZA = "b2e14c5c79c6df5b85f4fe7ed8db7a262b9da7e07ccb0ea9f4747b8ccda8a4f3"
KAT_E = "f0b43e94ba45accaace692ed534382eb17e6ab5a19ce7b31f4486fdfc0d28640"
KAT_R = "f5a03b0648d2c4630eeac513e1bb81a15944da3827d5b74143ac7eaceee720b3"
KAT_S = "b1b6aa29df212fd8763182bc0d421ca1bb9038fd1f7f42d4840b69c485bbc1aa"

# Self-check the independent implementation against published standard vectors first.
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "independent SM3 KAT mismatch"
_kr, _ks, _kza, _ke = sm2_sign(KAT_DA, KAT_MSG, UID, KAT_K)
assert _kza.hex() == KAT_ZA and format(_ke, "064x") == KAT_E, "independent SM2 ZA/e KAT mismatch"
assert format(_kr, "064x") == KAT_R and format(_ks, "064x") == KAT_S, "independent SM2 r/s KAT mismatch"
assert sm2_verify(derive_public(KAT_DA), KAT_MSG, _kr, _ks, UID), "independent SM2 verify KAT mismatch"


def sign_report(kind, priv, msg, uid, sig, za, pub, nonce, khex):
    r, s = sig[:32], sig[32:]
    return {"Kind": kind, "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3",
            "PublicKey": pub.hex(), "UserId": uid.hex(), "MessageBytes": len(msg), "MessageSha256": sha(msg),
            "ZA": za.hex(), "Nonce": nonce, "K": khex, "R": r.hex(), "S": s.hex(),
            "Signature": sig.hex(), "SignatureBytes": len(sig), "Scope": SCOPE}


def verify_report(pub, msg, sig, uid, valid):
    return {"Kind": "Sm2Verify", "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3",
            "PublicKey": pub.hex(), "UserId": uid.hex(), "MessageBytes": len(msg), "MessageSha256": sha(msg),
            "SignatureSha256": sha(sig), "Valid": valid, "Scope": SCOPE}


# --- OpenSSL helpers (second independent implementation), used only when available. ---
def der_len(n):
    if n < 0x80:
        return bytes([n])
    b = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return bytes([0x80 | len(b)]) + b


def tlv(tag, content):
    return bytes([tag]) + der_len(len(content)) + content


def der_int(x):
    b = x.to_bytes((x.bit_length() + 7) // 8 or 1, "big")
    if b[0] & 0x80:
        b = b"\x00" + b
    return tlv(0x02, b)


def der_seq(*parts):
    return tlv(0x30, b"".join(parts))


SM2_OID = tlv(0x06, bytes.fromhex("2a811ccf5501822d"))


def privkey_pem(da, pub):
    ec = der_seq(der_int(1), tlv(0x04, da.to_bytes(32, "big")),
                 tlv(0xA0, SM2_OID), tlv(0xA1, tlv(0x03, b"\x00" + pub_bytes(pub))))
    return "-----BEGIN EC PRIVATE KEY-----\n" + base64.encodebytes(ec).decode() + "-----END EC PRIVATE KEY-----\n"


def sig_der(r, s):
    return der_seq(der_int(r), der_int(s))


def openssl_crosscheck():
    exe = shutil.which("openssl")
    if not exe:
        return {"available": False, "reason": "openssl not on PATH"}
    ossl = work / "openssl"
    ossl.mkdir()

    def o(args, **kw):
        return subprocess.run([exe, *args], cwd=ossl, capture_output=True, text=True, **kw)

    if o(["version"]).returncode != 0:
        return {"available": False, "reason": "openssl version probe failed"}
    probe = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "probe.pem"])
    if probe.returncode != 0:
        return {"available": False, "reason": "openssl lacks SM2 curve support", "detail": probe.stderr.strip()}

    results = {"available": True, "version": o(["version"]).stdout.strip()}
    # 1) OpenSSL verifies the standard KAT signature derived by independent Python SM2.
    pub = derive_public(KAT_DA)
    (ossl / "std.pem").write_text(privkey_pem(KAT_DA, pub))
    (ossl / "std-msg.txt").write_bytes(KAT_MSG)
    (ossl / "std-sig.der").write_bytes(sig_der(_kr, _ks))
    v = o(["pkeyutl", "-verify", "-inkey", "std.pem", "-rawin", "-in", "std-msg.txt", "-sigfile", "std-sig.der",
           "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    assert v.returncode == 0, f"OpenSSL failed to verify standard KAT signature: {v.stderr}"
    results["opensslVerifiesStandardKat"] = True

    # 2) OpenSSL keygen -> Python public derivation must match.
    g = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "gen.pem"])
    assert g.returncode == 0, g.stderr
    txt = o(["ec", "-in", "gen.pem", "-text", "-noout"]).stdout
    lines = txt.splitlines()
    priv_hex = pub_hex = ""
    for i, ln in enumerate(lines):
        if ln.strip().startswith("priv:"):
            priv_hex = "".join(x.strip() for x in lines[i + 1:i + 4]).replace(":", "")
        if ln.strip().startswith("pub:"):
            pub_hex = "".join(x.strip() for x in lines[i + 1:i + 6]).replace(":", "")
    da2 = int(priv_hex, 16)
    pub2 = derive_public(da2)
    assert pub_bytes(pub2) == bytes.fromhex(pub_hex), "Python public derivation differs from OpenSSL"
    results["opensslKeygenPythonDerivationMatch"] = True

    # 3) OpenSSL signs -> Python verifies.
    m2 = b"ofd-rw sm2 interop message 290"
    (ossl / "m2.txt").write_bytes(m2)
    sg = o(["pkeyutl", "-sign", "-inkey", "gen.pem", "-rawin", "-in", "m2.txt", "-out", "m2-sig.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    assert sg.returncode == 0, sg.stderr
    der = (ossl / "m2-sig.der").read_bytes()
    assert der[0] == 0x30
    body = der[2:2 + der[1]]
    assert body[0] == 0x02
    rlen = body[1]
    r2 = int.from_bytes(body[2:2 + rlen], "big")
    rest = body[2 + rlen:]
    assert rest[0] == 0x02
    s2 = int.from_bytes(rest[2:2 + rest[1]], "big")
    assert sm2_verify(pub2, m2, r2, s2, UID), "Python failed to verify OpenSSL signature"
    results["opensslSignPythonVerify"] = True

    # 4) Python signs (fixed synthetic k) -> OpenSSL verifies.
    k3 = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210 % (N - 1) + 1
    r3, s3, _, _ = sm2_sign(da2, m2, UID, k3)
    (ossl / "m3-sig.der").write_bytes(sig_der(r3, s3))
    v3 = o(["pkeyutl", "-verify", "-inkey", "gen.pem", "-rawin", "-in", "m2.txt", "-sigfile", "m3-sig.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    assert v3.returncode == 0, f"OpenSSL failed to verify Python signature: {v3.stderr}"
    results["pythonSignOpensslVerify"] = True

    # 5) OpenSSL SM3 == Python SM3.
    (ossl / "h.txt").write_bytes(b"abc")
    hs = o(["dgst", "-sm3", "h.txt"]).stdout.strip()
    assert hs.split("=")[-1].strip() == sm3(b"abc").hex(), "OpenSSL SM3 differs from Python SM3"
    results["opensslSm3Match"] = True

    # 6) The actual C# CLI random-nonce signature must verify under OpenSSL.
    cli = json.loads(run([executable, "sm2-sign", priv_hex, m2.hex()]).stdout)
    assert cli["PublicKey"] == pub_hex, "CLI public derivation differs from OpenSSL keygen public key"
    csig = bytes.fromhex(cli["Signature"])
    cr, cs = int.from_bytes(csig[:32], "big"), int.from_bytes(csig[32:], "big")
    (ossl / "cli-sig.der").write_bytes(sig_der(cr, cs))
    vc = o(["pkeyutl", "-verify", "-inkey", "gen.pem", "-rawin", "-in", "m2.txt", "-sigfile", "cli-sig.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    assert vc.returncode == 0, f"OpenSSL failed to verify the C# CLI signature: {vc.stderr}"
    results["opensslVerifiesCliSignature"] = True
    return results


try:
    # 1) sm2-kat: independently recompute pub/ZA/r/s/signature and require exact report equality.
    pub = derive_public(KAT_DA)
    r, s, za, e = sm2_sign(KAT_DA, KAT_MSG, UID, KAT_K)
    sig = r.to_bytes(32, "big") + s.to_bytes(32, "big")
    expected_kat = {"Kind": "Sm2KnownAnswer", "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3",
                    "Standard": "GB/T 32918.5-2017 Appendix A.2", "PrivateKey": format(KAT_DA, "064x"),
                    "PublicKey": pub_bytes(pub).hex(), "UserId": UID.hex(), "Message": KAT_MSG.hex(),
                    "K": format(KAT_K, "064x"), "ZA": za.hex(), "R": r.to_bytes(32, "big").hex(),
                    "S": s.to_bytes(32, "big").hex(), "Signature": sig.hex(),
                    "PublicKeyMatches": pub_bytes(pub).hex() == ("04" + format(0x09F9DF311E5421A150DD7D161E4BC5C672179FAD1833FC076BB08FF356F35020, "064x") + format(0xCCEA490CE26775A52DC6EA718CC1AA600AED05FBF35E084A6632F6072DA9AD13, "064x")),
                    "ZAMatches": za.hex() == KAT_ZA, "SignatureMatches": sig.hex() == KAT_R + KAT_S,
                    "VerifyMatches": sm2_verify(pub, KAT_MSG, r, s, UID), "Scope": SCOPE}
    assert expected_kat["PublicKeyMatches"] and expected_kat["ZAMatches"] and expected_kat["SignatureMatches"] and expected_kat["VerifyMatches"]
    cli_kat = json.loads(run([executable, "sm2-kat"]).stdout)
    if cli_kat != expected_kat:
        raise AssertionError(f"CLI sm2-kat differs from independent SM2:\n{cli_kat}\n{expected_kat}")

    # 2) Committed synthetic model must equal the independent computation for both blocks.
    committed = json.loads((samples / "sm2-kat.json").read_text(encoding="utf-8"))
    assert committed["UserId"] == UID.hex()
    for block in ("Kat", "Synthetic"):
        b = committed[block]
        da = int(b["PrivateKey"], 16); msg = bytes.fromhex(b["Message"]); k = int(b["K"], 16)
        p = derive_public(da); rr, ss, zza, ee = sm2_sign(da, msg, UID, k)
        assert b["PublicKey"] == pub_bytes(p).hex(), f"{block} public key mismatch"
        assert b["ZA"] == zza.hex(), f"{block} ZA mismatch"
        assert b["R"] == rr.to_bytes(32, "big").hex(), f"{block} R mismatch"
        assert b["S"] == ss.to_bytes(32, "big").hex(), f"{block} S mismatch"
        assert b["Signature"] == (rr.to_bytes(32, "big") + ss.to_bytes(32, "big")).hex(), f"{block} signature mismatch"
        if "E" in b:
            assert b["E"] == format(ee, "064x"), f"{block} E mismatch"
        assert sm2_verify(p, msg, rr, ss, UID), f"{block} verify mismatch"

    # 3) sm2-sign-fixed on the standard vector: exact report equality.
    cli_fixed = json.loads(run([executable, "sm2-sign-fixed", format(KAT_DA, "064x"), KAT_MSG.hex(), format(KAT_K, "064x")]).stdout)
    exp_fixed = sign_report("Sm2SignatureFixedK", KAT_DA, KAT_MSG, UID, sig, za, pub_bytes(pub), "fixed", format(KAT_K, "064x"))
    if cli_fixed != exp_fixed:
        raise AssertionError(f"CLI sm2-sign-fixed differs from independent SM2:\n{cli_fixed}\n{exp_fixed}")

    # 4) Second independent synthetic fixture (different key/message/nonce/user ID) built in Python.
    da2 = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210
    msg2 = bytes((i * 17 + 9) & 255 for i in range(48))
    k2 = 0xA1B2C3D4E5F60718293A4B5C6D7E8F90A1B2C3D4E5F60718293A4B5C6D7E8F90
    uid2 = b"second-synthetic-id"
    p2 = derive_public(da2); r2, s2, za2, _ = sm2_sign(da2, msg2, uid2, k2)
    sig2 = r2.to_bytes(32, "big") + s2.to_bytes(32, "big")
    cli_f2 = json.loads(run([executable, "sm2-sign-fixed", format(da2, "064x"), msg2.hex(), format(k2, "064x"), uid2.hex()]).stdout)
    exp_f2 = sign_report("Sm2SignatureFixedK", da2, msg2, uid2, sig2, za2, pub_bytes(p2), "fixed", format(k2, "064x"))
    if cli_f2 != exp_f2:
        raise AssertionError("CLI differs on the second independent synthetic fixture")

    # 5) sm2-verify valid: CLI Valid matches independent Python verify, exact report equality.
    cli_v = json.loads(run([executable, "sm2-verify", pub_bytes(pub).hex(), KAT_MSG.hex(), sig.hex()]).stdout)
    if cli_v != verify_report(pub_bytes(pub), KAT_MSG, sig, UID, True):
        raise AssertionError("CLI sm2-verify valid report differs")
    cli_v2 = json.loads(run([executable, "sm2-verify", pub_bytes(p2).hex(), msg2.hex(), sig2.hex(), uid2.hex()]).stdout)
    if cli_v2 != verify_report(pub_bytes(p2), msg2, sig2, uid2, True):
        raise AssertionError("CLI sm2-verify second fixture report differs")

    # 6) sm2-verify tampered signature / message / wrong key / wrong ID all return Valid=false.
    bad = bytearray(sig); bad[10] ^= 0x01
    assert json.loads(run([executable, "sm2-verify", pub_bytes(pub).hex(), KAT_MSG.hex(), bad.hex()]).stdout)["Valid"] is False
    assert json.loads(run([executable, "sm2-verify", pub_bytes(pub).hex(), b"message digesi".hex(), sig.hex()]).stdout)["Valid"] is False
    assert json.loads(run([executable, "sm2-verify", pub_bytes(p2).hex(), KAT_MSG.hex(), sig.hex()]).stdout)["Valid"] is False
    assert json.loads(run([executable, "sm2-verify", pub_bytes(pub).hex(), KAT_MSG.hex(), sig.hex(), b"8765432187654321".hex()]).stdout)["Valid"] is False
    # r/s out of range are verification failures (exit 0, Valid=false), not format errors.
    zero_r = "00" * 32 + sig[32:].hex()
    assert json.loads(run([executable, "sm2-verify", pub_bytes(pub).hex(), KAT_MSG.hex(), zero_r]).stdout)["Valid"] is False

    # 7) sm2-keygen: independently derive the public key from the reported private scalar and round-trip.
    kg = json.loads(run([executable, "sm2-keygen"]).stdout)
    assert kg["Kind"] == "Sm2KeyPair" and kg["Synthetic"] is True and kg["Scope"] == SCOPE
    assert kg["PrivateKeyBytes"] == 32 and kg["PublicKeyBytes"] == 65
    dkg = int(kg["PrivateKey"], 16)
    assert 1 <= dkg <= N - 2, "generated private scalar out of range"
    assert kg["PublicKey"] == pub_bytes(derive_public(dkg)).hex(), "CLI keygen public derivation differs"
    assert kg["DerivationMatches"] is True and kg["RoundTripValid"] is True

    # 8) sm2-sign random nonce: pub/ZA predicted exactly, signature verified independently.
    rs = json.loads(run([executable, "sm2-sign", format(da2, "064x"), msg2.hex(), uid2.hex()]).stdout)
    assert rs["Kind"] == "Sm2Signature" and rs["Nonce"] == "random" and rs["K"] is None
    assert rs["PublicKey"] == pub_bytes(p2).hex() and rs["ZA"] == za2.hex()
    assert rs["MessageBytes"] == len(msg2) and rs["MessageSha256"] == sha(msg2) and rs["SignatureBytes"] == 64
    rsig = bytes.fromhex(rs["Signature"])
    assert sm2_verify(p2, msg2, int.from_bytes(rsig[:32], "big"), int.from_bytes(rsig[32:], "big"), uid2), "independent verify of CLI random signature failed"
    cli_rv = json.loads(run([executable, "sm2-verify", rs["PublicKey"], msg2.hex(), rs["Signature"], uid2.hex()]).stdout)
    assert cli_rv["Valid"] is True

    # 9) OpenSSL bidirectional cross-check (second independent implementation) when available.
    report["openssl"] = openssl_crosscheck()

    # 10) Refusal probes (all exit 1).
    good_priv = format(KAT_DA, "064x"); good_pub = pub_bytes(pub).hex(); good_k = format(KAT_K, "064x")
    run([executable, "sm2-sign-fixed", "00", KAT_MSG.hex(), good_k], expected=1)                       # short private key
    run([executable, "sm2-sign-fixed", "00" * 32, KAT_MSG.hex(), good_k], expected=1)                  # private scalar 0
    run([executable, "sm2-sign-fixed", good_priv, KAT_MSG.hex(), "00" * 32], expected=1)               # k = 0
    run([executable, "sm2-sign-fixed", good_priv, KAT_MSG.hex(), format(N, "064x")], expected=1)       # k = n
    run([executable, "sm2-sign-fixed", good_priv, "zz", good_k], expected=1)                           # invalid message hex
    run([executable, "sm2-verify", "00" * 65, KAT_MSG.hex(), sig.hex()], expected=1)                   # short public key
    bad_prefix = "03" + good_pub[2:]
    run([executable, "sm2-verify", bad_prefix, KAT_MSG.hex(), sig.hex()], expected=1)                  # compressed prefix
    off_curve = good_pub[:80] + ("00" if good_pub[80] != "0" else "01") + good_pub[81:]
    run([executable, "sm2-verify", off_curve, KAT_MSG.hex(), sig.hex()], expected=1)                   # off-curve point
    run([executable, "sm2-verify", good_pub, KAT_MSG.hex(), "00" * 63], expected=1)                    # short signature
    run([executable, "sm2-sign", good_priv, "00" * 8193], expected=1)                                  # message > 8192 bytes
    run([executable, "sm2-sign", good_priv, KAT_MSG.hex(), "00" * 8192], expected=1)                   # user ID > 8191 bytes
    run([executable, "sm2-sign", good_priv], expected=1)                                               # recognized command, missing message arg

    report["independent"] = {"sm3Abc": sm3(b"abc").hex(), "katZA": za.hex(), "katE": format(e, "064x"),
                             "katSignature": sig.hex(), "secondFixtureSignature": sig2.hex(),
                             "secondFixtureZA": za2.hex()}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "sm2-signature-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SM2 signature acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'sm2-signature-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)