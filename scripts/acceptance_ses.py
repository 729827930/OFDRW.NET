#!/usr/bin/env python3
"""Independent acceptance for the bounded read-only SES v1 parser: walk the committed synthetic
seal/signature DER with an independent Python TLV walker, compare every published-CLI report field
(including SHA-256 of opaque bytes), check the committed model report, and verify v5/truncated
inputs refuse with exit 1. No product code is reused; no signature is verified.
(286: the unsupported-version probe moved from v4 to v5 because v4 parsing shipped in 286.)"""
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
samples = root / "samples" / "documents" / "ses-v1"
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


def seal_fields(node):
    """Independently extract every reported field from a SESeal TLV node."""
    info, sign = node[2]
    header, es_id, prop, picture = info[2][:4]
    hid, version, vid = header[2]
    ptype, name, cert_list, created, start, end = prop[2]
    pic_type, pic_data, width, height = picture[2]
    cert, algorithm, sign_data = sign[2]
    extensions = []
    if len(info[2]) == 5:
        for ext in info[2][4][2]:
            if len(ext[2]) == 3:
                extensions.append({"Oid": oid(ext[2][0]), "Critical": ext[2][1][1] == b"\xff",
                                   "ValueBytes": len(ext[2][2][1]), "ValueSha256": sha(ext[2][2][1])})
            else:
                extensions.append({"Oid": oid(ext[2][0]), "Critical": False,
                                   "ValueBytes": len(ext[2][1][1]), "ValueSha256": sha(ext[2][1][1])})
    return {
        "Kind": "Seal", "Version": integer(version), "Id": text(hid, 0x16), "Vid": text(vid, 0x16),
        "EsId": text(es_id, 0x16), "Type": integer(ptype), "Name": text(name, 0x0C),
        "CertListCount": len(cert_list[2]), "CreateDate": text(created, 0x17),
        "ValidStart": text(start, 0x17), "ValidEnd": text(end, 0x17),
        "Picture": {"Type": text(pic_type, 0x16), "WidthMm": integer(width), "HeightMm": integer(height),
                    "DataBytes": len(pic_data[1]), "DataSha256": sha(pic_data[1])},
        "Extensions": extensions,
        "SignInfo": {"CertBytes": len(cert[1]), "CertSha256": sha(cert[1]),
                     "SignatureAlgorithm": oid(algorithm), "SignDataBytes": len(bit(sign_data)),
                     "SignDataSha256": sha(bit(sign_data))},
    }


try:
    seal_der = (samples / "seal.dat").read_bytes()
    signature_der = (samples / "signature.dat").read_bytes()
    seal_node = tlv(seal_der)
    assert seal_node[3] == len(seal_der), "trailing seal bytes"
    expected_seal = seal_fields(seal_node)
    assert expected_seal["Id"] == "ES" and expected_seal["Version"] == 1
    assert expected_seal["Name"] == "测试专用章" and expected_seal["EsId"] == "ES-TEST-0001"

    cli_seal = json.loads(run([executable, "inspect-ses", samples / "seal.dat"]).stdout)
    if cli_seal != expected_seal:
        raise AssertionError(f"CLI seal report differs from independent DER walk:\n{cli_seal}\n{expected_seal}")

    sig_node = tlv(signature_der)
    assert sig_node[3] == len(signature_der), "trailing signature bytes"
    tbs, value = sig_node[2]
    tversion, eseal, time_info, data_hash, prop_info, cert, algorithm = tbs[2]
    expected_signature = {
        "Kind": "Signature", "Version": integer(tversion), "Seal": seal_fields(eseal),
        "TimeInfoBytes": len(bit(time_info)), "TimeInfoSha256": sha(bit(time_info)),
        "DataHashBytes": len(bit(data_hash)), "DataHashSha256": sha(bit(data_hash)),
        "PropertyInfo": text(prop_info, 0x16), "CertBytes": len(cert[1]), "CertSha256": sha(cert[1]),
        "SignatureAlgorithm": oid(algorithm),
        "SignatureValueBytes": len(bit(value)), "SignatureValueSha256": sha(bit(value)),
    }
    cli_signature = json.loads(run([executable, "inspect-ses", samples / "signature.dat", "--signature"]).stdout)
    if cli_signature != expected_signature:
        raise AssertionError("CLI signature report differs from independent DER walk")

    committed = json.loads((samples / "seal-report.json").read_text(encoding="utf-8"))
    if committed["Info"]["EsId"] != expected_seal["EsId"] or committed["Info"]["Property"]["Name"] != expected_seal["Name"]:
        raise AssertionError("Committed model report differs")
    if committed["SignInfo"]["SignatureAlgorithm"] != expected_seal["SignInfo"]["SignatureAlgorithm"]:
        raise AssertionError("Committed model report algorithm differs")

    # Independent v5-shaped seal (5 top-level fields, header version 5) must refuse as unsupported.
    def w(tag, content):
        if len(content) < 0x80:
            return bytes([tag, len(content)]) + content
        return bytes([tag, 0x81, len(content)]) + content

    def seq(*children):
        return w(0x30, b"".join(children))

    def ia5(s):
        return w(0x16, s.encode("ascii"))

    header_v5 = seq(ia5("ES"), w(0x02, b"\x05"), ia5("PY"))
    info_v5 = seq(header_v5, ia5("ES-V5"), seq(w(0x02, b"\x01"), w(0x0C, "章".encode()), seq(), w(0x17, b"260101000000Z"), w(0x17, b"260101000000Z"), w(0x17, b"360101000000Z")), seq(ia5("GIF"), w(0x04, b"G"), w(0x02, b"\x28"), w(0x02, b"\x1e")))
    v5 = seq(info_v5, w(0x04, b"\x01"), w(0x06, b"\x2a\x81\x1c\xcf\x55\x01\x83\x45"), w(0x03, b"\x00\x02"), w(0x03, b"\x00\x03"))
    v5_path = clean / "v5.dat"
    v5_path.write_bytes(v5)
    refused = run([executable, "inspect-ses", v5_path], expected=1)
    if "Unsupported" not in refused.stderr or "v5" not in refused.stderr:
        raise AssertionError(f"v5 refusal message differs: {refused.stderr}")
    truncated = clean / "truncated.dat"
    truncated.write_bytes(seal_der[:-1])
    run([executable, "inspect-ses", truncated], expected=1)
    report["independent"] = {"sealEsId": expected_seal["EsId"], "pictureSha256": expected_seal["Picture"]["DataSha256"],
                             "signatureValueSha256": expected_signature["SignatureValueSha256"]}
    report["passed"] = True
except Exception as error:  # noqa: BLE001
    report["failure"] = f"{type(error).__name__}: {error}"
finally:
    (work / "ses-acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"SES acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'ses-acceptance.json'}")
    if not report.get("passed"):
        sys.exit(1)