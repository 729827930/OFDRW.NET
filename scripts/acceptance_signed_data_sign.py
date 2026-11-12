#!/usr/bin/env python3
"""Independent GB/T 35275 SignedData *signature production container* acceptance.

A pure-Python SM3 (GB/T 32905) + SM2 (GB/T 32918) implementation and DER encoder/walker,
re-derived from the specification (NOT from the C# implementation), independently produces a
GM/T 35275 SignedData exactly as upstream GBT35275DSContainer.sign does: attached content =
SM3(original) (or its Base64 text), encryptedDigest = a real SM2-with-SM3 DER SEQUENCE{r,s}
over that attached content, wrapped in the GM ContentInfo envelope. The published
`sign-signed-data` CLI (fixed nonce) must reproduce these bytes EXACTLY, and the published
`verify-signed-data` CLI must accept the produced envelope (Result=true). The same fixture is
verified independently in pure Python and (when OpenSSL 3.x with SM2/SM3 is available) the
C#-produced signature must ALSO be accepted by OpenSSL, both for a fixed synthetic key and for
a freshly generated OpenSSL SM2 key whose private scalar is fed to the C# signer. The
Base64-digest compatible variant and refusal probes (bad/short/zero private key, bad/zero/n
nonce, oversized original, malformed/empty certificate, mismatched key/certificate, wrong
argc, pre-existing output) are exercised. This produces a real signature over synthetic
content with a caller-supplied synthetic private scalar: NO certificate chain/trust/CRL/OCSP
or validity-time check, no real private key/certificate/SignedValue. Certificate trust
NOT_VERIFIED. Synthetic fixtures only.
"""
import argparse, base64, hashlib, json, os, shutil, subprocess, sys
from pathlib import Path

GM_SIGNED = "1.2.156.10197.6.1.4.2.2"
GM_DATA = "1.2.156.10197.6.1.4.2.1"
SM3_OID = "1.2.156.10197.1.401"
SM2SIGN = "1.2.156.10197.1.301.1"
SM2_WITH_SM3 = "1.2.156.10197.1.501"
ID_EC_PUBLICKEY = "1.2.840.10045.2.1"
SM2_CURVE = "1.2.156.10197.1.301"
UID = b"1234567812345678"
ATTR_NAMES = {"2.5.4.3": "CN", "2.5.4.6": "C", "2.5.4.10": "O", "2.5.4.11": "OU"}


