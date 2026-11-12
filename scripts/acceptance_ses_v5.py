#!/usr/bin/env python3
"""Independent acceptance for the bounded read-only SES v5 parser: walk the committed synthetic
v5 seal/signature DER with an independent Python TLV walker, compare every published-CLI report
field (including SHA-256 of opaque bytes and the optional seal-level timeStamp), check the
committed model report, confirm v1/v4 samples still parse, and verify malformed/unknown-arity/
truncated inputs refuse with exit 1. No product code is reused; no signature is verified."""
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
samples = root / "samples" / "documents" / "ses-v5"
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
    """Independent minimal DER TLV reader: (tag, content, children, end)."""
    tag = data[at]; at += 1
    first = data[at]; at += 1
    if first < 0x80:
        length = first
    else:
        count = first & 0x7F
        assert count in (1, 2) and data[at] != 0, "long form"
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
            cursor = child[3]
    return tag, content, children, at + length


def integer(node):
    assert node[0] == 0x02
    return int.from_bytes(node[1], "big", signed=True)


def text(node, tag):
    assert node[0] == tag
    return node[1].decode("utf-8" if tag == 0x0C else "ascii")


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


def sha(data):
    return hashlib.sha256(data).hexdigest()


def extensions(node):
    out = []
    for ext in node[2]:
        if len(ext[2]) == 3:
            out.append({"Oid": oid(ext[2][0]), "Critical": ext[2][1][1] == b"\xff",
                        "ValueBytes": len(ext[2][2][1]), "ValueSha256": sha(ext[2][2][1])})
        else:
            out.append({"Oid": oid(ext[2][0]), "Critical": False,
                        "ValueBytes": len(ext[2][1][1]), "ValueSha256": sha(ext[2][1][1])})
    return out


def seal_v5_fields(node):
    """Independently extract every reported field from a v5 SESeal TLV node."""
    children = node[2]
    info, cert, algorithm, signed_value = children[:4]
    header, es_id, prop, picture = info[2][:4]
    hid, version, vid = header[2]
    ptype, name, list_type, cert_list, created, start, end = prop[2]
    pic_type, pic_data, width, height = picture[2]
    list_type_value = integer(list_type)
    certs, digests = [], []
    if list_type_value == 1:
        for item in cert_list[2]:
            assert item[0] == 0x04
            certs.append({"CertBytes": len(item[1]), "CertSha256": sha(item[1])})
    else:
        assert list_type_value == 2
        for item in cert_list[2]:
            dtype, value = item[2]
            digests.append({"Type": text(dtype, 0x13), "ValueBytes": len(value[1]), "ValueSha256": sha(value[1])})
    stamp = None
    if len(children) == 5:
        tagged = children[4]
        assert tagged[0] == 0xA0 and len(tagged[2]) == 1
        s = bit(tagged[2][0])
        stamp = {"Bytes": len(s), "Sha256": sha(s)}
    return {
        "Kind": "Seal", "Version": integer(version), "Id": text(hid, 0x16), "Vid": text(vid, 0x16),
        "EsId": text(es_id, 0x16), "Type": integer(ptype), "Name": text(name, 0x0C),
        "CertListType": list_type_value, "Certs": certs, "CertDigests": digests,
        "CreateDate": text(created, 0x18), "ValidStart": text(start, 0x18), "ValidEnd": text(end, 0x18),
        "Picture": {"Type": text(pic_type, 0x16), "WidthMm": integer(width), "HeightMm": integer(height),
                    "DataBytes": len(pic_data[1]), "DataSha256": sha(pic_data[1])},
        "Extensions": extensions(info[2][4]) if len(info[2]) == 5 else [],
        "CertBytes": len(cert[1]), "CertSha256": sha(cert[1]),
        "SignatureAlgorithm": oid(algorithm),
        "SignedValueBytes": len(bit(signed_value)), "SignedValueSha256": sha(bit(signed_value)),
        "TimeStamp": stamp,
    }


