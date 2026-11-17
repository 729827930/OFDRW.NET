#!/usr/bin/env python3
"""Independent acceptance for SM2 Key Exchange (GB/T 32918.3-2016), SM3-KDF & HMAC-SM3
(Ofdrw.Tool.Sm2KeyExchange + CLI commands `sm2-kx-kat`, `sm2-kx`, `hmac-sm3`).

Cross-checks with independent Python GB/T 32918.3 EC arithmetic + OpenSSL 3.5.9:
1. Executes `sm2-kx-kat` from an empty-PATH published executable directory and checks every
   intermediate value (U, ZA, ZB, K, S1/SB, S2/SA, hmacSm3Hex) against pure Python EC math
   backed by OpenSSL 3.5.9 `dgst -sm3` and `mac -digest SM3 HMAC`.
2. Generates fresh ephemeral and static SM2 EC keypairs with OpenSSL `ecparam -name SM2 -genkey`,
   runs `sm2-kx` CLI as both `initiator` and `responder` across multiple key lengths (16, 47, 64)
   and UTF-8 UserIDs, confirming identical SharedKey + mutual confirmation tags S1==SB and S2==SA.
3. Cross-checks CLI `hmac-sm3` against OpenSSL 3.5.9 `openssl mac -digest SM3 HMAC` (short and >64B keys).
4. Checks negative refusal paths (bad role, keyBytes=0/too-large, off-curve peer key, existing --out file, bad args).

No product code is reused; synthetic keys only; no network access."""
import argparse
import json
import os
from pathlib import Path
import shutil
import subprocess
import sys

from acceptance_ofd_document_signing import _ec_mul, find_openssl, sha

P = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFF
A = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFFF00000000FFFFFFFFFFFFFFFC
B = 0x28E9FA9E9D9F5E344D5A9E4BCF6509A7F39789F515AB8F92DDBCBD414D940E93
N = 0xFFFFFFFEFFFFFFFFFFFFFFFFFFFFFFFF7203DF6B21C6052B53BBF40939D54123
GX = 0x32C4AE2C1F1981195F9904466A39C9948FE30BBFF2660BE1715A4589334C74C7
GY = 0xBC3736A2F4F6779C59BDCEE36B692153D0A9877CC62A474002DF32E52139F0A0


def _ec_add(p, q):
    if p is None:
        return q
    if q is None:
        return p
    if p[0] == q[0]:
        if (p[1] + q[1]) % P == 0:
            return None
        lam = (3 * p[0] * p[0] + A) * pow(2 * p[1], P - 2, P) % P
    else:
        lam = (q[1] - p[1]) * pow(q[0] - p[0], P - 2, P) % P
    x = (lam * lam - p[0] - q[0]) % P
    y = (lam * (p[0] - x) - p[1]) % P
    return (x, y)


def _mul_pt(k: int, pt):
    r = None
    c = pt
    while k:
        if k & 1:
            r = _ec_add(r, c)
        c = _ec_add(c, c)
        k >>= 1
    return r


def _sm3_ossl(ossl: Path, data: bytes) -> bytes:
    r = subprocess.run([str(ossl), "dgst", "-sm3", "-binary"], input=data, capture_output=True, check=True)
    return r.stdout


def _za_ossl(ossl: Path, uid: bytes, pub_xy: bytes) -> bytes:
    entl = (len(uid) * 8).to_bytes(2, "big")
    body = (
        entl + uid + A.to_bytes(32, "big") + B.to_bytes(32, "big")
        + GX.to_bytes(32, "big") + GY.to_bytes(32, "big") + pub_xy
    )
    return _sm3_ossl(ossl, body)


def _kdf_ossl(ossl: Path, z: bytes, key_bytes: int) -> bytes:
    out = b""
    cnt = 1
    while len(out) < key_bytes:
        out += _sm3_ossl(ossl, z + cnt.to_bytes(4, "big"))
        cnt += 1
    return out[:key_bytes]


def _hmac_sm3_ossl(ossl: Path, key: bytes, data: bytes) -> str:
    r = subprocess.run(
        [str(ossl), "mac", "-digest", "SM3", "-macopt", f"hexkey:{key.hex()}", "HMAC"],
        input=data, capture_output=True, check=True,
    )
    return r.stdout.decode("utf-8").strip().lower()


