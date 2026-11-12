#!/usr/bin/env python3
"""Independent acceptance for the bounded managed SM4 block-cipher primitive: re-derive every
published-CLI report field with an independent Python SM4 implementation (GB/T 32907-2016, including
the 1,000,000-iteration known answer and SM4-CBC/PKCS#7), require exact JSON equality, re-check the
committed synthetic model, cross-check a second independent CBC fixture, and verify malformed/oversized
inputs refuse with exit 1. No product code is reused; no OFD document is encrypted and no signature is
verified. All keys are public standard example constants or invented placeholders."""
import argparse
import hashlib
import json
import os
from pathlib import Path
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
samples = root / "samples" / "documents" / "sm4-cipher"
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


# --- Independent SM4 (GB/T 32907-2016), written from the specification, not from product code. ---
SBOX = [
    0xd6, 0x90, 0xe9, 0xfe, 0xcc, 0xe1, 0x3d, 0xb7, 0x16, 0xb6, 0x14, 0xc2, 0x28, 0xfb, 0x2c, 0x05,
    0x2b, 0x67, 0x9a, 0x76, 0x2a, 0xbe, 0x04, 0xc3, 0xaa, 0x44, 0x13, 0x26, 0x49, 0x86, 0x06, 0x99,
    0x9c, 0x42, 0x50, 0xf4, 0x91, 0xef, 0x98, 0x7a, 0x33, 0x54, 0x0b, 0x43, 0xed, 0xcf, 0xac, 0x62,
    0xe4, 0xb3, 0x1c, 0xa9, 0xc9, 0x08, 0xe8, 0x95, 0x80, 0xdf, 0x94, 0xfa, 0x75, 0x8f, 0x3f, 0xa6,
    0x47, 0x07, 0xa7, 0xfc, 0xf3, 0x73, 0x17, 0xba, 0x83, 0x59, 0x3c, 0x19, 0xe6, 0x85, 0x4f, 0xa8,
    0x68, 0x6b, 0x81, 0xb2, 0x71, 0x64, 0xda, 0x8b, 0xf8, 0xeb, 0x0f, 0x4b, 0x70, 0x56, 0x9d, 0x35,
    0x1e, 0x24, 0x0e, 0x5e, 0x63, 0x58, 0xd1, 0xa2, 0x25, 0x22, 0x7c, 0x3b, 0x01, 0x21, 0x78, 0x87,
    0xd4, 0x00, 0x46, 0x57, 0x9f, 0xd3, 0x27, 0x52, 0x4c, 0x36, 0x02, 0xe7, 0xa0, 0xc4, 0xc8, 0x9e,
    0xea, 0xbf, 0x8a, 0xd2, 0x40, 0xc7, 0x38, 0xb5, 0xa3, 0xf7, 0xf2, 0xce, 0xf9, 0x61, 0x15, 0xa1,
    0xe0, 0xae, 0x5d, 0xa4, 0x9b, 0x34, 0x1a, 0x55, 0xad, 0x93, 0x32, 0x30, 0xf5, 0x8c, 0xb1, 0xe3,
    0x1d, 0xf6, 0xe2, 0x2e, 0x82, 0x66, 0xca, 0x60, 0xc0, 0x29, 0x23, 0xab, 0x0d, 0x53, 0x4e, 0x6f,
    0xd5, 0xdb, 0x37, 0x45, 0xde, 0xfd, 0x8e, 0x2f, 0x03, 0xff, 0x6a, 0x72, 0x6d, 0x6c, 0x5b, 0x51,
    0x8d, 0x1b, 0xaf, 0x92, 0xbb, 0xdd, 0xbc, 0x7f, 0x11, 0xd9, 0x5c, 0x41, 0x1f, 0x10, 0x5a, 0xd8,
    0x0a, 0xc1, 0x31, 0x88, 0xa5, 0xcd, 0x7b, 0xbd, 0x2d, 0x74, 0xd0, 0x12, 0xb8, 0xe5, 0xb4, 0xb0,
    0x89, 0x69, 0x97, 0x4a, 0x0c, 0x96, 0x77, 0x7e, 0x65, 0xb9, 0xf1, 0x09, 0xc5, 0x6e, 0xc6, 0x84,
    0x18, 0xf0, 0x7d, 0xec, 0x3a, 0xdc, 0x4d, 0x20, 0x79, 0xee, 0x5f, 0x3e, 0xd7, 0xcb, 0x39, 0x48,
]
FK = [0xa3b1bac6, 0x56aa3350, 0x677d9197, 0xb27022dc]
MASK = 0xffffffff


