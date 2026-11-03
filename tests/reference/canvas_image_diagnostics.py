#!/usr/bin/env python3
"""Reproduce bounded crop/compositing and cross-renderer controls. No SDK/browser.

Requires an explicitly supplied previously validated published CLI. This is a
diagnostic (zero-tolerance failures stay false), not a new product acceptance.
"""
import argparse
from collections import Counter
from fractions import Fraction as F
import hashlib
import io
import json
import os
from pathlib import Path
import re
import subprocess
import sys
import xml.etree.ElementTree as E
import zipfile
import zlib
from PIL import Image, __version__ as pillow_version
from pypdf import PdfReader, __version__ as pypdf_version

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/'scripts'))
import fd_tree as ft
N = '{http://www.ofdspec.org/2016}'
EXPECTED = {(1, 'pdftocairo'): (5861, 29), (2, 'pdftocairo'): (2289, 21),
            (1, 'pdftoppm'): (12632, 222), (2, 'pdftoppm'): (4002, 187)}


def publication_identity(cli, manifest):
    """Bind all 27 old publication files, not just the native apphost stub."""
    raw = manifest.read_bytes()
    assert len(raw) <= 64*1024
    rows = json.loads(raw)
    assert len(rows) == 27 and cli.name == 'Ofdrw.Cli' and cli.name in rows
    fd = os.open(cli.parent, ft.FLAGS)
    try:
        for name, expected in rows.items():
            data, _ = ft.read_owned(fd, name, max_bytes=16*1024**2)
            assert dict(bytes=len(data), sha256=hashlib.sha256(data).hexdigest()) == expected, name
    finally:
        os.close(fd)
    return dict(manifest=record(manifest), files=rows)


def record(path):
    raw = path.read_bytes()
    return dict(bytes=len(raw), sha256=hashlib.sha256(raw).hexdigest())


def pixels(path, mode='RGBA'):
    with Image.open(path) as im:
        im.load()
        return im.convert(mode)


def difference(a, b):
    assert a.size == b.size and a.mode == b.mode
    diffs = [abs(x-y) for x, y in zip(a.tobytes(), b.tobytes())]
    return dict(channels=sum(d != 0 for d in diffs), max=max(diffs, default=0))


def command(args, out, label, env=None):
    p = subprocess.run(list(map(str, args)), env=env, capture_output=True,
                       cwd=out, timeout=180)
    (out/(label+'.stdout')).write_bytes(p.stdout)
    (out/(label+'.stderr')).write_bytes(p.stderr)
    assert p.returncode == 0, (label, p.returncode, p.stderr[:1000])


def render(pdf, out, name, page=None):
    for tool in ['pdftocairo', 'pdftoppm']:
        args = [tool]
        if page is not None:
            args += ['-f', str(page), '-l', str(page)]
        target = out/(name+'-'+tool+(f'-{page}' if page else ''))
        command(args+['-singlefile', '-png', '-scale-to-x', '400',
                      '-scale-to-y', '360', pdf, target], out, target.name)


