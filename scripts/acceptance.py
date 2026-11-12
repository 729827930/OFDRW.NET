#!/usr/bin/env python3
"""Local-only packaged CLI acceptance. No deployment, package publication, Java runtime or font download.
Requires the .NET 10 SDK and licensed test-only FontTools/Pillow installations for independent checks.
"""
import argparse
import hashlib
import importlib.metadata
import io
import json
import os
from pathlib import Path
import platform
import shutil
import struct
import subprocess
import tempfile
import xml.etree.ElementTree as ET
import zipfile
import zlib

parser = argparse.ArgumentParser()
parser.add_argument("--dotnet", default=shutil.which("dotnet"))
parser.add_argument("--work-dir", help="Must not already exist; defaults to a new temporary directory")
args = parser.parse_args()
if not args.dotnet:
    parser.error("Set PATH to .NET 10 or provide --dotnet /path/to/dotnet")
root = Path(__file__).resolve().parent.parent
dotnet = Path(args.dotnet).resolve()
work = Path(args.work_dir).resolve() if args.work_dir else Path(tempfile.mkdtemp(prefix="ofdrw-acceptance-"))
if args.work_dir:
    work.mkdir(parents=True, exist_ok=False)
assets = work / "assets"
assets.mkdir()
clean = work / "clean"
clean.mkdir()
empty_path = work / "empty-path"
empty_path.mkdir()
sdk_env = dict(os.environ, DOTNET_CLI_TELEMETRY_OPTOUT="1", DOTNET_GENERATE_ASPNET_CERTIFICATE="false", DOTNET_ADD_GLOBAL_TOOLS_TO_PATH="false", OFDRW_TEST_ASSET_DIR=str(assets))
report = {"platform": platform.platform(), "architecture": platform.machine(), "workDirectory": str(work), "checks": [], "windowsTested": platform.system() == "Windows",
          "sdkEnvironment": {name: sdk_env.get(name) for name in ["DOTNET_GENERATE_ASPNET_CERTIFICATE", "DOTNET_ADD_GLOBAL_TOOLS_TO_PATH", "DOTNET_CLI_HOME", "DOTNET_CLI_TELEMETRY_OPTOUT"]}}


def run(command, expected=0, cwd=root, env=sdk_env):
    # Localized .NET runtime exceptions may reach stderr in the OEM code page; record them lossy
    # instead of crashing the reader thread. Exit-code and stdout assertions stay strict.
    result = subprocess.run([str(x) for x in command], cwd=cwd, env=env, capture_output=True, text=True, encoding="utf-8", errors="replace")
    report["checks"].append({"command": [str(x) for x in command], "exitCode": result.returncode, "expectedExitCode": expected,
                             "stderr": result.stderr.strip(), "passed": result.returncode == expected})
    if result.returncode != expected:
        raise AssertionError(f"Unexpected exit {result.returncode}: {command}\n{result.stdout}\n{result.stderr}")
    return result


def rewrite(source, target, transform):
    with zipfile.ZipFile(source) as archive, zipfile.ZipFile(target, "w", zipfile.ZIP_DEFLATED) as output:
        for name in archive.namelist():
            data = archive.read(name)
            if name == "OFD.xml":
                data = transform(data)
            output.writestr(name, data)