def rotl(x, n):
    return ((x << n) | (x >> (32 - n))) & MASK


def tau(a):
    return (SBOX[(a >> 24) & 255] << 24) | (SBOX[(a >> 16) & 255] << 16) | (SBOX[(a >> 8) & 255] << 8) | SBOX[a & 255]


def lin(b):
    return (b ^ rotl(b, 2) ^ rotl(b, 10) ^ rotl(b, 18) ^ rotl(b, 24)) & MASK


def lin_prime(b):
    return (b ^ rotl(b, 13) ^ rotl(b, 23)) & MASK


# T-tables: T[j][b] = L(SBox[b] << (24-8j)); L is GF(2)-linear so T(x) = XOR of four table lookups.
TT = [[lin(SBOX[b] << (24 - 8 * j)) for b in range(256)] for j in range(4)]


def t(x):
    return TT[0][(x >> 24) & 255] ^ TT[1][(x >> 16) & 255] ^ TT[2][(x >> 8) & 255] ^ TT[3][x & 255]


CK = []
for _i in range(32):
    _v = 0
    for _j in range(4):
        _v = (_v << 8) | (((4 * _i + _j) * 7) & 255)
    CK.append(_v)


def expand_key(key):
    assert len(key) == 16
    k0 = int.from_bytes(key[0:4], "big") ^ FK[0]
    k1 = int.from_bytes(key[4:8], "big") ^ FK[1]
    k2 = int.from_bytes(key[8:12], "big") ^ FK[2]
    k3 = int.from_bytes(key[12:16], "big") ^ FK[3]
    rk = []
    for i in range(32):
        nxt = k0 ^ lin_prime(tau(k1 ^ k2 ^ k3 ^ CK[i]))
        rk.append(nxt)
        k0, k1, k2, k3 = k1, k2, k3, nxt
    return rk


def crypt_block(rk, block):
    x0 = int.from_bytes(block[0:4], "big")
    x1 = int.from_bytes(block[4:8], "big")
    x2 = int.from_bytes(block[8:12], "big")
    x3 = int.from_bytes(block[12:16], "big")
    for i in range(32):
        x0, x1, x2, x3 = x1, x2, x3, (x0 ^ t(x1 ^ x2 ^ x3 ^ rk[i])) & MASK
    return x3.to_bytes(4, "big") + x2.to_bytes(4, "big") + x1.to_bytes(4, "big") + x0.to_bytes(4, "big")


def encrypt_block(key, block):
    return crypt_block(expand_key(key), block)


def decrypt_block(key, block):
    return crypt_block(expand_key(key)[::-1], block)


def cbc_encrypt(key, iv, plain):
    pad = 16 - (len(plain) % 16)
    padded = plain + bytes([pad]) * pad
    rk = expand_key(key)
    out = bytearray()
    chain = iv
    for off in range(0, len(padded), 16):
        blk = bytes(a ^ b for a, b in zip(padded[off:off + 16], chain))
        enc = crypt_block(rk, blk)
        out += enc
        chain = enc
    return bytes(out)


def cbc_decrypt(key, iv, cipher):
    assert len(cipher) > 0 and len(cipher) % 16 == 0
    rk = expand_key(key)[::-1]
    out = bytearray()
    chain = iv
    for off in range(0, len(cipher), 16):
        dec = crypt_block(rk, cipher[off:off + 16])
        out += bytes(a ^ b for a, b in zip(dec, chain))
        chain = cipher[off:off + 16]
    pad = out[-1]
    assert 1 <= pad <= 16 and all(b == pad for b in out[-pad:])
    return bytes(out[:-pad])


