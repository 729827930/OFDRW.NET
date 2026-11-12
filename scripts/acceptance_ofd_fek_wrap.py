#!/usr/bin/env python3
"""Independent acceptance for the bounded OFD FEK wrap/unwrap primitive (GM/T 0099-2020 附录 C).
Re-derive every published-CLI report field with independent pure-Python SM3 (GB/T 32905), SM4-CBC/PKCS#7
(GB/T 32907), the GB/T 32918.3 password KDF, SM2 encryption (GB/T 32918.4) and the GB/T 35276 SM2Cipher
DER wrapper, require exact JSON equality, re-check the committed synthetic model, cross-check second
independent fixtures and a UTF-8 password, and (when OpenSSL 3.x with SM2/SM3 is available) verify the
certificate-mode EncryptedWK is a genuine SM2Cipher OpenSSL can decrypt and that the CLI unwraps an
OpenSSL-produced ciphertext. Malformed/oversized/wrong-secret inputs must refuse with exit 1. No product
code is reused; no OFD document is encrypted, no UserInfo/DecyptSeed XML is produced and no certificate
trust is evaluated. All keys are public standard example constants or invented synthetic placeholders;
userCert is an opaque carrier blob, never a real certificate or private key."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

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


# --- Independent SM4 (GB/T 32907-2016). ---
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
    lam = ((3 * x1 * x1 + A) * _inv(2 * y1, P) % P) if p1 == p2 else ((y2 - y1) * _inv(x2 - x1, P) % P)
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


def kdf(z, klen):
    """GB/T 32918.3/32918.4 KDF: SM3(Z || ct_be32) for ct=1..ceil(klen/256), concat, truncate to klen bits."""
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


def password_kek(password):
    """OFD password KEK = KDF(password_UTF8, 16 bytes) = SM3(password_UTF8 || 0x00000001)[0:16]."""
    return kdf(password.encode("utf-8"), 128)


def sm2_encrypt(pub, msg, k):
    assert _on_curve(pub), "public key off curve"
    assert 1 <= k < N
    assert len(msg) > 0
    c1pt = scalar_mult(k, G)
    x1, y1 = c1pt
    shared = scalar_mult(k, pub)
    assert shared is not None
    x2, y2 = shared
    tt = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(msg) * 8)
    assert any(tt), "KDF all zero"
    c2 = bytes(a ^ b for a, b in zip(msg, tt))
    c3 = sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big"))
    return b"\x04" + x1.to_bytes(32, "big") + y1.to_bytes(32, "big") + c3 + c2


def sm2_decrypt(da, c1c3c2):
    if len(c1c3c2) < 97 or c1c3c2[0] != 0x04:
        raise ValueError("bad ciphertext")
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
    tt = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(c2) * 8)
    if not any(tt):
        raise ValueError("KDF all zero")
    msg = bytes(a ^ b for a, b in zip(c2, tt))
    if sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big")) != c3:
        raise ValueError("C3 hash mismatch")
    return msg


# --- DER helpers (GB/T 35276-2017 7.2 SM2Cipher). ---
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


def c1c3c2_to_der(c):
    x = int.from_bytes(c[1:33], "big")
    y = int.from_bytes(c[33:65], "big")
    return der_seq(der_int(x), der_int(y), tlv(0x04, c[65:97]), tlv(0x04, c[97:]))


def der_to_c1c3c2(der):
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
        tag = body[j]
        k = j + 1
        if body[k] & 0x80:
            n = body[k] & 0x7f
            ln = int.from_bytes(body[k + 1:k + 1 + n], "big")
            k += 1 + n
        else:
            ln = body[k]
            k += 1
        parts.append((tag, body[k:k + ln]))
        j = k + ln
    assert len(parts) == 4
    x = int.from_bytes(parts[0][1], "big")
    y = int.from_bytes(parts[1][1], "big")
    c3 = parts[2][1]
    c2 = parts[3][1]
    assert len(c3) == 32
    return b"\x04" + x.to_bytes(32, "big") + y.to_bytes(32, "big") + c3 + c2


SM2_OID = tlv(0x06, bytes.fromhex("2a811ccf5501822d"))


def privkey_pem(da, pub):
    ec = der_seq(der_int(1), tlv(0x04, da.to_bytes(32, "big")),
                 tlv(0xA0, SM2_OID), tlv(0xA1, tlv(0x03, b"\x00" + pub_bytes(pub))))
    return "-----BEGIN EC PRIVATE KEY-----\n" + base64.encodebytes(ec).decode() + "-----END EC PRIVATE KEY-----\n"


def sha(data):
    return hashlib.sha256(data).hexdigest()


# --- Fixed synthetic KAT vectors (identical to the CLI/unit-test constants). ---
STANDARD = "GM/T 0099-2020 附录 C / GB/T 32918.3-2016 5.4.3 KDF"
SCOPE = ("Bounded OFD FEK wrap/unwrap primitive (GM/T 0099-2020 附录 C): password SM3-KDF+SM4-CBC (1.1.1) "
         "and certificate SM2+SM2Cipher DER (1.1.2) over caller-supplied synthetic keys; not the OFD document "
         "encryption container, UserInfo/DecyptSeed XML, package integration or integrity protection.")
PW = "ofd-fek-password"
PW_USER = "alice"
PW_TYPE = "Owner"
PW_FEK = bytes.fromhex("000102030405060708090a0b0c0d0e0f")
PW_IV = bytes.fromhex("101112131415161718191a1b1c1d1e1f")
PW_KEK = "b24fe62891c10b497f282c4067f9b7fa"
PW_WK = "23db9e8005e2bce6793aed9ecce00639bbcad524f7f1231c0aa026aa35ac4167"
CERT_DA = 0x1649AB77A00637BD5E2EFE283FBF353534AA7F7CB89463F208DDBC2920BB0DA0
CERT_K = 0x4C62EEFD6ECFC2B95B92FD6C3D9575148AFA17425546D49018E5388D49DD7B4F
CERT_PUB = "04191bff8148006eea72d857cb974db9f4903b3ca3655d8d597ad4663f5044dcb1e2f7888af1fcd8c653a8059cd2f379855389f71a7709e2c1ee1e914c855ef119"
CERT_FEK = bytes.fromhex("0f0e0d0c0b0a09080706050403020100")
CERT_IV = bytes.fromhex("1f1e1d1c1b1a19181716151413121110")
CERT_USER = "bob"
CERT_WK = ("3079022011c88ae04cec1ba554d03d5b5970333a83585826c2a985de5520d9e934389efb02210084b52d344fb21aa8ea38a4940c8332692b8d4da2393549212eafdc0f11ca5c9c"
           "0420465b75dddd985c2e8948c7b46fdc9bca78126179f3eabd0bfb5ac032570710680410bd0b46c748314a04f1121ecb2f9af717")
CERT_BLOB = bytes.fromhex("3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274")

# Self-check the independent implementations against published standard known answers first.
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "independent SM3 KAT mismatch"
assert crypt_block(expand_key(bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")),
                   bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")).hex() == "681edf34d206965e86b3e94f536e4246", "independent SM4 KAT mismatch"
assert pub_bytes(derive_public(CERT_DA)).hex() == CERT_PUB, "independent SM2 public derivation KAT mismatch"


def kat_values():
    kek = password_kek(PW)
    pw_wk = cbc_encrypt(kek, PW_IV, PW_FEK)
    cert_pub = derive_public(CERT_DA)
    cert_c1c3c2 = sm2_encrypt(cert_pub, CERT_FEK, CERT_K)
    cert_wk = c1c3c2_to_der(cert_c1c3c2)
    assert kek.hex() == PW_KEK, "independent password KEK differs from the published constant"
    assert pw_wk.hex() == PW_WK, "independent password EncryptedWK differs from the published constant"
    assert cert_wk.hex() == CERT_WK, "independent certificate EncryptedWK differs from the published constant"
    assert cbc_decrypt(kek, PW_IV, pw_wk) == PW_FEK
    assert sm2_decrypt(CERT_DA, der_to_c1c3c2(cert_wk)) == CERT_FEK
    return kek, pw_wk, cert_pub, cert_wk


def emit_samples(repo):
    kek, pw_wk, cert_pub, cert_wk = kat_values()
    out = repo / "samples/documents/ofd-fek-wrap"
    out.mkdir(parents=True, exist_ok=True)
    model = {
        "Kind": "OfdFekKnownAnswer",
        "Standard": STANDARD,
        "Note": ("Synthetic OFD FEK wrap/unwrap fixtures. The password block is KEK=SM3-KDF(password_UTF8,16) "
                 "and EncryptedWK=SM4-CBC-PKCS#7(KEK,IV,FEK[16]) (32 bytes); the certificate block is "
                 "EncryptedWK=SM2Cipher DER of SM2-encrypt(publicKey,FEK[16]) with a fixed nonce. Each value is "
                 "independently re-derived in pure Python and must be reproduced byte-for-byte by the published "
                 "fek-kat/fek-wrap CLI. userCert is a synthetic opaque carrier placeholder, NOT a real certificate; "
                 "no real private key, no OFD document encryption, no UserInfo/DecyptSeed XML."),
        "Password": {"CaseId": "1.1.1", "Password": PW, "UserName": PW_USER, "UserType": PW_TYPE,
                     "Fek": PW_FEK.hex(), "Iv": PW_IV.hex(), "Kek": kek.hex(),
                     "EncryptedWk": pw_wk.hex(), "EncryptedWkBytes": len(pw_wk)},
        "Certificate": {"CaseId": "1.1.2", "PrivateKey": format(CERT_DA, "064x"), "PublicKey": pub_bytes(cert_pub).hex(),
                        "K": format(CERT_K, "064x"), "Fek": CERT_FEK.hex(), "Iv": CERT_IV.hex(),
                        "UserName": CERT_USER, "UserType": None, "UserCert": CERT_BLOB.hex(),
                        "UserCertBytes": len(CERT_BLOB), "EncryptedWk": cert_wk.hex(), "EncryptedWkBytes": len(cert_wk)},
        "CryptographicStatus": "SYNTHETIC_KAT",
    }
    (out / "ofd-fek-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("emitted samples to", out)
    print("password Kek", kek.hex(), "EncryptedWk", pw_wk.hex())
    print("certificate EncryptedWk", cert_wk.hex(), "bytes", len(cert_wk))


def find_openssl():
    for cand in ["openssl", "openssl.exe"]:
        p = shutil.which(cand)
        if p:
            return p
    for cand in [r"C:\Program Files\Git\ucrt64\bin\openssl.exe", r"C:\Program Files\OpenSSL-Win64\bin\openssl.exe", r"C:\Program Files\Git\usr\bin\openssl.exe"]:
        if Path(cand).is_file():
            return cand
    return None


def wrap_password_report(password, fek, iv, user, utype):
    kek = password_kek(password)
    wk = cbc_encrypt(kek, iv, fek)
    return {"Kind": "OfdFekWrap", "Mode": "password", "CaseId": "1.1.1", "Standard": STANDARD,
            "UserName": user, "UserType": utype, "Fek": fek.hex(), "Iv": iv.hex(), "Kek": kek.hex(),
            "EncryptedWk": wk.hex(), "EncryptedWkBytes": len(wk), "UserCert": None, "Scope": SCOPE}


def wrap_cert_report(pub, fek, iv, blob, user, utype, nonce, khex, wk):
    return {"Kind": "OfdFekWrap", "Mode": "certificate", "CaseId": "1.1.2", "Standard": STANDARD,
            "UserName": user, "UserType": utype, "Fek": fek.hex(), "Iv": iv.hex(), "PublicKey": pub.hex(),
            "Nonce": nonce, "K": khex, "EncryptedWk": wk.hex(), "EncryptedWkBytes": len(wk),
            "UserCert": blob.hex(), "UserCertBytes": len(blob), "Scope": SCOPE}


def unwrap_report(mode, caseid, iv, wk, fek):
    return {"Kind": "OfdFekUnwrap", "Mode": mode, "CaseId": caseid, "Iv": iv.hex(),
            "EncryptedWkBytes": len(wk), "EncryptedWkSha256": sha(wk), "Fek": fek.hex(),
            "FekBytes": len(fek), "IvBytes": len(iv), "Scope": SCOPE}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    if a.emit_samples:
        emit_samples(repo)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required (or --emit-samples)")
    published = a.published.resolve()
    work = a.work_dir.resolve()
    if work.exists():
        ap.error("--work-dir must not already exist")
    work.mkdir(parents=True)
    clean, empty = work / "clean", work / "empty-path"
    clean.mkdir()
    empty.mkdir()
    samples = repo / "samples/documents/ofd-fek-wrap"
    report = {"platform": sys.platform, "checks": []}
    app_env = {"DOTNET_ROOT": str(a.dotnet_root.resolve()), "PATH": str(empty),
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

    def equal(label, cli, expected):
        if cli != expected:
            raise AssertionError(f"{label} differs from independent computation:\nCLI={cli}\nEXP={expected}")

    try:
        kek, pw_wk, cert_pub, cert_wk = kat_values()
        cert_pub_b = pub_bytes(cert_pub)

        # 1) fek-kat: independently recompute both blocks and require exact report equality.
        expected_kat = {
            "Kind": "OfdFekKnownAnswer", "Standard": STANDARD,
            "Password": {"CaseId": "1.1.1", "Password": PW, "UserName": PW_USER, "UserType": PW_TYPE,
                         "Fek": PW_FEK.hex(), "Iv": PW_IV.hex(), "Kek": kek.hex(), "EncryptedWk": pw_wk.hex(),
                         "EncryptedWkBytes": len(pw_wk), "KekMatches": True, "EncryptedWkMatches": True, "UnwrapMatches": True},
            "Certificate": {"CaseId": "1.1.2", "PrivateKey": format(CERT_DA, "064x"), "PublicKey": cert_pub_b.hex(),
                            "K": format(CERT_K, "064x"), "Fek": CERT_FEK.hex(), "Iv": CERT_IV.hex(), "UserName": CERT_USER,
                            "UserType": None, "UserCert": CERT_BLOB.hex(), "UserCertBytes": len(CERT_BLOB),
                            "EncryptedWk": cert_wk.hex(), "EncryptedWkBytes": len(cert_wk),
                            "PublicKeyMatches": True, "EncryptedWkMatches": True, "UnwrapMatches": True},
            "Scope": SCOPE}
        equal("fek-kat", json.loads(run([executable, "fek-kat"]).stdout), expected_kat)

        # 2) Committed synthetic model must equal the independent computation.
        committed = json.loads((samples / "ofd-fek-kat.json").read_text(encoding="utf-8"))
        assert committed["Kind"] == "OfdFekKnownAnswer" and committed["CryptographicStatus"] == "SYNTHETIC_KAT"
        cp = committed["Password"]
        assert cp["Kek"] == password_kek(cp["Password"]).hex()
        assert cp["EncryptedWk"] == cbc_encrypt(bytes.fromhex(cp["Kek"]), bytes.fromhex(cp["Iv"]), bytes.fromhex(cp["Fek"])).hex()
        cc = committed["Certificate"]
        cda = int(cc["PrivateKey"], 16)
        cpub = derive_public(cda)
        assert cc["PublicKey"] == pub_bytes(cpub).hex()
        cwk = c1c3c2_to_der(sm2_encrypt(cpub, bytes.fromhex(cc["Fek"]), int(cc["K"], 16)))
        assert cc["EncryptedWk"] == cwk.hex()
        assert sm2_decrypt(cda, der_to_c1c3c2(cwk)) == bytes.fromhex(cc["Fek"])

        # 3) fek-wrap password on the KAT vector: exact report equality.
        cli = json.loads(run([executable, "fek-wrap", "password", PW, PW_FEK.hex(), PW_IV.hex(), PW_USER, PW_TYPE]).stdout)
        equal("fek-wrap password KAT", cli, wrap_password_report(PW, PW_FEK, PW_IV, PW_USER, PW_TYPE))

        # 4) fek-wrap cert --k on the KAT vector: exact report equality.
        cli = json.loads(run([executable, "fek-wrap", "cert", cert_pub_b.hex(), CERT_FEK.hex(), CERT_IV.hex(),
                              CERT_BLOB.hex(), CERT_USER, "--k=" + format(CERT_K, "064x")]).stdout)
        equal("fek-wrap cert KAT", cli, wrap_cert_report(cert_pub_b, CERT_FEK, CERT_IV, CERT_BLOB, CERT_USER, None, "fixed", format(CERT_K, "064x"), cert_wk))

        # 5) fek-unwrap password/cert on the KAT vectors: exact report equality (FEK recovered).
        cli = json.loads(run([executable, "fek-unwrap", "password", PW, PW_IV.hex(), pw_wk.hex()]).stdout)
        equal("fek-unwrap password KAT", cli, unwrap_report("password", "1.1.1", PW_IV, pw_wk, PW_FEK))
        cli = json.loads(run([executable, "fek-unwrap", "cert", format(CERT_DA, "064x"), CERT_IV.hex(), cert_wk.hex()]).stdout)
        equal("fek-unwrap cert KAT", cli, unwrap_report("certificate", "1.1.2", CERT_IV, cert_wk, CERT_FEK))

        # 6) Second independent password fixture (UTF-8 password, different FEK/IV, no userType).
        pw2 = "second-口令-pw-éñ"
        fek2 = bytes(range(16, 32))
        iv2 = bytes((i * 3 + 1) & 255 for i in range(16))
        cli = json.loads(run([executable, "fek-wrap", "password", pw2, fek2.hex(), iv2.hex(), "carol"]).stdout)
        equal("fek-wrap password fixture2", cli, wrap_password_report(pw2, fek2, iv2, "carol", None))
        wk2 = bytes.fromhex(cli["EncryptedWk"])
        assert cbc_decrypt(password_kek(pw2), iv2, wk2) == fek2
        cli = json.loads(run([executable, "fek-unwrap", "password", pw2, iv2.hex(), wk2.hex()]).stdout)
        equal("fek-unwrap password fixture2", cli, unwrap_report("password", "1.1.1", iv2, wk2, fek2))

        # 7) Second independent certificate fixture (different key/FEK/IV/nonce, with userType).
        da3 = 0x0FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA987654321
        k3 = 0x778899AABBCCDDEEFF00112233445566778899AABBCCDDEEFF00112233445566
        fek3 = bytes((i * 17 + 9) & 255 for i in range(16))
        iv3 = bytes((i * 23 + 5) & 255 for i in range(16))
        blob3 = der_seq(der_int(2), tlv(0x04, b"second-synthetic-carrier"))
        pub3 = derive_public(da3)
        wk3 = c1c3c2_to_der(sm2_encrypt(pub3, fek3, k3))
        cli = json.loads(run([executable, "fek-wrap", "cert", pub_bytes(pub3).hex(), fek3.hex(), iv3.hex(),
                              blob3.hex(), "dave", "User", "--k=" + format(k3, "064x")]).stdout)
        equal("fek-wrap cert fixture2", cli, wrap_cert_report(pub_bytes(pub3), fek3, iv3, blob3, "dave", "User", "fixed", format(k3, "064x"), wk3))
        cli = json.loads(run([executable, "fek-unwrap", "cert", format(da3, "064x"), iv3.hex(), wk3.hex()]).stdout)
        equal("fek-unwrap cert fixture2", cli, unwrap_report("certificate", "1.1.2", iv3, wk3, fek3))

        # 8) Random-nonce certificate wrap: independently decrypt the EncryptedWK DER back to the FEK.
        cli = json.loads(run([executable, "fek-wrap", "cert", pub_bytes(pub3).hex(), fek3.hex(), iv3.hex(), blob3.hex(), "erin"]).stdout)
        assert cli["Nonce"] == "random" and cli["K"] is None and cli["UserType"] is None
        rwk = bytes.fromhex(cli["EncryptedWk"])
        assert sm2_decrypt(da3, der_to_c1c3c2(rwk)) == fek3, "independent decrypt of CLI random-nonce FEK wrap failed"
        cli2 = json.loads(run([executable, "fek-unwrap", "cert", format(da3, "064x"), iv3.hex(), rwk.hex()]).stdout)
        equal("fek-unwrap cert random", cli2, unwrap_report("certificate", "1.1.2", iv3, rwk, fek3))

        # 9) UTF-8 password KDF: the CLI KEK equals the independent SM3-KDF over the UTF-8 bytes.
        for upw in ["口令🔑éñ", "p@ss-_with-符号", "a" * 200]:
            ucli = json.loads(run([executable, "fek-wrap", "password", upw, PW_FEK.hex(), PW_IV.hex(), "u"]).stdout)
            assert ucli["Kek"] == password_kek(upw).hex(), "UTF-8 password KEK differs from independent KDF"
            assert ucli["EncryptedWk"] == cbc_encrypt(password_kek(upw), PW_IV, PW_FEK).hex()

        # 10) OpenSSL bidirectional certificate-mode interop (second independent implementation) when available.
        report["openssl"] = openssl_crosscheck(run, executable, work, pub_bytes, fek3, iv3, blob3)

        # 11) Refusal probes (all exit 1).
        gp = PW; gf = PW_FEK.hex(); gi = PW_IV.hex(); gwk = pw_wk.hex()
        gpub = cert_pub_b.hex(); gpriv = format(CERT_DA, "064x"); gblob = CERT_BLOB.hex(); gcwk = cert_wk.hex()
        run([executable, "fek-wrap", "password", "", gf, gi, "alice"], expected=1)                 # empty password
        run([executable, "fek-wrap", "password", gp, gf, gi, ""], expected=1)                      # empty userName
        run([executable, "fek-wrap", "password", gp, "00" * 15, gi, "alice"], expected=1)          # FEK not 16 bytes
        run([executable, "fek-wrap", "password", gp, gf, "00" * 15, "alice"], expected=1)          # IV not 16 bytes
        run([executable, "fek-wrap", "password", gp, gf, gi, "alice", "Owner", "extra"], expected=1)  # too many args
        run([executable, "fek-wrap", "password", gp, "zz", gi, "alice"], expected=1)               # invalid hex FEK
        run([executable, "fek-wrap", "cert", "00" * 32, gf, gi, gblob, "bob"], expected=1)         # public key not 65 bytes
        off_pub = gpub[:80] + ("00" if gpub[80] != "0" else "01") + gpub[81:]
        run([executable, "fek-wrap", "cert", off_pub, gf, gi, gblob, "bob"], expected=1)           # off-curve public key
        run([executable, "fek-wrap", "cert", gpub, gf, gi, "", "bob"], expected=1)                 # empty userCert
        run([executable, "fek-wrap", "cert", gpub, gf, gi, gblob, ""], expected=1)                 # empty userName
        run([executable, "fek-wrap", "cert", gpub, gf, gi, gblob, "bob", "--k=" + "00" * 31], expected=1)  # k not 32 bytes
        run([executable, "fek-wrap", "cert", gpub, gf, gi, gblob, "bob", "--k=" + format(N, "064x")], expected=1)  # k = n
        run([executable, "fek-unwrap", "password", "wrong-password", gi, gwk], expected=1)         # wrong password
        tampered = bytearray(pw_wk); tampered[-1] ^= 0xFF
        run([executable, "fek-unwrap", "password", gp, gi, bytes(tampered).hex()], expected=1)     # bad PKCS#7 padding
        run([executable, "fek-unwrap", "password", gp, gi, "00" * 15], expected=1)                 # WK not multiple of 16
        run([executable, "fek-unwrap", "password", gp, gi, "zz"], expected=1)                      # invalid hex
        run([executable, "fek-unwrap", "password", gp, "00" * 15, gwk], expected=1)                # IV not 16 bytes
        run([executable, "fek-unwrap", "cert", format(0x0FEDCBA9876543210FEDCBA9876543210FEDCBA9876543210FEDCBA987654321, "064x"), CERT_IV.hex(), gcwk], expected=1)  # wrong key
        ctampered = bytearray(cert_wk); ctampered[-1] ^= 0xFF
        run([executable, "fek-unwrap", "cert", gpriv, CERT_IV.hex(), bytes(ctampered).hex()], expected=1)  # tampered C2
        run([executable, "fek-unwrap", "cert", gpriv, CERT_IV.hex(), "3000"], expected=1)          # malformed DER
        run([executable, "fek-unwrap", "cert", "00" * 31, CERT_IV.hex(), gcwk], expected=1)        # private key not 32 bytes
        run([executable, "fek-wrap", "bogus", gp, gf, gi, "alice"], expected=1)                    # bad wrap mode
        run([executable, "fek-unwrap", "bogus", gp, gi, gwk], expected=1)                          # bad unwrap mode

        report["independent"] = {"sm3Abc": sm3(b"abc").hex(), "passwordKek": kek.hex(), "passwordEncryptedWk": pw_wk.hex(),
                                 "certificatePublicKey": cert_pub_b.hex(), "certificateEncryptedWk": cert_wk.hex(),
                                 "certificateEncryptedWkBytes": len(cert_wk), "secondPasswordFixtureWk": wk2.hex(),
                                 "secondCertificateFixtureWk": wk3.hex()}
        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-fek-wrap-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD FEK wrap acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ofd-fek-wrap-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


def openssl_crosscheck(run, executable, work, pub_bytes, fek, iv, blob):
    exe = find_openssl()
    if not exe:
        return {"available": False, "reason": "openssl not found"}
    ossl = work / "openssl"
    ossl.mkdir()

    def o(args):
        return subprocess.run([exe, *args], cwd=ossl, capture_output=True, text=True, encoding="utf-8", errors="replace")

    if o(["version"]).returncode != 0:
        return {"available": False, "reason": "openssl version probe failed"}
    probe = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "probe.pem"])
    if probe.returncode != 0:
        return {"available": False, "reason": "openssl lacks SM2 curve support", "detail": probe.stderr.strip()}
    results = {"available": True, "version": o(["version"]).stdout.strip()}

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
    da = int(priv_hex, 16)
    assert pub_bytes(derive_public(da)) == bytes.fromhex(pub_hex), "Python public derivation differs from OpenSSL"
    o(["ec", "-in", "gen.pem", "-pubout", "-out", "gen-pub.pem"])

    # 1) The CLI certificate-mode EncryptedWK (fixed synthetic nonce) must decrypt under OpenSSL to the FEK.
    k = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210 % (N - 1) + 1
    cli = json.loads(run([executable, "fek-wrap", "cert", pub_hex, fek.hex(), iv.hex(), blob.hex(), "openssl-user", "--k=" + format(k, "064x")]).stdout)
    wk_der = bytes.fromhex(cli["EncryptedWk"])
    (ossl / "fek-wk.der").write_bytes(wk_der)
    d = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "fek-wk.der", "-out", "fek-plain.bin"])
    assert d.returncode == 0 and (ossl / "fek-plain.bin").read_bytes() == fek, f"OpenSSL failed to decrypt the CLI FEK EncryptedWK: {d.stderr}"
    results["opensslDecryptsCliFekWrap"] = True

    # 2) OpenSSL encrypts a 16-byte FEK (random nonce) -> the CLI must unwrap it.
    (ossl / "fek.bin").write_bytes(fek)
    e = o(["pkeyutl", "-encrypt", "-pubin", "-inkey", "gen-pub.pem", "-in", "fek.bin", "-out", "fek-ossl.der"])
    assert e.returncode == 0, e.stderr
    ossl_der = (ossl / "fek-ossl.der").read_bytes()
    assert sm2_decrypt(da, der_to_c1c3c2(ossl_der)) == fek, "Python failed to decrypt OpenSSL FEK ciphertext"
    cli2 = json.loads(run([executable, "fek-unwrap", "cert", priv_hex, iv.hex(), ossl_der.hex()]).stdout)
    assert cli2["Fek"] == fek.hex(), "CLI failed to unwrap an OpenSSL-produced FEK ciphertext"
    results["cliUnwrapsOpensslFekWrap"] = True

    # 3) OpenSSL SM3 == Python SM3 (the password KDF hash).
    (ossl / "h.txt").write_bytes(b"abc")
    hs = o(["dgst", "-sm3", "h.txt"]).stdout.strip()
    assert hs.split("=")[-1].strip() == sm3(b"abc").hex(), "OpenSSL SM3 differs from Python SM3"
    results["opensslSm3Match"] = True
    return results


if __name__ == "__main__":
    main()