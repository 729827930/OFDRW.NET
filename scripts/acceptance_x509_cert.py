#!/usr/bin/env python3
"""Independent acceptance for the bounded read-only X.509 certificate parser: walk the committed
synthetic v3/v1 certificate DER with an independent Python TLV walker, compare every published-CLI
report field (including SHA-256 of opaque public key/signature/parameters/extension bytes), check the
committed model report, cross-check a second independent fixture, and verify malformed/inconsistent/
truncated inputs refuse with exit 1. No product code is reused; no signature or chain is verified."""
import argparse
import base64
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
samples = root / "samples" / "documents" / "x509-cert"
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


def tlv(data, at=0):
    """Independent minimal DER TLV reader: (tag, content, children, start, end)."""
    start = at
    tag = data[at]; at += 1
    first = data[at]; at += 1
    if first < 0x80:
        length = first
    else:
        count = first & 0x7F
        assert count in (1, 2, 3, 4) and data[at] != 0, "long form"
        length = int.from_bytes(data[at:at + count], "big"); at += count
        assert length >= 0x80, "minimal length"
    content = data[at:at + length]
    assert len(content) == length, "truncated"
    children = []
    if tag & 0x20:
        cursor = 0
        while cursor < len(content):
            child = tlv(content, cursor)
            children.append(child)
            cursor = child[4]
    return tag, content, children, start, at + length


def encoded(node):
    """Re-encode a node to its minimal DER TLV (the product walker requires minimal lengths)."""
    tag, content = node[0], node[1]
    n = len(content)
    if n < 0x80:
        lb = bytes([n])
    elif n < 0x100:
        lb = bytes([0x81, n])
    elif n < 0x10000:
        lb = bytes([0x82, n >> 8, n & 0xFF])
    else:
        lb = bytes([0x83, n >> 16, (n >> 8) & 0xFF, n & 0xFF])
    return bytes([tag]) + lb + content


def integer(node):
    assert node[0] == 0x02
    return int.from_bytes(node[1], "big", signed=True)


