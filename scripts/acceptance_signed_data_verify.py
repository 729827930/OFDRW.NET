#!/usr/bin/env python3
"""Independent GB/T 35275 SignedData *verification container* acceptance.

A pure-Python SM3 (GB/T 32905) + SM2 (GB/T 32918) implementation and DER encoder/walker,
re-derived from the specification (NOT from the C# implementation), independently builds a
GM/T 35275 SignedData whose attached content is SM3(original) and whose encryptedDigest is a
real SM2-with-SM3 signature over that content, then requires the published `verify-signed-data`
CLI to accept it. The same fixture is verified independently in pure Python and (when OpenSSL
3.x with SM2/SM3 is available) a freshly generated OpenSSL SM2 key + self-signed certificate +
OpenSSL signature must ALSO be accepted by the C# verifier, with OpenSSL itself confirming the
primitive. The Base64-digest compatible variant, a multi-signer container, and refusal probes
(wrong original, tampered/malformed signature, missing certificate, attributes, detached,
non-GM, non-SM2 algorithm, budgets) are exercised. This is signature/digest CONSISTENCY only:
no certificate chain/trust/CRL/OCSP or validity-time check, no private key of any real party,
no real SignedValue or certificate. Synthetic fixtures only. Certificate trust NOT_VERIFIED.
"""
import argparse, base64, hashlib, json, os, shutil, subprocess, sys
from pathlib import Path

GM_SIGNED = "1.2.156.10197.6.1.4.2.2"
GM_DATA = "1.2.156.10197.6.1.4.2.1"
PKCS7_SIGNED = "1.2.840.113549.1.7.2"
SM3_OID = "1.2.156.10197.1.401"
SM2SIGN = "1.2.156.10197.1.301.1"
SM2_WITH_SM3 = "1.2.156.10197.1.501"
ID_EC_PUBLICKEY = "1.2.840.10045.2.1"
SM2_CURVE = "1.2.156.10197.1.301"
RSA_ENCRYPTION = "1.2.840.113549.1.1.1"
SHA256 = "2.16.840.1.101.3.4.2.1"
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


def enc_int_bytes(magnitude):
    start = 0
    while start < len(magnitude) - 1 and magnitude[start] == 0:
        start += 1
    m = magnitude[start:]
    if m[0] & 0x80:
        m = b"\x00" + m
    return tlv(0x02, m)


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


def signer_info(issuer_enc, serial_enc, signature, digest_alg=SM3_OID, enc_alg=SM2SIGN, auth_attrs=None):
    fields = [enc_int(1), enc_seq(issuer_enc, serial_enc), enc_seq(enc_oid(digest_alg))]
    if auth_attrs is not None:
        fields.append(enc_implicit_set(0, auth_attrs))
    fields.append(enc_seq(enc_oid(enc_alg)))
    fields.append(enc_octet(signature))
    return enc_seq(*fields)


def build_signed_data(content, signers, certs, outer_oid=GM_SIGNED, attached=True):
    da = enc_set(enc_seq(enc_oid(SM3_OID)))
    inner = enc_seq(enc_oid(GM_DATA), enc_explicit(0, enc_octet(content))) if attached else enc_seq(enc_oid(GM_DATA))
    parts = [enc_int(1), da, inner, enc_implicit_set(0, *certs)]
    parts.append(enc_set(*signers))
    return enc_seq(enc_oid(outer_oid), enc_explicit(0, enc_seq(*parts)))


# Fixed synthetic key for the deterministic committed sample (NOT a real key).
VERIFY_DA = 0x0123456789ABCDEFFEDCBA98765432100123456789ABCDEFFEDCBA9876543210 % (N - 1) + 1
VERIFY_K = 0x0FEDCBA98765432100123456789ABCDEFFEDCBA98765432100123456789ABCDEF % (N - 1) + 1
VERIFY_PUB = derive_public(VERIFY_DA)
ORIGINAL = "GB/T 35275 verification container synthetic original".encode("utf-8")
SERIAL = bytes.fromhex("0102030405")


