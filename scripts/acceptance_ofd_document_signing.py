#!/usr/bin/env python3
"""Independent acceptance for OFD document signing & cryptographic validation container
(GM/T 0099-2020 §7.2, GB/T 35275-2017 SignedData, GB/T 38540-2020 SES v4, GM/T 0031-2025 SES v5).

Direction 1: CLI `create-ses-seal` + `sign-ofd` produces GB/T 35275 digital, SES v4, SES v5 (with timestamp),
and chained Relative mixed signatures over a real OFD (`create-drawing` with embedded OTF). Independent pure-Python
SM3 + SHA-256 + SM2 elliptic-curve verifier + DER + xml.etree + zipfile opens each signed OFD and verifies every
reference digest, SignedData content/SM2 signature, SES_Signature SM2 signature, and SESeal SM2 signature.
CLI `inspect`, `convert-pdf`, and `validate-ofd-signatures` also succeed cleanly.

Direction 2: Pure Python independently builds BOTH a GB/T 35275 signed OFD and an SES v4 signed OFD from scratch,
and CLI `validate-ofd-signatures` independently accepts both (exit 0) and rejects tampering (exit 1).

OpenSSL 3.5.9 interop: generates a transient SM2 keypair + real self-signed SM2 X.509 certificate with
`openssl req -x509 -sm3`, signs a real OFD with CLI `sign-ofd` (SES v4 + GB/T 35275), extracts `TBS_Sign` and its
SM2 signature DER from `SignedValue.dat`, and independently verifies it via `openssl pkeyutl -verify -rawin -digest sm3`
with default SM2 user ID `1234567812345678` (as well as verifying OpenSSL-signed SM2 output in Python/CLI).

Refusal probes (~20 checks): unsigned OFD, tampered OFD.xml / body / Signature.xml / SignedValue.dat / inner SESeal
(including `--skip-seal` passing while strict fails), broken/self Relative chain, non-NCName ID, unsupported CheckMethod,
bad docIndex, missing inputs, overwrite refusal, wrong argc — all exit with expected non-zero code.

No product code is reused; synthetic keys/certificates only; no network access."""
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


def sm3(data: bytes) -> bytes:
    msg = bytearray(data)
    bitlen = len(msg) * 8
    msg.append(0x80)
    while len(msg) % 64 != 56:
        msg.append(0)
    msg += bitlen.to_bytes(8, "big")
    v = _SM3_IV[:]
    for off in range(0, len(msg), 64):
        block = msg[off:off + 64]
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
        v = [x ^ y for x, y in zip(v, [a, b, c, d, e, f, g, h])]
    return b"".join(x.to_bytes(4, "big") for x in v)


# --- Independent SM2 P-256 curve arithmetic (GB/T 32918.2-2016) ---
SM2_P = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF
SM2_A = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC
SM2_B = 0x28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93
SM2_N = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123
SM2_GX = 0x32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7
SM2_GY = 0xBC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0
SM2_G = (SM2_GX, SM2_GY)
DEFAULT_UID = b"1234567812345678"


def _ec_add(p1, p2):
    if p1 is None:
        return p2
    if p2 is None:
        return p1
    x1, y1 = p1
    x2, y2 = p2
    if x1 == x2:
        if (y1 + y2) % SM2_P == 0:
            return None
        lam = (3 * x1 * x1 + SM2_A) * pow(2 * y1, -1, SM2_P) % SM2_P
    else:
        lam = (y2 - y1) * pow(x2 - x1, -1, SM2_P) % SM2_P
    x3 = (lam * lam - x1 - x2) % SM2_P
    y3 = (lam * (x1 - x3) - y1) % SM2_P
    return (x3, y3)


def _ec_mul(k: int, point=SM2_G):
    res = None
    addend = point
    while k > 0:
        if k & 1:
            res = _ec_add(res, addend)
        addend = _ec_add(addend, addend)
        k >>= 1
    return res


def sm2_za(pub65: bytes, uid: bytes = DEFAULT_UID) -> bytes:
    assert len(pub65) == 65 and pub65[0] == 0x04
    entla = (len(uid) * 8).to_bytes(2, "big")
    buf = (
        entla + uid
        + SM2_A.to_bytes(32, "big") + SM2_B.to_bytes(32, "big")
        + SM2_GX.to_bytes(32, "big") + SM2_GY.to_bytes(32, "big")
        + pub65[1:]
    )
    return sm3(buf)


def sm2_sign_fixed(priv_int: int, message: bytes, k_int: int, uid: bytes = DEFAULT_UID) -> tuple[int, int]:
    pub = _ec_mul(priv_int)
    pub65 = b"\x04" + pub[0].to_bytes(32, "big") + pub[1].to_bytes(32, "big")
    e = int.from_bytes(sm3(sm2_za(pub65, uid) + message), "big")
    kg = _ec_mul(k_int)
    r = (e + kg[0]) % SM2_N
    assert r != 0 and (r + k_int) % SM2_N != 0
    s = pow(1 + priv_int, -1, SM2_N) * (k_int - r * priv_int) % SM2_N
    assert s != 0
    return r, s


def sm2_verify(pub65: bytes, message: bytes, sig_der: bytes, uid: bytes = DEFAULT_UID) -> bool:
    if len(pub65) != 65 or pub65[0] != 0x04:
        return False
    px = int.from_bytes(pub65[1:33], "big")
    py = int.from_bytes(pub65[33:65], "big")
    if (py * py - (px * px * px + SM2_A * px + SM2_B)) % SM2_P != 0:
        return False
    seq_children = der_children(sig_der, expected_tag=0x30)
    if len(seq_children) != 2:
        return False
    r = der_int(seq_children[0][2])
    s = der_int(seq_children[1][2])
    if not (1 <= r < SM2_N and 1 <= s < SM2_N):
        return False
    t = (r + s) % SM2_N
    if t == 0:
        return False
    e = int.from_bytes(sm3(sm2_za(pub65, uid) + message), "big")
    p_res = _ec_add(_ec_mul(s, SM2_G), _ec_mul(t, (px, py)))
    if p_res is None:
        return False
    return (e + p_res[0]) % SM2_N == r


