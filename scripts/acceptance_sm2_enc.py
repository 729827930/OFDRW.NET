#!/usr/bin/env python3
"""Independent acceptance for the bounded managed SM2 public-key encryption primitive (GB/T 32918.4, sm2p256v1).
Re-derive every published-CLI report field with an independent pure-Python SM2 encryption + SM3 KDF implementation
written from the specification, require exact JSON equality, re-check the committed synthetic model, cross-check a
second independent multi-block key, and (when OpenSSL 3.x with SM2/SM3 is available) cross-verify bidirectionally
against OpenSSL by wrapping/unwrapping the GB/T 35276 SM2Cipher DER. Malformed/oversized/out-of-range/tampered
inputs must refuse with exit 1. No product code is reused; no OFD document is encrypted and no certificate trust is
evaluated. All keys are public standard example constants or invented synthetic placeholders, never real secrets."""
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
samples = root / "samples" / "documents" / "sm2-encryption"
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


def pub_bytes(pub):
    return b"\x04" + pub[0].to_bytes(32, "big") + pub[1].to_bytes(32, "big")


def _on_curve(pt):
    if pt is None:
        return False
    x, y = pt
    return (y * y - (x * x * x + A * x + B)) % P == 0


def sha(data):
    return hashlib.sha256(data).hexdigest()


# --- Independent SM2 encryption (GB/T 32918.4): SM3 KDF, C1=k*G, C2=M xor t, C3=SM3(x2||M||y2). ---
def kdf(z, klen):
    """GB/T 32918.4 KDF: SM3(Z || ct) for ct=1..ceil(klen/256), concatenate, truncate to klen bits."""
    if klen == 0:
        return b""
    ct = 1
    out = b""
    for _ in range((klen + 255) // 256):
        out += sm3(z + ct.to_bytes(4, "big"))
        ct += 1
    nbytes = (klen + 7) // 8
    out = out[:nbytes]
    rem = klen % 8
    if rem:
        out = out[:-1] + bytes([out[-1] & (0xFF << (8 - rem))])
    return out


def sm2_encrypt(pub, msg, k):
    """pub=(x,y) affine, msg non-empty bytes, k int in [1,n-1]. Returns (c1c3c2, C1pt, C3, C2, x2, y2)."""
    assert _on_curve(pub), "public key off curve"
    assert 1 <= k < N
    assert len(msg) > 0, "empty message"
    c1pt = scalar_mult(k, G)
    x1, y1 = c1pt
    shared = scalar_mult(k, pub)
    assert shared is not None
    x2, y2 = shared
    t = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(msg) * 8)
    assert any(t), "KDF all zero"
    c2 = bytes(a ^ b for a, b in zip(msg, t))
    c3 = sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big"))
    c1 = b"\x04" + x1.to_bytes(32, "big") + y1.to_bytes(32, "big")
    return c1 + c3 + c2, c1pt, c3, c2, x2, y2


def sm2_decrypt(da, c1c3c2):
    """da int private scalar; c1c3c2 raw bytes. Returns plaintext or raises ValueError."""
    if len(c1c3c2) < 97:
        raise ValueError("ciphertext too short")
    if c1c3c2[0] != 0x04:
        raise ValueError("C1 not uncompressed")
    x1 = int.from_bytes(c1c3c2[1:33], "big")
    y1 = int.from_bytes(c1c3c2[33:65], "big")
    c3 = c1c3c2[65:97]
    c2 = c1c3c2[97:]
    if not _on_curve((x1, y1)):
        raise ValueError("C1 off curve")
    shared = scalar_mult(da, (x1, y1))
    if shared is None:
        raise ValueError("shared infinity")
    x2, y2 = shared
    t = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(c2) * 8)
    if not any(t):
        raise ValueError("KDF all zero")
    msg = bytes(a ^ b for a, b in zip(c2, t))
    u = sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big"))
    if u != c3:
        raise ValueError("C3 hash mismatch")
    return msg


SCOPE = ("Raw SM2 public-key encryption primitive (GB/T 32918.4, sm2p256v1) producing GM/T 0009-2012 C1C3C2 "
         "over caller-supplied synthetic keys; not the OFD document encryption container, ASN.1 SM2Cipher wrapper, or key exchange.")
