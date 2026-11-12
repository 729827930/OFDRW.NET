#!/usr/bin/env python3
"""Independent acceptance for the bounded SM2Cipher ASN.1 structure wrapper (GB/T 35276-2017 7.2).
Re-derive every published-CLI report field with an independent pure-Python DER writer/walker and SM2
encryption + SM3 KDF written from the specification, require exact JSON equality, re-check the committed
synthetic model, cross-check a second independent multi-block fixture and coordinate-encoding edge cases,
and (when OpenSSL 3.x with SM2/SM3 is available) cross-verify bidirectionally: OpenSSL-produced SM2Cipher
DER must unwrap in C# to a C1C3C2 that both Python and C# decrypt, and C#-wrapped DER must decrypt under
OpenSSL and reproduce OpenSSL's exact DER bytes. Malformed/oversized/out-of-range inputs must refuse with
exit 1. No product code is reused; the structure layer performs no crypto itself. All keys are public
standard example constants or invented synthetic placeholders, never real secrets."""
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
samples = root / "samples" / "documents" / "sm2-cipher"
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


def sha(data):
    return hashlib.sha256(data).hexdigest()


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


# --- Independent SM2 encryption (GB/T 32918.4): SM3 KDF, C1=k*G, C2=M xor t, C3=SM3(x2||M||y2). ---
def kdf(z, klen):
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
    assert _on_curve(pub) and 1 <= k < N and len(msg) > 0
    x1, y1 = scalar_mult(k, G)
    x2, y2 = scalar_mult(k, pub)
    t = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(msg) * 8)
    assert any(t)
    c2 = bytes(a ^ b for a, b in zip(msg, t))
    c3 = sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big"))
    return b"\x04" + x1.to_bytes(32, "big") + y1.to_bytes(32, "big") + c3 + c2


def sm2_decrypt(da, c1c3c2):
    if len(c1c3c2) < 98 or c1c3c2[0] != 0x04:
        raise ValueError("bad ciphertext")
    x1 = int.from_bytes(c1c3c2[1:33], "big")
    y1 = int.from_bytes(c1c3c2[33:65], "big")
    c3 = c1c3c2[65:97]
    c2 = c1c3c2[97:]
    if not _on_curve((x1, y1)):
        raise ValueError("C1 off curve")
    x2, y2 = scalar_mult(da, (x1, y1))
    t = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(c2) * 8)
    if not any(t):
        raise ValueError("KDF all zero")
    msg = bytes(a ^ b for a, b in zip(c2, t))
    if sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big")) != c3:
        raise ValueError("C3 hash mismatch")
    return msg


# --- Independent DER writer/walker for the GB/T 35276-2017 7.2 SM2Cipher structure. ---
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


def c1c3c2_to_der(c1c3c2):
    """Wrap raw C1C3C2 into SM2Cipher SEQUENCE{x INTEGER, y INTEGER, hash OCTET STRING, cipherText OCTET STRING}."""
    x = int.from_bytes(c1c3c2[1:33], "big")
    y = int.from_bytes(c1c3c2[33:65], "big")
    return der_seq(der_int(x), der_int(y), tlv(0x04, c1c3c2[65:97]), tlv(0x04, c1c3c2[97:]))


def der_to_c1c3c2(der):
    """Independently walk a SM2Cipher DER SEQUENCE back to raw C1C3C2, checking tags and widths."""
    assert der[0] == 0x30, "root not SEQUENCE"
    i = 1
    if der[i] & 0x80:
        n = der[i] & 0x7f
        i += 1 + n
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
    assert len(parts) == 4, f"arity {len(parts)}"
    assert parts[0][0] == 0x02 and parts[1][0] == 0x02, "coordinate not INTEGER"
    assert parts[2][0] == 0x04 and parts[3][0] == 0x04, "hash/cipherText not OCTET STRING"
    x = int.from_bytes(parts[0][1], "big"); y = int.from_bytes(parts[1][1], "big")
    c3 = parts[2][1]; c2 = parts[3][1]
    assert len(c3) == 32 and len(c2) >= 1
    return b"\x04" + x.to_bytes(32, "big") + y.to_bytes(32, "big") + c3 + c2


SCOPE = ("SM2Cipher ASN.1 structure wrapper (GB/T 35276-2017 7.2) converting to/from GM/T 0009-2012 raw C1C3C2; "
         "structure parse/build only, no encryption, decryption, on-curve or C3 verification (NOT_VERIFIED); "
         "not the OFD document encryption container or key exchange.")