def layers(cli, out, sample):
    out.mkdir()
    with zipfile.ZipFile(sample/'canvas.ofd') as z:
        original = {n: z.read(n) for n in z.namelist()}
    env = dict(os.environ, DOTNET_ROOT='/workspace/.toolchains/dotnet',
               DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',
               DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    allowed = {'original': {'TextObject', 'PathObject', 'ImageObject'},
               'caption': {'TextObject'}, 'no-text': {'PathObject', 'ImageObject'},
               'images': {'ImageObject'}, 'paths': {'PathObject'}}
    E.register_namespace('ofd', N[1:-1])
    for variant, keep in allowed.items():
        ofd = out/(variant+'.ofd')
        if variant == 'original':
            ofd.write_bytes((sample/'canvas.ofd').read_bytes())
        else:
            with zipfile.ZipFile(ofd, 'x', zipfile.ZIP_DEFLATED) as z:
                for name, raw in original.items():
                    if name.endswith('/Content.xml'):
                        tree = E.fromstring(raw)
                        for parent in tree.iter():
                            for child in list(parent):
                                local = child.tag.removeprefix(N)
                                if local in allowed['original'] and local not in keep:
                                    parent.remove(child)
                        raw = E.tostring(tree, encoding='utf-8', xml_declaration=True)
                    z.writestr(name, raw)
        pdf = out/(variant+'.pdf')
        command([cli, 'convert-pdf', ofd, pdf], out, variant+'-pdf', env)
        for page in [1, 2]:
            command([cli, 'render', ofd, str(page), '400', '360',
                     out/f'{variant}-native-{page}.png'], out, variant+f'-native{page}', env)
            render(pdf, out, variant, page)


def raw_pdf(path, media, header, rgba, physical, group, mask):
    """Independent tiny PDF writer: no exporter/pypdf writer implementation."""
    objects = []

    def add(b):
        objects.append(b if isinstance(b, bytes) else b.encode())
        return len(objects)

    def stream(dictionary, b):
        compressed = zlib.compress(b)
        return add(('<< '+dictionary+' /Length '+str(len(compressed))+
                    ' /Filter /FlateDecode >>\nstream\n').encode()+compressed+b'\nendstream')

    add('<< /Type /Catalog /Pages 2 0 R >>')
    add('<< /Type /Pages /Count 1 /Kids [3 0 R] >>')
    add(b'')
    alpha = stream('/Type /XObject /Subtype /Image /Width 6 /Height 4 '
                   '/ColorSpace /DeviceGray /BitsPerComponent 8', rgba.getchannel('A').tobytes()) if mask else 0
    image = stream('/Type /XObject /Subtype /Image /Width 6 /Height 4 '
                   '/ColorSpace /DeviceRGB /BitsPerComponent 8'+
                   (f' /SMask {alpha} 0 R' if alpha else ''), rgba.convert('RGB').tobytes())
    if group:
        image = stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1] '
                       '/Group << /S /Transparency /CS /DeviceRGB /I true /K false >> '
                       f'/Resources << /XObject << /RawImage {image} 0 R >> >>', b'/RawImage Do\n')
    start = header if physical else 'q 1 0 0 -1 0 360 cm'
    dest = '12 0 0 10 60 50' if physical else '48 0 0 40 240 200'
    content = stream('', (start+'\n0.11764705882352941 0.27450980392156865 '
                         '0.8627450980392157 rg\n0 0 400 360 re f\nq '+dest+
                         ' cm 1 0 0 -1 0 1 cm /Im Do Q Q\n').encode())
    objects[2] = (f'<< /Type /Page /Parent 2 0 R /MediaBox [{media if physical else "0 0 400 360"}] '
                  f'/Resources << /XObject << /Im {image} 0 R >> >> /Contents {content} 0 R >>').encode()
    body = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n')
    offsets = [0]
    for i, obj in enumerate(objects, 1):
        offsets.append(len(body))
        body += f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
    xref = len(body)
    body += f'xref\n0 {len(offsets)}\n0000000000 65535 f \n'.encode()
    body += b''.join(f'{n:010} 00000 n \n'.encode() for n in offsets[1:])
    body += (f'trailer\n<< /Root 1 0 R /Size {len(offsets)} >>\nstartxref\n{xref}\n%%EOF\n').encode()
    path.write_bytes(body)
    with PdfReader(path) as reader:
        assert len(reader.pages) == 1


def pdf_controls(out, sample):
    out.mkdir()
    raw = (sample/'canvas.pdf').read_bytes()
    media = re.search(rb'/MediaBox\s*\[([^]]+)\]', raw).group(1).decode()
    with PdfReader(io.BytesIO(raw)) as reader:
        header = reader.pages[0].get_contents().get_data().decode().splitlines()[0]
    rgba = pixels(sample/'source.png')
    for physical in [False, True]:
        for group in [False, True]:
            for mask in [False, True]:
                name = ('physical' if physical else 'pixel')+('-group' if group else '-direct')+('-mask' if mask else '-rgb')
                path = out/(name+'.pdf')
                raw_pdf(path, media, header, rgba, physical, group, mask)
                render(path, out, name)