LAYOUT = "C1C3C2 (GM/T 0009-2012)"
KAT_DA = 0x1649AB77A00637BD5E2EFE283FBF353534AA7F7CB89463F208DDBC2920BB0DA0
KAT_MSG = b"encryption standard"
KAT_K = 0x4C62EEFD6ECFC2B95B92FD6C3D9575148AFA17425546D49018E5388D49DD7B4F
KAT_PUB = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119"
KAT_CIPHER = ("0411c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c"
              "0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2ed"
              "d76b28b93a4b3765997a3bbc58f998731d0aa2")
KAT_CIPHER_BYTES = bytes.fromhex(KAT_CIPHER)

# Self-check the independent implementation against the fixed-nonce example vector first.
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "independent SM3 KAT mismatch"
_kpub = derive_public(KAT_DA)
assert pub_bytes(_kpub).hex() == KAT_PUB, "independent SM2 public derivation KAT mismatch"
_kcipher, _, _, _, _, _ = sm2_encrypt(_kpub, KAT_MSG, KAT_K)
assert _kcipher.hex() == KAT_CIPHER, "independent SM2 encryption KAT mismatch"
assert sm2_decrypt(KAT_DA, _kcipher) == KAT_MSG, "independent SM2 decrypt KAT mismatch"


def kat_report(da, pub, msg, k, cipher, pub_match, cipher_match, decrypt_match):
    return {"Kind": "Sm2EncryptionKnownAnswer", "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3",
            "Standard": "GB/T 32918.4-2016 (fixed-nonce example vector)", "Layout": LAYOUT,
            "PrivateKey": format(da, "064x"), "PublicKey": pub.hex(), "Message": msg.hex(), "K": format(k, "064x"),
            "C1": cipher[:65].hex(), "C3": cipher[65:97].hex(), "C2": cipher[97:].hex(),
            "Cipher": cipher.hex(), "CipherBytes": len(cipher),
            "PublicKeyMatches": pub_match, "CipherMatches": cipher_match, "DecryptMatches": decrypt_match, "Scope": SCOPE}


def encrypt_report(kind, pub, msg, cipher, nonce, khex):
    return {"Kind": kind, "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3", "Layout": LAYOUT,
            "PublicKey": pub.hex(), "MessageBytes": len(msg), "MessageSha256": sha(msg), "Nonce": nonce, "K": khex,
            "C1": cipher[:65].hex(), "C3": cipher[65:97].hex(), "C2": cipher[97:].hex(),
            "Cipher": cipher.hex(), "CipherBytes": len(cipher), "Scope": SCOPE}


def decrypt_report(cipher, plain):
    return {"Kind": "Sm2Decryption", "Algorithm": "SM2", "Curve": "sm2p256v1", "Hash": "SM3", "Layout": LAYOUT,
            "CipherBytes": len(cipher), "CipherSha256": sha(cipher), "MessageBytes": len(plain),
            "Message": plain.hex(), "MessageSha256": sha(plain), "Scope": SCOPE}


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


def c1c3c2_to_der(c1c3c2):
    """Wrap raw C1C3C2 into GB/T 35276-2017 7.2 SM2Cipher SEQUENCE{x INTEGER, y INTEGER, hash OCTET STRING, cipherText OCTET STRING}."""
    x = int.from_bytes(c1c3c2[1:33], "big")
    y = int.from_bytes(c1c3c2[33:65], "big")
    return der_seq(der_int(x), der_int(y), tlv(0x04, c1c3c2[65:97]), tlv(0x04, c1c3c2[97:]))


