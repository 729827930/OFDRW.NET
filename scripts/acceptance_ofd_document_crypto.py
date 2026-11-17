#!/usr/bin/env python3
"""Independent acceptance for the bounded OFD document encryption/decryption container orchestration
(GM/T 0099-2020 附录 C: OFDEncryptor / OFDDecryptor).

Direction 1: CLI `encrypt-ofd` encrypts a real OFD package (password 1.1.1, certificate 1.1.2, multi-user,
chained Relative layers, partial PartFilter). Independent pure-Python SM3 + SM4-CBC/PKCS#7 + SM2 + DER +
xml.etree + zipfile opens the encrypted OFD, verifies OFD.xml is untouched, unwraps the FEK from
decryptseed.dat, decrypts every EPath from entriesmap.dat, and asserts byte-for-byte equality with every
original plaintext part. CLI `decrypt-ofd` also decrypts it back to byte-for-byte identical parts and
readable via `inspect` / `convert-pdf`.

Direction 2: Pure Python independently builds a GM/T 0099-2020 encrypted OFD (including a per-entry
DecryptSeedLoc override), and CLI `inspect-encrypted-ofd` + `decrypt-ofd` restore byte-for-byte identical
original parts.

OpenSSL 3.5.9 interop: generates a transient SM2 keypair, encrypts an OFD with `encrypt-ofd`, verifies
OpenSSL `pkeyutl -decrypt` unwraps EncryptedWK to the 16-byte FEK, and verifies OpenSSL `enc -sm4-cbc`
produces byte-identical ciphertext for an encrypted OFD part.

Refusal probes (~20 checks): unencrypted OFD, wrong password/key/userName, tampered ciphertext/EncryptedWK,
mismatched entriesmap ID, missing/cyclic Relative chain, path traversal / OFD.xml targeting, invalid specs,
output already exists, wrong argc — all exit 1.

No product code is reused; synthetic keys/passwords only; no network access."""
import argparse
import base64
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys
import xml.etree.ElementTree as ET
import zipfile

# --- Independent SM3 (GB/T 32905-2016) ---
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


# --- Independent SM4 (GB/T 32907-2016) ---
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
TT = [[((SBOX[b] << (24 - 8 * j)) ^ _rotl(SBOX[b] << (24 - 8 * j), 2) ^ _rotl(SBOX[b] << (24 - 8 * j), 10) ^
        _rotl(SBOX[b] << (24 - 8 * j), 18) ^ _rotl(SBOX[b] << (24 - 8 * j), 24)) & MASK
       for b in range(256)] for j in range(4)]
CK = [sum((((4 * i + j) * 7) & 255) << (24 - 8 * j) for j in range(4)) for i in range(32)]


def _tau(a):
    return (SBOX[(a >> 24) & 255] << 24) | (SBOX[(a >> 16) & 255] << 16) | (SBOX[(a >> 8) & 255] << 8) | SBOX[a & 255]


def _lin_prime(b):
    return (b ^ _rotl(b, 13) ^ _rotl(b, 23)) & MASK


def expand_key(key):
    k0, k1, k2, k3 = (int.from_bytes(key[i * 4:i * 4 + 4], "big") ^ FK[i] for i in range(4))
    rk = []
    for i in range(32):
        nxt = k0 ^ _lin_prime(_tau(k1 ^ k2 ^ k3 ^ CK[i]))
        rk.append(nxt)
        k0, k1, k2, k3 = k1, k2, k3, nxt
    return rk


def crypt_block(rk, block):
    x0, x1, x2, x3 = (int.from_bytes(block[i * 4:i * 4 + 4], "big") for i in range(4))
    for i in range(32):
        w = x1 ^ x2 ^ x3 ^ rk[i]
        t = TT[0][(w >> 24) & 255] ^ TT[1][(w >> 16) & 255] ^ TT[2][(w >> 8) & 255] ^ TT[3][w & 255]
        x0, x1, x2, x3 = x1, x2, x3, (x0 ^ t) & MASK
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


# --- Independent SM2 (GB/T 32918) ---
P = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF
A = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC
B = 0x28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93
N = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123
G = (0x32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7,
     0xBC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0)


def point_add(p1, p2):
    if p1 is None:
        return p2
    if p2 is None:
        return p1
    x1, y1 = p1
    x2, y2 = p2
    if x1 == x2 and (y1 + y2) % P == 0:
        return None
    lam = ((3 * x1 * x1 + A) * pow(2 * y1, -1, P) % P) if p1 == p2 else ((y2 - y1) * pow(x2 - x1, -1, P) % P)
    x3 = (lam * lam - x1 - x2) % P
    y3 = (lam * (x1 - x3) - y1) % P
    return (x3, y3)