def make_fixtures():
    digest = sm3(ORIGINAL)
    cert = make_cert(VERIFY_PUB, SERIAL, "Test CA", "SM2 Signer")
    ie, se, dn, sn = cert_issuer_serial(cert)
    r, s = sm2_sign(VERIFY_DA, digest, UID, VERIFY_K)
    sig = sig_der(r, s)
    primary = build_signed_data(digest, [signer_info(ie, se, sig)], [cert])
    # Base64-digest compatible variant: attached content (and signed message) is the Base64 TEXT.
    b64text = base64.b64encode(digest)
    rb, sb = sm2_sign(VERIFY_DA, b64text, UID, VERIFY_K)
    base64_der = build_signed_data(b64text, [signer_info(ie, se, sig_der(rb, sb))], [cert])
    # Multi-signer: two certificates (distinct serials), both signing the same digest.
    serial2 = bytes.fromhex("090909")
    cert2 = make_cert(VERIFY_PUB, serial2, "Test CA", "SM2 Signer B")
    ie2, se2, _, _ = cert_issuer_serial(cert2)
    multi = build_signed_data(digest, [signer_info(ie, se, sig), signer_info(ie2, se2, sig)], [cert, cert2])
    return {
        "digest": digest, "cert": cert, "sig": sig, "primary": primary, "issuer_dn": dn, "serial": sn,
        "b64text": b64text, "base64": base64_der, "multi": multi, "cert2": cert2,
    }


def cli_env(dotnet_root):
    return dict(os.environ, DOTNET_ROOT=str(dotnet_root), DOTNET_MULTILEVEL_LOOKUP="0",
                DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_CLI_TELEMETRY_OPTOUT="1")


def run_cli(dotnet_root, published, argv, work):
    exe = dotnet_root / ("dotnet.exe" if os.name == "nt" else "dotnet")
    return subprocess.run([str(exe), str(published / "Ofdrw.Cli.dll"), *argv],
                          capture_output=True, text=True, encoding="utf-8", env=cli_env(dotnet_root), cwd=str(work))