LAYOUT = "SEQUENCE { XCoordinate INTEGER, YCoordinate INTEGER, HASH OCTET STRING(32), CipherText OCTET STRING }"
KAT_DA = 0x1649AB77A00637BD5E2EFE283FBF353534AA7F7CB89463F208DDBC2920BB0DA0
KAT_MSG = b"encryption standard"
KAT_K = 0x4C62EEFD6ECFC2B95B92FD6C3D9575148AFA17425546D49018E5388D49DD7B4F
KAT_CIPHER = bytes.fromhex(
    "0411c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb84b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c"
    "0137e757931553826a245a0baef73e2a693a861c6e93509cda65c2b97c0ab2ed"
    "d76b28b93a4b3765997a3bbc58f998731d0aa2")

# Self-check the independent implementation against the fixed-nonce example vector first.
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "independent SM3 KAT mismatch"
_kpub = derive_public(KAT_DA)
assert sm2_encrypt(_kpub, KAT_MSG, KAT_K) == KAT_CIPHER, "independent SM2 encryption KAT mismatch"
assert sm2_decrypt(KAT_DA, KAT_CIPHER) == KAT_MSG, "independent SM2 decrypt KAT mismatch"
KAT_DER = c1c3c2_to_der(KAT_CIPHER)
assert der_to_c1c3c2(KAT_DER) == KAT_CIPHER, "independent SM2Cipher round-trip mismatch"


def structure_report(raw):
    return {"XCoordinate": raw[1:33].hex(), "YCoordinate": raw[33:65].hex(), "Hash": raw[65:97].hex(),
            "CipherTextBytes": len(raw) - 97, "CipherTextSha256": sha(raw[97:])}


def wrap_report(raw):
    der = c1c3c2_to_der(raw)
    return {"Kind": "Sm2CipherWrap", "InputLayout": "C1C3C2 (GM/T 0009-2012)", "OutputLayout": "SM2Cipher DER (GB/T 35276-2017 7.2)",
            "C1C3C2": raw.hex(), "C1C3C2Bytes": len(raw), "Der": der.hex(), "DerBytes": len(der), "DerSha256": sha(der),
            "Structure": structure_report(raw), "RoundTripMatches": True, "CryptographicStatus": "NOT_VERIFIED", "Scope": SCOPE}


def unwrap_report(der):
    raw = der_to_c1c3c2(der)
    return {"Kind": "Sm2CipherUnwrap", "InputLayout": "SM2Cipher DER (GB/T 35276-2017 7.2)", "OutputLayout": "C1C3C2 (GM/T 0009-2012)",
            "Der": der.hex(), "DerBytes": len(der), "C1C3C2": raw.hex(), "C1C3C2Bytes": len(raw),
            "Structure": structure_report(raw), "RoundTripMatches": True, "CryptographicStatus": "NOT_VERIFIED", "Scope": SCOPE}


def inspect_report(der):
    raw = der_to_c1c3c2(der)
    return {"Kind": "Sm2CipherStructure", "Standard": "GB/T 35276-2017 7.2 (SM2Cipher ASN.1)", "Layout": LAYOUT,
            "DerBytes": len(der), "DerSha256": sha(der), "Structure": structure_report(raw),
            "C1C3C2": raw.hex(), "C1C3C2Bytes": len(raw), "CryptographicStatus": "NOT_VERIFIED", "Scope": SCOPE}


# --- OpenSSL helpers (second independent implementation), used only when available. ---
SM2_OID = tlv(0x06, bytes.fromhex("2a811ccf5501822d"))