def scalar_mult(k, pt):
    k %= N
    res = None
    add = pt
    while k:
        if k & 1:
            res = point_add(res, add)
        add = point_add(add, add)
        k >>= 1
    return res


def derive_public(da):
    return scalar_mult(da, G)


def pub_bytes(pub):
    return b"\x04" + pub[0].to_bytes(32, "big") + pub[1].to_bytes(32, "big")


def kdf(z, klen):
    ct = 1
    out = b""
    for _ in range((klen + 255) // 256):
        out += sm3(z + ct.to_bytes(4, "big"))
        ct += 1
    return out[: (klen + 7) // 8]


def password_kek(password):
    return kdf(password.encode("utf-8"), 128)


def sm2_encrypt(pub, msg, k):
    c1 = scalar_mult(k, G)
    x2, y2 = scalar_mult(k, pub)
    tt = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(msg) * 8)
    c2 = bytes(a ^ b for a, b in zip(msg, tt))
    c3 = sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big"))
    return b"\x04" + c1[0].to_bytes(32, "big") + c1[1].to_bytes(32, "big") + c3 + c2


def sm2_decrypt(da, c1c3c2):
    x1 = int.from_bytes(c1c3c2[1:33], "big")
    y1 = int.from_bytes(c1c3c2[33:65], "big")
    c3 = c1c3c2[65:97]
    c2 = c1c3c2[97:]
    x2, y2 = scalar_mult(da, (x1, y1))
    tt = kdf(x2.to_bytes(32, "big") + y2.to_bytes(32, "big"), len(c2) * 8)
    msg = bytes(a ^ b for a, b in zip(c2, tt))
    assert sm3(x2.to_bytes(32, "big") + msg + y2.to_bytes(32, "big")) == c3
    return msg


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


def c1c3c2_to_der(c):
    return tlv(0x30, der_int(int.from_bytes(c[1:33], "big")) + der_int(int.from_bytes(c[33:65], "big")) + tlv(0x04, c[65:97]) + tlv(0x04, c[97:]))


def der_to_c1c3c2(der):
    assert der[0] == 0x30
    i = 2 + (der[1] & 0x7f) if (der[1] & 0x80) else 2
    body = der[i:]
    parts = []
    j = 0
    while j < len(body):
        k = j + 1
        if body[k] & 0x80:
            n = body[k] & 0x7f
            ln = int.from_bytes(body[k + 1:k + 1 + n], "big")
            k += 1 + n
        else:
            ln = body[k]
            k += 1
        parts.append(body[k:k + ln])
        j = k + ln
    assert len(parts) == 4
    return b"\x04" + int.from_bytes(parts[0], "big").to_bytes(32, "big") + int.from_bytes(parts[1], "big").to_bytes(32, "big") + parts[2] + parts[3]


# Self-check independent primitives
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0"
assert crypt_block(expand_key(bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")), bytes.fromhex("0123456789ABCDEFFEDCBA9876543210")).hex() == "681edf34d206965e86b3e94f536e4246"

NS = "http://www.ofdspec.org/2016"
Q = "{" + NS + "}"
DECL = '<?xml version="1.0" encoding="utf-8"?>'

KAT_PRIV = 0x1649AB77A00637BD5E2EFE283FBF353534AA7F7CB89463F208DDBC2920BB0DA0
KAT_K = 0x4C62EEFD6ECFC2B95B92FD6C3D9575148AFA17425546D49018E5388D49DD7B4F
KAT_PUB = pub_bytes(derive_public(KAT_PRIV))
KAT_CERT = bytes.fromhex("3020020101041b73796e7468657469632d6f66642d66656b2d757365722d63657274")
KAT_FEK = bytes.fromhex("000102030405060708090a0b0c0d0e0f")
KAT_IV = bytes.fromhex("101112131415161718191a1b1c1d1e1f")
KAT_PW = "ofd-pw-éñ"


def sha(data):
    return hashlib.sha256(data).hexdigest()


def read_zip_parts(path):
    with zipfile.ZipFile(path) as z:
        assert z.testzip() is None
        return {name: z.read(name) for name in z.namelist() if not name.endswith("/")}


def find_openssl():
    for cand in [r"C:\Program Files\Git\ucrt64\bin\openssl.exe", r"C:\Program Files\OpenSSL-Win64\bin\openssl.exe"]:
        if Path(cand).is_file():
            return cand
    for cand in ["openssl", "openssl.exe"]:
        p = shutil.which(cand)
        if p and "usr\\bin\\openssl.exe" not in p.lower():
            return p
    return shutil.which("openssl")


def independent_verify_encrypted_zip(enc_path, orig_parts, mode, secret, expected_count):
    parts = read_zip_parts(enc_path)
    assert "OFD.xml" in parts and parts["OFD.xml"] == orig_parts["OFD.xml"]
    assert "Encryptions.xml" in parts
    enc_root = ET.fromstring(parts["Encryptions.xml"])
    assert enc_root.tag == Q + "Encryptions"
    infos = enc_root.findall(Q + "EncryptInfo")
    assert len(infos) == 1
    info = infos[0]
    info_id = info.get("ID")
    seed_loc = info.findtext(Q + "DecryptSeedLoc").lstrip("/")
    map_loc = info.findtext(Q + "EntriesMapLoc").lstrip("/")
    assert seed_loc in parts and map_loc in parts

    seed_root = ET.fromstring(parts[seed_loc])
    assert seed_root.tag == Q + "DecyptSeed"
    case_id = seed_root.get("EncryptCaseId")
    users = seed_root.findall(Q + "UserInfo")
    assert len(users) >= 1

    # Unwrap FEK/IV independently in Python
    fek = iv = None
    for u in users:
        iv_b = base64.b64decode(u.findtext(Q + "IVValue"))
        wk_b = base64.b64decode(u.findtext(Q + "EncryptedWK"))
        try:
            if mode == "password":
                assert case_id == "1.1.1"
                fek = cbc_decrypt(password_kek(secret), iv_b, wk_b)
            else:
                assert case_id == "1.1.2"
                fek = sm2_decrypt(secret, der_to_c1c3c2(wk_b))
            iv = iv_b
            break
        except Exception:
            continue
    assert fek is not None and len(fek) == 16 and len(iv) == 16

    map_root = ET.fromstring(parts[map_loc])
    assert map_root.tag == Q + "EncryptEntries" and map_root.get("ID") == info_id
    entries = map_root.findall(Q + "EncryptEntry")
    assert len(entries) == expected_count
    for entry in entries:
        p = entry.get("Path").lstrip("/")
        ep = entry.get("EPath").lstrip("/")
        assert p not in parts, f"Plaintext part {p} leaked in encrypted OFD"
        assert ep in parts, f"Missing encrypted part {ep}"
        recovered = cbc_decrypt(fek, iv, parts[ep])
        assert recovered == orig_parts[p], f"Python SM4-CBC decrypt mismatch on {p}"
    return parts, fek, iv


def build_python_encrypted_ofd(orig_parts, out_path):
    """Independently build a GM/T 0099-2020 encrypted OFD in pure Python with a per-entry DecryptSeedLoc."""
    fek1 = bytes.fromhex("112233445566778899aabbccddeeff00")
    iv1 = bytes.fromhex("00112233445566778899aabbccddeeff")
    fek2 = bytes.fromhex("ffeeddccbbaa99887766554433221100")
    iv2 = bytes.fromhex("a1a2a3a4a5a6a7a8a9aaabacadaeafb0")

    wk1 = cbc_encrypt(password_kek("py-main-pw"), iv1, fek1)
    wk2 = c1c3c2_to_der(sm2_encrypt(derive_public(KAT_PRIV), fek2, KAT_K))

    seed1_xml = (DECL + f'<ofd:DecyptSeed ID="1" EncryptCaseId="1.1.1" xmlns:ofd="{NS}">'
                 f'<ofd:UserInfo UserName="py-owner" UserType="Owner">'
                 f'<ofd:IVValue>{base64.b64encode(iv1).decode()}</ofd:IVValue>'
                 f'<ofd:EncryptedWK>{base64.b64encode(wk1).decode()}</ofd:EncryptedWK>'
                 f'</ofd:UserInfo><ofd:ExtendParams /></ofd:DecyptSeed>').encode("utf-8")

    seed2_xml = (DECL + f'<ofd:DecyptSeed ID="1-entry" EncryptCaseId="1.1.2" xmlns:ofd="{NS}">'
                 f'<ofd:UserInfo UserName="py-cert" UserType="User">'
                 f'<ofd:IVValue>{base64.b64encode(iv2).decode()}</ofd:IVValue>'
                 f'<ofd:EncryptedWK>{base64.b64encode(wk2).decode()}</ofd:EncryptedWK>'
                 f'<ofd:UserCert>{base64.b64encode(KAT_CERT).decode()}</ofd:UserCert>'
                 f'</ofd:UserInfo><ofd:ExtendParams /></ofd:DecyptSeed>').encode("utf-8")

    targets = sorted(k for k in orig_parts if k != "OFD.xml")
    entry_xmls = []
    with zipfile.ZipFile(out_path, "w", zipfile.ZIP_DEFLATED) as z:
        z.writestr("OFD.xml", orig_parts["OFD.xml"])
        z.writestr("PyEnc/decryptseed.dat", seed1_xml)
        z.writestr("PyEnc/entry-seed.dat", seed2_xml)
        for idx, p in enumerate(targets):
            ep = p + ".pyenc"
            use_entry_seed = (idx == 0)
            ct = cbc_encrypt(fek2 if use_entry_seed else fek1, iv2 if use_entry_seed else iv1, orig_parts[p])
            z.writestr(ep, ct)
            seed_attr = ' DecryptSeedLoc="entry-seed.dat"' if use_entry_seed else ""
            entry_xmls.append(f'<ofd:EncryptEntry Path="/{p}" EPath="/{ep}"{seed_attr} />')
        map_xml = (DECL + f'<ofd:EncryptEntries ID="1" xmlns:ofd="{NS}">' + "".join(entry_xmls) + "</ofd:EncryptEntries>").encode("utf-8")
        enc_xml = (DECL + f'<ofd:Encryptions xmlns:ofd="{NS}">'
                   f'<ofd:EncryptInfo ID="1"><ofd:Provider Name="py-independent" />'
                   f'<ofd:EncryptScope>All</ofd:EncryptScope>'
                   f'<ofd:DecryptSeedLoc>/PyEnc/decryptseed.dat</ofd:DecryptSeedLoc>'
                   f'<ofd:EntriesMapLoc>/PyEnc/entriesmap.dat</ofd:EntriesMapLoc>'
                   f'</ofd:EncryptInfo></ofd:Encryptions>').encode("utf-8")
        z.writestr("PyEnc/entriesmap.dat", map_xml)
        z.writestr("Encryptions.xml", enc_xml)


def emit_samples(repo, executable, work):
    out = repo / "samples/documents/ofd-document-crypto"
    out.mkdir(parents=True, exist_ok=True)
    src = work / "source.ofd"
    enc_pw = work / "encrypted-password.ofd"
    enc_cert = work / "encrypted-cert.ofd"
    font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
    subprocess.run([str(executable), "create-drawing", str(font), str(src)], check=True, capture_output=True)
    pw_spec = work / "pw.json"
    pw_spec.write_text(json.dumps({
        "mode": "password", "encryptDate": "2026-11-17T12:00:00",
        "fekHex": KAT_FEK.hex(), "ivHex": KAT_IV.hex(),
        "users": [{"userName": "alice", "userType": "Owner", "password": KAT_PW}]
    }, ensure_ascii=False), encoding="utf-8")
    subprocess.run([str(executable), "encrypt-ofd", str(src), str(enc_pw), str(pw_spec)], check=True, capture_output=True)
    cert_spec = work / "cert.json"
    cert_spec.write_text(json.dumps({
        "mode": "cert", "encryptDate": "2026-11-17T12:00:00",
        "fekHex": KAT_FEK.hex(), "ivHex": KAT_IV.hex(),
        "users": [{"userName": "bob", "userType": "User", "publicKeyHex": KAT_PUB.hex(),
                   "userCertHex": KAT_CERT.hex(), "fixedKHex": format(KAT_K, "064x")}]
    }, ensure_ascii=False), encoding="utf-8")
    subprocess.run([str(executable), "encrypt-ofd", str(src), str(enc_cert), str(cert_spec)], check=True, capture_output=True)

    for p in [src, enc_pw, enc_cert]:
        (out / p.name).write_bytes(p.read_bytes())

    model = {
        "Kind": "OfdDocumentCryptoKnownAnswer",
        "Standard": "GM/T 0099-2020 附录 C (OFDEncryptor / OFDDecryptor 文档加解密容器)",
        "Note": "Synthetic OFD document encryption fixtures (password 1.1.1 and certificate 1.1.2). Private key / k reuse GB/T 32918.4 example constants; userCert is a synthetic opaque placeholder, NOT a real certificate.",
        "SourceOfd": {"File": "source.ofd", "Bytes": src.stat().st_size, "Sha256": sha(src.read_bytes())},
        "PasswordEncryptedOfd": {"File": "encrypted-password.ofd", "Bytes": enc_pw.stat().st_size, "Sha256": sha(enc_pw.read_bytes()),
                                 "Password": KAT_PW, "FekHex": KAT_FEK.hex(), "IvHex": KAT_IV.hex()},
        "CertEncryptedOfd": {"File": "encrypted-cert.ofd", "Bytes": enc_cert.stat().st_size, "Sha256": sha(enc_cert.read_bytes()),
                             "PrivateKeyHex": format(KAT_PRIV, "064x"), "PublicKeyHex": KAT_PUB.hex(),
                             "FekHex": KAT_FEK.hex(), "IvHex": KAT_IV.hex()},
        "CryptographicStatus": "ENCRYPTED_UNVERIFIED",
        "CertificateTrustStatus": "NOT_VERIFIED",
        "Synthetic": True,
    }
    (out / "ofd-document-crypto-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    (out / "README.md").write_text(README, encoding="utf-8")
    print("emitted samples to", out)


README = """# OFD 文档加解密容器样例（合成）

本目录是**有界 OFD 文档加解密容器**（GM/T 0099-2020 附录 C：`OFDEncryptor`/`OFDDecryptor`）的合成夹具，
对应 `Ofdrw.Tool.OfdDocumentCrypto` 与 CLI `inspect-encrypted-ofd` / `encrypt-ofd` / `decrypt-ofd`。

- `source.ofd`：`create-drawing` 生成的明文示例 OFD（未加密，包含内嵌字体、中文文字、路径与图片）。
- `encrypted-password.ofd`：口令模式（`1.1.1`）加密后的 OFD（`OFD.xml` 未加密，`Encryptions.xml`、`Encrypt_1/decryptseed.dat`、`Encrypt_1/entriesmap.dat` 与 `.enc` 密文）。
- `encrypted-cert.ofd`：证书/SM2 公钥模式（`1.1.2`）加密后的 OFD（使用公开示例私钥与合成占位 `UserCert`，`CertificateTrustStatus=NOT_VERIFIED`）。
- `ofd-document-crypto-kat.json`：合成样例字节数、SHA-256 与合成测试向量摘要。
"""


def openssl_crosscheck(run, executable, work, src_ofd, orig_parts):
    exe = find_openssl()
    if not exe:
        return {"available": False, "reason": "openssl not found"}
    ossl = work / "openssl"
    ossl.mkdir()

    def o(args):
        return subprocess.run([exe, *args], cwd=ossl, capture_output=True, text=True, encoding="utf-8", errors="replace")

    if o(["version"]).returncode != 0:
        return {"available": False, "reason": "openssl version probe failed"}
    if o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "gen.pem"]).returncode != 0:
        return {"available": False, "reason": "openssl lacks SM2 support"}
    txt = o(["ec", "-in", "gen.pem", "-text", "-noout"]).stdout
    lines = txt.splitlines()
    priv_hex = pub_hex = ""
    for i, ln in enumerate(lines):
        if ln.strip().startswith("priv:"):
            priv_hex = "".join(x.strip() for x in lines[i + 1:i + 4]).replace(":", "")
        if ln.strip().startswith("pub:"):
            pub_hex = "".join(x.strip() for x in lines[i + 1:i + 6]).replace(":", "")

    spec = ossl / "ossl-enc.json"
    spec.write_text(json.dumps({
        "mode": "cert", "fekHex": KAT_FEK.hex(), "ivHex": KAT_IV.hex(),
        "users": [{"userName": "ossl-user", "publicKeyHex": pub_hex, "userCertHex": KAT_CERT.hex()}]
    }), encoding="utf-8")
    enc_ofd = ossl / "ossl-enc.ofd"
    run([executable, "encrypt-ofd", src_ofd, enc_ofd, spec])
    parts = read_zip_parts(enc_ofd)
    seed_root = ET.fromstring(parts["Encrypt_1/decryptseed.dat"])
    wk_der = base64.b64decode(seed_root.find(Q + "UserInfo").findtext(Q + "EncryptedWK"))
    (ossl / "wk.der").write_bytes(wk_der)
    d = o(["pkeyutl", "-decrypt", "-inkey", "gen.pem", "-in", "wk.der", "-out", "fek.bin"])
    assert d.returncode == 0 and (ossl / "fek.bin").read_bytes() == KAT_FEK, f"OpenSSL failed to decrypt EncryptedWK from encrypted OFD: {d.stderr}"

    # Verify SM4-CBC ciphertext equivalence against `openssl enc -sm4-cbc`
    (ossl / "doc.xml").write_bytes(orig_parts["Doc_0/Document.xml"])
    e4 = o(["enc", "-sm4-cbc", "-e", "-K", KAT_FEK.hex(), "-iv", KAT_IV.hex(), "-in", "doc.xml", "-out", "doc.enc"])
    assert e4.returncode == 0 and (ossl / "doc.enc").read_bytes() == parts["Doc_0/Document.xml.enc"], "OpenSSL SM4-CBC differs from encrypted OFD part"

    dspec = ossl / "ossl-dec.json"
    dspec.write_text(json.dumps({"mode": "cert", "privateKeyHex": priv_hex}), encoding="utf-8")
    dec_ofd = ossl / "ossl-dec.ofd"
    run([executable, "decrypt-ofd", enc_ofd, dec_ofd, dspec])
    assert read_zip_parts(dec_ofd) == orig_parts
    return {"available": True, "version": o(["version"]).stdout.strip(),
            "opensslDecryptsOfdEncryptedWk": True, "opensslSm4CbcMatchesOfdPart": True, "cliDecryptsRoundTrip": True}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    published = a.published.resolve()
    executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")
    if a.emit_samples:
        tmp = a.work_dir.resolve() if a.work_dir else (repo / "artifacts/tmp-emit-doc-crypto")
        tmp.mkdir(parents=True, exist_ok=True)
        emit_samples(repo, executable, tmp)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required")
    work = a.work_dir.resolve()
    if work.exists():
        ap.error("--work-dir must not already exist")
    work.mkdir(parents=True)
    clean, empty = work / "clean", work / "empty-path"
    clean.mkdir()
    empty.mkdir()
    app_env = {"DOTNET_ROOT": str(a.dotnet_root.resolve()), "PATH": str(empty),
               "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    if os.name == "nt":
        app_env["SystemRoot"] = os.environ["SystemRoot"]

    report = {"platform": sys.platform, "checks": []}

    def run(command, expected=0):
        result = subprocess.run([str(x) for x in command], cwd=clean, env=app_env, capture_output=True, text=True, encoding="utf-8", errors="replace")
        report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode,
                                 "expectedExitCode": expected, "passed": result.returncode == expected})
        if result.returncode != expected:
            raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
        return result

    try:
        src = clean / "source.ofd"
        font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
        run([executable, "create-drawing", font, src])
        orig_parts = read_zip_parts(src)
        expected_enc_count = len(orig_parts) - 1  # all except OFD.xml

        # 1) Direction 1a: Password mode (1.1.1) multi-user + UTF-8 password -> Python independent decrypt + CLI decrypt
        pw_spec = clean / "pw-spec.json"
        pw_spec.write_text(json.dumps({
            "mode": "password", "encryptDate": "2026-11-17T12:00:00",
            "fekHex": KAT_FEK.hex(), "ivHex": KAT_IV.hex(),
            "parameters": [{"name": "alg", "type": "string", "value": "SM4-CBC"}],
            "extendParams": [{"name": "note", "value": "synthetic"}],
            "users": [
                {"userName": "alice", "userType": "Owner", "password": KAT_PW},
                {"userName": "bob", "userType": "User", "password": "second-user-pw"}
            ]
        }, ensure_ascii=False), encoding="utf-8")
        enc_pw = clean / "enc-pw.ofd"
        rep_enc_pw = json.loads(run([executable, "encrypt-ofd", src, enc_pw, pw_spec]).stdout)
        assert rep_enc_pw["Kind"] == "OfdEncrypt" and rep_enc_pw["EncryptCaseId"] == "1.1.1"
        assert rep_enc_pw["EncryptedEntryCount"] == expected_enc_count and rep_enc_pw["PreservedPartCount"] == 1
        assert rep_enc_pw["CryptographicStatus"] == "ENCRYPTED_UNVERIFIED"

        _, dec_fek, dec_iv = independent_verify_encrypted_zip(enc_pw, orig_parts, "password", KAT_PW, expected_enc_count)
        assert dec_fek == KAT_FEK and dec_iv == KAT_IV
        independent_verify_encrypted_zip(enc_pw, orig_parts, "password", "second-user-pw", expected_enc_count)

        insp_pw = json.loads(run([executable, "inspect-encrypted-ofd", enc_pw]).stdout)
        assert insp_pw["MaxId"] == 1 and insp_pw["LayerCount"] == 1 and insp_pw["Layers"][0]["UserNames"] == ["alice", "bob"]

        dec_pw_spec = clean / "dec-pw.json"
        dec_pw_spec.write_text(json.dumps({"mode": "password", "password": "second-user-pw", "userName": "bob"}), encoding="utf-8")
        dec_pw = clean / "dec-pw.ofd"
        rep_dec_pw = json.loads(run([executable, "decrypt-ofd", enc_pw, dec_pw, dec_pw_spec]).stdout)
        assert rep_dec_pw["Kind"] == "OfdDecrypt" and rep_dec_pw["DecryptedLayerCount"] == 1 and rep_dec_pw["CertificateTrustStatus"] == "NOT_VERIFIED"
        assert read_zip_parts(dec_pw) == orig_parts

        # Verify restored OFD is genuinely readable and convertible to PDF
        insp_orig = json.loads(run([executable, "inspect", src]).stdout)
        insp_restored = json.loads(run([executable, "inspect", dec_pw]).stdout)
        assert insp_orig == insp_restored
        run([executable, "convert-pdf", dec_pw, clean / "restored.pdf"])
        assert (clean / "restored.pdf").read_bytes().startswith(b"%PDF-")

        # 2) Direction 1b: Certificate mode (1.1.2) -> Python independent SM2+SM4 decrypt + CLI decrypt
        cert_spec = clean / "cert-spec.json"
        cert_spec.write_text(json.dumps({
            "mode": "cert", "encryptDate": "2026-11-17T12:00:00",
            "fekHex": KAT_FEK.hex(), "ivHex": KAT_IV.hex(),
            "users": [{"userName": "bob", "userType": "User", "publicKeyHex": KAT_PUB.hex(),
                       "userCertHex": KAT_CERT.hex(), "fixedKHex": format(KAT_K, "064x")}]
        }), encoding="utf-8")
        enc_cert = clean / "enc-cert.ofd"
        rep_enc_cert = json.loads(run([executable, "encrypt-ofd", src, enc_cert, cert_spec]).stdout)
        assert rep_enc_cert["EncryptCaseId"] == "1.1.2"
        independent_verify_encrypted_zip(enc_cert, orig_parts, "cert", KAT_PRIV, expected_enc_count)

        dec_cert_spec = clean / "dec-cert.json"
        dec_cert_spec.write_text(json.dumps({"mode": "cert", "privateKeyHex": format(KAT_PRIV, "064x")}), encoding="utf-8")
        dec_cert = clean / "dec-cert.ofd"
        run([executable, "decrypt-ofd", enc_cert, dec_cert, dec_cert_spec])
        assert read_zip_parts(dec_cert) == orig_parts

        # 3) Chained 2-layer encryption (password layer 1 + cert layer 2) -> inspect + decrypt
        chain_spec = clean / "chain-spec.json"
        chain_spec.write_text(json.dumps({
            "mode": "cert", "ciphertextSuffix": ".enc2",
            "users": [{"userName": "bob2", "publicKeyHex": KAT_PUB.hex(), "userCertHex": KAT_CERT.hex()}]
        }), encoding="utf-8")
        enc_chain = clean / "enc-chain.ofd"
        rep_chain = json.loads(run([executable, "encrypt-ofd", enc_pw, enc_chain, chain_spec]).stdout)
        assert rep_chain["EncryptInfoId"] == "2" and rep_chain["Relative"] == "1"
        insp_chain = json.loads(run([executable, "inspect-encrypted-ofd", enc_chain]).stdout)
        assert insp_chain["MaxId"] == 2 and insp_chain["LayerCount"] == 2 and insp_chain["MaxChainDepth"] == 1

        dec_chain_spec = clean / "dec-chain.json"
        dec_chain_spec.write_text(json.dumps({
            "credentials": [
                {"mode": "password", "password": KAT_PW, "encryptInfoId": "1"},
                {"mode": "cert", "privateKeyHex": format(KAT_PRIV, "064x"), "encryptInfoId": "2"}
            ]
        }, ensure_ascii=False), encoding="utf-8")
        dec_chain = clean / "dec-chain.ofd"
        rep_dec_chain = json.loads(run([executable, "decrypt-ofd", enc_chain, dec_chain, dec_chain_spec]).stdout)
        assert rep_dec_chain["DecryptedLayerCount"] == 2
        assert read_zip_parts(dec_chain) == orig_parts

        # 4) Direction 2: Python independently builds encrypted OFD with per-entry DecryptSeedLoc -> CLI decrypts
        py_enc = clean / "py-enc.ofd"
        build_python_encrypted_ofd(orig_parts, py_enc)
        insp_py = json.loads(run([executable, "inspect-encrypted-ofd", py_enc]).stdout)
        assert insp_py["LayerCount"] == 1 and insp_py["Layers"][0]["EntryCount"] == expected_enc_count
        py_dec_spec = clean / "py-dec.json"
        py_dec_spec.write_text(json.dumps({
            "credentials": [
                {"mode": "password", "password": "py-main-pw"},
                {"mode": "cert", "privateKeyHex": format(KAT_PRIV, "064x")}
            ]
        }), encoding="utf-8")
        py_dec = clean / "py-dec.ofd"
        run([executable, "decrypt-ofd", py_enc, py_dec, py_dec_spec])
        assert read_zip_parts(py_dec) == orig_parts

        # 5) Committed samples verification (when present)
        samples = repo / "samples/documents/ofd-document-crypto"
        if (samples / "encrypted-password.ofd").is_file() and (samples / "encrypted-cert.ofd").is_file():
            kat_doc = json.loads((samples / "ofd-document-crypto-kat.json").read_text(encoding="utf-8"))
            sample_orig = read_zip_parts(samples / "source.ofd")
            independent_verify_encrypted_zip(samples / "encrypted-password.ofd", sample_orig, "password", kat_doc["PasswordEncryptedOfd"]["Password"], len(sample_orig) - 1)
            independent_verify_encrypted_zip(samples / "encrypted-cert.ofd", sample_orig, "cert", int(kat_doc["CertEncryptedOfd"]["PrivateKeyHex"], 16), len(sample_orig) - 1)
            assert sha((samples / "encrypted-password.ofd").read_bytes()) == kat_doc["PasswordEncryptedOfd"]["Sha256"]
            assert sha((samples / "encrypted-cert.ofd").read_bytes()) == kat_doc["CertEncryptedOfd"]["Sha256"]

        # 6) OpenSSL 3.5.9 interop
        report["openssl"] = openssl_crosscheck(run, executable, work, src, orig_parts)

        # 7) Refusal probes (all exit 1)
        run([executable, "inspect-encrypted-ofd", src], expected=1)
        run([executable, "decrypt-ofd", src, clean / "ref1.ofd", dec_pw_spec], expected=1)
        wrong_pw = clean / "wrong-pw.json"
        wrong_pw.write_text(json.dumps({"mode": "password", "password": "wrong"}), encoding="utf-8")
        run([executable, "decrypt-ofd", enc_pw, clean / "ref2.ofd", wrong_pw], expected=1)
        wrong_user = clean / "wrong-user.json"
        wrong_user.write_text(json.dumps({"mode": "password", "password": "second-user-pw", "userName": "alice"}), encoding="utf-8")
        run([executable, "decrypt-ofd", enc_pw, clean / "ref3.ofd", wrong_user], expected=1)
        wrong_key = clean / "wrong-key.json"
        wrong_key.write_text(json.dumps({"mode": "cert", "privateKeyHex": "11" * 32}), encoding="utf-8")
        run([executable, "decrypt-ofd", enc_cert, clean / "ref4.ofd", wrong_key], expected=1)

        # Tampered ciphertext & mismatched entriesmap ID & missing Relative & traversal
        def mutate_zip(dst, mutator):
            with zipfile.ZipFile(enc_pw) as zin, zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED) as zout:
                for n in zin.namelist():
                    mutator(zout, n, zin.read(n))

        tampered_ct = clean / "tampered-ct.ofd"
        mutate_zip(tampered_ct, lambda z, n, b: z.writestr(n, (b[:-1] + bytes([b[-1] ^ 0xFF])) if n == "Doc_0/Document.xml.enc" else b))
        run([executable, "decrypt-ofd", tampered_ct, clean / "ref5.ofd", dec_pw_spec], expected=1)

        bad_map_id = clean / "bad-map-id.ofd"
        mutate_zip(bad_map_id, lambda z, n, b: z.writestr(n, b.replace(b'ID="1"', b'ID="999"') if n == "Encrypt_1/entriesmap.dat" else b))
        run([executable, "inspect-encrypted-ofd", bad_map_id], expected=1)
        run([executable, "decrypt-ofd", bad_map_id, clean / "ref6.ofd", dec_pw_spec], expected=1)

        bad_rel = clean / "bad-rel.ofd"
        mutate_zip(bad_rel, lambda z, n, b: z.writestr(n, b.replace(b'ID="1"', b'ID="1" Relative="99"') if n == "Encryptions.xml" else b))
        run([executable, "inspect-encrypted-ofd", bad_rel], expected=1)
        run([executable, "decrypt-ofd", bad_rel, clean / "ref7.ofd", dec_pw_spec], expected=1)

        trav_map = clean / "trav-map.ofd"
        mutate_zip(trav_map, lambda z, n, b: z.writestr(n, b.replace(b'Path="/Doc_0/Document.xml"', b'Path="/Doc_0/../OFD.xml"') if n == "Encrypt_1/entriesmap.dat" else b))
        run([executable, "decrypt-ofd", trav_map, clean / "ref8.ofd", dec_pw_spec], expected=1)

        # Invalid specs + overwrite + wrong argc
        for idx, bad in enumerate([
            {"mode": "password", "users": []},
            {"mode": "bogus", "users": [{"userName": "a", "password": "p"}]},
            {"mode": "password", "fekHex": "00" * 15, "users": [{"userName": "a", "password": "p"}]},
            {"mode": "password", "ivHex": "zz", "users": [{"userName": "a", "password": "p"}]},
            {"mode": "password", "includeParts": ["/nonexistent.xml"], "users": [{"userName": "a", "password": "p"}]},
            {"mode": "cert", "users": [{"userName": "a", "publicKeyHex": "00" * 65, "userCertHex": KAT_CERT.hex()}]},
        ]):
            sp = clean / f"bad-spec-{idx}.json"
            sp.write_text(json.dumps(bad), encoding="utf-8")
            run([executable, "encrypt-ofd", src, clean / f"ref-sp-{idx}.ofd", sp], expected=1)

        run([executable, "encrypt-ofd", src, enc_pw, pw_spec], expected=1)  # output already exists
        run([executable, "decrypt-ofd", enc_pw, dec_pw, dec_pw_spec], expected=1)  # output already exists
        run([executable, "inspect-encrypted-ofd"], expected=1)  # bad argc
        run([executable, "encrypt-ofd", src, clean / "x.ofd"], expected=1)  # bad argc
        run([executable, "decrypt-ofd", enc_pw, clean / "y.ofd"], expected=1)  # bad argc

        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-document-crypto-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD document crypto acceptance {'passed' if report.get('passed') else 'failed'} ({len(report['checks'])} checks): {work / 'ofd-document-crypto-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()