def sha(data):
    return hashlib.sha256(data).hexdigest()


KAT_KEY = bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")
KAT_PLAIN = bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")
KAT_CIPHER = "681edf34d206965e86b3e94f536e4246"
KAT_ITERATED = "595298c7c6fd271f0402f804c33d3f66"
KAT_SCOPE = ("Raw SM4 block-cipher known-answer self-test (GB/T 32907 Appendix A); "
             "not OFD document encryption and not signature verification.")
CBC_SCOPE = "Raw SM4-CBC/PKCS7 primitive with caller-supplied synthetic key/IV; not OFD document encryption."

# Self-check the independent implementation against the published single-block known answer first.
assert encrypt_block(KAT_KEY, KAT_PLAIN).hex() == KAT_CIPHER, "independent SM4 single-block KAT mismatch"
assert t(0x01234567) == lin(tau(0x01234567)), "T-table inconsistent with L(tau)"


def cipher_report(operation, key, iv, data, output):
    return {"Kind": "Sm4Cbc", "Mode": "CBC", "Padding": "PKCS7", "Operation": operation,
            "KeyBytes": len(key), "KeySha256": sha(key), "Iv": iv.hex(),
            "InputBytes": len(data), "InputSha256": sha(data),
            "OutputHex": output.hex(), "OutputBytes": len(output), "OutputSha256": sha(output),
            "Scope": CBC_SCOPE, "CryptographicStatus": "NOT_VERIFIED"}