def der_to_c1c3c2(der):
    """Unwrap a GB/T 35276 SM2Cipher DER SEQUENCE back to raw C1C3C2."""
    assert der[0] == 0x30
    i = 1
    if der[i] & 0x80:
        i += 1 + (der[i] & 0x7f)
    else:
        i += 1
    body = der[i:]
    parts = []
    j = 0
    while j < len(body):
        tag = body[j]; k = j + 1
        if body[k] & 0x80:
            n = body[k] & 0x7f; ln = int.from_bytes(body[k + 1:k + 1 + n], "big"); k += 1 + n
        else:
            ln = body[k]; k += 1
        parts.append((tag, body[k:k + ln])); j = k + ln
    assert len(parts) == 4, len(parts)
    x = int.from_bytes(parts[0][1], "big"); y = int.from_bytes(parts[1][1], "big")
    c3 = parts[2][1]; c2 = parts[3][1]
    assert len(c3) == 32
    return b"\x04" + x.to_bytes(32, "big") + y.to_bytes(32, "big") + c3 + c2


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
    # 1) OpenSSL decrypts the standard fixed-nonce KAT ciphertext derived by independent Python SM2.
    pub = derive_public(KAT_DA)
    (ossl / "std.pem").write_text(privkey_pem(KAT_DA, pub))
    (ossl / "std-cipher.der").write_bytes(c1c3c2_to_der(KAT_CIPHER_BYTES))
    d = o(["pkeyutl", "-decrypt", "-inkey", "std.pem", "-in", "std-cipher.der", "-out", "std-plain.txt"])
    assert d.returncode == 0, f"OpenSSL failed to decrypt standard KAT ciphertext: {d.stderr}"
    assert (ossl / "std-plain.txt").read_bytes() == KAT_MSG, "OpenSSL recovered wrong KAT plaintext"
    results["opensslDecryptsStandardKat"] = True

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
    o(["ec", "-in", "gen.pem", "-pubout", "-out", "gen-pub.pem"])

    # 3) OpenSSL encrypts (random k) -> Python decrypts.
    m2 = b"ofd-rw sm2 encryption interop message 291"
    (ossl / "m2.txt").write_bytes(m2)
    e = o(["pkeyutl", "-encrypt", "-pubin", "-inkey", "gen-pub.pem", "-in", "m2.txt", "-out", "m2-cipher.der"])
    assert e.returncode == 0, e.stderr
    ossl_c1c3c2 = der_to_c1c3c2((ossl / "m2-cipher.der").read_bytes())
    assert sm2_decrypt(da2, ossl_c1c3c2) == m2, "Python failed to decrypt OpenSSL ciphertext"
    results["opensslEncryptPythonDecrypt"] = True

    # 4) Python encrypts (fixed synthetic k) -> OpenSSL decrypts.
    k3 = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210 % (N - 1) + 1
    py_cipher, _, _, _, _, _ = sm2_encrypt(pub2, m2, k3)
    (ossl / "m2-py-cipher.der").write_bytes(c1c3c2_to_der(py_cipher))
    d3 = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "m2-py-cipher.der", "-out", "m2-py-plain.txt"])
    assert d3.returncode == 0 and (ossl / "m2-py-plain.txt").read_bytes() == m2, f"OpenSSL failed to decrypt Python ciphertext: {d3.stderr}"
    results["pythonEncryptOpensslDecrypt"] = True

    # 5) OpenSSL SM3 == Python SM3.
    (ossl / "h.txt").write_bytes(b"abc")
    hs = o(["dgst", "-sm3", "h.txt"]).stdout.strip()
    assert hs.split("=")[-1].strip() == sm3(b"abc").hex(), "OpenSSL SM3 differs from Python SM3"
    results["opensslSm3Match"] = True

    # 6) The actual C# CLI random-nonce ciphertext must decrypt under OpenSSL.
    cli = json.loads(run([executable, "sm2-encrypt", pub_hex, m2.hex()]).stdout)
    assert cli["PublicKey"] == pub_hex, "CLI public key differs from OpenSSL keygen public key"
    cli_cipher = bytes.fromhex(cli["Cipher"])
    (ossl / "cli-cipher.der").write_bytes(c1c3c2_to_der(cli_cipher))
    dc = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "cli-cipher.der", "-out", "cli-plain.txt"])
    assert dc.returncode == 0 and (ossl / "cli-plain.txt").read_bytes() == m2, f"OpenSSL failed to decrypt the C# CLI ciphertext: {dc.stderr}"
    results["opensslDecryptsCliCiphertext"] = True

    # 7) The actual C# CLI must decrypt an OpenSSL-produced ciphertext.
    cli_dec = json.loads(run([executable, "sm2-decrypt", priv_hex, ossl_c1c3c2.hex()]).stdout)
    assert cli_dec["Message"] == m2.hex(), "CLI failed to decrypt OpenSSL ciphertext"
    results["cliDecryptsOpensslCiphertext"] = True
    return results