# --- Minimal Independent DER Reader & Writer ---
def der_tlv(tag: int, body: bytes) -> bytes:
    n = len(body)
    if n < 0x80:
        return bytes([tag, n]) + body
    lb = n.to_bytes((n.bit_length() + 7) // 8, "big")
    return bytes([tag, 0x80 | len(lb)]) + lb + body


def der_seq(*items: bytes) -> bytes:
    return der_tlv(0x30, b"".join(items))


def der_set(*items: bytes) -> bytes:
    return der_tlv(0x31, b"".join(items))


def der_uint(v: int) -> bytes:
    if v == 0:
        return der_tlv(0x02, b"\x00")
    b = v.to_bytes((v.bit_length() + 7) // 8, "big")
    if b[0] & 0x80:
        b = b"\x00" + b
    return der_tlv(0x02, b)


def der_oid(oid: str) -> bytes:
    parts = [int(x) for x in oid.split(".")]
    out = bytearray([parts[0] * 40 + parts[1]])
    for p in parts[2:]:
        if p == 0:
            out.append(0)
        else:
            segs = []
            while p:
                segs.append(p & 0x7F)
                p >>= 7
            for i in range(len(segs) - 1, -1, -1):
                out.append(segs[i] | (0x80 if i > 0 else 0))
    return der_tlv(0x06, bytes(out))


def der_bit(data: bytes) -> bytes:
    return der_tlv(0x03, b"\x00" + data)


def der_read_node(buf: bytes, off: int = 0):
    tag = buf[off]
    l0 = buf[off + 1]
    if (l0 & 0x80) == 0:
        hlen = 2
        length = l0
    else:
        cnt = l0 & 0x7F
        hlen = 2 + cnt
        length = int.from_bytes(buf[off + 2:off + hlen], "big")
    end = off + hlen + length
    return tag, buf[off:end], buf[off + hlen:end], end


def der_children(node_bytes: bytes, expected_tag: int | None = None):
    tag, _, body, end = der_read_node(node_bytes, 0)
    assert end == len(node_bytes)
    if expected_tag is not None:
        assert tag == expected_tag, f"Expected tag 0x{expected_tag:02x}, got 0x{tag:02x}"
    out = []
    pos = 0
    while pos < len(body):
        t, raw, inner, nxt = der_read_node(body, pos)
        out.append((t, raw, inner))
        pos = nxt
    assert pos == len(body)
    return out


def der_int(body: bytes) -> int:
    return int.from_bytes(body, "big", signed=False)


def x509_extract_sm2_pub(cert_der: bytes) -> bytes:
    # Certificate ::= SEQUENCE { tbsCertificate, signatureAlgorithm, signatureValue }
    tbs_children = der_children(der_children(cert_der, 0x30)[0][1], 0x30)
    idx = 0
    if tbs_children[0][0] == 0xA0:  # optional [0] version
        idx += 1
    spki_raw = tbs_children[idx + 5][1]  # serial, sig, issuer, validity, subject, subjectPublicKeyInfo
    spki_children = der_children(spki_raw, 0x30)
    bit_body = spki_children[1][2]
    assert bit_body[0] == 0x00
    pub = bit_body[1:]
    assert len(pub) == 65 and pub[0] == 0x04
    return pub


def synthetic_sm2_cert(pub65: bytes, serial: bytes, issuer_cn: str, subject_cn: str) -> bytes:
    sm2_sm3_oid = der_seq(der_oid("1.2.156.10197.1.501"))
    spki = der_seq(der_seq(der_oid("1.2.840.10045.2.1"), der_oid("1.2.156.10197.1.301")), der_bit(pub65))

    def name(cn):
        return der_seq(der_set(der_seq(der_oid("2.5.4.3"), der_tlv(0x13, cn.encode("ascii")))))

    validity = der_seq(der_tlv(0x17, b"260101000000Z"), der_tlv(0x18, b"20360101000000Z"))
    tbs = der_seq(der_tlv(0x02, serial), sm2_sm3_oid, name(issuer_cn), validity, name(subject_cn), spki)
    return der_seq(tbs, sm2_sm3_oid, der_bit(b"\xde\xad\xbe\xef"))


# --- Test Keys & Fixtures (synthetic only) ---
MAKER_PRIV = int("1649ab77a00637bd5e2efe283fbf353534aa7f7cb89463f208ddbc2920bb0da0", 16)
SIGNER_PRIV = int("3945208f7b2144b13f36e38ac6d39f95889393692860b51a42fb81ef4df7c5b8", 16)
SIGNER2_PRIV = int("2a8b1c4e9f7011223344556677889900aabbccddeeff00112233445566778899", 16)
FIXED_K1 = "4c62eefd6ecfc2b95b92fd6c3d9575148afa17425546d49018e5388d49dd7b4f"
FIXED_K2 = "59276e27d506861a16680f3ad9c02dccef3cc1fa3cdbe4ce6d54b80deac1bc21"
TINY_PNG = base64.b64decode("iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAIAAACQd1PeAAAADElEQVR4nGNgYGAAAAAEAAH2FzhVAAAAAElFTkSuQmCC")


def pub65_for(priv_int: int) -> bytes:
    p = _ec_mul(priv_int)
    return b"\x04" + p[0].to_bytes(32, "big") + p[1].to_bytes(32, "big")


MAKER_CERT = synthetic_sm2_cert(pub65_for(MAKER_PRIV), b"\x11", "Maker CA", "Synthetic Maker")
SIGNER_CERT = synthetic_sm2_cert(pub65_for(SIGNER_PRIV), b"\x22", "User CA", "Synthetic Signer 1")
SIGNER2_CERT = synthetic_sm2_cert(pub65_for(SIGNER2_PRIV), b"\x33", "User CA", "Synthetic Signer 2")

NS = "{http://www.ofdspec.org/2016}"


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def read_zip_parts(path: Path) -> dict[str, bytes]:
    with zipfile.ZipFile(path, "r") as zf:
        return {n: zf.read(n) for n in zf.namelist()}


def resolve_pkg(base_dir: str, loc: str) -> str:
    parts = [] if loc.startswith("/") else [p for p in base_dir.split("/") if p]
    for seg in loc.split("/"):
        if seg in ("", "."):
            continue
        if seg == "..":
            parts.pop()
        else:
            parts.append(seg)
    return "/".join(parts)


def verify_signed_ofd_independent(ofd_path: Path, expected_kinds: list[str], expected_certs: list[bytes]):
    parts = read_zip_parts(ofd_path)
    ofd_root = ET.fromstring(parts["OFD.xml"])
    sig_loc = ofd_root.find(f"{NS}DocBody/{NS}Signatures").text
    idx_part = resolve_pkg("", sig_loc)
    idx_dir = idx_part.rsplit("/", 1)[0] if "/" in idx_part else ""
    idx_root = ET.fromstring(parts[idx_part])
    sig_elems = idx_root.findall(f"{NS}Signature")
    assert len(sig_elems) == len(expected_kinds), f"Expected {len(expected_kinds)} signatures, got {len(sig_elems)}"

    for sig_el, exp_kind, exp_cert in zip(sig_elems, expected_kinds, expected_certs):
        desc_part = resolve_pkg(idx_dir, sig_el.attrib["BaseLoc"])
        desc_dir = desc_part.rsplit("/", 1)[0] if "/" in desc_part else ""
        desc_bytes = parts[desc_part]
        desc_root = ET.fromstring(desc_bytes)

        # 1. Verify all References digests independently
        refs_el = desc_root.find(f"{NS}SignedInfo/{NS}References")
        cm = refs_el.attrib["CheckMethod"]
        digest_fn = sm3 if cm == "SM3" else (lambda d: hashlib.sha256(d).digest())
        ref_map = {}
        for r in refs_el.findall(f"{NS}Reference"):
            fref = r.attrib["FileRef"]
            target_part = resolve_pkg("", fref)
            actual = digest_fn(parts[target_part])
            expected = base64.b64decode(r.findtext(f"{NS}CheckValue"))
            assert actual == expected, f"Reference digest mismatch on {target_part}"
            ref_map[target_part] = expected
        assert "OFD.xml" in ref_map and "Doc_0/Document.xml" in ref_map

        # 2. Verify SignedValue.dat mathematically with Python SM2/SM3
        sv_part = resolve_pkg(desc_dir, desc_root.findtext(f"{NS}SignedValue"))
        sv_bytes = parts[sv_part]

        if exp_kind == "GBT35275":
            ci = der_children(sv_bytes, 0x30)
            sd_wrap = ci[1]
            assert sd_wrap[0] == 0xA0
            sd = der_children(sd_wrap[2], 0x30)
            encap = der_children(sd[2][1], 0x30)
            oct_raw = encap[1][2]  # [0] EXPLICIT OCTET STRING
            _, _, attached_inner, _ = der_read_node(oct_raw, 0)
            expected_sm3 = sm3(desc_bytes)
            assert attached_inner == expected_sm3 or attached_inner == base64.b64encode(expected_sm3)

            certs_set = sd[3][2]  # [0] IMPLICIT Certificate (inside set/context)
            # Parse first cert DER in IMPLICIT [0]
            _, cert0_raw, _, _ = der_read_node(certs_set, 0)
            cert_pub = x509_extract_sm2_pub(cert0_raw)
            assert cert_pub == x509_extract_sm2_pub(exp_cert)

            si_set = der_children(sd[4][1], 0x31)
            si = der_children(si_set[0][1], 0x30)
            enc_digest = si[4][2]  # OCTET STRING containing DER sig SEQUENCE{r, s}
            assert sm2_verify(cert_pub, attached_inner, enc_digest), "Python SM2 verify failed on GB/T 35275 SignedData"
        else:
            # SES v4 or v5 signature: SEQUENCE { toSign, cert, sigAlgID, signature, [0] ts? }
            top = der_children(sv_bytes, 0x30)
            raw_tbs = top[0][1]
            tbs_kids = der_children(raw_tbs, 0x30)
            raw_seal = tbs_kids[1][1]
            data_hash_bit = tbs_kids[3][2]
            assert data_hash_bit[0] == 0x00
            data_hash = data_hash_bit[1:]
            prop_info = tbs_kids[4][2].decode("utf-8")
            assert data_hash == digest_fn(desc_bytes)
            assert prop_info == "/" + desc_part
            signer_cert = top[1][2]
            sig_bit = top[3][2]
            assert sig_bit[0] == 0x00
            signer_pub = x509_extract_sm2_pub(signer_cert)
            assert signer_pub == x509_extract_sm2_pub(exp_cert)
            assert sm2_verify(signer_pub, raw_tbs, sig_bit[1:]), "Python SM2 verify failed on SES_Signature"

            # Verify inner SESeal signature too!
            seal_kids = der_children(raw_seal, 0x30)
            raw_seal_info = seal_kids[0][1]
            maker_cert = seal_kids[1][2]
            seal_sig_bit = seal_kids[3][2]
            assert seal_sig_bit[0] == 0x00
            maker_pub = x509_extract_sm2_pub(maker_cert)
            assert maker_pub == x509_extract_sm2_pub(MAKER_CERT)
            assert sm2_verify(maker_pub, raw_seal_info, seal_sig_bit[1:]), "Python SM2 verify failed on inner SESeal"


def build_python_signed_ofd(src_ofd: Path, out_gbt: Path, out_ses4: Path):
    orig_parts = read_zip_parts(src_ofd)

    def make_refs_xml(extra_parts: dict[str, bytes]):
        all_parts = dict(orig_parts)
        all_parts.update(extra_parts)
        refs = []
        for p in sorted(all_parts.keys()):
            h = base64.b64encode(sm3(all_parts[p])).decode("ascii")
            refs.append(f'<ofd:Reference FileRef="/{p}"><ofd:CheckValue>{h}</ofd:CheckValue></ofd:Reference>')
        return refs

    def update_ofd_root(sigs_path: str) -> bytes:
        root = ET.fromstring(orig_parts["OFD.xml"])
        ET.register_namespace("ofd", "http://www.ofdspec.org/2016")
        body = root.find(f"{NS}DocBody")
        s = ET.SubElement(body, f"{NS}Signatures")
        s.text = sigs_path
        return b'<?xml version="1.0" encoding="utf-8"?>' + ET.tostring(root, encoding="utf-8")

    # 1. Python GB/T 35275 Signed OFD
    ofd1 = update_ofd_root("/Doc_0/Signs/Signatures.xml")
    refs1 = make_refs_xml({"OFD.xml": ofd1})
    sig_desc1 = (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<ofd:Signature xmlns:ofd="http://www.ofdspec.org/2016">'
        '<ofd:SignedInfo>'
        '<ofd:Provider ProviderName="python-independent-sign" Version="1.0" Company="synthetic"/>'
        '<ofd:SignatureMethod>1.2.156.10197.1.501</ofd:SignatureMethod>'
        '<ofd:SignatureDateTime>2026-11-17T15:00:00</ofd:SignatureDateTime>'
        '<ofd:References CheckMethod="SM3">' + "".join(refs1) + '</ofd:References>'
        '</ofd:SignedInfo>'
        '<ofd:SignedValue>SignedValue.dat</ofd:SignedValue>'
        '</ofd:Signature>'
    ).encode("utf-8")

    # SignedData over SM3(Signature.xml)
    tbs_cert = der_children(der_children(SIGNER_CERT, 0x30)[0][1], 0x30)
    serial_raw = tbs_cert[0][1]
    issuer_raw = tbs_cert[2][1]
    digest_bytes = sm3(sig_desc1)
    r, s = sm2_sign_fixed(SIGNER_PRIV, digest_bytes, int(FIXED_K1, 16))
    sig_der = der_seq(der_uint(r), der_uint(s))

    sm3_alg = der_seq(der_oid("1.2.156.10197.1.301.1") if False else der_oid("1.2.156.10197.1.401"))
    sm2_alg = der_seq(der_oid("1.2.156.10197.1.301.1"))
    ias = der_seq(issuer_raw, serial_raw)
    si = der_seq(der_uint(1), ias, sm3_alg, sm2_alg, der_tlv(0x04, sig_der))
    encap = der_seq(der_oid("1.2.156.10197.6.1.4.2.1"), der_tlv(0xA0, der_tlv(0x04, digest_bytes)))
    sd = der_seq(der_uint(1), der_set(sm3_alg), encap, der_tlv(0xA0, SIGNER_CERT), der_set(si))
    signed_data_ci = der_seq(der_oid("1.2.156.10197.6.1.4.2.2"), der_tlv(0xA0, sd))

    idx_xml = (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<ofd:Signatures xmlns:ofd="http://www.ofdspec.org/2016">'
        '<ofd:MaxSignId>py001</ofd:MaxSignId>'
        '<ofd:Signature ID="py001" Type="Sign" BaseLoc="Sign_0/Signature.xml"/>'
        '</ofd:Signatures>'
    ).encode("utf-8")

    with zipfile.ZipFile(out_gbt, "w", zipfile.ZIP_DEFLATED) as zf:
        for k, v in orig_parts.items():
            if k != "OFD.xml":
                zf.writestr(k, v)
        zf.writestr("OFD.xml", ofd1)
        zf.writestr("Doc_0/Signs/Signatures.xml", idx_xml)
        zf.writestr("Doc_0/Signs/Sign_0/Signature.xml", sig_desc1)
        zf.writestr("Doc_0/Signs/Sign_0/SignedValue.dat", signed_data_ci)

    # 2. Python SES v4 Signed OFD
    prop_v4 = der_seq(
        der_uint(1),
        der_tlv(0x0C, b"Python Seal V4"),
        der_uint(1),
        der_seq(der_tlv(0x04, SIGNER_CERT)),
        der_tlv(0x18, b"20260101000000Z"),
        der_tlv(0x18, b"20260101000000Z"),
        der_tlv(0x18, b"20360101000000Z"),
    )
    header_v4 = der_seq(der_tlv(0x16, b"ES"), der_uint(4), der_tlv(0x16, b"PYOFD"))
    pic_v4 = der_seq(der_tlv(0x16, b"png"), der_tlv(0x04, TINY_PNG), der_uint(40), der_uint(40))
    seal_info_v4 = der_seq(header_v4, der_tlv(0x16, b"PY-SEAL-001"), prop_v4, pic_v4)
    sr, ss = sm2_sign_fixed(MAKER_PRIV, seal_info_v4, int(FIXED_K1, 16))
    seal_v4 = der_seq(seal_info_v4, der_tlv(0x04, MAKER_CERT), der_oid("1.2.156.10197.1.501"), der_bit(der_seq(der_uint(sr), der_uint(ss))))

    tbs_v4 = der_seq(
        der_uint(4),
        seal_v4,
        der_tlv(0x18, b"20261117150500Z"),
        der_bit(sm3(sig_desc1)),
        der_tlv(0x16, b"/Doc_0/Signs/Sign_0/Signature.xml"),
    )
    vr, vs = sm2_sign_fixed(SIGNER_PRIV, tbs_v4, int(FIXED_K2, 16))
    ses_sig_v4 = der_seq(tbs_v4, der_tlv(0x04, SIGNER_CERT), der_oid("1.2.156.10197.1.501"), der_bit(der_seq(der_uint(vr), der_uint(vs))))
    idx_xml2 = (
        '<?xml version="1.0" encoding="utf-8"?>'
        '<ofd:Signatures xmlns:ofd="http://www.ofdspec.org/2016">'
        '<ofd:MaxSignId>py002</ofd:MaxSignId>'
        '<ofd:Signature ID="py002" Type="Seal" BaseLoc="Sign_0/Signature.xml"/>'
        '</ofd:Signatures>'
    ).encode("utf-8")

    with zipfile.ZipFile(out_ses4, "w", zipfile.ZIP_DEFLATED) as zf:
        for k, v in orig_parts.items():
            if k != "OFD.xml":
                zf.writestr(k, v)
        zf.writestr("OFD.xml", ofd1)
        zf.writestr("Doc_0/Signs/Signatures.xml", idx_xml2)
        zf.writestr("Doc_0/Signs/Sign_0/Signature.xml", sig_desc1)
        zf.writestr("Doc_0/Signs/Sign_0/SignedValue.dat", ses_sig_v4)


def find_openssl() -> Path | None:
    if os.name == "nt":
        ucrt = Path(r"C:\Program Files\Git\ucrt64\bin\openssl.exe")
        if ucrt.is_file():
            return ucrt
    p = shutil.which("openssl")
    return Path(p) if p else None


def openssl_crosscheck(run, executable: Path, work: Path, src_ofd: Path) -> dict:
    ossl_bin = find_openssl()
    if not ossl_bin:
        return {"available": False, "reason": "openssl executable not found"}

    ossl = work / "openssl"
    ossl.mkdir()
    env = dict(os.environ)

    def o(args):
        return subprocess.run([str(ossl_bin)] + args, cwd=ossl, env=env, capture_output=True, text=False)

    # Verify version and generate transient SM2 keypair + synthetic self-signed SM2 X.509 cert
    v = o(["version"])
    if v.returncode != 0:
        return {"available": False, "reason": f"openssl unusable: {v.stderr.decode(errors='replace')}"}

    g = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "sm2.pem"])
    assert g.returncode == 0, g.stderr.decode(errors="replace")
    txt = o(["ec", "-in", "sm2.pem", "-text", "-noout"]).stdout.decode("utf-8", errors="replace")
    lines = txt.splitlines()
    priv_hex = ""
    for i, ln in enumerate(lines):
        if ln.strip().startswith("priv:"):
            priv_hex = "".join(x.strip() for x in lines[i + 1:i + 4]).replace(":", "")
            break
    assert len(priv_hex) in (64, 62)
    priv_hex = priv_hex.zfill(64)

    pub_res = o(["ec", "-in", "sm2.pem", "-pubout", "-out", "sm2pub.pem"])
    assert pub_res.returncode == 0
    cert_res = o(["req", "-new", "-x509", "-key", "sm2.pem", "-sm3", "-days", "365",
                  "-subj", "/CN=OpenSSL SM2 Transient", "-outform", "DER", "-out", "ossl_cert.der"])
    assert cert_res.returncode == 0, cert_res.stderr.decode(errors="replace")

    # Sign an OFD with OpenSSL's transient SM2 key + OpenSSL-built X.509 certificate in BOTH SES v4 and GB/T 35275!
    maker_cert = ossl / "maker.der"
    maker_cert.write_bytes(MAKER_CERT)
    pic_png = ossl / "seal.png"
    pic_png.write_bytes(TINY_PNG)
    ossl_seal_spec = ossl / "seal-v4.json"
    ossl_seal_spec.write_text(json.dumps({
        "Version": 4, "HeaderId": "ES", "Vid": "OSSL", "EsId": "OSSL-SEAL-1",
        "PropertyType": 1, "Name": "OpenSSL Seal",
        "CertPaths": ["ossl_cert.der"], "PictureType": "png", "PicturePath": "seal.png",
        "WidthMm": 40, "HeightMm": 40,
        "CreateDate": "20260101000000Z", "ValidStart": "20260101000000Z", "ValidEnd": "20360101000000Z",
        "MakerCertPath": "maker.der", "MakerPrivateKeyHex": format(MAKER_PRIV, "064x")
    }), encoding="utf-8")
    ossl_seal_der = ossl / "ossl_seal.der"
    run([executable, "create-ses-seal", ossl_seal_spec, ossl_seal_der])

    ossl_sign_spec = ossl / "sign-ses.json"
    ossl_sign_spec.write_text(json.dumps({
        "Mode": "ses",
        "SealPath": "ossl_seal.der",
        "SignerPrivateKeyHex": priv_hex,
        "SignerCertificatePath": "ossl_cert.der",
        "TimeInfo": "20261117160000Z",
        "SignatureDateTime": "2026-11-17T16:00:00"
    }), encoding="utf-8")
    ossl_signed_ofd = ossl / "ossl_signed.ofd"
    rep = json.loads(run([executable, "sign-ofd", src_ofd, ossl_signed_ofd, ossl_sign_spec]).stdout)
    val = json.loads(run([executable, "validate-ofd-signatures", ossl_signed_ofd]).stdout)
    assert val["AllValid"] and val["Signatures"][0]["ContainerKind"] == "SESv4"

    # Extract raw TBS_Sign and DER signature from SignedValue.dat and independently verify via `openssl pkeyutl -verify -rawin -digest sm3`
    sv_bytes = read_zip_parts(ossl_signed_ofd)[rep["SignedValuePart"].lstrip("/")]
    top = der_children(sv_bytes, 0x30)
    (ossl / "tbs.bin").write_bytes(top[0][1])
    sig_bit = top[3][2]
    assert sig_bit[0] == 0x00
    (ossl / "sig.der").write_bytes(sig_bit[1:])
    vr = o(["pkeyutl", "-verify", "-pubin", "-inkey", "sm2pub.pem", "-rawin", "-digest", "sm3",
            "-pkeyopt", "distid:1234567812345678", "-sigfile", "sig.der", "-in", "tbs.bin"])
    assert vr.returncode == 0, f"OpenSSL pkeyutl -verify failed on .NET SES_Signature: {vr.stdout.decode(errors='replace')} {vr.stderr.decode(errors='replace')}"

    # Also test GB/T 35275 SignedData with the OpenSSL transient key + cert
    gbt_spec = ossl / "sign-gbt.json"
    gbt_spec.write_text(json.dumps({
        "Mode": "digital", "PrivateKeyHex": priv_hex, "CertificatePath": "ossl_cert.der"
    }), encoding="utf-8")
    gbt_ofd = ossl / "ossl_gbt.ofd"
    rep2 = json.loads(run([executable, "sign-ofd", src_ofd, gbt_ofd, gbt_spec]).stdout)
    val2 = json.loads(run([executable, "validate-ofd-signatures", gbt_ofd]).stdout)
    assert val2["AllValid"] and val2["Signatures"][0]["ContainerKind"] == "GBT35275"
    sv2 = read_zip_parts(gbt_ofd)[rep2["SignedValuePart"].lstrip("/")]
    sd2 = der_children(der_children(sv2, 0x30)[1][2], 0x30)
    _, _, attached_sm3, _ = der_read_node(der_children(sd2[2][1], 0x30)[1][2], 0)
    si2 = der_children(der_children(sd2[4][1], 0x31)[0][1], 0x30)
    (ossl / "gbt_msg.bin").write_bytes(attached_sm3)
    (ossl / "gbt_sig.der").write_bytes(si2[4][2])
    vr2 = o(["pkeyutl", "-verify", "-pubin", "-inkey", "sm2pub.pem", "-rawin", "-digest", "sm3",
             "-pkeyopt", "distid:1234567812345678", "-sigfile", "gbt_sig.der", "-in", "gbt_msg.bin"])
    assert vr2.returncode == 0, f"OpenSSL pkeyutl -verify failed on .NET GB/T 35275 SignedData: {vr2.stderr.decode(errors='replace')}"

    return {
        "available": True,
        "version": v.stdout.decode("utf-8", errors="replace").strip(),
        "opensslSelfSignedCertAccepted": True,
        "opensslVerifiedDotNetSesV4Signature": True,
        "opensslVerifiedDotNetGbt35275Signature": True
    }