# ---------- independent DER encoder/walker (spec-derived, not from C#) ----------
def tlv(tag, content):
    n = len(content)
    if n < 0x80:
        lb = bytes([n])
    else:
        be = n.to_bytes((n.bit_length() + 7) // 8, "big")
        lb = bytes([0x80 | len(be)]) + be
    return bytes([tag]) + lb + content


def subid(v):
    if v == 0:
        return b"\x00"
    bs = []
    while v:
        bs.append(v & 0x7F)
        v >>= 7
    bs.reverse()
    for i in range(len(bs) - 1):
        bs[i] |= 0x80
    return bytes(bs)


def enc_oid(oid):
    p = [int(x) for x in oid.split(".")]
    out = subid(p[0] * 40 + p[1])
    for x in p[2:]:
        out += subid(x)
    return tlv(0x06, out)


def enc_int(v):
    if v == 0:
        b = b"\x00"
    else:
        b = v.to_bytes((v.bit_length() + 7) // 8, "big")
        if b[0] & 0x80:
            b = b"\x00" + b
    return tlv(0x02, b)


def enc_octet(b):
    return tlv(0x04, b)


def enc_bit(b):
    return tlv(0x03, b"\x00" + b)


def enc_seq(*c):
    return tlv(0x30, b"".join(c))


def enc_set(*c):
    return tlv(0x31, b"".join(c))


def enc_explicit(no, child):
    return tlv(0xA0 | no, child)


def enc_implicit_set(no, *c):
    return tlv(0xA0 | no, b"".join(c))


def enc_printable(text):
    return tlv(0x13, text.encode("ascii"))


def enc_utc(text):
    return tlv(0x17, text.encode("ascii"))


def enc_generalized(text):
    return tlv(0x18, text.encode("ascii"))


def read_node(buf, start):
    tag = buf[start]
    at = start + 1
    first = buf[at]
    at += 1
    if first < 0x80:
        length = first
    else:
        cnt = first & 0x7F
        length = int.from_bytes(buf[at:at + cnt], "big")
        at += cnt
    content = buf[at:at + length]
    node = {"tag": tag, "content": content, "encoded": buf[start:at + length], "children": None}
    if tag & 0x20:
        kids = []
        cur = 0
        while cur < len(content):
            kid, nxt = read_node(content, cur)
            kids.append(kid)
            cur = nxt
        node["children"] = kids
    return node, at + length


def walk(der):
    node, end = read_node(der, 0)
    if end != len(der):
        raise ValueError("trailing bytes")
    return node


def dec_oid(content):
    vals = []
    v = 0
    for b in content:
        v = (v << 7) | (b & 0x7F)
        if not (b & 0x80):
            vals.append(v)
            v = 0
    first = vals[0]
    a, b = (0, first) if first < 40 else (1, first - 40) if first < 80 else (2, first - 80)
    return ".".join([str(a), str(b)] + [str(x) for x in vals[1:]])


def dec_string(node):
    t, c = node["tag"], node["content"]
    if t in (0x13, 0x16):
        return c.decode("ascii")
    if t == 0x0C:
        return c.decode("utf-8")
    if t == 0x1E:
        return c.decode("utf-16-be")
    raise ValueError(f"unsupported DirectoryString tag {t:#x}")


def name_dn(name_node):
    rdns = []
    for rdn in name_node["children"]:
        parts = []
        for atv in rdn["children"]:
            oid = dec_oid(atv["children"][0]["content"])
            parts.append(ATTR_NAMES.get(oid, oid) + "=" + dec_string(atv["children"][1]))
        rdns.append("+".join(parts))
    return ",".join(rdns)


def sha(b):
    return hashlib.sha256(b).hexdigest()


def hx(b):
    return b.hex()


# ---------- independent SM3 (GB/T 32905-2016) ----------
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


# ---------- independent SM2 curve sm2p256v1 (GB/T 32918.5) ----------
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
    return r, s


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


def sig_der(r, s):
    return enc_seq(enc_int(r), enc_int(s))


def parse_sig_der(der):
    body = walk(der)["children"]
    r = int.from_bytes(body[0]["content"], "big")
    s = int.from_bytes(body[1]["content"], "big")
    return r, s


# Self-check the independent implementation against published standard vectors first.
assert sm3(b"abc").hex() == "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0", "independent SM3 KAT mismatch"
_KAT_DA = 0x3945208F7B2144B13F36E38AC6D39F95889393692860B51A42FB81EF4DF7C5B8
_KAT_K = 0x59276E27D506861A16680F3AD9C02DCCEF3CC1FA3CDBE4CE6D54B80DEAC1BC21
_kr, _ks = sm2_sign(_KAT_DA, b"message digest", UID, _KAT_K)
assert format(_kr, "064x") == "f5a03b0648d2c4630eeac513e1bb81a15944da3827d5b74143ac7eaceee720b3", "independent SM2 r KAT mismatch"
assert format(_ks, "064x") == "b1b6aa29df212fd8763182bc0d421ca1bb9038fd1f7f42d4840b69c485bbc1aa", "independent SM2 s KAT mismatch"
assert sm2_verify(derive_public(_KAT_DA), b"message digest", _kr, _ks, UID), "independent SM2 verify KAT mismatch"


# ---------- synthetic certificate + SignedData assembly (independent) ----------
def name(cn):
    return enc_seq(enc_set(enc_seq(enc_oid("2.5.4.3"), enc_printable(cn))))


def make_cert(pub, serial, issuer_cn, subject_cn, spki_alg=ID_EC_PUBLICKEY):
    sig_alg = enc_seq(enc_oid(SM2_WITH_SM3))
    spki = enc_seq(enc_seq(enc_oid(spki_alg), enc_oid(SM2_CURVE)), enc_bit(pub_bytes(pub)))
    tbs = enc_seq(tlv(0x02, serial), sig_alg, name(issuer_cn),
                  enc_seq(enc_utc("260101000000Z"), enc_generalized("20360101000000Z")), name(subject_cn), spki)
    return enc_seq(tbs, sig_alg, enc_bit(bytes.fromhex("deadbeef")))


def cert_issuer_serial(cert_der):
    tbs = walk(cert_der)["children"][0]["children"]
    i = 1 if tbs[0]["tag"] == 0xA0 else 0
    return tbs[i + 2]["encoded"], tbs[i]["encoded"], name_dn(tbs[i + 2]), tbs[i]["content"]


def cert_pubkey(cert_der):
    tbs = walk(cert_der)["children"][0]["children"]
    i = 1 if tbs[0]["tag"] == 0xA0 else 0
    spki = tbs[i + 5]["children"]
    point = spki[1]["content"][1:]  # strip BIT STRING unused-bits octet
    assert point[0] == 0x04 and len(point) == 65
    return (int.from_bytes(point[1:33], "big"), int.from_bytes(point[33:65], "big"))


def signer_info(issuer_enc, serial_enc, signature, digest_alg=SM3_OID, enc_alg=SM2SIGN):
    return enc_seq(enc_int(1), enc_seq(issuer_enc, serial_enc), enc_seq(enc_oid(digest_alg)),
                   enc_seq(enc_oid(enc_alg)), enc_octet(signature))


def build_signed_data(content, signers, certs, outer_oid=GM_SIGNED):
    da = enc_set(enc_seq(enc_oid(SM3_OID)))
    inner = enc_seq(enc_oid(GM_DATA), enc_explicit(0, enc_octet(content)))
    parts = [enc_int(1), da, inner, enc_implicit_set(0, *certs), enc_set(*signers)]
    return enc_seq(enc_oid(outer_oid), enc_explicit(0, enc_seq(*parts)))


# Fixed synthetic key for the deterministic committed sample (the published GB/T 32918.5 Appendix A.2
# test-vector key, NOT a real key). The C# SignedDataSignerTests use the same key/original/serial.
SIGN_DA = _KAT_DA
SIGN_K = _KAT_K
SIGN_PUB = derive_public(SIGN_DA)
ORIGINAL = "GB/T 35275 signature production container synthetic original".encode("utf-8")
SERIAL = bytes.fromhex("0102030405")
PRIV_HEX = format(SIGN_DA, "064x")
K_HEX = format(SIGN_K, "064x")


def make_fixtures():
    digest = sm3(ORIGINAL)
    cert = make_cert(SIGN_PUB, SERIAL, "Test CA", "SM2 Signer")
    ie, se, dn, sn = cert_issuer_serial(cert)
    r, s = sm2_sign(SIGN_DA, digest, UID, SIGN_K)
    sig = sig_der(r, s)
    primary = build_signed_data(digest, [signer_info(ie, se, sig)], [cert])
    # Base64-digest compatible variant: attached content (and signed message) is the Base64 TEXT.
    b64text = base64.b64encode(digest)
    rb, sb = sm2_sign(SIGN_DA, b64text, UID, SIGN_K)
    base64_der = build_signed_data(b64text, [signer_info(ie, se, sig_der(rb, sb))], [cert])
    return {"digest": digest, "cert": cert, "sig": sig, "primary": primary, "issuer_dn": dn,
            "serial": sn, "b64text": b64text, "base64": base64_der}


def cli_env(dotnet_root):
    return dict(os.environ, DOTNET_ROOT=str(dotnet_root), DOTNET_MULTILEVEL_LOOKUP="0",
                DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def run_cli(dotnet_root, published, argv, work):
    exe = dotnet_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    return subprocess.run([str(exe), str(published / "Ofdrw.Cli.dll"), *argv],
                          capture_output=True, text=True, encoding="utf-8", env=cli_env(dotnet_root), cwd=str(work))


def emit_samples(fixtures):
    out = Path(__file__).resolve().parents[1] / "samples/documents/signed-data-sign"
    out.mkdir(parents=True, exist_ok=True)
    (out / "sign-original.bin").write_bytes(ORIGINAL)
    (out / "sign-cert.der").write_bytes(fixtures["cert"])
    (out / "sign-signed-data.der").write_bytes(fixtures["primary"])
    (out / "sign-signed-data-base64.der").write_bytes(fixtures["base64"])
    model = {
        "Kind": "SignedDataSignKnownAnswer",
        "Standard": "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 (SignedData signature production container)",
        "Note": "Synthetic signature-production fixtures built independently in pure Python (SM3 + SM2 + DER), mirroring upstream GBT35275DSContainer.sign. sign-signed-data.der attaches SM3(original) and carries a real SM2-with-SM3 signature (fixed synthetic nonce) over that digest; the published sign-signed-data CLI must reproduce these bytes exactly and verify-signed-data must accept them (Result=true). sign-signed-data-base64.der is the Base64-digest compatible variant. The certificate carries a real synthetic SM2 public key but a placeholder certificate signature; trust is NOT_VERIFIED. No real SignedValue/certificate/private key.",
        "OriginalBytes": len(ORIGINAL), "OriginalSha256": sha(ORIGINAL),
        "PublicKey": hx(pub_bytes(SIGN_PUB)), "ExpectedDigest": hx(fixtures["digest"]),
        "CertificateSha256": sha(fixtures["cert"]),
        "Primary": {"DerBytes": len(fixtures["primary"]), "DerSha256": sha(fixtures["primary"])},
        "Base64": {"DerBytes": len(fixtures["base64"]), "DerSha256": sha(fixtures["base64"])},
        "CertificateTrustStatus": "NOT_VERIFIED", "Synthetic": True,
    }
    (out / "signed-data-sign-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("emitted samples to", out)
    for k in ["primary", "base64"]:
        print(f"{k} sha256", sha(fixtures[k]), "bytes", len(fixtures[k]))


def find_openssl():
    for cand in ["openssl", "openssl.exe"]:
        p = shutil.which(cand)
        if p:
            return p
    for cand in [r"C:\Program Files\Git\ucrt64\bin\openssl.exe", r"C:\Program Files\OpenSSL-Win64\bin\openssl.exe", r"C:\Program Files\Git\usr\bin\openssl.exe"]:
        if Path(cand).is_file():
            return cand
    return None


SM2_OID_DER = tlv(0x06, bytes.fromhex("2a811ccf5501822d"))


def privkey_pem(da, pub):
    ec = enc_seq(enc_int(1), tlv(0x04, da.to_bytes(32, "big")),
                 tlv(0xA0, SM2_OID_DER), tlv(0xA1, tlv(0x03, b"\x00" + pub_bytes(pub))))
    return "-----BEGIN EC PRIVATE KEY-----\n" + base64.encodebytes(ec).decode() + "-----END EC PRIVATE KEY-----\n"


def openssl_interop(fixtures, dotnet_root, published, work, check):
    exe = find_openssl()
    if not exe:
        return {"available": False, "reason": "openssl not found"}
    ossl = work / "openssl"
    ossl.mkdir()

    def o(args):
        return subprocess.run([exe, *args], cwd=ossl, capture_output=True, text=True, encoding="utf-8")

    if o(["version"]).returncode != 0:
        return {"available": False, "reason": "openssl version probe failed"}
    probe = o(["ecparam", "-name", "SM2", "-genkey", "-noout", "-out", "probe.pem"])
    if probe.returncode != 0:
        return {"available": False, "reason": "openssl lacks SM2 curve support", "detail": probe.stderr.strip()}
    res = {"available": True, "version": o(["version"]).stdout.strip()}

    # OpenSSL SM3 == Python SM3.
    (ossl / "h.txt").write_bytes(b"abc")
    hs = o(["dgst", "-sm3", "h.txt"]).stdout.strip().split("=")[-1].strip()
    res["opensslSm3Match"] = hs == sm3(b"abc").hex()
    check("openssl.sm3_match", res["opensslSm3Match"])

    # Direction A: the C# fixed-k signature over SM3(original) must verify under OpenSSL with the synthetic key.
    (ossl / "original.bin").write_bytes(ORIGINAL)
    (ossl / "cert.der").write_bytes(fixtures["cert"])
    ra = run_cli(dotnet_root, published, ["sign-signed-data", "original.bin", PRIV_HEX, "cert.der", "a.der", f"--k={K_HEX}"], ossl)
    repa = json.loads(ra.stdout) if ra.returncode == 0 else {}
    check("openssl.csharp_fixedk_exit", ra.returncode == 0, ra.stderr)
    res["csharpFixedKByteMatch"] = repa.get("Der") == hx(fixtures["primary"])
    check("openssl.csharp_fixedk_bytematch", res["csharpFixedKByteMatch"])
    attached = bytes.fromhex(repa["AttachedContent"])
    sig = bytes.fromhex(repa["EncryptedDigestHex"])
    (ossl / "std.pem").write_text(privkey_pem(SIGN_DA, SIGN_PUB))
    (ossl / "attached.bin").write_bytes(attached)
    (ossl / "sig.der").write_bytes(sig)
    va = o(["pkeyutl", "-verify", "-inkey", "std.pem", "-rawin", "-in", "attached.bin", "-sigfile", "sig.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    res["opensslVerifiesCsharpFixedKSignature"] = va.returncode == 0
    check("openssl.openssl_verifies_csharp_fixedk", res["opensslVerifiesCsharpFixedKSignature"], va.stderr)
    # Independent Python also verifies the C#-produced signature.
    rr, rs = parse_sig_der(sig)
    res["pythonVerifiesCsharpSignature"] = sm2_verify(SIGN_PUB, attached, rr, rs, UID)
    check("openssl.python_verifies_csharp_signature", res["pythonVerifiesCsharpSignature"])

    # Direction B: a freshly generated OpenSSL SM2 key -> feed its private scalar to the C# signer ->
    # OpenSSL must verify the C#-produced signature, and the C# verifier must accept the envelope.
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
    res["opensslKeygenPythonDerivationMatch"] = pub_bytes(pub2) == bytes.fromhex(pub_hex)
    check("openssl.keygen_python_derivation_match", res["opensslKeygenPythonDerivationMatch"])
    cert2 = make_cert(pub2, SERIAL, "Test CA", "SM2 Interop Signer")
    (ossl / "cert2.der").write_bytes(cert2)
    digest = sm3(ORIGINAL)
    (ossl / "digest.bin").write_bytes(digest)
    rb = run_cli(dotnet_root, published, ["sign-signed-data", "original.bin", priv_hex, "cert2.der", "b.der"], ossl)
    repb = json.loads(rb.stdout) if rb.returncode == 0 else {}
    check("openssl.csharp_opensslkey_exit", rb.returncode == 0, rb.stderr)
    res["csharpOpensslKeySelfVerified"] = repb.get("Verified") is True
    check("openssl.csharp_opensslkey_self_verified", res["csharpOpensslKeySelfVerified"])
    sigb = bytes.fromhex(repb["EncryptedDigestHex"])
    (ossl / "sigb.der").write_bytes(sigb)
    vb = o(["pkeyutl", "-verify", "-inkey", "gen.pem", "-rawin", "-in", "digest.bin", "-sigfile", "sigb.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    res["opensslVerifiesCsharpOpensslKeySignature"] = vb.returncode == 0
    check("openssl.openssl_verifies_csharp_opensslkey", res["opensslVerifiesCsharpOpensslKeySignature"], vb.stderr)
    # The C# verification container must also accept the envelope built around the OpenSSL key.
    vb2 = run_cli(dotnet_root, published, ["verify-signed-data", "original.bin", "b.der"], ossl)
    repv = json.loads(vb2.stdout) if vb2.returncode == 0 else {}
    res["cliVerifiesCsharpOpensslKeyEnvelope"] = vb2.returncode == 0 and repv.get("Result") is True
    check("openssl.cli_verifies_csharp_opensslkey_envelope", res["cliVerifiesCsharpOpensslKeyEnvelope"], vb2.stderr or repv.get("Hit"))
    # OpenSSL asn1parse well-formedness of the produced container and certificate.
    ap = o(["asn1parse", "-inform", "DER", "-in", "b.der"])
    res["producedDerWellFormed"] = ap.returncode == 0 and "SEQUENCE" in ap.stdout
    check("openssl.produced_der_wellformed", res["producedDerWellFormed"])
    res["certBytes"] = len(cert2)
    return res


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument("--published", type=Path)
    ap.add_argument("--work-dir", type=Path)
    ap.add_argument("--dotnet-root", type=Path)
    ap.add_argument("--emit-samples", action="store_true")
    a = ap.parse_args()
    repo = Path(__file__).resolve().parents[1]
    fixtures = make_fixtures()
    if a.emit_samples:
        emit_samples(fixtures)
        return
    if not (a.published and a.work_dir and a.dotnet_root):
        ap.error("--published, --work-dir and --dotnet-root are required (or --emit-samples)")
    a.published = a.published.resolve()
    a.dotnet_root = a.dotnet_root.resolve()
    work = a.work_dir.resolve()
    work.mkdir(parents=True, exist_ok=False)
    checks = []

    def check(name, ok, detail=""):
        checks.append({"name": name, "passed": bool(ok), "detail": detail})
        print(("PASS " if ok else "FAIL ") + name + ("" if ok else " :: " + str(detail)))

    # Prepare common inputs.
    (work / "original.bin").write_bytes(ORIGINAL)
    (work / "cert.der").write_bytes(fixtures["cert"])

    def sign(argv, label):
        r = run_cli(a.dotnet_root, a.published, ["sign-signed-data", *argv], work)
        rep = json.loads(r.stdout) if r.stdout.strip().startswith("{") else {}
        return rep, r

    # 1. Fixed-k production: the CLI must reproduce the independently built envelope byte-for-byte.
    rep, r = sign(["original.bin", PRIV_HEX, "cert.der", "fixed.der", f"--k={K_HEX}"], "fixed")
    check("fixed.exit", r.returncode == 0, r.stderr)
    if rep:
        check("fixed.kind", rep["Kind"] == "SignedDataSign")
        check("fixed.bytematch", rep["Der"] == hx(fixtures["primary"]), rep.get("DerSha256"))
        check("fixed.derbytes", rep["DerBytes"] == len(fixtures["primary"]))
        check("fixed.dersha", rep["DerSha256"] == sha(fixtures["primary"]))
        check("fixed.verified", rep["Verified"] is True)
        check("fixed.hit", rep["Hit"] == "")
        check("fixed.fixedk", rep["FixedK"] is True)
        check("fixed.not_base64", rep["EnableFileHashBase64"] is False)
        check("fixed.isgm", rep["IsGmOid"] is True)
        check("fixed.contenttype", rep["ContentType"] == GM_SIGNED)
        check("fixed.expected_digest", rep["ExpectedDigest"] == hx(fixtures["digest"]))
        check("fixed.attached", rep["AttachedContent"] == hx(fixtures["digest"]))
        check("fixed.encrypted_digest", rep["EncryptedDigestHex"] == hx(fixtures["sig"]))
        check("fixed.signer_count", rep["SignerCount"] == 1)
        check("fixed.cert_count", rep["CertificateCount"] == 1)
        check("fixed.issuer", rep["Issuer"] == fixtures["issuer_dn"])
        check("fixed.serial", rep["SerialNumber"] == hx(fixtures["serial"]))
        check("fixed.trust_not_verified", rep["CertificateTrustStatus"] == "NOT_VERIFIED")
        check("fixed.original_sha", rep["OriginalSha256"] == sha(ORIGINAL))
        check("fixed.cert_sha", rep["CertificateSha256"] == sha(fixtures["cert"]))
    # The written output file equals the independent envelope, and verify-signed-data accepts it.
    check("fixed.output_file_matches", (work / "fixed.der").read_bytes() == fixtures["primary"])
    vr = run_cli(a.dotnet_root, a.published, ["verify-signed-data", "original.bin", "fixed.der"], work)
    vrep = json.loads(vr.stdout) if vr.returncode == 0 else {}
    check("fixed.verifier_accepts", vr.returncode == 0 and vrep.get("Result") is True, vr.stderr)
    check("fixed.verifier_content_matches", vrep.get("ContentMatchesDigest") is True)
    check("fixed.verifier_sig_valid", vrep.get("Signers", [{}])[0].get("SignatureValid") is True)
    # Independent Python verifies the signature over the attached digest.
    rr, rs = parse_sig_der(fixtures["sig"])
    check("fixed.python_independent_verify", sm2_verify(cert_pubkey(fixtures["cert"]), fixtures["digest"], rr, rs, UID))

    # 2. Base64-digest compatible variant.
    repb, rb = sign(["original.bin", PRIV_HEX, "cert.der", "b64.der", "--base64", f"--k={K_HEX}"], "base64")
    check("base64.exit", rb.returncode == 0, rb.stderr)
    if repb:
        check("base64.bytematch", repb["Der"] == hx(fixtures["base64"]))
        check("base64.verified", repb["Verified"] is True)
        check("base64.flag", repb["EnableFileHashBase64"] is True)
        check("base64.attached", repb["AttachedContent"] == hx(fixtures["b64text"]))
    vrb = run_cli(a.dotnet_root, a.published, ["verify-signed-data", "original.bin", "b64.der"], work)
    vrepb = json.loads(vrb.stdout) if vrb.returncode == 0 else {}
    check("base64.verifier_accepts", vrb.returncode == 0 and vrepb.get("Result") is True, vrb.stderr)
    check("base64.verifier_is_base64", vrepb.get("ContentIsBase64Digest") is True)
    check("base64.verifier_not_raw", vrepb.get("ContentMatchesDigest") is False)

    # 3. Random-nonce production self-verifies (and differs from the fixed-k envelope).
    repr_, rr_ = sign(["original.bin", PRIV_HEX, "cert.der", "rand.der"], "random")
    check("random.exit", rr_.returncode == 0, rr_.stderr)
    check("random.verified", repr_.get("Verified") is True)
    check("random.fixedk_false", repr_.get("FixedK") is False)
    check("random.differs_from_fixed", repr_.get("Der") != hx(fixtures["primary"]))
    vrr = run_cli(a.dotnet_root, a.published, ["verify-signed-data", "original.bin", "rand.der"], work)
    check("random.verifier_accepts", vrr.returncode == 0, vrr.stderr)

    # 4. Committed samples re-derive exactly and the CLI accepts them.
    sd = repo / "samples/documents/signed-data-sign"
    s_original = (sd / "sign-original.bin").read_bytes()
    s_cert = (sd / "sign-cert.der").read_bytes()
    s_primary = (sd / "sign-signed-data.der").read_bytes()
    s_base64 = (sd / "sign-signed-data-base64.der").read_bytes()
    s_model = json.loads((sd / "signed-data-sign-kat.json").read_text(encoding="utf-8"))
    check("sample.original_matches", s_original == ORIGINAL)
    check("sample.cert_matches", s_cert == fixtures["cert"])
    check("sample.primary_matches", s_primary == fixtures["primary"])
    check("sample.base64_matches", s_base64 == fixtures["base64"])
    check("sample.model_primary_sha", s_model["Primary"]["DerSha256"] == sha(s_primary))
    check("sample.model_base64_sha", s_model["Base64"]["DerSha256"] == sha(s_base64))
    check("sample.model_digest", s_model["ExpectedDigest"] == hx(fixtures["digest"]))
    check("sample.model_pubkey", s_model["PublicKey"] == hx(pub_bytes(SIGN_PUB)))
    check("sample.model_trust", s_model["CertificateTrustStatus"] == "NOT_VERIFIED")
    reps, rs_ = sign([str(sd / "sign-original.bin"), PRIV_HEX, str(sd / "sign-cert.der"), "sample-out.der", f"--k={K_HEX}"], "sample")
    check("sample.cli_bytematch", reps.get("Der") == hx(s_primary))

    # 5. OpenSSL interop (second independent implementation): C# signature verified by OpenSSL.
    interop = openssl_interop(fixtures, a.dotnet_root, a.published, work, check)

    # 6. Refusal / failure probes.
    refusals = []

    def refuse(argv, label, want_verified=None):
        r = run_cli(a.dotnet_root, a.published, ["sign-signed-data", *argv], work)
        rep = json.loads(r.stdout) if r.stdout.strip().startswith("{") else {}
        refused = r.returncode != 0
        ok = refused and (want_verified is None or rep.get("Verified") is want_verified)
        refusals.append({"label": label, "exit": r.returncode, "verified": rep.get("Verified"), "refused": ok})
        check(f"refuse.{label}", ok, f"exit={r.returncode} {r.stderr.strip()[:160]}")

    refuse(["original.bin", "00", "cert.der"], "short_private_key")
    refuse(["original.bin", "00" * 32, "cert.der"], "zero_private_scalar")
    refuse(["original.bin", "zz" * 32, "cert.der"], "invalid_private_hex")
    refuse(["original.bin", PRIV_HEX, "cert.der", f"--k={'00' * 32}"], "zero_nonce")
    refuse(["original.bin", PRIV_HEX, "cert.der", f"--k={format(N, '064x')}"], "nonce_equals_n")
    refuse(["original.bin", PRIV_HEX, "cert.der", "--k=00"], "short_nonce")
    # Oversized original (> 1 MiB).
    (work / "big.bin").write_bytes(b"\x00" * (1024 * 1024 + 1))
    refuse(["big.bin", PRIV_HEX, "cert.der"], "oversized_original")
    # Malformed / empty certificate.
    (work / "bad-cert.der").write_bytes(bytes.fromhex("3000"))
    refuse(["original.bin", PRIV_HEX, "bad-cert.der"], "malformed_certificate")
    (work / "empty-cert.der").write_bytes(b"")
    refuse(["original.bin", PRIV_HEX, "empty-cert.der"], "empty_certificate")
    # Mismatched key/certificate: structurally valid envelope, but verification fails (Verified=false, exit 1).
    other_cert = make_cert(derive_public(SIGN_DA + 1), SERIAL, "Test CA", "SM2 Signer")
    (work / "other-cert.der").write_bytes(other_cert)
    refuse(["original.bin", PRIV_HEX, "other-cert.der", "mismatch.der"], "mismatched_key_certificate", want_verified=False)
    # Wrong argc (missing certificate).
    refuse(["original.bin", PRIV_HEX], "wrong_argc")
    # Pre-existing output file is refused (FileMode.CreateNew).
    (work / "exists.der").write_bytes(b"")
    refuse(["original.bin", PRIV_HEX, "cert.der", "exists.der", f"--k={K_HEX}"], "output_exists")

    passed = all(c["passed"] for c in checks)
    report = {
        "passed": passed, "checks": len(checks), "results": checks, "refusals": refusals, "openssl": interop,
        "independent": {"sm3Abc": sm3(b"abc").hex(), "expectedDigest": hx(fixtures["digest"]),
                        "publicKey": hx(pub_bytes(SIGN_PUB)), "primaryDerSha256": sha(fixtures["primary"]),
                        "base64DerSha256": sha(fixtures["base64"]), "certSha256": sha(fixtures["cert"])},
        "scope": "Independent pure-Python GB/T 35275 SignedData signature production container: SM3+SM2+DER re-derived from the spec produce the envelope the published sign-signed-data CLI must reproduce byte-for-byte (fixed nonce) and verify-signed-data must accept; independent Python verify; OpenSSL verifies the C#-produced signature for both a fixed synthetic key and a freshly generated OpenSSL SM2 key fed to the C# signer; Base64 variant; random-nonce self-verify; refusal probes. Real signature over synthetic content with a caller-supplied synthetic private scalar, certificate trust NOT_VERIFIED, no real private key/certificate/SignedValue.",
    }
    (work / "acceptance-signed-data-sign.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\n{sum(c['passed'] for c in checks)}/{len(checks)} checks passed; report sha256={sha((work / 'acceptance-signed-data-sign.json').read_bytes())}")
    sys.exit(0 if passed else 1)


if __name__ == "__main__":
    main()