try:
    # 1) sm2-enc-kat: independently recompute pub/cipher and require exact report equality.
    pub = derive_public(KAT_DA)
    cipher, _, c3, c2, _, _ = sm2_encrypt(pub, KAT_MSG, KAT_K)
    expected_kat = kat_report(KAT_DA, pub_bytes(pub), KAT_MSG, KAT_K, cipher,
                              pub_bytes(pub).hex() == KAT_PUB, cipher.hex() == KAT_CIPHER,
                              sm2_decrypt(KAT_DA, cipher) == KAT_MSG)
    assert expected_kat["PublicKeyMatches"] and expected_kat["CipherMatches"] and expected_kat["DecryptMatches"]
    cli_kat = json.loads(run([executable, "sm2-enc-kat"]).stdout)
    if cli_kat != expected_kat:
        raise AssertionError(f"CLI sm2-enc-kat differs from independent SM2:\n{cli_kat}\n{expected_kat}")

    # 2) Committed synthetic model must equal the independent computation for both blocks.
    committed = json.loads((samples / "sm2-enc-kat.json").read_text(encoding="utf-8"))
    assert committed["Kind"] == "Sm2EncryptionKnownAnswer" and committed["Layout"] == LAYOUT
    for block in ("Kat", "Synthetic"):
        b = committed[block]
        da = int(b["PrivateKey"], 16); msg = bytes.fromhex(b["Message"]); k = int(b["K"], 16)
        p = derive_public(da); cc, _, cc3, cc2, _, _ = sm2_encrypt(p, msg, k)
        assert b["PublicKey"] == pub_bytes(p).hex(), f"{block} public key mismatch"
        assert b["C1"] == cc[:65].hex(), f"{block} C1 mismatch"
        assert b["C3"] == cc3.hex(), f"{block} C3 mismatch"
        assert b["C2"] == cc2.hex(), f"{block} C2 mismatch"
        assert b["Cipher"] == cc.hex(), f"{block} cipher mismatch"
        assert sm2_decrypt(da, cc) == msg, f"{block} decrypt mismatch"

    # 3) sm2-enc-fixed on the standard vector: exact report equality.
    cli_fixed = json.loads(run([executable, "sm2-enc-fixed", pub_bytes(pub).hex(), KAT_MSG.hex(), format(KAT_K, "064x")]).stdout)
    exp_fixed = encrypt_report("Sm2EncryptionFixedK", pub_bytes(pub), KAT_MSG, cipher, "fixed", format(KAT_K, "064x"))
    if cli_fixed != exp_fixed:
        raise AssertionError(f"CLI sm2-enc-fixed differs from independent SM2:\n{cli_fixed}\n{exp_fixed}")

    # 4) Second independent multi-block synthetic fixture (different key/message/nonce) built in Python.
    da2 = 0x0FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA987654321
    msg2 = bytes((i * 29 + 7) & 255 for i in range(70))  # 70 bytes => 3 KDF blocks, last truncated to 6 bytes
    k2 = 0x778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566
    p2 = derive_public(da2); cipher2, _, _, _, _, _ = sm2_encrypt(p2, msg2, k2)
    cli_f2 = json.loads(run([executable, "sm2-enc-fixed", pub_bytes(p2).hex(), msg2.hex(), format(k2, "064x")]).stdout)
    exp_f2 = encrypt_report("Sm2EncryptionFixedK", pub_bytes(p2), msg2, cipher2, "fixed", format(k2, "064x"))
    if cli_f2 != exp_f2:
        raise AssertionError("CLI differs on the second independent multi-block fixture")

    # 5) sm2-decrypt valid: CLI plaintext matches independent Python decrypt, exact report equality.
    cli_d = json.loads(run([executable, "sm2-decrypt", format(KAT_DA, "064x"), cipher.hex()]).stdout)
    if cli_d != decrypt_report(cipher, KAT_MSG):
        raise AssertionError("CLI sm2-decrypt valid report differs")
    cli_d2 = json.loads(run([executable, "sm2-decrypt", format(da2, "064x"), cipher2.hex()]).stdout)
    if cli_d2 != decrypt_report(cipher2, msg2):
        raise AssertionError("CLI sm2-decrypt second fixture report differs")

    # 6) Tampered C3 / C2 / wrong key / off-curve C1 are decryption failures (exit 1).
    bad_c3 = bytearray(cipher); bad_c3[70] ^= 0x01
    run([executable, "sm2-decrypt", format(KAT_DA, "064x"), bytes(bad_c3).hex()], expected=1)
    bad_c2 = bytearray(cipher); bad_c2[100] ^= 0x01
    run([executable, "sm2-decrypt", format(KAT_DA, "064x"), bytes(bad_c2).hex()], expected=1)
    run([executable, "sm2-decrypt", format(da2, "064x"), cipher.hex()], expected=1)  # wrong key -> C3 mismatch
    off_curve = bytearray(cipher); off_curve[40] ^= 0x01
    run([executable, "sm2-decrypt", format(KAT_DA, "064x"), bytes(off_curve).hex()], expected=1)

    # 7) sm2-enc-keygen: independently derive the public key from the reported private scalar and round-trip.
    kg = json.loads(run([executable, "sm2-enc-keygen"]).stdout)
    assert kg["Kind"] == "Sm2EncryptionKeyPair" and kg["Synthetic"] is True and kg["Scope"] == SCOPE
    assert kg["PrivateKeyBytes"] == 32 and kg["PublicKeyBytes"] == 65
    dkg = int(kg["PrivateKey"], 16)
    assert 1 <= dkg <= N - 2, "generated private scalar out of range"
    assert kg["PublicKey"] == pub_bytes(derive_public(dkg)).hex(), "CLI keygen public derivation differs"
    assert kg["DerivationMatches"] is True and kg["RoundTripMatches"] is True

    # 8) sm2-encrypt random nonce: pub predicted exactly, ciphertext independently decrypted to the message.
    re = json.loads(run([executable, "sm2-encrypt", pub_bytes(p2).hex(), msg2.hex()]).stdout)
    assert re["Kind"] == "Sm2Encryption" and re["Nonce"] == "random" and re["K"] is None
    assert re["PublicKey"] == pub_bytes(p2).hex()
    assert re["MessageBytes"] == len(msg2) and re["MessageSha256"] == sha(msg2) and re["CipherBytes"] == 97 + len(msg2)
    rcipher = bytes.fromhex(re["Cipher"])
    assert sm2_decrypt(da2, rcipher) == msg2, "independent decrypt of CLI random ciphertext failed"
    cli_rd = json.loads(run([executable, "sm2-decrypt", format(da2, "064x"), re["Cipher"]]).stdout)
    assert cli_rd["Message"] == msg2.hex()

    # 9) OpenSSL bidirectional cross-check (second independent implementation) when available.
    report["openssl"] = openssl_crosscheck()

    # 10) Refusal probes (all exit 1).
    good_priv = format(KAT_DA, "064x"); good_pub = pub_bytes(pub).hex(); good_k = format(KAT_K, "064x")
    run([executable, "sm2-encrypt", "00", KAT_MSG.hex()], expected=1)                                  # short public key
    run([executable, "sm2-encrypt", "00" * 65, KAT_MSG.hex()], expected=1)                             # bad prefix 0x00
    bad_prefix = "03" + good_pub[2:]
    run([executable, "sm2-encrypt", bad_prefix, KAT_MSG.hex()], expected=1)                            # compressed prefix
    off_pub = good_pub[:80] + ("00" if good_pub[80] != "0" else "01") + good_pub[81:]
    run([executable, "sm2-encrypt", off_pub, KAT_MSG.hex()], expected=1)                               # off-curve point
    run([executable, "sm2-enc-fixed", good_pub, KAT_MSG.hex(), "00" * 32], expected=1)                 # k = 0
    run([executable, "sm2-enc-fixed", good_pub, KAT_MSG.hex(), format(N, "064x")], expected=1)         # k = n
    run([executable, "sm2-encrypt", good_pub, ""], expected=1)                                         # empty message
    run([executable, "sm2-encrypt", good_pub, "zz"], expected=1)                                       # invalid message hex
    run([executable, "sm2-encrypt", good_pub, "00" * 8193], expected=1)                                # message > 8192 bytes
    run([executable, "sm2-decrypt", "00" * 32, cipher.hex()], expected=1)                              # private scalar 0
    run([executable, "sm2-decrypt", good_priv, "00" * 97], expected=1)                                 # ciphertext 97 bytes < 98
    run([executable, "sm2-decrypt", good_priv, "00" * 50], expected=1)                                 # short ciphertext
    run([executable, "sm2-decrypt", good_priv, "00" * 8290], expected=1)                               # ciphertext > 8289 bytes
    run([executable, "sm2-encrypt", good_pub], expected=1)                                             # recognized command, missing message arg

    report["independent"] = {"sm3Abc": sm3(b"abc").hex(), "katPublicKey": pub_bytes(pub).hex(),
                             "katCipher": cipher.hex(), "katC3": c3.hex(), "katC2": c2.hex(),
                             "secondFixtureCipher": cipher2.hex(), "secondFixtureMessageBytes": len(msg2)}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "sm2-encryption-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SM2 encryption acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'sm2-encryption-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)