def point_reference(out, crop):
    # Original world matrix [24,6,10,20,21,24], device 4px/mm.
    counts = Counter()
    values = [F(0), F(0), F(0)]
    for sy in range(8):
        for sx in range(8):
            x, y = (F(136)+F(2*sx+1, 16))/4, (F(144)+F(2*sy+1, 16))/4
            u, v = (20*(x-21)-10*(y-24))/420, (-6*(x-21)+24*(y-24))/420
            assert 0 <= u < 1 and 0 <= v < 1
            # Inverse current CTM + viewport: all samples inside original clip;
            # outside the later green overlay's [4,10] x [4,8].
            localx = ((x-15)-F(1, 2)*(y-19))/F(7, 8)
            localy = (-F(1, 4)*(x-15)+(y-19))/F(7, 8)
            assert 2 < localx < 42 and 2 < localy < 34
            assert not (4 <= localx <= 10 and 4 <= localy <= 8)
            cell = int(u*3), int(v*2)
            counts[cell] += 1
            rgba = crop.getpixel(cell)
            alpha = F(rgba[3]*127, 255*255)
            for c, background in enumerate([30, 70, 220]):
                values[c] += (rgba[c]*alpha+background*(1-alpha))/64
    expected = [int(n+F(1, 2)) for n in values]
    native = list(pixels(out/'layers/original-native-1.png', 'RGB').getpixel((136, 144)))
    cairo = list(pixels(out/'layers/original-pdftocairo-1.png', 'RGB').getpixel((136, 144)))
    center = [int(F(c*127+bg*128, 255)+F(1, 2)) for c, bg in zip(crop.getpixel((1, 1))[:3], [30, 70, 220])]
    assert expected == native == [113, 82, 142]
    assert cairo == center == [134, 78, 113]
    return dict(point=[136, 144], independent64SampleRGBAOverBlue=expected,
                sourceCellCounts={str(k): v for k, v in sorted(counts.items())},
                native=native, cairo=cairo, centerCellOverBlue=center,
                scope='This original point only; does not classify every mismatching pixel')


