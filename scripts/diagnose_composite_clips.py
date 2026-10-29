#!/usr/bin/env python3
"""Reproduce a known visual failure; exit 1 means the original pixel gate failed.

SPDX-License-Identifier: MIT. The classic PDF controls below contain no OFD,
converter, font or imported renderer implementation. Diagnostic AA-off runs are
separate evidence and never replace the default-renderer acceptance gate.
"""
import argparse, hashlib, json, os, pathlib, platform, posixpath, shutil, subprocess, zipfile
import xml.etree.ElementTree as ET
from fractions import Fraction as F
from PIL import Image
from pypdf import PdfReader


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def analytic_rectangles(source):
    """Independent exact arithmetic for this deliberately rectangular fixture."""
    q = '{http://www.ofdspec.org/2016}'
    with zipfile.ZipFile(source) as z:
        assert z.testzip() is None
        parts = {name: z.read(name) for name in z.namelist()}
    docpart = ET.fromstring(parts['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text
    doc = ET.fromstring(parts[docpart])
    respart = posixpath.join(posixpath.dirname(docpart), doc.find(q+'CommonData/'+q+'PublicRes').text)
    units = {u.attrib['ID']: u for u in ET.fromstring(parts[respart]).find(q+'CompositeGraphicUnits')}

    def numbers(text):
        return list(map(F, text.split()))

    def apply(points, matrix):
        a, b, c, d, e, f = matrix
        return [(a*x+c*y+e, b*x+d*y+f) for x, y in points]

    def move(points, x, y):
        return [(px+x, py+y) for px, py in points]

    def box(x, y, w, h):
        return [(x, y), (x+w, y), (x+w, y+h), (x, y+h)]

    def bounds(points):
        x, y = zip(*points)
        result = [min(x), min(y), max(x), max(y)]
        assert set(points) == set(box(result[0], result[1], result[2]-result[0], result[3]-result[1]))
        return result

    def path_points(element):
        tokens = element.find(q+'AbbreviatedData').text.split()
        assert tokens[0] in ['M', 'S'] and tokens[3] == tokens[6] == tokens[9] == 'L' and tokens[12:] == ['C']
        return [(F(tokens[i]), F(tokens[i+1])) for i in [1, 4, 7, 10]]

    def path(element):
        # Strictly this fixture: a filled, unstroked axis-aligned four-corner path.
        assert element.attrib == {'Stroke': 'false', 'Fill': 'true'}
        return path_points(element)

    result = []
    for index, ref in enumerate(doc.find(q+'Pages'), 1):
        pg = ET.fromstring(parts[posixpath.join(posixpath.dirname(docpart), ref.attrib['BaseLoc'])])
        assert pg.find(q+'Area/'+q+'PhysicalBox').text == '0 0 60 60'
        owner = pg.find(q+'Content/'+q+'Layer/'+q+'CompositeObject')
        unit = units[owner.attrib['ResourceID']]
        child = unit.find(q+'Content/'+q+'PathObject')
        ob = numbers(owner.attrib['Boundary']); cb = numbers(child.attrib['Boundary'])
        oc = numbers(owner.attrib['CTM']); cc = numbers(child.attrib['CTM'])
        def world(points):
            return move(apply(points, oc), ob[0], ob[1])
        def childworld(points, transformed=True):
            return world(move(apply(points, cc) if transformed else points, cb[0], cb[1]))
        childclips = child.find(q+'Clips'); ownerclips = owner.find(q+'Clips')
        childmask = bounds(childworld(path(childclips.find(q+'Clip/'+q+'Area/'+q+'Path')), childclips.attrib['TransFlag'] == 'true'))
        wp = path(ownerclips.find(q+'Clip/'+q+'Area/'+q+'Path'))
        wrappermask = bounds(world(wp) if ownerclips.attrib['TransFlag'] == 'true' else move(wp, ob[0], ob[1]))
        assert child.attrib['Stroke'] == 'false' and child.attrib['Fill'] == 'true'
        painted = bounds(childworld(path_points(child)))
        regions = [painted, childmask, wrappermask, bounds(world(box(*cb))),
                   bounds(world(box(F(0), F(0), F(unit.attrib['Width']), F(unit.attrib['Height'])))), bounds(box(*ob))]
        final = [max(r[0] for r in regions), max(r[1] for r in regions), min(r[2] for r in regions), min(r[3] for r in regions)]
        final = final if final[0] < final[2] and final[1] < final[3] else None
        assert child.find(q+'FillColor').attrib == {'Value': '20 100 200', 'Alpha': '255'}
        assert all(v.denominator == 1 for r in regions for v in r), 'This fixture needs integer world boundaries.'
        result.append({'page': index, 'childMask': list(map(int, childmask)), 'wrapperMask': list(map(int, wrappermask)),
                       'finalRectangle': list(map(int, final)) if final else None,
                       'allWorldBounds': [[str(v) for v in r] for r in regions]})
    assert len(result) == 4 and [r['finalRectangle'] for r in result] == [[26,27,28,30], [26,29,34,35], None, [28,29,36,37]]
    return result


def raw_pdf(path, rectangles):
    objects = []
    def add(body):
        objects.append(body.encode() if isinstance(body, str) else body)
        return len(objects)
    def stream(meta, body):
        body = body.encode()
        return add(('<< '+meta+f' /Length {len(body)} >>\nstream\n').encode()+body+b'\nendstream')
    def form(body, resources='', group=True):
        return stream('/Type /XObject /Subtype /Form /BBox [0 0 60 60] '+
                      ('/Group << /S /Transparency /CS /DeviceGray /I true /K false >> ' if group else '')+
                      '/Resources << '+resources+' >>', body)
    def rect(b):
        return f'{b[0]} {b[1]} {b[2]-b[0]} {b[3]-b[1]} re'
    def mask(b):
        return form('1 g '+rect(b)+' f\n' if b else '')
    catalog = add(''); pages = add(''); ids = []; cases = []; k = 72/25.4
    colour = f'{20/255} {100/255} {200/255} rg\n'
    for row in rectangles:
        final = row['finalRectangle']
        for mode in ['plain', 'form-final', 'group-final', 'alpha-final', 'alpha-split']:
            body = f'q {k} 0 0 {-k} 0 {60*k} cm\n'; resources = ''
            if mode == 'plain':
                body += colour+(rect(final)+' f\n' if final else '')
            elif mode in ['form-final', 'group-final']:
                group = form(colour+(rect(final)+' f\n' if final else ''), group=mode == 'group-final')
                resources = f'/XObject << /F {group} 0 R >>'; body += '/F Do\n'
            else:
                if mode == 'alpha-final':
                    group = mask(final)
                else:
                    previous = mask(row['childMask']); other = mask(row['wrapperMask'])
                    state = add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {other} 0 R >> >>')
                    group = form('/N gs /P Do\n', f'/ExtGState << /N {state} 0 R >> /XObject << /P {previous} 0 R >>')
                state = add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {group} 0 R >> >>')
                resources = f'/ExtGState << /M {state} 0 R >>'; body += colour+'/M gs 0 0 60 60 re f\n'
            content = stream('', body+'Q\n')
            ids.append(add(f'<< /Type /Page /Parent {pages} 0 R /MediaBox [0 0 {60*k} {60*k}] /Resources << {resources} >> /Contents {content} 0 R >>'))
            cases.append({'originalPage': row['page'], 'mode': mode, 'rawPage': len(ids)})
    objects[catalog-1] = f'<< /Type /Catalog /Pages {pages} 0 R >>'.encode()
    objects[pages-1] = ('<< /Type /Pages /Count '+str(len(ids))+' /Kids ['+' '.join(f'{i} 0 R' for i in ids)+'] >>').encode()
    data = bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n'); offsets = [0]
    for i, obj in enumerate(objects, 1):
        offsets.append(len(data)); data += f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
    start = len(data); data += f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode()
    data += b''.join(f'{n:010d} 00000 n \n'.encode() for n in offsets[1:])
    data += f'trailer\n<< /Size {len(objects)+1} /Root {catalog} 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode()
    path.write_bytes(data)
    assert len(PdfReader(path, strict=True).pages) == 20
    return cases


def reference(rect, size):
    # All fixture edges fall on integer pixel boundaries at 120/240/480.
    k = F(size, 60); out = bytearray(b'\xff'*(size*size*3))
    if rect:
        x, y, r, b = [int(F(v)*k) for v in rect]
        for row in range(y, b):
            out[(row*size+x)*3:(row*size+r)*3] = bytes([20,100,200])*(r-x)
    return bytes(out)


def compare(image, expected):
    data = image.convert('RGB').tobytes(); assert len(data) == len(expected)
    diff = [abs(a-b) for a, b in zip(data, expected)]
    bad = sorted(set(i//3 for i, d in enumerate(diff) if d > 1))
    points = [(i % image.width, i // image.width) for i in bad]
    return {'maxChannelError': max(diff), 'tolerance': 1, 'passed': max(diff) <= 1,
            'pixelsExceed1': len(bad), 'differenceBox': [min(x for x,y in points), min(y for x,y in points), max(x for x,y in points), max(y for x,y in points)] if points else None,
            'nonWhitePixels': sum(data[i:i+3] != b'\xff\xff\xff' for i in range(0, len(data), 3)),
            'rgbSHA256': hashlib.sha256(data).hexdigest()}


def main():
    p = argparse.ArgumentParser(description=__doc__)
    for name in ['source', 'baseline-pdf', 'published', 'dotnet-root', 'work-dir']:
        p.add_argument('--'+name, type=pathlib.Path, required=True)
    a = p.parse_args(); work = a.work_dir.resolve(); work.mkdir(parents=True, exist_ok=False)
    # This is a frozen regression tool, not a general untrusted ZIP parser.
    assert sha(a.source) == '04d0b7010067a7f861dbb8c5001550caf022c7ac2be6b927d8cdc2b4d748a7fd'
    assert sha(a.baseline_pdf) == '129d03393770de7ca2534b5e0cfe29ab6a25f85e05d2cce41552982827036335'
    clean = work/'clean'; clean.mkdir(); empty = work/'empty-path'; empty.mkdir()
    report = {'diagnosticCompleted': False, 'passed': False, 'fullLibraryVisualAcceptancePassed': False,
              'originalTolerance': 1, 'runtimeChanged': False, 'coordinateBiasApplied': False, 'hardClipFallback': False,
              'sourceSHA256': sha(a.source), 'beforePdfSHA256': sha(a.baseline_pdf), 'calls': [], 'originalGates': [], 'diagnostics': []}
    report['platform'] = platform.platform()
    report['toolVersions'] = []
    for tool in ['pdftoppm', 'pdftocairo']:
        resolved = shutil.which(tool); assert resolved, 'Missing test renderer '+tool
        version = subprocess.run([resolved, '-v'], capture_output=True, text=True, timeout=10)
        assert version.returncode == 0
        report['toolVersions'].append({'tool': tool, 'resolved': resolved, 'version': version.stdout+version.stderr})
    def run(command, cli=False):
        env = {'DOTNET_ROOT': str(a.dotnet_root.resolve()), 'PATH': str(empty), 'LANG': 'C.UTF-8'} if cli else os.environ
        r = subprocess.run(list(map(str, command)), cwd=clean, env=env, capture_output=True, text=True, timeout=120)
        report['calls'].append({'command': list(map(str, command)), 'exitCode': r.returncode, 'stderr': r.stderr})
        assert r.returncode == 0 and 'Unhandled exception' not in r.stderr, (command, r.stdout, r.stderr)
    try:
        rows = analytic_rectangles(a.source); report['exactGeometry'] = rows
        pdf = work/'product.pdf'; exe = a.published.resolve()/'Ofdrw.Cli'
        run([exe, 'convert-pdf', a.source.resolve(), pdf], True)
        assert pdf.read_bytes() == a.baseline_pdf.read_bytes(), 'Changed output must be investigated; do not replace the baseline.'
        report['productPdfByteExactBaseline'] = True
        raw = work/'independent-controls.pdf'; cases = raw_pdf(raw, rows)
        report['rawPDFSHA256'] = sha(raw)
        for size in [120, 240, 480]:
            for page, row in enumerate(rows, 1):
                image = work/f'native-{size}-{page}.png'
                run([exe, 'render', a.source.resolve(), page, size, size, image], True)
                result = compare(Image.open(image), reference(row['finalRectangle'], size))
                assert result['maxChannelError'] == 0
                report['diagnostics'].append({'kind': 'native', 'page': page, 'size': size, **result})
            for tool, flag in [('pdftocairo', []), ('pdftoppm', []), ('pdftoppm', ['-aaVector', 'no'])]:
                label = tool+('-aa-off' if flag else '')
                # AA off is a diagnosis at the original size, never a new acceptance setting.
                if flag and size != 120: continue
                for source, stem, count in [(pdf, 'product', 4), (raw, 'raw', 20)]:
                    prefix = work/f'{stem}-{label}-{size}'
                    run([tool, *flag, '-png', '-scale-to-x', size, '-scale-to-y', size, source, prefix])
                    for page in range(1, count+1):
                        case = cases[page-1] if stem == 'raw' else {'originalPage': page, 'mode': 'product'}
                        png = pathlib.Path(str(prefix)+f'-{page:0{len(str(count))}}.png')
                        im = Image.open(png); assert im.size == (size, size)
                        result = {'kind': stem, 'backend': label, 'size': size, **case,
                                  **compare(im, reference(rows[case['originalPage']-1]['finalRectangle'], size))}
                        report['diagnostics'].append(result)
                        if size == 120 and stem == 'product' and not flag: report['originalGates'].append(result)
        report['diagnosticCompleted'] = True
        report['passed'] = all(r['passed'] for r in report['originalGates'])
        report['scope'] = 'Four no-font exact rectangular fixtures only. AA-off and additional resolutions diagnose sampling; original full-buffer default-renderer gate remains authoritative.'
    finally:
        (work/'diagnosis.json').write_text(json.dumps(report, ensure_ascii=False, indent=2)+'\n')
    print(json.dumps({k: v for k,v in report.items() if k not in ['calls','diagnostics','exactGeometry']}, ensure_ascii=False))
    return 0 if report['passed'] else 1


if __name__ == '__main__':
    raise SystemExit(main())