def emit_samples(fixtures):
    out = Path(__file__).resolve().parents[1] / "samples/documents/signed-data-verify"
    out.mkdir(parents=True, exist_ok=True)
    (out / "verify-original.bin").write_bytes(ORIGINAL)
    (out / "verify-cert.der").write_bytes(fixtures["cert"])
    (out / "verify-signed-data.der").write_bytes(fixtures["primary"])
    (out / "verify-signed-data-base64.der").write_bytes(fixtures["base64"])
    (out / "verify-signed-data-multi.der").write_bytes(fixtures["multi"])
    model = {
        "Kind": "SignedDataVerifyKnownAnswer",
        "Standard": "GB/T 35275-2017 / GM/T 0099-2020 7.2.2 (SignedData verification container)",
        "Note": "Synthetic verification fixtures built independently in pure Python (SM3 + SM2 + DER). verify-signed-data.der attaches SM3(original) and carries a real SM2-with-SM3 signature over that digest; the published verify-signed-data CLI must accept it (Result=true). verify-signed-data-base64.der is the Base64-digest compatible variant; verify-signed-data-multi.der has two signers. The certificate carries a real synthetic SM2 public key but a placeholder certificate signature; trust is NOT_VERIFIED. No real SignedValue/certificate/private key.",
        "OriginalBytes": len(ORIGINAL), "OriginalSha256": sha(ORIGINAL),
        "PublicKey": hx(pub_bytes(VERIFY_PUB)), "ExpectedDigest": hx(fixtures["digest"]),
        "CertificateSha256": sha(fixtures["cert"]),
        "Primary": {"DerBytes": len(fixtures["primary"]), "DerSha256": sha(fixtures["primary"])},
        "Base64": {"DerBytes": len(fixtures["base64"]), "DerSha256": sha(fixtures["base64"])},
        "Multi": {"DerBytes": len(fixtures["multi"]), "DerSha256": sha(fixtures["multi"])},
        "CertificateTrustStatus": "NOT_VERIFIED", "Synthetic": True,
    }
    (out / "signed-data-verify-kat.json").write_text(json.dumps(model, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print("emitted samples to", out)
    for k in ["primary", "base64", "multi"]:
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

    # Generate an SM2 key + self-signed certificate (transient synthetic key, NOT committed).
    g = o(["genpkey", "-algorithm", "SM2", "-out", "sm2.key"])
    assert g.returncode == 0, g.stderr
    req = o(["req", "-x509", "-key", "sm2.key", "-out", "sm2.crt", "-days", "3650",
             "-subj", "/C=CN/O=OFDRW.NET Test/CN=SM2 Interop Signer", "-sm3"])
    assert req.returncode == 0, req.stderr
    der = o(["x509", "-in", "sm2.crt", "-outform", "DER", "-out", "sm2.crt.der"])
    assert der.returncode == 0, der.stderr
    cert_der = (ossl / "sm2.crt.der").read_bytes()
    pub = cert_pubkey(cert_der)
    res["certBytes"] = len(cert_der)

    # OpenSSL signs SM3(original); the C# verifier must accept the resulting GM SignedData.
    digest = sm3(ORIGINAL)
    (ossl / "original.bin").write_bytes(ORIGINAL)
    (ossl / "digest.bin").write_bytes(digest)
    sg = o(["pkeyutl", "-sign", "-inkey", "sm2.key", "-rawin", "-in", "digest.bin", "-out", "sig.der",
            "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    assert sg.returncode == 0, sg.stderr
    sig = (ossl / "sig.der").read_bytes()
    r, s = parse_sig_der(sig)
    # Independent Python verifies the OpenSSL signature over the digest.
    res["pythonVerifiesOpensslSignature"] = sm2_verify(pub, digest, r, s, UID)
    check("openssl.python_verifies_openssl_signature", res["pythonVerifiesOpensslSignature"])
    # OpenSSL itself verifies the primitive.
    v = o(["pkeyutl", "-verify", "-inkey", "sm2.key", "-rawin", "-in", "digest.bin", "-sigfile", "sig.der",
           "-pkeyopt", "digest:sm3", "-pkeyopt", "distid:1234567812345678"])
    res["opensslVerifiesOwnSignature"] = v.returncode == 0
    check("openssl.openssl_verifies_own_signature", res["opensslVerifiesOwnSignature"])
    # Build the GM SignedData around the OpenSSL cert + signature; the C# verifier must accept it.
    ie, se, dn, sn = cert_issuer_serial(cert_der)
    signed_value = build_signed_data(digest, [signer_info(ie, se, sig)], [cert_der])
    sv = ossl / "interop-signed-data.der"
    sv.write_bytes(signed_value)
    rc = run_cli(dotnet_root, published, ["verify-signed-data", str(ossl / "original.bin"), str(sv)], work)
    rep = json.loads(rc.stdout) if rc.returncode == 0 else {}
    res["cliVerifiesOpensslFixture"] = rc.returncode == 0 and rep.get("Result") is True
    check("openssl.cli_verifies_openssl_fixture", res["cliVerifiesOpensslFixture"], rc.stderr or rep.get("Hit"))
    if rep:
        check("openssl.cli_fixture_content_matches", rep.get("ContentMatchesDigest") is True)
        check("openssl.cli_fixture_signer_valid", rep.get("Signers", [{}])[0].get("SignatureValid") is True)
    # OpenSSL asn1parse well-formedness of the interop container and certificate.
    ap = o(["asn1parse", "-inform", "DER", "-in", str(sv)])
    res["interopDerWellFormed"] = ap.returncode == 0 and "SEQUENCE" in ap.stdout
    check("openssl.interop_der_wellformed", res["interopDerWellFormed"])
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

    def verify(original_bytes, signed_value, label, expect):
        op = work / f"{label}-original.bin"
        sp = work / f"{label}-signed.der"
        op.write_bytes(original_bytes)
        sp.write_bytes(signed_value)
        r = run_cli(a.dotnet_root, a.published, ["verify-signed-data", str(op), str(sp)], work)
        rep = json.loads(r.stdout) if r.stdout.strip().startswith("{") else {}
        ok = (r.returncode == 0) if expect else (r.returncode != 0)
        check(f"{label}.exit", ok, f"exit={r.returncode} {r.stderr.strip()[:200]}")
        return rep, r

    # 1. Primary fixture: C# verifier accepts the independently built GM SignedData.
    rep, _ = verify(ORIGINAL, fixtures["primary"], "primary", True)
    if rep:
        check("primary.kind", rep["Kind"] == "SignedDataVerify")
        check("primary.result", rep["Result"] is True)
        check("primary.hit", rep["Hit"] == "")
        check("primary.isgm", rep["IsGmOid"] is True)
        check("primary.contenttype", rep["ContentType"] == GM_SIGNED)
        check("primary.content_matches", rep["ContentMatchesDigest"] is True)
        check("primary.not_base64", rep["ContentIsBase64Digest"] is False)
        check("primary.expected_digest", rep["ExpectedDigest"] == hx(fixtures["digest"]))
        check("primary.attached_content", rep["AttachedContent"] == hx(fixtures["digest"]))
        check("primary.signer_count", rep["SignerCount"] == 1)
        check("primary.trust_not_verified", rep["CertificateTrustStatus"] == "NOT_VERIFIED")
        s0 = rep["Signers"][0]
        check("primary.cert_found", s0["CertificateFound"] is True)
        check("primary.sig_valid", s0["SignatureValid"] is True)
        check("primary.issuer", s0["Issuer"] == fixtures["issuer_dn"], s0["Issuer"])
        check("primary.serial", s0["SerialNumber"] == hx(fixtures["serial"]))
        check("primary.subject", s0["CertificateSubject"] == "CN=SM2 Signer")
    # Independent Python verification of the same fixture.
    r, s = parse_sig_der(fixtures["sig"])
    check("primary.python_independent_verify", sm2_verify(cert_pubkey(fixtures["cert"]), fixtures["digest"], r, s, UID))

    # 2. Base64-digest compatible variant.
    repb, _ = verify(ORIGINAL, fixtures["base64"], "base64", True)
    if repb:
        check("base64.result", repb["Result"] is True)
        check("base64.content_not_raw", repb["ContentMatchesDigest"] is False)
        check("base64.is_base64", repb["ContentIsBase64Digest"] is True)
        check("base64.attached", repb["AttachedContent"] == hx(fixtures["b64text"]))
        check("base64.sig_valid", repb["Signers"][0]["SignatureValid"] is True)

    # 3. Multi-signer container.
    repm, _ = verify(ORIGINAL, fixtures["multi"], "multi", True)
    if repm:
        check("multi.result", repm["Result"] is True)
        check("multi.signer_count", repm["SignerCount"] == 2)
        check("multi.both_valid", all(x["SignatureValid"] for x in repm["Signers"]))
        check("multi.subjects", [x["CertificateSubject"] for x in repm["Signers"]] == ["CN=SM2 Signer", "CN=SM2 Signer B"])

    # 4. Committed samples re-derive exactly and the CLI accepts them.
    sd = repo / "samples/documents/signed-data-verify"
    s_original = (sd / "verify-original.bin").read_bytes()
    s_cert = (sd / "verify-cert.der").read_bytes()
    s_primary = (sd / "verify-signed-data.der").read_bytes()
    s_base64 = (sd / "verify-signed-data-base64.der").read_bytes()
    s_multi = (sd / "verify-signed-data-multi.der").read_bytes()
    s_model = json.loads((sd / "signed-data-verify-kat.json").read_text(encoding="utf-8"))
    check("sample.original_matches", s_original == ORIGINAL)
    check("sample.cert_matches", s_cert == fixtures["cert"])
    check("sample.primary_matches", s_primary == fixtures["primary"])
    check("sample.base64_matches", s_base64 == fixtures["base64"])
    check("sample.multi_matches", s_multi == fixtures["multi"])
    check("sample.model_primary_sha", s_model["Primary"]["DerSha256"] == sha(s_primary))
    check("sample.model_base64_sha", s_model["Base64"]["DerSha256"] == sha(s_base64))
    check("sample.model_multi_sha", s_model["Multi"]["DerSha256"] == sha(s_multi))
    check("sample.model_digest", s_model["ExpectedDigest"] == hx(fixtures["digest"]))
    check("sample.model_pubkey", s_model["PublicKey"] == hx(pub_bytes(VERIFY_PUB)))
    reps, _ = verify(s_original, s_primary, "sample_primary", True)
    check("sample.cli_accepts_primary", reps.get("Result") is True)

    # 5. OpenSSL interop (second independent implementation).
    interop = openssl_interop(fixtures, a.dotnet_root, a.published, work, check)

    # 6. Refusal / failure probes.
    refusals = []

    def fail_probe(original_bytes, signed_value, label, want_hit=None):
        op = work / f"{label}-original.bin"
        sp = work / f"{label}-signed.der"
        op.write_bytes(original_bytes)
        sp.write_bytes(signed_value)
        r = run_cli(a.dotnet_root, a.published, ["verify-signed-data", str(op), str(sp)], work)
        rep = json.loads(r.stdout) if r.stdout.strip().startswith("{") else {}
        # A verification failure exits 1 with Result=false; a structural refusal exits non-zero without JSON.
        refused = r.returncode != 0
        hit_ok = (want_hit is None) or (rep.get("Hit") == want_hit)
        ok = refused and hit_ok
        refusals.append({"label": label, "exit": r.returncode, "result": rep.get("Result"), "hit": rep.get("Hit"), "refused": ok})
        check(f"refuse.{label}", ok, f"exit={r.returncode} hit={rep.get('Hit')}")

    ie, se, _, _ = cert_issuer_serial(fixtures["cert"])
    digest = fixtures["digest"]
    sig = fixtures["sig"]
    # Wrong original -> digest mismatch (Result=false, hit 待签名原文不符).
    fail_probe(b"a different original", fixtures["primary"], "wrong_original", "待签名原文不符")
    # Tampered signature (flip a bit in r) -> Result=false, hit 签名值不一致.
    rr, ss = parse_sig_der(sig)
    tampered = build_signed_data(digest, [signer_info(ie, se, sig_der(rr ^ 1, ss))], [fixtures["cert"]])
    fail_probe(ORIGINAL, tampered, "tampered_signature", "签名值不一致")
    # Malformed signature value (not a SEQUENCE) -> Result=false, hit 签名值不一致.
    malformed = build_signed_data(digest, [signer_info(ie, se, enc_octet(b"\x01\x02\x03"))], [fixtures["cert"]])
    fail_probe(ORIGINAL, malformed, "malformed_signature", "签名值不一致")
    # Missing certificate: signer references a serial no embedded certificate carries.
    missing = build_signed_data(digest, [signer_info(ie, tlv(0x02, bytes.fromhex("0a0b0c")), sig)], [fixtures["cert"]])
    fail_probe(ORIGINAL, missing, "missing_certificate", "没有找到匹配的证书无法验证签名")
    # Authenticated attributes (PKCS#9 variant) -> structural refusal.
    attr = enc_seq(enc_oid("1.2.840.113549.1.9.4"), enc_set(enc_octet(digest)))
    with_attrs = build_signed_data(digest, [signer_info(ie, se, sig, auth_attrs=attr)], [fixtures["cert"]])
    fail_probe(ORIGINAL, with_attrs, "authenticated_attributes")
    # Detached content -> structural refusal.
    detached = build_signed_data(digest, [signer_info(ie, se, sig)], [fixtures["cert"]], attached=False)
    fail_probe(ORIGINAL, detached, "detached_content")
    # Non-GM (PKCS#7) envelope -> structural refusal.
    pkcs7 = build_signed_data(digest, [signer_info(ie, se, sig)], [fixtures["cert"]], outer_oid=PKCS7_SIGNED)
    fail_probe(ORIGINAL, pkcs7, "non_gm_envelope")
    # Non-SM2 digestEncryptionAlgorithm -> structural refusal.
    rsa_alg = build_signed_data(digest, [signer_info(ie, se, sig, enc_alg=RSA_ENCRYPTION)], [fixtures["cert"]])
    fail_probe(ORIGINAL, rsa_alg, "non_sm2_algorithm")
    # Non-SM3 digestAlgorithm -> structural refusal.
    sha_alg = build_signed_data(digest, [signer_info(ie, se, sig, digest_alg=SHA256)], [fixtures["cert"]])
    fail_probe(ORIGINAL, sha_alg, "non_sm3_algorithm")
    # Non-SM2/EC certificate public key algorithm -> structural refusal.
    rsa_cert = make_cert(VERIFY_PUB, SERIAL, "Test CA", "SM2 Signer", spki_alg=RSA_ENCRYPTION)
    ie_r, se_r, _, _ = cert_issuer_serial(rsa_cert)
    rsa_spki = build_signed_data(digest, [signer_info(ie_r, se_r, sig)], [rsa_cert])
    fail_probe(ORIGINAL, rsa_spki, "non_sm2_certificate")
    # Oversized original -> budget refusal.
    fail_probe(b"\x00" * (1024 * 1024 + 1), fixtures["primary"], "oversized_original")
    # Empty signedValue -> refusal.
    fail_probe(ORIGINAL, b"", "empty_signed_value")
    # Wrong argc -> refusal.
    rw = run_cli(a.dotnet_root, a.published, ["verify-signed-data", str(work / "primary-original.bin")], work)
    refusals.append({"label": "wrong_argc", "exit": rw.returncode, "refused": rw.returncode != 0})
    check("refuse.wrong_argc", rw.returncode != 0)

    passed = all(c["passed"] for c in checks)
    report = {
        "passed": passed, "checks": len(checks), "results": checks, "refusals": refusals, "openssl": interop,
        "independent": {"sm3Abc": sm3(b"abc").hex(), "expectedDigest": hx(digest), "publicKey": hx(pub_bytes(VERIFY_PUB)),
                        "primaryDerSha256": sha(fixtures["primary"]), "base64DerSha256": sha(fixtures["base64"]),
                        "multiDerSha256": sha(fixtures["multi"]), "certSha256": sha(fixtures["cert"])},
        "scope": "Independent pure-Python GB/T 35275 SignedData verification container: SM3+SM2+DER re-derived from the spec build a GM SignedData the published verify-signed-data CLI must accept; independent Python verify; OpenSSL SM2 key/cert/signature interop accepted by the C# verifier and confirmed by OpenSSL; Base64 variant; multi-signer; refusal probes. Signature/digest consistency only, certificate trust NOT_VERIFIED, synthetic fixtures, no real private key/SignedValue/certificate.",
    }
    (work / "acceptance-signed-data-verify.json").write_text(json.dumps(report, indent=2, ensure_ascii=False) + "\n", encoding="utf-8")
    print(f"\n{sum(c['passed'] for c in checks)}/{len(checks)} checks passed; report sha256={sha((work / 'acceptance-signed-data-verify.json').read_bytes())}")
    sys.exit(0 if passed else 1)


if __name__ == "__main__":
    main()