def verify_png(data, expected_pixels):
    assert data[:8] == bytes([137, 80, 78, 71, 13, 10, 26, 10])
    offset = 8
    compressed = b""
    chunks = []
    while offset < len(data):
        length = struct.unpack_from(">I", data, offset)[0]
        kind = data[offset + 4:offset + 8]
        payload = data[offset + 8:offset + 8 + length]
        crc = struct.unpack_from(">I", data, offset + 8 + length)[0]
        assert zlib.crc32(kind + payload) == crc
        if kind == b"IDAT":
            compressed += payload
        chunks.append(kind.decode("ascii"))
        offset += length + 12
    assert chunks == ["IHDR", "IDAT", "IEND"]
    from PIL import Image
    image = Image.open(io.BytesIO(data))
    image.load()
    assert [image.getpixel((x, y)) for y in range(image.height) for x in range(image.width)] == expected_pixels
    # Encoder uses filter type None; check the RGB scanline bytes independently of Pillow too.
    row_bytes = image.width * 3
    raw = zlib.decompress(compressed)
    assert len(raw) == image.height * (row_bytes + 1)
    for row in range(image.height):
        scanline = raw[row * (row_bytes + 1):(row + 1) * (row_bytes + 1)]
        assert scanline[0] == 0
        assert list(scanline[1:]) == [c for pixel in expected_pixels[row * image.width:(row + 1) * image.width] for c in pixel]
    return {"dimensions": [image.width, image.height], "chunkCrcs": "passed", "pixelComparison": "passed"}