def analyze(out, sample, original_java):
    crop = pixels(sample/'source.png').crop((1, 1, 4, 3))
    with zipfile.ZipFile(sample/'canvas.ofd') as z:
        assert pixels(io.BytesIO(z.read('Doc_0/Res/image-7.png'))).tobytes() == crop.tobytes()
    controls = {}
    for name in ['raw-copy', 'subimage', 'src', 'src-over', 'src-over-pre']:
        controls[name] = difference(crop, pixels(out/'java-composite'/f'{name}.png'))
    assert all(controls[n] == dict(channels=0, max=0) for n in ['raw-copy', 'subimage', 'src'])
    assert controls['src-over'] == controls['src-over-pre'] == dict(channels=9, max=255)
    assert pixels(original_java).tobytes() == pixels(out/'java-composite/src-over.png').tobytes()
    ramp, over, src = [pixels(out/'java-composite'/n) for n in ['ramp.png', 'ramp-over.png', 'ramp-src.png']]
    assert ramp.tobytes() == src.tobytes()
    model_mismatches = hidden = alpha_changes = 0
    first = None
    for a, b in zip(ramp.get_flattened_data(), over.get_flattened_data()):
        alpha_changes += a[3] != b[3]
        for channel in range(3):
            hidden += a[3] == 0 and a[channel] != b[channel]
            # Deliberately test/reject a tempting universal rounding claim.
            alpha, c = a[3], a[channel]
            premul = (c*alpha+127)//255
            model = (premul*255+alpha//2)//alpha if alpha else 0
            if model != b[channel]:
                model_mismatches += 1
                if first is None:
                    first = dict(input=c, alpha=alpha, actual=b[channel], model=model)
    assert model_mismatches > 0 and alpha_changes == 0
    metrics = []
    for variant in ['original', 'caption', 'no-text', 'images', 'paths']:
        for page in [1, 2]:
            native = pixels(out/'layers'/f'{variant}-native-{page}.png', 'RGB')
            for backend in ['pdftocairo', 'pdftoppm']:
                d = difference(native, pixels(out/'layers'/f'{variant}-{backend}-{page}.png', 'RGB'))
                metrics.append(dict(variant=variant, page=page, backend=backend,
                                    **d, originalZeroTolerancePassed=d['channels'] == 0))
                if variant == 'original':
                    assert (d['channels'], d['max']) == EXPECTED[page, backend]
    # All original page2 Cairo differences equal caption; image ROI exactly equal.
    native = pixels(out/'layers/original-native-2.png', 'RGB')
    cairo = pixels(out/'layers/original-pdftocairo-2.png', 'RGB')
    assert native.crop((0, 48, 400, 360)).tobytes() == cairo.crop((0, 48, 400, 360)).tobytes()
    rows = []
    for physical in [False, True]:
        for group in [False, True]:
            for mask in [False, True]:
                name = ('physical' if physical else 'pixel')+('-group' if group else '-direct')+('-mask' if mask else '-rgb')
                for backend in ['pdftocairo', 'pdftoppm']:
                    im = pixels(out/'pdf-controls'/f'{name}-{backend}.png', 'RGB')
                    assert im.size == (400, 360)
                    expected = (84, 20, 228) if physical and backend == 'pdftoppm' else (238, 86, 6)
                    assert im.getpixel((256, 229)) == expected
                    rows.append(dict(name=name, backend=backend, pixel256_229=list(expected)))
    return dict(javaControls=controls, originalJavaRawZeroTolerancePassed=False,
                originalJavaResultReproducedByDefaultSrcOver=True,
                ramp=dict(pixels=65536, SRCAllRGBAExact=True, hiddenChannels=hidden,
                          rawDifference=difference(ramp, over), alphaChanges=alpha_changes,
                          simple8BitModelMismatchChannels=model_mismatches, firstModelMismatch=first),
                layers=metrics, page2CairoImageROIExact=True,
                fractionPoint=point_reference(out, crop), independentPDFControls=rows,
                groupsAndSMaskNotNecessaryForObservedSplashPhysicalBoundaryShift=True,
                originalFourFullPageZeroGatesStillFalse=True, fullVisualAcceptancePassed=False,
                allMismatchingPixelsClassified=False, confirmedRuntimeFixes=0,
                runtimeImplementationChanged=False, SDKCalls=0, browserCalls=0,
                historicalEvidenceInheritedRatherThanNewBuild=True)


def main():
    p = argparse.ArgumentParser(description=__doc__)
    p.add_argument('--out', type=Path, required=True)
    p.add_argument('--published-cli', type=Path)
    p.add_argument('--publication-manifest', type=Path, required=True,
                   help='Preserved manifest of all 27 previously validated published files')
    p.add_argument('--original-java-crop', type=Path, required=True)
    p.add_argument('--reuse', action='store_true', help='Analyze existing actual controls; do not regenerate')
    p.add_argument('--strict-visual-gate', action='store_true', help='Exit 1 for retained original visual failures')
    a = p.parse_args()
    sample = ROOT/'samples/documents/canvas-images'
    frozen = {n: record(sample/n) for n in ['source.png', 'plan.json', 'canvas.ofd', 'canvas.pdf']}
    assert a.published_cli and a.published_cli.is_file()
    publication = publication_identity(a.published_cli.resolve(), a.publication_manifest.resolve())
    out = a.out.resolve()
    if not a.reuse:
        assert a.published_cli and a.published_cli.is_file()
        out.mkdir(mode=0o700)
        (out/'java-composite').mkdir()
        (out/'java-classes').mkdir()
        (out/'java-temp').mkdir()
        command(['/usr/bin/java', '-Djava.io.tmpdir='+str(out/'java-temp'),
                 '-m', 'jdk.compiler/com.sun.tools.javac.Main', '-d', out/'java-classes',
                 ROOT/'tests/reference/CropCompositeProbe.java'], out, 'javac')
        command(['/usr/bin/java', '-Djava.awt.headless=true', '-Djava.io.tmpdir='+str(out/'java-temp'),
                 '-cp', out/'java-classes', 'CropCompositeProbe', sample/'source.png', out/'java-composite'], out, 'java')
        layers(a.published_cli.resolve(), out/'layers', sample)
        pdf_controls(out/'pdf-controls', sample)
    result = analyze(out, sample, a.original_java_crop.resolve())
    assert frozen == {n: record(sample/n) for n in frozen}
    assert publication == publication_identity(a.published_cli.resolve(), a.publication_manifest.resolve())
    result['originalInputs'] = frozen
    result['originalJavaCrop'] = record(a.original_java_crop)
    result['javaAPIMetadata'] = json.loads((out/'java.stdout').read_text())
    result['pythonLibraries'] = dict(Pillow=pillow_version, pypdf=pypdf_version)
    result['explicitOldPublication27FilesVerifiedBeforeAndAfter'] = publication
    (out/'diagnostic-report.json').write_text(json.dumps(result, indent=2)+'\n')
    print(json.dumps(dict(diagnosticAssertionsPassed=True, fullVisualAcceptancePassed=False,
                          originalJavaRawZeroTolerancePassed=False, originalFullPageFalseGates=4,
                          confirmedRuntimeFixes=0)))
    return 1 if a.strict_visual_gate else 0


if __name__ == '__main__':
    sys.exit(main())