def privkey_pem(da, pub):
    ec = der_seq(der_int(1), tlv(0x04, da.to_bytes(32, "big")),
                 tlv(0xA0, SM2_OID), tlv(0xA1, tlv(0x03, b"\x00" + pub_bytes(pub))))
    return "-----BEGIN EC PRIVATE KEY-----\n" + base64.encodebytes(ec).decode() + "-----END EC PRIVATE KEY-----\n"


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
    # OpenSSL keygen -> independent Python public derivation must match.
    g = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "gen.pem"])
    assert g.returncode == 0, g.stderr
    lines = o(["ec", "-in", "gen.pem", "-text", "-noout"]).stdout.splitlines()
    priv_hex = pub_hex = ""
    for i, ln in enumerate(lines):
        if ln.strip().startswith("priv:"):
            priv_hex = "".join(x.strip() for x in lines[i + 1:i + 4]).replace(":", "")
        if ln.strip().startswith("pub:"):
            pub_hex = "".join(x.strip() for x in lines[i + 1:i + 6]).replace(":", "")
    da = int(priv_hex, 16)
    assert pub_bytes(derive_public(da)) == bytes.fromhex(pub_hex), "Python public derivation differs from OpenSSL"
    o(["ec", "-in", "gen.pem", "-pubout", "-out", "gen-pub.pem"])
    msg = b"ofd-rw sm2cipher structure interop message 292"
    (ossl / "m.txt").write_bytes(msg)

    # 1) OpenSSL encrypts (random k) -> REAL SM2Cipher DER. C# unwrap must equal independent Python unwrap,
    #    and both Python and C# must decrypt the resulting C1C3C2 to the message.
    e = o(["pkeyutl", "-encrypt", "-pubin", "-inkey", "gen-pub.pem", "-in", "m.txt", "-out", "m-cipher.der"])
    assert e.returncode == 0, e.stderr
    ossl_der = (ossl / "m-cipher.der").read_bytes()
    py_raw = der_to_c1c3c2(ossl_der)
    cli_unwrap = json.loads(run([executable, "sm2-cipher-unwrap", ossl_der.hex()]).stdout)
    assert cli_unwrap["C1C3C2"] == py_raw.hex(), "C# unwrap differs from independent Python unwrap of OpenSSL DER"
    assert cli_unwrap == unwrap_report(ossl_der), "C# unwrap report differs from independent expectation"
    assert sm2_decrypt(da, bytes.fromhex(cli_unwrap["C1C3C2"])) == msg, "Python failed to decrypt C#-unwrapped OpenSSL ciphertext"
    cli_dec = json.loads(run([executable, "sm2-decrypt", priv_hex, cli_unwrap["C1C3C2"]]).stdout)
    assert cli_dec["Message"] == msg.hex(), "C# failed to decrypt C#-unwrapped OpenSSL ciphertext"
    results["opensslEncryptCliUnwrapPythonDecrypt"] = True

    # 2) C# wrap of the unwrapped OpenSSL C1C3C2 must reproduce OpenSSL's exact DER bytes.
    cli_wrap = json.loads(run([executable, "sm2-cipher-wrap", cli_unwrap["C1C3C2"]]).stdout)
    assert cli_wrap["Der"] == ossl_der.hex(), "C# re-wrap does not reproduce OpenSSL's exact SM2Cipher DER"
    assert cli_wrap == wrap_report(py_raw), "C# wrap report differs from independent expectation"
    results["cliWrapReproducesOpensslDer"] = True

    # 3) C# sm2-encrypt (random k) raw C1C3C2 -> C# wrap -> DER -> OpenSSL decrypts to the message.
    cli_enc = json.loads(run([executable, "sm2-encrypt", pub_hex, msg.hex()]).stdout)
    raw = bytes.fromhex(cli_enc["Cipher"])
    wrapped = json.loads(run([executable, "sm2-cipher-wrap", raw.hex()]).stdout)
    (ossl / "cli-cipher.der").write_bytes(bytes.fromhex(wrapped["Der"]))
    d = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "cli-cipher.der", "-out", "cli-plain.txt"])
    assert d.returncode == 0 and (ossl / "cli-plain.txt").read_bytes() == msg, f"OpenSSL failed to decrypt C#-wrapped DER: {d.stderr}"
    results["cliEncryptWrapOpensslDecrypt"] = True

    # 4) Independent Python encrypt (fixed synthetic k) -> C# wrap -> DER -> OpenSSL decrypts.
    k = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210 % (N - 1) + 1
    py_cipher = sm2_encrypt(derive_public(da), msg, k)
    py_wrapped = json.loads(run([executable, "sm2-cipher-wrap", py_cipher.hex()]).stdout)
    assert py_wrapped["Der"] == c1c3c2_to_der(py_cipher).hex(), "C# wrap differs from independent Python DER"
    (ossl / "py-cipher.der").write_bytes(bytes.fromhex(py_wrapped["Der"]))
    d2 = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "py-cipher.der", "-out", "py-plain.txt"])
    assert d2.returncode == 0 and (ossl / "py-plain.txt").read_bytes() == msg, f"OpenSSL failed to decrypt Python->C# DER: {d2.stderr}"
    results["pythonEncryptCliWrapOpensslDecrypt"] = True

    # 5) OpenSSL decrypts the standard fixed-nonce KAT DER wrapped by the C# CLI.
    (ossl / "std.pem").write_text(privkey_pem(KAT_DA, derive_public(KAT_DA)))
    kat_wrapped = json.loads(run([executable, "sm2-cipher-wrap", KAT_CIPHER.hex()]).stdout)
    (ossl / "kat-cipher.der").write_bytes(bytes.fromhex(kat_wrapped["Der"]))
    d3 = o(["pkeyutl", "-decrypt", "-inkey", "std.pem", "-in", "kat-cipher.der", "-out", "kat-plain.txt"])
    assert d3.returncode == 0 and (ossl / "kat-plain.txt").read_bytes() == KAT_MSG, f"OpenSSL failed to decrypt C#-wrapped KAT DER: {d3.stderr}"
    results["opensslDecryptsCliWrappedKat"] = True

    # 6) OpenSSL SM3 == independent Python SM3 (sanity for the C3 tag algorithm).
    (ossl / "h.txt").write_bytes(b"abc")
    assert o(["dgst", "-sm3", "h.txt"]).stdout.strip().split("=")[-1].strip() == sm3(b"abc").hex(), "OpenSSL SM3 differs"
    results["opensslSm3Match"] = True
    return results