try:
    for package, version in {"fonttools": "4.61.1", "Pillow": "12.3.0"}.items():
        if importlib.metadata.version(package) != version:
            raise RuntimeError(f"Test tool {package} differs from audited version {version}; review its license/version before using it.")
    run([dotnet, "build", "OFDRW.NET.sln", "-c", "Release", "--nologo"])
    run([dotnet, "run", "--project", "tests/Ofdrw.Tests", "-c", "Release", "--no-build", "--", work / "tests.xml"])
    published = work / "published"
    run([dotnet, "publish", "samples/Ofdrw.Cli", "-c", "Release", "--no-restore", "--self-contained", "false", "-o", published, "--nologo"])
    executable = published / ("Ofdrw.Cli.exe" if os.name == "nt" else "Ofdrw.Cli")
    # No source tree or Java executable is on the clean app's PATH; only the installed .NET runtime is supplied.
    app_env = {"DOTNET_ROOT": str(dotnet.parent), "PATH": str(empty_path), "LANG": "C.UTF-8", "DOTNET_CLI_TELEMETRY_OPTOUT": "1"}
    if os.name == "nt":
        app_env["SystemRoot"] = os.environ["SystemRoot"]

    def cli(*arguments, expected=0):
        return run([executable, *arguments], expected=expected, cwd=clean, env=app_env)

    cli("create", "simple.ofd")
    simple = json.loads(cli("inspect", "simple.ofd").stdout)
    assert simple["documents"][0]["pageCount"] == 2 and "你好" in simple["documents"][0]["text"][0]
    cli("create-graphics", "mixed.ofd")
    mixed = json.loads(cli("inspect", "mixed.ofd").stdout)
    assert mixed["documents"][0]["templateCount"] == 1
    with zipfile.ZipFile(clean / "mixed.ofd") as archive:
        png_name = next(n for n in archive.namelist() if n.endswith(".png"))
        report["mixedImage"] = verify_png(archive.read(png_name), [(255, 0, 0), (0, 255, 0)])

    cli("create-measured", assets / "synthetic.ttf", "measured.ofd", "AB中😀")
    measured = json.loads(cli("inspect", "measured.ofd").stdout)
    assert measured["documents"][0]["text"] == ["AB中😀"]
    from fontTools.ttLib import TTFont
    font = TTFont(assets / "synthetic.ttf")
    cmap = font.getBestCmap()
    glyph_ids = [font.getGlyphID(cmap[ord(c)]) for c in "AB中😀"]
    advances = [font["hmtx"].metrics[cmap[ord(c)]][0] * 10 / font["head"].unitsPerEm for c in "AB中😀"]
    assert glyph_ids == [1, 2, 3, 4] and advances == [6, 7, 10, 9]
    ns = {"o": "http://www.ofdspec.org/2016"}
    with zipfile.ZipFile(clean / "measured.ofd") as archive:
        page = ET.fromstring(archive.read("Doc_0/Pages/Page_0/Content.xml"))
        delta = [float(v) for v in page.find(".//o:TextCode", ns).get("DeltaX").split()]
        assert delta == advances[:-1]
        embedded = next(n for n in archive.namelist() if n.endswith(".ttf"))
        assert archive.read(embedded) == (assets / "synthetic.ttf").read_bytes()
    report["independentFont"] = {"glyphIds": glyph_ids, "advancesMmAtSize10": advances, "embeddedBytesIdentical": True}
    cli("render-polygons", assets / "polygons.ofd", "1", "4", "4", "polygons.png")
    report["polygonImage"] = verify_png((clean / "polygons.png").read_bytes(), [(255, 127, 127) if x < 2 else (255, 255, 255) for y in range(4) for x in range(4)])

    original_hash = hashlib.sha256((clean / "simple.ofd").read_bytes()).hexdigest()
    cli("create", "simple.ofd", expected=1)
    assert hashlib.sha256((clean / "simple.ofd").read_bytes()).hexdigest() == original_hash
    cli("render-polygons", "simple.ofd", "1", "4", "4", "unsupported.png", expected=1)
    assert not (clean / "unsupported.png").exists()
    cli("convert-pdf", "simple.ofd", "unsupported.pdf", expected=1)
    assert not (clean / "unsupported.pdf").exists()
    (clean / "malformed.ofd").write_bytes(b"not a zip")
    cli("inspect", "malformed.ofd", expected=1)
    cli("render-polygons", assets / "polygons.ofd", "1", "999999999999999999999", "4", "overflow.png", expected=1)
    assert not (clean / "overflow.png").exists()
    with zipfile.ZipFile(clean / "hostile.ofd", "w") as archive:
        archive.writestr("OFD.xml", "<!DOCTYPE OFD [<!ENTITY x SYSTEM 'file:///invalid-test'>]><OFD xmlns='http://www.ofdspec.org'/>")
    cli("inspect", "hostile.ofd", "--legacy-namespace", expected=1)
    with zipfile.ZipFile(clean / "deep.ofd", "w") as archive:
        archive.writestr("OFD.xml", "<x>" * 1000 + "value" + "</x>" * 1000)
    cli("inspect", "deep.ofd", expected=1)
    with (clean / "oversized.ttf").open("wb") as stream:
        stream.truncate(32 * 1024 * 1024 + 1)
    cli("create-measured", "oversized.ttf", "oversized.ofd", "A", expected=1)
    assert not (clean / "oversized.ofd").exists()
    rewrite(clean / "simple.ofd", clean / "legacy.ofd", lambda b: b.replace(b"http://www.ofdspec.org/2016", b"http://www.ofdspec.org"))
    cli("inspect", "legacy.ofd", expected=1)
    cli("inspect", "legacy.ofd", "--legacy-namespace")

    def nonpadded(data):
        xml = ET.fromstring(data)
        info = xml.find("o:DocBody/o:DocInfo", ns)
        ET.SubElement(info, "{http://www.ofdspec.org/2016}CreationDate").text = "2023-7-12"
        return ET.tostring(xml, encoding="utf-8", xml_declaration=True)
    rewrite(clean / "simple.ofd", clean / "nonpadded.ofd", nonpadded)
    cli("inspect", "nonpadded.ofd")
    cli("inspect", "nonpadded.ofd", "--strict-dates", expected=1)
    assert all(" at " not in check["stderr"] and "Unhandled exception" not in check["stderr"] for check in report["checks"] if check["expectedExitCode"] != 0)
    report["testTools"] = {"fonttools": importlib.metadata.version("fonttools"), "Pillow": importlib.metadata.version("Pillow")}
    report["publishedFiles"] = sorted(p.name for p in published.iterdir())
    assert not any(name.endswith((".java", ".jar", ".csproj", ".cs")) for name in report["publishedFiles"])
    report["runtime"] = run([dotnet, "--list-runtimes"]).stdout.strip().splitlines()
    report["passed"] = True
except Exception as error:
    report["passed"] = False
    report["failure"] = str(error)
    raise
finally:
    (work / "acceptance.json").write_text(json.dumps(report, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(f"Acceptance {'passed' if report.get('passed') else 'failed'}: {work / 'acceptance.json'}")