try:
    seal_der = (samples / "seal-v5.dat").read_bytes()
    signature_der = (samples / "signature-v5.dat").read_bytes()
    seal_node = tlv(seal_der)
    assert seal_node[3] == len(seal_der), "trailing seal bytes"
    expected_seal = seal_v5_fields(seal_node)
    assert expected_seal["Id"] == "ES" and expected_seal["Version"] == 5
    assert expected_seal["Name"] == "测试专用章V5" and expected_seal["EsId"] == "ES-V5-0001"
    assert expected_seal["CertListType"] == 1 and len(expected_seal["Certs"]) == 2
    assert expected_seal["TimeStamp"] is not None

    cli_seal = json.loads(run([executable, "inspect-ses", samples / "seal-v5.dat"]).stdout)
    if cli_seal != expected_seal:
        raise AssertionError(f"CLI v5 seal report differs from independent DER walk:\n{cli_seal}\n{expected_seal}")

    sig_node = tlv(signature_der)
    assert sig_node[3] == len(signature_der), "trailing signature bytes"
    tbs, cert, algorithm, value, tagged_stamp = sig_node[2]
    tversion, eseal, time_info, data_hash, prop_info, tagged_ext = tbs[2]
    assert tagged_ext[0] == 0xA0 and len(tagged_ext[2]) == 1
    assert tagged_stamp[0] == 0xA0 and len(tagged_stamp[2]) == 1
    stamp = bit(tagged_stamp[2][0])
    expected_signature = {
        "Kind": "Signature", "Version": integer(tversion), "Seal": seal_v5_fields(eseal),
        "TimeInfo": text(time_info, 0x18),
        "DataHashBytes": len(bit(data_hash)), "DataHashSha256": sha(bit(data_hash)),
        "PropertyInfo": text(prop_info, 0x16), "Extensions": extensions(tagged_ext[2][0]),
        "CertBytes": len(cert[1]), "CertSha256": sha(cert[1]),
        "SignatureAlgorithm": oid(algorithm),
        "SignatureValueBytes": len(bit(value)), "SignatureValueSha256": sha(bit(value)),
        "TimeStamp": {"Bytes": len(stamp), "Sha256": sha(stamp)},
    }
    cli_signature = json.loads(run([executable, "inspect-ses", samples / "signature-v5.dat", "--signature"]).stdout)
    if cli_signature != expected_signature:
        raise AssertionError("CLI v5 signature report differs from independent DER walk")

    committed = json.loads((samples / "seal-v5-report.json").read_text(encoding="utf-8"))
    if committed["Info"]["EsId"] != expected_seal["EsId"] or committed["Info"]["Property"]["Name"] != expected_seal["Name"]:
        raise AssertionError("Committed v5 model report differs")
    if committed["Info"]["Header"]["Version"] != 5 or committed["Info"]["Property"]["CertListType"] != 1:
        raise AssertionError("Committed v5 model report version/cert list differs")
    if committed["SignatureAlgorithm"] != expected_seal["SignatureAlgorithm"]:
        raise AssertionError("Committed v5 model report algorithm differs")

    # v1 and v4 regression: the same CLI still parses the committed v1 and v4 seals.
    v1_report = json.loads(run([executable, "inspect-ses", root / "samples" / "documents" / "ses-v1" / "seal.dat"]).stdout)
    if v1_report["Kind"] != "Seal" or v1_report["Version"] != 1 or v1_report["EsId"] != "ES-TEST-0001":
        raise AssertionError("v1 regression report differs")
    v4_report = json.loads(run([executable, "inspect-ses", root / "samples" / "documents" / "ses-v4" / "seal-v4.dat"]).stdout)
    if v4_report["Kind"] != "Seal" or v4_report["Version"] != 4 or v4_report["EsId"] != "ES-V4-0001":
        raise AssertionError("v4 regression report differs")

    def w(tag, content):
        if len(content) < 0x80:
            return bytes([tag, len(content)]) + content
        return bytes([tag, 0x81, len(content)]) + content

    def seq(*children):
        return w(0x30, b"".join(children))

    def ia5(s):
        return w(0x16, s.encode("ascii"))

    header_v5 = seq(ia5("ES"), w(0x02, b"\x05"), ia5("PY"))
    picture = seq(ia5("GIF"), w(0x04, b"G"), w(0x02, b"\x28"), w(0x02, b"\x1e"))
    prop_v5 = seq(w(0x02, b"\x01"), w(0x0C, "章".encode()), w(0x02, b"\x01"), seq(w(0x04, b"\x01")),
                  w(0x18, b"20260101000000Z"), w(0x18, b"20260101000000Z"), w(0x18, b"20360101000000Z"))
    info_v5 = seq(header_v5, ia5("ES-V5"), prop_v5, picture)

    # Malformed v5: a raw BIT STRING 5th seal field (not wrapped in [0]) must refuse.
    raw_stamp = seq(info_v5, w(0x04, b"\x01"), w(0x06, b"\x2a\x81\x1c\xcf\x55\x01\x83\x45"), w(0x03, b"\x00\x02"), w(0x03, b"\x00\x03"))
    raw_path = clean / "raw-stamp.dat"
    raw_path.write_bytes(raw_stamp)
    run([executable, "inspect-ses", raw_path], expected=1)

    # Malformed v5: certListType 3 must refuse.
    bad_prop = seq(w(0x02, b"\x01"), w(0x0C, "章".encode()), w(0x02, b"\x03"), seq(),
                   w(0x18, b"20260101000000Z"), w(0x18, b"20260101000000Z"), w(0x18, b"20360101000000Z"))
    bad_v5 = seq(seq(header_v5, ia5("ES-BAD"), bad_prop, picture), w(0x04, b"\x01"), w(0x06, b"\x2a\x81\x1c\xcf\x55\x01\x83\x45"), w(0x03, b"\x00\x02"))
    bad_path = clean / "bad-list-type.dat"
    bad_path.write_bytes(bad_v5)
    run([executable, "inspect-ses", bad_path], expected=1)

    # Unknown top-level arity must refuse (every recognized version v1/v4/v5 is now supported).
    unknown = seq(ia5("a"), ia5("b"), ia5("c"))
    unknown_path = clean / "unknown-arity.dat"
    unknown_path.write_bytes(unknown)
    refused = run([executable, "inspect-ses", unknown_path], expected=1)
    if "Unknown SES seal structure" not in refused.stderr:
        raise AssertionError(f"unknown-arity refusal message differs: {refused.stderr}")

    truncated = clean / "truncated.dat"
    truncated.write_bytes(seal_der[:-1])
    run([executable, "inspect-ses", truncated], expected=1)
    report["independent"] = {"sealEsId": expected_seal["EsId"], "pictureSha256": expected_seal["Picture"]["DataSha256"],
                             "sealTimeStampSha256": expected_seal["TimeStamp"]["Sha256"],
                             "signatureValueSha256": expected_signature["SignatureValueSha256"],
                             "signatureTimeStampSha256": expected_signature["TimeStamp"]["Sha256"]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "ses-v5-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SES v5 acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ses-v5-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)