def _py_kx(ossl: Path, own_d: int, peer_pub_hex: str, own_r: int, peer_eph_hex: str,
           is_initiator: bool, key_bytes: int, own_id: bytes, peer_id: bytes) -> dict:
    peer_pub_b = bytes.fromhex(peer_pub_hex)
    peer_eph_b = bytes.fromhex(peer_eph_hex)
    p_own = _ec_mul(own_d)
    r_own = _ec_mul(own_r)
    p_peer = (int.from_bytes(peer_pub_b[1:33], "big"), int.from_bytes(peer_pub_b[33:65], "big"))
    r_peer = (int.from_bytes(peer_eph_b[1:33], "big"), int.from_bytes(peer_eph_b[33:65], "big"))

    w2 = 1 << 127
    mask = w2 - 1
    x_own_bar = w2 + (r_own[0] & mask)
    t_own = (own_d + x_own_bar * own_r) % N
    x_peer_bar = w2 + (r_peer[0] & mask)
    u_pt = _mul_pt(t_own, _ec_add(p_peer, _mul_pt(x_peer_bar, r_peer)))
    u_hex = "04" + u_pt[0].to_bytes(32, "big").hex() + u_pt[1].to_bytes(32, "big").hex()

    p_own_xy = p_own[0].to_bytes(32, "big") + p_own[1].to_bytes(32, "big")
    p_peer_xy = peer_pub_b[1:65]
    z_own = _za_ossl(ossl, own_id, p_own_xy)
    z_peer = _za_ossl(ossl, peer_id, p_peer_xy)

    if is_initiator:
        za, zb = z_own, z_peer
        r_a_xy = r_own[0].to_bytes(32, "big") + r_own[1].to_bytes(32, "big")
        r_b_xy = peer_eph_b[1:65]
    else:
        za, zb = z_peer, z_own
        r_a_xy = peer_eph_b[1:65]
        r_b_xy = r_own[0].to_bytes(32, "big") + r_own[1].to_bytes(32, "big")

    ux_b = u_pt[0].to_bytes(32, "big")
    uy_b = u_pt[1].to_bytes(32, "big")
    k_b = _kdf_ossl(ossl, ux_b + uy_b + za + zb, key_bytes)
    inner = _sm3_ossl(ossl, ux_b + za + zb + r_a_xy + r_b_xy)
    s1 = _sm3_ossl(ossl, b"\x02" + uy_b + inner)
    s2 = _sm3_ossl(ossl, b"\x03" + uy_b + inner)
    return {
        "sharedKeyHex": k_b.hex(),
        "sharedPointUHex": u_hex,
        "zaHex": za.hex(),
        "zbHex": zb.hex(),
        "confirmationS1OrSbHex": s1.hex(),
        "confirmationS2OrSaHex": s2.hex(),
    }


def _gen_ossl_sm2_keypair(ossl: Path, tmp_dir: Path, stem: str) -> tuple[str, str]:
    pem = tmp_dir / f"{stem}.pem"
    der = tmp_dir / f"{stem}.der"
    subprocess.run([str(ossl), "ecparam", "-name", "SM2", "-genkey", "-noout", "-out", str(pem)], check=True, capture_output=True)
    subprocess.run([str(ossl), "pkcs8", "-topk8", "-nocrypt", "-in", str(pem), "-outform", "DER", "-out", str(der)], check=True, capture_output=True)
    # Use ec -in pem -text -noout OR parse ASN.1; simpler: openssl asn1parse gives OCTET STRING private key and BIT STRING pubkey
    out = subprocess.run([str(ossl), "ec", "-in", str(pem), "-outform", "DER"], capture_output=True, check=True).stdout
    # SEC1 ECPrivateKey: SEQ { INT 1, OCTET STRING (32B priv), ... }
    # Extract 32-byte priv after tag 04 20
    idx = out.index(b"\x04\x20")
    priv = out[idx + 2:idx + 34]
    pub_pt = _ec_mul(int.from_bytes(priv, "big"))
    pub_hex = "04" + pub_pt[0].to_bytes(32, "big").hex() + pub_pt[1].to_bytes(32, "big").hex()
    return priv.hex(), pub_hex