def oid(node):
    assert node[0] == 0x06
    content = node[1]
    first, at = 0, 0
    while True:
        b = content[at]; at += 1
        first = (first << 7) | (b & 0x7F)
        if not b & 0x80:
            break
    arcs = [str(first // 40 if first < 80 else 2), str(first % 40 if first < 80 else first - 80)]
    while at < len(content):
        arc = 0
        while True:
            b = content[at]; at += 1
            arc = (arc << 7) | (b & 0x7F)
            if not b & 0x80:
                break
        arcs.append(str(arc))
    return ".".join(arcs)


def bit(node):
    assert node[0] == 0x03 and node[1][0] == 0
    return node[1][1:]


def implicit_bit(node):
    assert node[1][0] == 0
    return node[1][1:]


def sha(data):
    return hashlib.sha256(data).hexdigest()


ATTR_NAMES = {"2.5.4.3": "CN", "2.5.4.6": "C", "2.5.4.7": "L", "2.5.4.8": "ST", "2.5.4.10": "O",
              "2.5.4.11": "OU", "2.5.4.5": "serialNumber", "2.5.4.4": "SN", "2.5.4.42": "GN",
              "2.5.4.9": "street", "2.5.4.17": "postalCode", "1.2.840.113549.1.9.1": "emailAddress",
              "0.9.2342.19200300.100.1.25": "DC", "0.9.2342.19200300.100.1.1": "UID"}


def dirstring(node):
    tag, content = node[0], node[1]
    if tag == 0x13:
        return content.decode("ascii"), "PrintableString"
    if tag == 0x0C:
        return content.decode("utf-8"), "UTF8String"
    if tag == 0x16:
        return content.decode("ascii"), "IA5String"
    if tag == 0x1E:
        return content.decode("utf-16-be"), "BMPString"
    raise AssertionError(f"unsupported DirectoryString tag {tag:#x}")


def alg_report(node):
    children = node[2]
    algorithm = oid(children[0])
    if len(children) == 2:
        p = encoded(children[1])
        return {"Algorithm": algorithm, "ParametersPresent": True, "ParametersNull": p == bytes([0x05, 0x00]),
                "ParametersBytes": len(p), "ParametersSha256": sha(p)}
    return {"Algorithm": algorithm, "ParametersPresent": False, "ParametersNull": False,
            "ParametersBytes": 0, "ParametersSha256": None}


def name_report(node):
    out = []
    for rdn in node[2]:
        assert rdn[0] == 0x31
        attrs = []
        for atv in rdn[2]:
            t, v = atv[2]
            ty = oid(t)
            val, vt = dirstring(v)
            attrs.append({"Type": ty, "Name": ATTR_NAMES.get(ty), "Value": val, "ValueType": vt})
        out.append({"Attributes": attrs})
    return out


def time_report(node):
    if node[0] == 0x17:
        return node[1].decode("ascii"), "utcTime"
    if node[0] == 0x18:
        return node[1].decode("ascii"), "generalTime"
    raise AssertionError("bad Time tag")


def ext_report(node):
    assert node[0] == 0xA3 and len(node[2]) == 1
    out = []
    for ext in node[2][0][2]:
        f = ext[2]
        if len(f) == 3:
            out.append({"Oid": oid(f[0]), "Critical": f[1][1] == b"\xff",
                        "ValueBytes": len(f[2][1]), "ValueSha256": sha(f[2][1])})
        else:
            out.append({"Oid": oid(f[0]), "Critical": False,
                        "ValueBytes": len(f[1][1]), "ValueSha256": sha(f[1][1])})
    return out


def cert_fields(node):
    """Independently extract every reported field from an X.509 Certificate TLV node."""
    children = node[2]
    assert len(children) == 3
    tbs, outer_alg, sigval = children
    f = tbs[2]
    idx, version = 0, 1
    if f[0][0] == 0xA0:
        assert len(f[0][2]) == 1
        version = integer(f[0][2][0]) + 1
        idx = 1
    serial = f[idx]; idx += 1
    sig_alg = f[idx]; idx += 1
    issuer = f[idx]; idx += 1
    validity = f[idx]; idx += 1
    subject = f[idx]; idx += 1
    spki = f[idx]; idx += 1
    issuer_uid = subject_uid = None
    extensions = []
    while idx < len(f):
        child = f[idx]; idx += 1
        if child[0] == 0x81:
            issuer_uid = implicit_bit(child)
        elif child[0] == 0x82:
            subject_uid = implicit_bit(child)
        elif child[0] == 0xA3:
            extensions = ext_report(child)
        else:
            raise AssertionError("unexpected TBSCertificate field")
    serial_bytes = serial[1]
    assert serial_bytes[0] & 0x80 == 0, "serial must be non-negative"
    nb, nbk = time_report(validity[2][0])
    na, nak = time_report(validity[2][1])
    spki_alg, spki_key = spki[2]
    assert oid(sig_alg[2][0]) == oid(outer_alg[2][0]), "signature algorithm mismatch"
    return {
        "Kind": "Certificate", "Version": version,
        "SerialNumber": serial_bytes.hex(), "SerialNumberBytes": len(serial_bytes),
        "SignatureAlgorithm": alg_report(outer_alg),
        "Issuer": name_report(issuer),
        "Validity": {"NotBefore": nb, "NotBeforeKind": nbk, "NotAfter": na, "NotAfterKind": nak},
        "Subject": name_report(subject),
        "SubjectPublicKeyInfo": {"Algorithm": alg_report(spki_alg),
                                 "PublicKeyBytes": len(bit(spki_key)), "PublicKeySha256": sha(bit(spki_key))},
        "IssuerUniqueId": None if issuer_uid is None else {"Bytes": len(issuer_uid), "Sha256": sha(issuer_uid)},
        "SubjectUniqueId": None if subject_uid is None else {"Bytes": len(subject_uid), "Sha256": sha(subject_uid)},
        "Extensions": extensions,
        "SignatureValueBytes": len(bit(sigval)), "SignatureValueSha256": sha(bit(sigval)),
        "CryptographicStatus": "NOT_VERIFIED",
    }


# Independent DER builders for a second fixture and malformed probes (not product code).
def w(tag, content):
    n = len(content)
    if n < 0x80:
        return bytes([tag, n]) + content
    if n < 0x100:
        return bytes([tag, 0x81, n]) + content
    return bytes([tag, 0x82, n >> 8, n & 0xFF]) + content


def seq(*c):
    return w(0x30, b"".join(c))


def setof(*c):
    return w(0x31, b"".join(c))


def oid_enc(dotted):
    arcs = [int(x) for x in dotted.split(".")]

    def arc(v):
        g = [v & 0x7F]; v >>= 7
        while v:
            g.insert(0, 0x80 | (v & 0x7F)); v >>= 7
        return bytes(g)

    content = arc(arcs[0] * 40 + arcs[1])
    for a in arcs[2:]:
        content += arc(a)
    return w(0x06, content)


def printable(s):
    return w(0x13, s.encode("ascii"))


def utc(s):
    return w(0x17, s.encode("ascii"))


def gen(s):
    return w(0x18, s.encode("ascii"))


def pint(v):
    b = v.to_bytes((v.bit_length() + 8) // 8 or 1, "big")
    return w(0x02, b)


def bitstr(b):
    return w(0x03, b"\x00" + b)


def octet(b):
    return w(0x04, b)


def p_name(cn="T"):
    return seq(setof(seq(oid_enc("2.5.4.3"), printable(cn))))


def p_validity():
    return seq(utc("260101000000Z"), gen("20360101000000Z"))


def p_spki():
    return seq(seq(oid_enc("1.2.840.10045.2.1"), oid_enc("1.2.156.10197.1.301")), bitstr(b"\x04\x11\x22\x33"))


def p_alg(o="1.2.3", params=None):
    return seq(oid_enc(o)) if params is None else seq(oid_enc(o), params)


def p_tbs(serial, version=2, sig=None, optionals=()):
    f = []
    if version is not None:
        f.append(w(0xA0, pint(version)))
    f += [serial, sig or p_alg(), p_name(), p_validity(), p_name(), p_spki()]
    f += list(optionals)
    return seq(*f)


def p_cert(serial, version=2, outer="1.2.3", sig=None, optionals=()):
    return seq(p_tbs(serial, version, sig, optionals), p_alg(outer), bitstr(b"\x01"))


try:
    v3_der = (samples / "cert-v3.der").read_bytes()
    v3_node = tlv(v3_der)
    assert v3_node[4] == len(v3_der), "trailing v3 bytes"
    expected_v3 = cert_fields(v3_node)
    assert expected_v3["Version"] == 3 and expected_v3["SerialNumber"] == "0102030405"
    assert expected_v3["Issuer"][0]["Attributes"][0]["Value"] == "CN"
    assert expected_v3["Subject"][0]["Attributes"][0]["Value"] == "测试主体"
    assert expected_v3["Validity"]["NotBeforeKind"] == "utcTime" and expected_v3["Validity"]["NotAfterKind"] == "generalTime"
    assert len(expected_v3["Extensions"]) == 2 and expected_v3["Extensions"][0]["Critical"] is True
    assert expected_v3["SubjectPublicKeyInfo"]["Algorithm"]["ParametersPresent"] is True
    assert expected_v3["CryptographicStatus"] == "NOT_VERIFIED"

    cli_v3 = json.loads(run([executable, "inspect-cert", samples / "cert-v3.der"]).stdout)
    if cli_v3 != expected_v3:
        raise AssertionError(f"CLI v3 report differs from independent DER walk:\n{cli_v3}\n{expected_v3}")

    committed = json.loads((samples / "cert-v3-report.json").read_text(encoding="utf-8"))
    if committed["Tbs"]["Version"] != 3:
        raise AssertionError("Committed model report version differs")
    if base64.b64decode(committed["Tbs"]["SerialNumber"]).hex() != expected_v3["SerialNumber"]:
        raise AssertionError("Committed model report serial differs")
    if committed["SignatureAlgorithm"]["Algorithm"] != expected_v3["SignatureAlgorithm"]["Algorithm"]:
        raise AssertionError("Committed model report algorithm differs")
    if len(committed["Tbs"]["Extensions"]) != 2:
        raise AssertionError("Committed model report extensions differ")
    if sha(base64.b64decode(committed["SignatureValue"])) != expected_v3["SignatureValueSha256"]:
        raise AssertionError("Committed model report signature value differs")

    # v1 regression: minimal certificate, no version field / unique IDs / extensions, NULL parameters.
    v1_der = (samples / "cert-v1.der").read_bytes()
    v1_node = tlv(v1_der)
    assert v1_node[4] == len(v1_der), "trailing v1 bytes"
    expected_v1 = cert_fields(v1_node)
    assert expected_v1["Version"] == 1 and expected_v1["Extensions"] == []
    assert expected_v1["SignatureAlgorithm"]["ParametersNull"] is True
    cli_v1 = json.loads(run([executable, "inspect-cert", samples / "cert-v1.der"]).stdout)
    if cli_v1 != expected_v1:
        raise AssertionError("CLI v1 report differs from independent DER walk")

    # Second independent fixture: build a cert in Python, walk it, and require exact CLI equality.
    indep = p_cert(pint(7), version=2, outer="1.2.156.10197.1.501", sig=p_alg("1.2.156.10197.1.501"))
    indep_path = clean / "independent.der"
    indep_path.write_bytes(indep)
    indep_node = tlv(indep)
    assert indep_node[4] == len(indep)
    expected_indep = cert_fields(indep_node)
    cli_indep = json.loads(run([executable, "inspect-cert", indep_path]).stdout)
    if cli_indep != expected_indep:
        raise AssertionError("CLI report differs on the independently built certificate")

    # Malformed: negative serial number must refuse.
    neg = clean / "negative-serial.der"
    neg.write_bytes(p_cert(w(0x02, b"\xff")))
    run([executable, "inspect-cert", neg], expected=1)

    # Malformed: outer signatureAlgorithm OID differs from TBS signature OID must refuse.
    mismatch = clean / "algorithm-mismatch.der"
    mismatch.write_bytes(p_cert(pint(1), outer="1.2.3.4"))
    run([executable, "inspect-cert", mismatch], expected=1)

    # Malformed: extensions on a v1 certificate must refuse.
    ext_v1 = clean / "extensions-on-v1.der"
    ext_v1.write_bytes(p_cert(pint(1), version=None,
                              optionals=[w(0xA3, seq(seq(oid_enc("2.5.29.19"), octet(b"\x30\x00"))))]))
    run([executable, "inspect-cert", ext_v1], expected=1)

    # Malformed: TeletexString (T61) DirectoryString must refuse.
    t61_name = seq(setof(seq(oid_enc("2.5.4.3"), w(0x14, b"A"))))
    t61 = seq(seq(w(0xA0, pint(2)), pint(1), p_alg(), t61_name, p_validity(), p_name(), p_spki()), p_alg(), bitstr(b"\x01"))
    t61_path = clean / "t61-directorystring.der"
    t61_path.write_bytes(t61)
    run([executable, "inspect-cert", t61_path], expected=1)

    # Truncated input must refuse.
    truncated = clean / "truncated.der"
    truncated.write_bytes(v3_der[:-1])
    run([executable, "inspect-cert", truncated], expected=1)

    report["independent"] = {"v3SerialNumber": expected_v3["SerialNumber"],
                             "v3PublicKeySha256": expected_v3["SubjectPublicKeyInfo"]["PublicKeySha256"],
                             "v3SignatureValueSha256": expected_v3["SignatureValueSha256"],
                             "v3Extension0Sha256": expected_v3["Extensions"][0]["ValueSha256"],
                             "v1SignatureAlgorithm": expected_v1["SignatureAlgorithm"]["Algorithm"],
                             "independentSerialNumber": expected_indep["SerialNumber"]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "x509-cert-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"X.509 certificate acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'x509-cert-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)