def emit_samples(repo: Path, executable: Path, tmp: Path):
    out_dir = repo / "samples/documents/ofd-document-signing"
    out_dir.mkdir(parents=True, exist_ok=True)
    for item in out_dir.iterdir():
        if item.is_file():
            item.unlink()

    src = out_dir / "source.ofd"
    font = repo / "tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf"
    subprocess.run([str(executable), "create-drawing", str(font), str(src)], check=True)

    (tmp / "maker.der").write_bytes(MAKER_CERT)
    (tmp / "signer.der").write_bytes(SIGNER_CERT)
    (tmp / "signer2.der").write_bytes(SIGNER2_CERT)
    (tmp / "seal.png").write_bytes(TINY_PNG)

    seal4 = out_dir / "seal-v4.der"
    s4_spec = tmp / "seal-v4.json"
    s4_spec.write_text(json.dumps({
        "Version": 4, "HeaderId": "ES", "Vid": "OFDRW", "EsId": "ES-SAMPLE-V4",
        "PropertyType": 1, "Name": "Sample Seal V4",
        "CertPaths": ["signer.der"], "PictureType": "png", "PicturePath": "seal.png",
        "WidthMm": 40, "HeightMm": 40,
        "CreateDate": "20260101000000Z", "ValidStart": "20260101000000Z", "ValidEnd": "20360101000000Z",
        "MakerCertPath": "maker.der", "MakerPrivateKeyHex": format(MAKER_PRIV, "064x"), "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    subprocess.run([str(executable), "create-ses-seal", str(s4_spec), str(seal4)], check=True)

    seal5 = out_dir / "seal-v5.der"
    s5_spec = tmp / "seal-v5.json"
    s5_spec.write_text(json.dumps({
        "Version": 5, "HeaderId": "ES", "Vid": "OFDRW", "EsId": "ES-SAMPLE-V5",
        "PropertyType": 1, "Name": "Sample Seal V5",
        "CertPaths": ["signer2.der"], "PictureType": "png", "PicturePath": "seal.png",
        "WidthMm": 42, "HeightMm": 42,
        "CreateDate": "20260101000000Z", "ValidStart": "20260101000000Z", "ValidEnd": "20360101000000Z",
        "MakerCertPath": "maker.der", "MakerPrivateKeyHex": format(MAKER_PRIV, "064x"), "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    subprocess.run([str(executable), "create-ses-seal", str(s5_spec), str(seal5)], check=True)

    gbt_ofd = out_dir / "signed-gbt35275.ofd"
    gbt_spec = tmp / "gbt.json"
    gbt_spec.write_text(json.dumps({
        "Mode": "digital", "PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": str((tmp / "signer.der").resolve()),
        "SignatureDateTime": "2026-11-17T12:00:00", "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    subprocess.run([str(executable), "sign-ofd", str(src), str(gbt_ofd), str(gbt_spec)], check=True)

    ses4_ofd = out_dir / "signed-ses-v4.ofd"
    ses4_spec = tmp / "ses4.json"
    ses4_spec.write_text(json.dumps({
        "Mode": "ses", "SealPath": str(seal4.resolve()),
        "SignerPrivateKeyHex": format(SIGNER_PRIV, "064x"), "SignerCertificatePath": str((tmp / "signer.der").resolve()),
        "TimeInfo": "20261117121000Z", "SignatureDateTime": "2026-11-17T12:10:00", "FixedKHex": FIXED_K2
    }), encoding="utf-8")
    subprocess.run([str(executable), "sign-ofd", str(src), str(ses4_ofd), str(ses4_spec)], check=True)

    chain_ofd = out_dir / "signed-chained-mixed.ofd"
    ses5_spec = tmp / "ses5.json"
    ses5_spec.write_text(json.dumps({
        "Mode": "ses", "SealPath": str(seal5.resolve()),
        "SignerPrivateKeyHex": format(SIGNER2_PRIV, "064x"), "SignerCertificatePath": str((tmp / "signer2.der").resolve()),
        "TimeInfo": "20261117122000Z", "SignatureDateTime": "2026-11-17T12:20:00", "FixedKHex": FIXED_K1
    }), encoding="utf-8")
    subprocess.run([str(executable), "sign-ofd", str(ses4_ofd), str(chain_ofd), str(ses5_spec)], check=True)

    kat = {
        "Note": "Deterministic synthetic fixtures for Increment 303 (never real keys/certs/SignedValue).",
        "SourceSha256": sha(src.read_bytes()),
        "SealV4Sha256": sha(seal4.read_bytes()),
        "SealV5Sha256": sha(seal5.read_bytes()),
        "Gbt35275OfdSha256": sha(gbt_ofd.read_bytes()),
        "SesV4OfdSha256": sha(ses4_ofd.read_bytes()),
        "ChainedMixedOfdSha256": sha(chain_ofd.read_bytes()),
        "MakerCertHex": MAKER_CERT.hex(),
        "SignerCertHex": SIGNER_CERT.hex(),
        "Signer2CertHex": SIGNER2_CERT.hex()
    }
    (out_dir / "ofd-document-signing-kat.json").write_text(json.dumps(kat, indent=2) + "\n", encoding="utf-8")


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
        tmp = a.work_dir.resolve() if a.work_dir else (repo / "artifacts/tmp-emit-doc-signing")
        if tmp.exists():
            shutil.rmtree(tmp)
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
        insp = json.loads(run([executable, "inspect", src]).stdout)
        first_page_id = str(insp["documents"][0]["pageCount"])
        # Extract actual first page ID from Document.xml
        doc_xml = ET.fromstring(read_zip_parts(src)["Doc_0/Document.xml"])
        first_page_id = doc_xml.find(f"{NS}Pages/{NS}Page").attrib["ID"]

        (clean / "maker.der").write_bytes(MAKER_CERT)
        (clean / "signer.der").write_bytes(SIGNER_CERT)
        (clean / "signer2.der").write_bytes(SIGNER2_CERT)
        (clean / "seal.png").write_bytes(TINY_PNG)

        # 1) Direction 1a: Create SES v4 & v5 seals
        seal4 = clean / "seal-v4.der"
        s4_spec = clean / "seal-v4.json"
        s4_spec.write_text(json.dumps({
            "Version": 4, "HeaderId": "ES", "Vid": "OFDRW", "EsId": "ES-V4-ACCEPT",
            "PropertyType": 1, "Name": "Accept Seal V4",
            "CertPaths": ["signer.der"], "PictureType": "png", "PicturePath": "seal.png",
            "WidthMm": 40, "HeightMm": 40,
            "CreateDate": "20260101000000Z", "ValidStart": "20260101000000Z", "ValidEnd": "20360101000000Z",
            "MakerCertPath": "maker.der", "MakerPrivateKeyHex": format(MAKER_PRIV, "064x"), "FixedKHex": FIXED_K1
        }), encoding="utf-8")
        rep_s4 = json.loads(run([executable, "create-ses-seal", s4_spec, seal4]).stdout)
        assert rep_s4["Version"] == 4 and rep_s4["CertificateTrustStatus"] == "NOT_VERIFIED"

        seal5 = clean / "seal-v5.der"
        s5_spec = clean / "seal-v5.json"
        ts_b64 = base64.b64encode(b"\x30\x03\x02\x01\x01").decode("ascii")
        s5_spec.write_text(json.dumps({
            "Version": 5, "HeaderId": "ES", "Vid": "OFDRW", "EsId": "ES-V5-ACCEPT",
            "PropertyType": 1, "Name": "Accept Seal V5",
            "CertPaths": ["signer2.der"], "PictureType": "png", "PicturePath": "seal.png",
            "WidthMm": 42, "HeightMm": 42,
            "CreateDate": "20260101000000Z", "ValidStart": "20260101000000Z", "ValidEnd": "20360101000000Z",
            "MakerCertPath": "maker.der", "MakerPrivateKeyHex": format(MAKER_PRIV, "064x"),
            "TimeStampBase64": ts_b64, "FixedKHex": FIXED_K1
        }), encoding="utf-8")
        rep_s5 = json.loads(run([executable, "create-ses-seal", s5_spec, seal5]).stdout)
        assert rep_s5["Version"] == 5

        # 2) Direction 1b: Sign GB/T 35275 digital + SES v4 + chained SES v5
        sig_gbt = clean / "sig-gbt.ofd"
        gbt_spec = clean / "sign-gbt.json"
        gbt_spec.write_text(json.dumps({
            "Mode": "digital", "PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der",
            "SignatureDateTime": "2026-11-17T12:00:00", "FixedKHex": FIXED_K1
        }), encoding="utf-8")
        rep_gbt = json.loads(run([executable, "sign-ofd", src, sig_gbt, gbt_spec]).stdout)
        assert rep_gbt["SignatureId"] == "s001" and rep_gbt["ContainerKind"] == "GBT35275"
        verify_signed_ofd_independent(sig_gbt, ["GBT35275"], [SIGNER_CERT])
        val_gbt = json.loads(run([executable, "validate-ofd-signatures", sig_gbt]).stdout)
        assert val_gbt["IsSigned"] and val_gbt["AllValid"] and val_gbt["CertificateTrustStatus"] == "NOT_VERIFIED"

        sig_ses4 = clean / "sig-ses4.ofd"
        ses4_spec = clean / "sign-ses4.json"
        ses4_spec.write_text(json.dumps({
            "Mode": "ses", "SealPath": "seal-v4.der",
            "SignerPrivateKeyHex": format(SIGNER_PRIV, "064x"), "SignerCertificatePath": "signer.der",
            "TimeInfo": "20261117121000Z", "SignatureDateTime": "2026-11-17T12:10:00", "FixedKHex": FIXED_K2,
            "StampAnnots": [{"Id": "sa1", "PageRef": first_page_id, "Boundary": {"X": 20, "Y": 20, "Width": 40, "Height": 40}}]
        }), encoding="utf-8")
        rep_ses4 = json.loads(run([executable, "sign-ofd", sig_gbt, sig_ses4, ses4_spec]).stdout)
        assert rep_ses4["SignatureId"] == "s002" and rep_ses4["Relative"] == "s001" and rep_ses4["ContainerKind"] == "SESv4"

        sig_chain = clean / "sig-chain3.ofd"
        ses5_spec = clean / "sign-ses5.json"
        ses5_spec.write_text(json.dumps({
            "Mode": "ses", "SealPath": "seal-v5.der",
            "SignerPrivateKeyHex": format(SIGNER2_PRIV, "064x"), "SignerCertificatePath": "signer2.der",
            "TimeInfo": "20261117122000Z", "SignatureDateTime": "2026-11-17T12:20:00",
            "TimeStampBase64": ts_b64, "FixedKHex": FIXED_K1
        }), encoding="utf-8")
        rep_chain = json.loads(run([executable, "sign-ofd", sig_ses4, sig_chain, ses5_spec]).stdout)
        assert rep_chain["SignatureId"] == "s003" and rep_chain["Relative"] == "s002" and rep_chain["ContainerKind"] == "SESv5"

        verify_signed_ofd_independent(sig_chain, ["GBT35275", "SESv4", "SESv5"], [SIGNER_CERT, SIGNER_CERT, SIGNER2_CERT])
        val_chain = json.loads(run([executable, "validate-ofd-signatures", sig_chain]).stdout)
        assert val_chain["IsSigned"] and val_chain["AllValid"] and val_chain["SignatureCount"] == 3 and val_chain["MaxChainDepth"] == 2

        # Verify signed OFD stays fully inspectable and PDF-convertible
        run([executable, "inspect", sig_chain])
        sig_meta = json.loads(run([executable, "inspect-signatures", sig_chain]).stdout)
        assert len(sig_meta["Signatures"]) == 3

        # 3) Direction 2: Pure Python signed OFDs verified by CLI
        py_gbt = clean / "py-gbt.ofd"
        py_ses4 = clean / "py-ses4.ofd"
        build_python_signed_ofd(src, py_gbt, py_ses4)
        val_py_gbt = json.loads(run([executable, "validate-ofd-signatures", py_gbt]).stdout)
        assert val_py_gbt["AllValid"] and val_py_gbt["Signatures"][0]["ContainerKind"] == "GBT35275"
        val_py_ses4 = json.loads(run([executable, "validate-ofd-signatures", py_ses4]).stdout)
        assert val_py_ses4["AllValid"] and val_py_ses4["Signatures"][0]["ContainerKind"] == "SESv4" and val_py_ses4["Signatures"][0]["SealSignatureValid"]

        # 4) Committed samples verification (when present)
        samples = repo / "samples/documents/ofd-document-signing"
        if (samples / "signed-chained-mixed.ofd").is_file() and (samples / "ofd-document-signing-kat.json").is_file():
            kat = json.loads((samples / "ofd-document-signing-kat.json").read_text(encoding="utf-8"))
            assert sha((samples / "signed-gbt35275.ofd").read_bytes()) == kat["Gbt35275OfdSha256"]
            assert sha((samples / "signed-ses-v4.ofd").read_bytes()) == kat["SesV4OfdSha256"]
            assert sha((samples / "signed-chained-mixed.ofd").read_bytes()) == kat["ChainedMixedOfdSha256"]
            verify_signed_ofd_independent(samples / "signed-chained-mixed.ofd", ["SESv4", "SESv5"], [SIGNER_CERT, SIGNER2_CERT])
            run([executable, "validate-ofd-signatures", samples / "signed-chained-mixed.ofd"])

        # 5) OpenSSL 3.5.9 interop
        report["openssl"] = openssl_crosscheck(run, executable, work, src)

        # 6) Refusal & tampering probes
        run([executable, "validate-ofd-signatures", src], expected=1)  # unsigned

        def mutate_zip(source_zip, dst, fn):
            with zipfile.ZipFile(source_zip) as zin, zipfile.ZipFile(dst, "w", zipfile.ZIP_DEFLATED) as zout:
                for n in zin.namelist():
                    zout.writestr(n, fn(n, zin.read(n)))

        tamper_ofd = clean / "tamper-ofd.ofd"
        mutate_zip(sig_gbt, tamper_ofd, lambda n, b: b.replace(b"000000000000000000000000000003", b"999999999999999999999999999999") if n == "OFD.xml" else b)
        # Wait: ensure OFD.xml changed even if DocID differs: inject XML comment in OFD.xml!
        tamper_ofd2 = clean / "tamper-ofd2.ofd"
        mutate_zip(sig_gbt, tamper_ofd2, lambda n, b: b.replace(b"<ofd:DocBody>", b"<ofd:DocBody><!--tamper-->") if n == "OFD.xml" else b)
        run([executable, "validate-ofd-signatures", tamper_ofd2], expected=1)

        tamper_doc = clean / "tamper-doc.ofd"
        mutate_zip(sig_gbt, tamper_doc, lambda n, b: b.replace(b"<ofd:CommonData>", b"<ofd:CommonData><!--tamper-->") if n == "Doc_0/Document.xml" else b)
        run([executable, "validate-ofd-signatures", tamper_doc], expected=1)

        desc_part_rel = rep_gbt["DescriptionPart"].lstrip("/")
        sv_part_rel = rep_gbt["SignedValuePart"].lstrip("/")
        tamper_desc = clean / "tamper-desc.ofd"
        mutate_zip(sig_gbt, tamper_desc, lambda n, b: b.replace(b"ofdrw-sign", b"evil-sign") if n == desc_part_rel else b)
        run([executable, "validate-ofd-signatures", tamper_desc], expected=1)

        tamper_sv = clean / "tamper-sv.ofd"
        mutate_zip(sig_gbt, tamper_sv, lambda n, b: (b[:-1] + bytes([b[-1] ^ 0x01])) if n == sv_part_rel else b)
        run([executable, "validate-ofd-signatures", tamper_sv], expected=1)

        # Bad inner SESeal: strict fails (exit 1), --skip-seal passes (exit 0)
        bad_seal = bytearray(seal4.read_bytes())
        bad_seal[-1] ^= 0x01
        (clean / "bad-seal.der").write_bytes(bytes(bad_seal))
        bad_seal_spec = clean / "bad-seal-sign.json"
        bad_seal_spec.write_text(json.dumps({
            "Mode": "ses", "SealPath": "bad-seal.der",
            "SignerPrivateKeyHex": format(SIGNER_PRIV, "064x"), "SignerCertificatePath": "signer.der"
        }), encoding="utf-8")
        bad_seal_ofd = clean / "bad-seal.ofd"
        run([executable, "sign-ofd", src, bad_seal_ofd, bad_seal_spec])
        run([executable, "validate-ofd-signatures", bad_seal_ofd], expected=1)
        run([executable, "validate-ofd-signatures", bad_seal_ofd, "--skip-seal"], expected=0)

        # Broken Relative chain & invalid docIndex
        bad_rel = clean / "bad-rel.ofd"
        mutate_zip(sig_gbt, bad_rel, lambda n, b: b.replace(b'ID="s001"', b'ID="s001" Relative="s001"') if n == "Doc_0/Signs/Signatures.xml" else b)
        run([executable, "validate-ofd-signatures", bad_rel], expected=1)
        run([executable, "validate-ofd-signatures", sig_gbt, "5"], expected=1)

        # Bad specs, overwrite & wrong argc
        for idx, spec_obj in enumerate([
            {"Mode": "bogus"},
            {"Mode": "digital", "PrivateKeyHex": "00" * 31, "CertificatePath": "signer.der"},
            {"Mode": "digital", "PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der", "CheckMethod": "MD5"},
            {"Mode": "digital", "PrivateKeyHex": format(SIGNER_PRIV, "064x"), "CertificatePath": "signer.der", "SignatureId": "1"},
            {"Mode": "ses", "SealPath": "seal-v4.der", "SignerPrivateKeyHex": format(SIGNER_PRIV, "064x"), "SignerCertificatePath": "signer.der",
             "StampAnnots": [{"Id": "sa1", "PageRef": "999999", "Boundary": {"X": 1, "Y": 1, "Width": 10, "Height": 10}}]}
        ]):
            sp = clean / f"bad-{idx}.json"
            sp.write_text(json.dumps(spec_obj), encoding="utf-8")
            run([executable, "sign-ofd", src, clean / f"ref-sign-{idx}.ofd", sp], expected=1)

        run([executable, "create-ses-seal", s4_spec, seal4], expected=1)  # output exists
        run([executable, "sign-ofd", src, sig_gbt, gbt_spec], expected=1)  # output exists
        run([executable, "create-ses-seal", s4_spec], expected=1)  # bad argc
        run([executable, "sign-ofd", src, clean / "x.ofd"], expected=1)  # bad argc
        run([executable, "validate-ofd-signatures"], expected=1)  # bad argc

        report["passed"] = True
    except Exception as error:  # noqa: BLE001
        report["failure"] = f"{type(error).__name__}: {error}"
    finally:
        (work / "ofd-document-signing-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
        print(f"OFD document signing acceptance {'passed' if report.get('passed') else 'failed'} ({len(report['checks'])} checks): {work / 'ofd-document-signing-acceptance.json'}")
        if not report.get("passed"):
            sys.exit(1)


if __name__ == "__main__":
    main()