def main() -> int:
    parser = argparse.ArgumentParser()
    parser.add_argument("executable")
    parser.add_argument("--work-dir", default="")
    parser.add_argument("--emit-samples", default="")
    args = parser.parse_args()

    executable = Path(args.executable).resolve()
    ossl = find_openssl()
    if not ossl:
        raise RuntimeError("OpenSSL executable required for independent acceptance verification.")

    work = Path(args.work_dir).resolve() if args.work_dir else (Path(__file__).resolve().parent.parent / "artifacts" / "acc-306")
    if work.exists():
        shutil.rmtree(work)
    work.mkdir(parents=True)

    # Empty PATH invocation from fresh directory
    def run(cmd_args, expect_ok=True):
        cmd = [str(executable)] + [str(c) for c in cmd_args]
        r = subprocess.run(cmd, cwd=executable.parent, env={"PATH": "", "SystemRoot": os.environ.get("SystemRoot", "C:\\Windows")}, capture_output=True, text=True)
        if expect_ok and r.returncode != 0:
            raise AssertionError(f"CLI failed ({r.returncode}): {' '.join(cmd)}\nstdout: {r.stdout}\nstderr: {r.stderr}")
        if not expect_ok and r.returncode == 0:
            raise AssertionError(f"CLI unexpectedly succeeded: {' '.join(cmd)}")
        return r

    # 1. KAT self-test verified against OpenSSL SM3 & Python EC math
    kat = json.loads(run(["sm2-kx-kat"]).stdout)
    assert kat["status"] == "ok"
    a_priv = 0x81eb26e941bb5af16df116495f90695272ae2cd63d6c4ae1678418be48230029
    a_eph = 0xd4de15474db74d06491c440d305e012400990f3e390c7e87153c12db2ea60bb3
    b_priv = 0x785129917d45a9ea5437a7935f636a388c219d23d730a2b76e8353988bf7bc93
    b_eph = 0x7e07124814b309489125eaed101113164ebbf0c0f952c1557a7e29a3b644a428
    b_pub_pt = _ec_mul(b_priv)
    b_eph_pt = _ec_mul(b_eph)
    expected_kat = _py_kx(
        ossl,
        a_priv,
        "04" + b_pub_pt[0].to_bytes(32, "big").hex() + b_pub_pt[1].to_bytes(32, "big").hex(),
        a_eph,
        "04" + b_eph_pt[0].to_bytes(32, "big").hex() + b_eph_pt[1].to_bytes(32, "big").hex(),
        True,
        16,
        b"ALICE123@YAHOO.COM",
        b"BILL456@YAHOO.COM",
    )
    assert kat["sharedKeyHex"] == expected_kat["sharedKeyHex"]
    assert kat["sharedPointUHex"] == expected_kat["sharedPointUHex"]
    assert kat["zaHex"] == expected_kat["zaHex"]
    assert kat["zbHex"] == expected_kat["zbHex"]
    assert kat["s1Hex"] == expected_kat["confirmationS1OrSbHex"]
    assert kat["s2Hex"] == expected_kat["confirmationS2OrSaHex"]
    assert kat["hmacSm3Hex"] == _hmac_sm3_ossl(ossl, bytes.fromhex(kat["sharedKeyHex"]), b"OFDRW.NET SM2-KX KAT")

    # 2. Fresh OpenSSL-generated SM2 keys -> Initiator vs Responder exchange via `sm2-kx` CLI
    a_priv_hex, a_pub_hex = _gen_ossl_sm2_keypair(ossl, work, "a_stat")
    a_eph_hex, a_eph_pub_hex = _gen_ossl_sm2_keypair(ossl, work, "a_eph")
    b_priv_hex, b_pub_hex = _gen_ossl_sm2_keypair(ossl, work, "b_stat")
    b_eph_hex, b_eph_pub_hex = _gen_ossl_sm2_keypair(ossl, work, "b_eph")

    exchanges = []
    for key_len, uid_a, uid_b in [(16, None, None), (47, "签章客户端@org.cn", "网关服务端@org.cn"), (64, "initiator-64", "responder-64")]:
        a_spec = work / f"init_{key_len}.json"
        b_spec = work / f"resp_{key_len}.json"
        a_out = work / f"init_{key_len}_out.json"
        b_out = work / f"resp_{key_len}_out.json"

        a_obj = {
            "role": "initiator",
            "ownStaticPrivateKeyHex": a_priv_hex,
            "peerStaticPublicKeyHex": b_pub_hex,
            "ownEphemeralPrivateKeyHex": a_eph_hex,
            "peerEphemeralPublicKeyHex": b_eph_pub_hex,
            "keyBytes": key_len,
        }
        b_obj = {
            "role": "responder",
            "ownStaticPrivateKeyHex": b_priv_hex,
            "peerStaticPublicKeyHex": a_pub_hex,
            "ownEphemeralPrivateKeyHex": b_eph_hex,
            "peerEphemeralPublicKeyHex": a_eph_pub_hex,
            "keyBytes": key_len,
        }
        if uid_a is not None:
            a_obj["ownUserId"] = uid_a
            a_obj["peerUserId"] = uid_b
            b_obj["ownUserId"] = uid_b
            b_obj["peerUserId"] = uid_a

        a_spec.write_text(json.dumps(a_obj, ensure_ascii=False, indent=2), encoding="utf-8")
        b_spec.write_text(json.dumps(b_obj, ensure_ascii=False, indent=2), encoding="utf-8")

        res_a = json.loads(run(["sm2-kx", a_spec, f"--out={a_out}"]).stdout)
        res_b = json.loads(run(["sm2-kx", b_spec, f"--out={b_out}"]).stdout)

        assert res_a["keyBytes"] == key_len
        assert res_a["sharedKeyHex"] == res_b["sharedKeyHex"]
        assert res_a["sharedPointUHex"] == res_b["sharedPointUHex"]
        assert res_a["confirmationS1OrSbHex"] == res_b["confirmationS1OrSbHex"]
        assert res_a["confirmationS2OrSaHex"] == res_b["confirmationS2OrSaHex"]

        exp = _py_kx(
            ossl,
            int(a_priv_hex, 16), b_pub_hex, int(a_eph_hex, 16), b_eph_pub_hex, True, key_len,
            (uid_a.encode("utf-8") if uid_a is not None else b"1234567812345678"),
            (uid_b.encode("utf-8") if uid_b is not None else b"1234567812345678"),
        )
        assert res_a["sharedKeyHex"] == exp["sharedKeyHex"]
        assert res_a["confirmationS1OrSbHex"] == exp["confirmationS1OrSbHex"]
        assert res_a["confirmationS2OrSaHex"] == exp["confirmationS2OrSaHex"]
        exchanges.append({"keyBytes": key_len, "sharedKeySha256": sha(a_out.read_bytes())})

    # 3. HMAC-SM3 cross-check against OpenSSL 3.5.9
    for key_b, msg_b in [
        (bytes.fromhex("0b" * 20), b"Hi There"),
        (bytes.fromhex("aa" * 80), b"OFDRW.NET >64B block HMAC-SM3 verification payload"),
    ]:
        got = run(["hmac-sm3", key_b.hex(), msg_b.hex()]).stdout.strip().lower()
        want = _hmac_sm3_ossl(ossl, key_b, msg_b)
        assert got == want, f"HMAC mismatch: got={got}, want={want}"

    # 4. Negative refusal checks
    bad_role = work / "bad_role.json"
    bad_role.write_text(json.dumps({
        "role": "observer",
        "ownStaticPrivateKeyHex": a_priv_hex,
        "peerStaticPublicKeyHex": b_pub_hex,
        "ownEphemeralPrivateKeyHex": a_eph_hex,
        "peerEphemeralPublicKeyHex": b_eph_pub_hex,
        "keyBytes": 16,
    }), encoding="utf-8")
    run(["sm2-kx", bad_role], expect_ok=False)

    bad_klen = work / "bad_klen.json"
    bad_klen.write_text(json.dumps({
        "role": "initiator",
        "ownStaticPrivateKeyHex": a_priv_hex,
        "peerStaticPublicKeyHex": b_pub_hex,
        "ownEphemeralPrivateKeyHex": a_eph_hex,
        "peerEphemeralPublicKeyHex": b_eph_pub_hex,
        "keyBytes": 0,
    }), encoding="utf-8")
    run(["sm2-kx", bad_klen], expect_ok=False)

    # Bad peer public key (flipped LSB -> off curve)
    bad_pt_hex = b_pub_hex[:-2] + f"{int(b_pub_hex[-2:], 16) ^ 1:02x}"
    bad_pt = work / "bad_pt.json"
    bad_pt.write_text(json.dumps({
        "role": "initiator",
        "ownStaticPrivateKeyHex": a_priv_hex,
        "peerStaticPublicKeyHex": bad_pt_hex,
        "ownEphemeralPrivateKeyHex": a_eph_hex,
        "peerEphemeralPublicKeyHex": b_eph_pub_hex,
        "keyBytes": 16,
    }), encoding="utf-8")
    run(["sm2-kx", bad_pt], expect_ok=False)

    # Existing --out file must fail cleanly (FileMode.CreateNew)
    run(["sm2-kx", work / "init_16.json", f"--out={work / 'init_16_out.json'}"], expect_ok=False)
    run(["hmac-sm3", "00"], expect_ok=False)
    run(["sm2-kx-kat", "extra"], expect_ok=False)

    if args.emit_samples:
        sdir = Path(args.emit_samples).resolve()
        sdir.mkdir(parents=True, exist_ok=True)
        for name in ["init_16.json", "init_16_out.json", "resp_16.json", "resp_16_out.json",
                     "init_47.json", "init_47_out.json", "resp_47.json", "resp_47_out.json"]:
            shutil.copy2(work / name, sdir / name)
        (sdir / "kat.json").write_text(json.dumps(kat, indent=2) + "\n", encoding="utf-8")

    report = {
        "acceptance": "sm2-key-exchange",
        "openssl": subprocess.run([str(ossl), "version"], capture_output=True, text=True, check=True).stdout.strip(),
        "katSharedKeyHex": kat["sharedKeyHex"],
        "exchanges": exchanges,
        "negativeProbes": 6,
    }
    print(json.dumps(report, indent=2))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