try:
    # 1) sm4-kat: independently recompute the single block and the 1,000,000-iteration vector.
    single = encrypt_block(KAT_KEY, KAT_PLAIN)
    rk = expand_key(KAT_KEY)
    iterated = KAT_PLAIN
    for _ in range(1_000_000):
        iterated = crypt_block(rk, iterated)
    expected_kat = {"Kind": "Sm4KnownAnswer", "Algorithm": "SM4", "Standard": "GB/T 32907-2016",
                    "Key": KAT_KEY.hex(), "Plaintext": KAT_PLAIN.hex(),
                    "Ciphertext": single.hex(), "CiphertextMatches": single.hex() == KAT_CIPHER,
                    "RoundTripMatches": decrypt_block(KAT_KEY, single) == KAT_PLAIN,
                    "Iterations": 1_000_000, "IteratedCiphertext": iterated.hex(),
                    "IteratedCiphertextMatches": iterated.hex() == KAT_ITERATED,
                    "Scope": KAT_SCOPE, "CryptographicStatus": "NOT_VERIFIED"}
    assert expected_kat["CiphertextMatches"] and expected_kat["IteratedCiphertextMatches"] and expected_kat["RoundTripMatches"]
    cli_kat = json.loads(run([executable, "sm4-kat"]).stdout)
    if cli_kat != expected_kat:
        raise AssertionError(f"CLI sm4-kat differs from independent SM4:\n{cli_kat}\n{expected_kat}")

    # 2) Committed synthetic model must equal the independent computation.
    committed = json.loads((samples / "sm4-kat.json").read_text(encoding="utf-8"))
    assert committed["Ciphertext"] == single.hex()
    assert committed["IteratedCiphertext"] == iterated.hex()
    assert committed["Iterations"] == 1_000_000
    cbc = committed["Cbc"]
    cbc_key = bytes.fromhex(cbc["Key"]); cbc_iv = bytes.fromhex(cbc["Iv"]); cbc_plain = bytes.fromhex(cbc["Plaintext"])
    assert cbc["Ciphertext"] == cbc_encrypt(cbc_key, cbc_iv, cbc_plain).hex()
    assert cbc_decrypt(cbc_key, cbc_iv, bytes.fromhex(cbc["Ciphertext"])) == cbc_plain

    # 3) sm4-cipher encrypt/decrypt on the committed CBC vector: exact report equality both ways.
    enc = cbc_encrypt(cbc_key, cbc_iv, cbc_plain)
    cli_enc = json.loads(run([executable, "sm4-cipher", "encrypt", cbc_key.hex(), cbc_iv.hex(), cbc_plain.hex()]).stdout)
    if cli_enc != cipher_report("encrypt", cbc_key, cbc_iv, cbc_plain, enc):
        raise AssertionError("CLI sm4-cipher encrypt differs from independent SM4-CBC")
    cli_dec = json.loads(run([executable, "sm4-cipher", "decrypt", cbc_key.hex(), cbc_iv.hex(), enc.hex()]).stdout)
    if cli_dec != cipher_report("decrypt", cbc_key, cbc_iv, enc, cbc_plain):
        raise AssertionError("CLI sm4-cipher decrypt differs from independent SM4-CBC")

    # 4) Second independent fixture: a different multi-block key/IV/plaintext built in Python.
    k2 = bytes(range(16, 32)); iv2 = bytes(range(32, 48))
    plain2 = bytes((i * 13 + 5) & 255 for i in range(70))
    enc2 = cbc_encrypt(k2, iv2, plain2)
    cli_enc2 = json.loads(run([executable, "sm4-cipher", "encrypt", k2.hex(), iv2.hex(), plain2.hex()]).stdout)
    if cli_enc2 != cipher_report("encrypt", k2, iv2, plain2, enc2):
        raise AssertionError("CLI differs on the second independent CBC fixture")
    assert cbc_decrypt(k2, iv2, enc2) == plain2
    # Empty plaintext yields one full 0x10 padding block; round-trips to empty.
    enc_empty = cbc_encrypt(k2, iv2, b"")
    assert len(enc_empty) == 16
    cli_empty = json.loads(run([executable, "sm4-cipher", "encrypt", k2.hex(), iv2.hex(), ""]).stdout)
    if cli_empty != cipher_report("encrypt", k2, iv2, b"", enc_empty):
        raise AssertionError("CLI differs on empty-plaintext CBC")
    cli_empty_dec = json.loads(run([executable, "sm4-cipher", "decrypt", k2.hex(), iv2.hex(), enc_empty.hex()]).stdout)
    if cli_empty_dec != cipher_report("decrypt", k2, iv2, enc_empty, b""):
        raise AssertionError("CLI differs on empty-plaintext CBC decrypt")

    # 5) Refusal probes (all exit 1).
    good_key = cbc_key.hex(); good_iv = cbc_iv.hex()
    run([executable, "sm4-cipher", "encrypt", "0001", good_iv, "00"], expected=1)                 # short key
    run([executable, "sm4-cipher", "encrypt", good_key, "00", "00"], expected=1)                 # short IV
    run([executable, "sm4-cipher", "decrypt", good_key, good_iv, "000102"], expected=1)          # not multiple of 16
    run([executable, "sm4-cipher", "decrypt", good_key, good_iv, ""], expected=1)                # empty ciphertext
    run([executable, "sm4-cipher", "encrypt", good_key, good_iv, "zz"], expected=1)              # invalid hex
    run([executable, "sm4-cipher", "bogus", good_key, good_iv, "00"], expected=1)                # bad operation
    run([executable, "sm4-cipher", "encrypt", good_key, good_iv, "00" * 4097], expected=1)       # > 4096 bytes
    tampered = bytearray(enc); tampered[-1] ^= 0xFF
    run([executable, "sm4-cipher", "decrypt", good_key, good_iv, tampered.hex()], expected=1)    # bad PKCS#7 padding

    report["independent"] = {"singleBlockCiphertext": single.hex(), "iteratedCiphertext": iterated.hex(),
                             "cbcCiphertext": enc.hex(), "secondFixtureCiphertext": enc2.hex(),
                             "emptyPlaintextCiphertext": enc_empty.hex()}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "sm4-cipher-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SM4 cipher acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'sm4-cipher-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)