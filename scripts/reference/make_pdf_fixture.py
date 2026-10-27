#!/usr/bin/env python3
"""Original MIT two-page PDF test asset, built without external font/image bytes.
This is a reference-fixture generator, not an OFDRW.NET PDF converter.
"""
import argparse
from pathlib import Path
import zlib

parser = argparse.ArgumentParser()
parser.add_argument("output")
args = parser.parse_args()
target = Path(args.output)
if target.exists():
    raise FileExistsError(target)


def stream(dictionary, data):
    return dictionary + f" /Length {len(data)} >>\nstream\n".encode() + data + b"\nendstream"


image = zlib.compress(bytes([255, 0, 0, 0, 255, 0]))
objects = [
    b"<< /Type /Catalog /Pages 2 0 R >>",
    b"<< /Type /Pages /Kids [6 0 R 8 0 R] /Count 2 >>",
    b"<< /Type /Font /Subtype /Type1 /BaseFont /Helvetica >>",
    stream(b"<< /Type /XObject /Subtype /Image /Width 2 /Height 1 /ColorSpace /DeviceRGB /BitsPerComponent 8 /Filter /FlateDecode", image),
    stream(b"<<", b"BT /F1 10 Tf 20 280 Td (OFDRW.NET PDF reference Page 1) Tj ET\n1 0 0 rg 20 200 100 30 re f\nq 100 0 0 50 20 120 cm /Im0 Do Q"),
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 240 320] /Resources << /Font << /F1 3 0 R >> /XObject << /Im0 4 0 R >> >> /Contents 5 0 R >>",
    stream(b"<<", b"BT /F1 10 Tf 20 200 Td (OFDRW.NET PDF reference Page 2) Tj ET\n0 0 1 rg 20 150 100 20 re f"),
    b"<< /Type /Page /Parent 2 0 R /MediaBox [0 0 320 240] /Resources << /Font << /F1 3 0 R >> >> /Contents 7 0 R >>",
]
output = bytearray(b"%PDF-1.4\n%\xe2\xe3\xcf\xd3\n")
offsets = [0]
for number, obj in enumerate(objects, 1):
    offsets.append(len(output))
    output += f"{number} 0 obj\n".encode() + obj + b"\nendobj\n"
xref = len(output)
output += f"xref\n0 {len(objects) + 1}\n0000000000 65535 f \n".encode()
for offset in offsets[1:]:
    output += f"{offset:010} 00000 n \n".encode()
output += f"trailer\n<< /Size {len(objects) + 1} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n".encode()
target.write_bytes(output)
print(target)