try:
    # 1) sm2-cipher-wrap on the standard KAT: exact report equality with independent Python DER.
    cli_wrap = json.loads(run([executable, "sm2-cipher-wrap", KAT_CIPHER.hex()]).stdout)
    if cli_wrap != wrap_report(KAT_CIPHER):
        raise AssertionError(f"CLI sm2-cipher-wrap differs from independent SM2Cipher:\n{cli_wrap}\n{wrap_report(KAT_CIPHER)}")

    # 2) sm2-cipher-unwrap on the independent KAT DER: exact report equality.
    cli_unwrap = json.loads(run([executable, "sm2-cipher-unwrap", KAT_DER.hex()]).stdout)
    if cli_unwrap != unwrap_report(KAT_DER):
        raise AssertionError("CLI sm2-cipher-unwrap differs from independent SM2Cipher")

    # 3) inspect-sm2-cipher on a KAT DER file: exact report equality.
    der_file = work / "kat.der"
    der_file.write_bytes(KAT_DER)
    cli_inspect = json.loads(run([executable, "inspect-sm2-cipher", str(der_file)]).stdout)
    if cli_inspect != inspect_report(KAT_DER):
        raise AssertionError("CLI inspect-sm2-cipher differs from independent SM2Cipher")

    # 4) Committed synthetic model: both blocks must equal independent computation and decrypt.
    committed = json.loads((samples / "sm2-cipher-kat.json").read_text(encoding="utf-8"))
    assert committed["Kind"] == "Sm2CipherKnownAnswer" and committed["CryptographicStatus"] == "NOT_VERIFIED"
    for block in ("Kat", "Synthetic"):
        b = committed[block]
        raw = bytes.fromhex(b["C1C3C2"])
        der = c1c3c2_to_der(raw)
        assert b["Der"] == der.hex(), f"{block} DER mismatch"
        assert b["DerBytes"] == len(der), f"{block} DerBytes mismatch"
        assert b["XCoordinate"] == raw[1:33].hex(), f"{block} X mismatch"
        assert b["YCoordinate"] == raw[33:65].hex(), f"{block} Y mismatch"
        assert b["Hash"] == raw[65:97].hex(), f"{block} Hash mismatch"
        assert b["CipherText"] == raw[97:].hex(), f"{block} CipherText mismatch"
        assert sm2_decrypt(int(b["PrivateKey"], 16), raw) == bytes.fromhex(b["Message"]), f"{block} decrypt mismatch"
        # The committed DER must unwrap and re-wrap identically through the CLI.
        cw = json.loads(run([executable, "sm2-cipher-unwrap", b["Der"]]).stdout)
        assert cw["C1C3C2"] == b["C1C3C2"], f"{block} CLI unwrap mismatch"

    # 5) Second independent multi-block synthetic fixture (different key/message/nonce).
    da2 = 0x0FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA987654321
    msg2 = bytes((i * 29 + 7) & 255 for i in range(70))
    k2 = 0x778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566
    cipher2 = sm2_encrypt(derive_public(da2), msg2, k2)
    w2 = json.loads(run([executable, "sm2-cipher-wrap", cipher2.hex()]).stdout)
    if w2 != wrap_report(cipher2):
        raise AssertionError("CLI differs on the second independent multi-block fixture (wrap)")
    u2 = json.loads(run([executable, "sm2-cipher-unwrap", w2["Der"]]).stdout)
    if u2 != unwrap_report(c1c3c2_to_der(cipher2)):
        raise AssertionError("CLI differs on the second independent multi-block fixture (unwrap)")
    assert sm2_decrypt(da2, bytes.fromhex(u2["C1C3C2"])) == msg2, "second fixture decrypt mismatch"

    # 6) Coordinate-encoding edge cases: arbitrary magnitudes (structure-only, no curve check) must
    #    produce the same minimal DER as the independent writer (high-bit pad, small value, zero).
    for xmag, ymag in [(1, 2), (0x80, 0xFF), (0, 1), (2**256 - 1, 2**255), (2**255, 0)]:
        raw = b"\x04" + xmag.to_bytes(32, "big") + ymag.to_bytes(32, "big") + bytes(32) + b"\x01\x02\x03"
        cw = json.loads(run([executable, "sm2-cipher-wrap", raw.hex()]).stdout)
        assert cw["Der"] == c1c3c2_to_der(raw).hex(), f"coordinate encoding mismatch for x={xmag} y={ymag}"
        assert cw == wrap_report(raw), f"coordinate report mismatch for x={xmag} y={ymag}"

    # 7) OpenSSL bidirectional cross-check (second independent implementation) when available.
    report["openssl"] = openssl_crosscheck()

    # 8) Refusal probes (all exit 1).
    x = int.from_bytes(KAT_CIPHER[1:33], "big"); y = int.from_bytes(KAT_CIPHER[33:65], "big")
    c3 = KAT_CIPHER[65:97]; c2 = KAT_CIPHER[97:]
    good = c1c3c2_to_der(KAT_CIPHER)
    bad_ders = [
        der_seq(der_int(x), der_int(y), tlv(0x04, c3)),                       # arity 3
        der_seq(der_int(x), der_int(y), tlv(0x04, c3), tlv(0x04, c2), tlv(0x04, c2)),  # arity 5
        der_seq(der_int(x), der_int(y), der_int(int.from_bytes(c3, "big")), tlv(0x04, c2)),  # hash as INTEGER
        der_seq(der_int(x), der_int(y), tlv(0x04, c3), der_int(int.from_bytes(c2, "big"))),  # ct as INTEGER
        der_seq(tlv(0x02, b"\x00" + x.to_bytes(32, "big")), der_int(y), tlv(0x04, c3), tlv(0x04, c2)),  # non-minimal INTEGER
        der_seq(tlv(0x02, y.to_bytes(32, "big")), der_int(y), tlv(0x04, c3), tlv(0x04, c2)),  # negative coordinate
        der_seq(der_int(x), der_int(y), tlv(0x04, c3[:31]), tlv(0x04, c2)),  # hash 31 bytes
        der_seq(der_int(x), der_int(y), tlv(0x04, c3), tlv(0x04, b"")),      # empty ciphertext
        der_seq(der_int(x), der_int(y), tlv(0x04, c3), tlv(0x24, tlv(0x04, c2))),  # constructed OCTET STRING
        good + b"\x00",                                                      # trailing bytes
        tlv(0x04, b"\x01\x02\x03"),                                          # root not SEQUENCE
    ]
    for bd in bad_ders:
        run([executable, "sm2-cipher-unwrap", bd.hex()], expected=1)
    bad_raws = [
        b"\x03" + KAT_CIPHER[1:],                                            # bad prefix
        KAT_CIPHER[:97],                                                     # empty C2 (97 bytes)
        b"",                                                                 # empty
        b"\x04" + bytes(96) + bytes(8290),                                   # ciphertext > 8289 bytes
    ]
    for br in bad_raws:
        run([executable, "sm2-cipher-wrap", br.hex()], expected=1)
    run([executable, "sm2-cipher-wrap", "zz"], expected=1)                    # invalid hex
    run([executable, "sm2-cipher-unwrap", "00"], expected=1)                  # truncated DER
    bad_file = work / "bad.der"
    bad_file.write_bytes(good + b"\x00")
    run([executable, "inspect-sm2-cipher", str(bad_file)], expected=1)        # inspect trailing bytes
    run([executable, "sm2-cipher-wrap"], expected=1)                          # missing arg

    report["independent"] = {"sm3Abc": sm3(b"abc").hex(), "katDer": KAT_DER.hex(), "katDerBytes": len(KAT_DER),
                             "katC1C3C2": KAT_CIPHER.hex(), "secondFixtureDer": c1c3c2_to_der(cipher2).hex(),
                             "secondFixtureMessageBytes": len(msg2)}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "sm2-cipher-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SM2Cipher acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'sm2-cipher-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)