#!/usr/bin/env python3
"""Unsigned page editing acceptance with owned CJK/template/image fixtures.
Runs only a published apphost in a clean directory; Poppler, pypdf and the
pinned Java reader are independent test tools, never product dependencies.
Cropping/deletion are not redaction or removal of unused binary resources.
"""
import argparse, base64, copy, hashlib, json, os, pathlib, platform, posixpath, subprocess, zipfile
import xml.etree.ElementTree as ET
from PIL import Image, ImageChops, ImageFilter, ImageStat
from pypdf import PdfReader

p = argparse.ArgumentParser()
for name in ['published', 'dotnet-root', 'test-assets', 'work-dir', 'java-classpath']:
    p.add_argument('--' + name, required=True)
a = p.parse_args()
work = pathlib.Path(a.work_dir).resolve(); work.mkdir(parents=True, exist_ok=False)
assets = pathlib.Path(a.test_assets).resolve(); cli = pathlib.Path(a.published).resolve() / 'Ofdrw.Cli'
empty = work / 'empty-path'; empty.mkdir()
env = {'DOTNET_ROOT': str(pathlib.Path(a.dotnet_root).resolve()), 'PATH': str(empty), 'LANG': 'C.UTF-8', 'DOTNET_CLI_TELEMETRY_OPTOUT': '1'}
uri = 'http://www.ofdspec.org/2016'; ns = {'o': uri}; q = lambda n: '{' + uri + '}' + n
report = {'platform': platform.platform(), 'windowsTested': False, 'macosTested': False, 'checks': [],
          'scope': 'strict unsigned page/metadata editing; source-order searchable Unicode; viewport crop is not redaction; no general object edit, tagged PDF or signing acceptance'}

def run(args, expected=0, native=True):
    cmd = [str(cli), *map(str, args)] if native else list(map(str, args))
    r = subprocess.run(cmd, cwd=work, env=env if native else os.environ, capture_output=True, text=True, timeout=90)
    report['checks'].append({'command': cmd, 'exitCode': r.returncode, 'expectedExitCode': expected,
                             'stderr': r.stderr.strip(), 'passed': r.returncode == expected})
    assert r.returncode == expected and 'Unhandled exception' not in r.stderr, (cmd, r.returncode, r.stdout, r.stderr)
    return r

def parts(path):
    with zipfile.ZipFile(path) as z: return {n: z.read(n) for n in z.namelist()}

def save(path, data):
    with zipfile.ZipFile(path, 'w', zipfile.ZIP_DEFLATED) as z:
        for n, b in data.items(): z.writestr(n, b)

def change(data, name, fn):
    root = ET.fromstring(data[name]); fn(root); data[name] = ET.tostring(root, encoding='utf-8', xml_declaration=True)

def read(path):
    data = parts(path)
    def resolve(base, value):
        v = posixpath.normpath(value.lstrip('/') if value.startswith('/') else posixpath.join(base, value))
        assert not v.startswith('../') and v in data, (base, value)
        return v
    root = ET.fromstring(data['OFD.xml']); body = root.find('o:DocBody', ns)
    docpath = resolve('', body.find('o:DocRoot', ns).text); directory = posixpath.dirname(docpath)
    doc = ET.fromstring(data[docpath]); pages = []
    for node in doc.findall('o:Pages/o:Page', ns):
        name = resolve(directory, node.attrib['BaseLoc']); pages.append(ET.fromstring(data[name]))
    ids = [int(e.attrib['ID']) for n, b in data.items() if n.endswith('.xml') for e in ET.fromstring(b).iter() if 'ID' in e.attrib]
    assert len(ids) == len(set(ids)) and max(ids) == int(doc.find('o:CommonData/o:MaxUnitID', ns).text)
    # Independently resolve every resource and template reference in the output.
    binaries = []
    for loc in doc.findall('o:CommonData/o:PublicRes', ns) + doc.findall('o:CommonData/o:DocumentRes', ns):
        name = resolve(directory, loc.text); res = ET.fromstring(data[name]); base = posixpath.dirname(name)
        if res.attrib.get('BaseLoc'):
            loc = res.attrib['BaseLoc']; base = posixpath.normpath(loc.lstrip('/') if loc.startswith('/') else posixpath.join(base, loc))
        for e in res.iter():
            if e.tag in [q('FontFile'), q('MediaFile')]: binaries.append(resolve(base, e.text))
    for t in doc.findall('o:CommonData/o:TemplatePage', ns): resolve(directory, t.attrib['BaseLoc'])
    return body.find('o:DocInfo', ns), pages, data, binaries

def labels(pages): return [''.join(n.text or '' for n in p.findall('.//o:TextObject/o:TextCode', ns)) for p in pages]
def digest(path): return hashlib.sha256(path.read_bytes()).hexdigest()
def edit(plan, output='edited.ofd', inputs=('source-a.ofd', 'source-b.ofd'), expected=0):
    (work / 'plan.json').write_text(json.dumps(plan, ensure_ascii=False, indent=2) + '\n')
    return run(['edit-ofd', 'plan.json', output, *inputs], expected)

try:
    import importlib.metadata
    report['tools'] = {n: importlib.metadata.version(n) for n in ['Pillow', 'pypdf']}
    assert report['tools'] == {'Pillow': '12.3.0', 'pypdf': '6.10.0'}
    for label in ['a', 'b']: (work / f'source-{label}.ofd').write_bytes((assets / f'edit-source-{label}.ofd').read_bytes())
    hashes = {n: digest(work / n) for n in ['source-a.ofd', 'source-b.ofd']}
    plan = {'document': 1, 'modificationDate': '2026-10-27', 'metadata': {'title': 'Edited CJK'}, 'operations': [
        {'action': 'remove', 'pages': [2]}, {'action': 'move', 'page': 3, 'to': 1},
        {'action': 'duplicate', 'page': 2, 'before': 4},
        {'action': 'insert', 'source': 2, 'document': 1, 'pages': [2, 1], 'before': 3},
        {'action': 'crop', 'page': 2, 'box': [30, 40, 80, 50]}]}
    assert json.loads(edit(plan).stdout)['PageCount'] == 6
    (work / 'edit-plan.json').write_text(json.dumps(plan, ensure_ascii=False, indent=2) + '\n')
    info, pages, data, binaries = read(work / 'edited.ofd')
    wanted = ['中文D', '中文A', '测试B', '测试A', '中文C', '中文A']; assert labels(pages) == wanted
    assert info.find('o:Title', ns).text == 'Edited CJK' and info.find('o:Author', ns).text == 'Owned author'
    assert info.find('o:CreationDate', ns).text == '2020-01-02' and info.find('o:ModDate', ns).text == '2026-10-27'
    assert pages[1].find('o:Area/o:PhysicalBox', ns).text == '30 40 80 50'
    source_binaries = {hashlib.sha256(b).hexdigest() for n in hashes for name, b in parts(work / n).items() if not name.endswith('.xml')}
    assert {hashlib.sha256(data[n]).hexdigest() for n in binaries} == source_binaries
    edit(plan, 'repeat.ofd'); assert read(work / 'repeat.ofd')[0].find('o:DocID', ns).text == info.find('o:DocID', ns).text
    renamed = copy.deepcopy(plan); renamed['metadata']['title'] = 'Different title'; edit(renamed, 'renamed.ofd')
    assert read(work / 'renamed.ofd')[0].find('o:DocID', ns).text != info.find('o:DocID', ns).text
    report['edited'] = {'pages': 6, 'hostTextInOrder': wanted, 'newDocId': info.find('o:DocID', ns).text,
                        'deterministicContentAndMetadataIdentity': True, 'binaryResourcesPreserved': True}
    run(['inspect', 'edited.ofd']); run(['convert-pdf', 'edited.ofd', 'edited.pdf'])
    pdf = PdfReader(work / 'edited.pdf', strict=True); assert len(pdf.pages) == 6
    assert str(pdf.metadata['/ModDate']) == 'D:20261027' and str(pdf.metadata['/CreationDate']) == 'D:20200102'
    assert not any(p.get('/Annots') for p in pdf.pages)
    for i, page in enumerate(pdf.pages):
        text = ''.join(page.extract_text().split()); prefix = 'OFDRW.NETA' if i not in [2, 3] else 'OFDRW.NETB'
        assert text == prefix + wanted[i], (i, text)
    # Actual native crop is byte-identical to the same original world-coordinate window.
    mapping = [('a', 4), ('a', 1), ('b', 2), ('b', 1), ('a', 3), ('a', 1)]
    for label in ['a', 'b']:
        run(['convert-pdf', f'source-{label}.ofd', f'source-{label}.pdf'])
        for tool, key in [('pdftocairo', 'cairo'), ('pdftoppm', 'splash')]:
            run(['/usr/bin/' + tool, '-scale-to-x', 960, '-scale-to-y', 640, '-png', f'source-{label}.pdf', f'source-{label}-{key}'], native=False)
    report['pagePixels'] = []
    for i, (label, number) in enumerate(mapping, 1):
        w, h = (640, 400) if i == 2 else (960, 640)
        run(['render', f'source-{label}.ofd', number, 960, 640, f'source-{i}.png'])
        run(['render', 'edited.ofd', i, w, h, f'edited-{i}.png'])
        reference = Image.open(work / f'source-{i}.png').convert('RGB')
        if i == 2: reference = reference.crop((80, 80, 720, 480))
        assert ImageChops.difference(reference, Image.open(work / f'edited-{i}.png').convert('RGB')).getbbox() is None
        for tool, key in [('pdftocairo', 'cairo'), ('pdftoppm', 'splash')]:
            run(['/usr/bin/' + tool, '-f', i, '-l', i, '-scale-to-x', w, '-scale-to-y', h, '-png', 'edited.pdf', f'edited-{i}-{key}'], native=False)
            expected = Image.open(work / f'source-{label}-{key}-{number}.png').convert('RGB')
            if i == 2: expected = expected.crop((80, 80, 720, 480))
            actual = Image.open(work / f'edited-{i}-{key}-{i}.png').convert('RGB')
            delta = ImageChops.difference(actual, expected); maximum = max(max(c) for c in delta.get_flattened_data())
            mean = sum(ImageStat.Stat(delta).mean) / 3
            x = actual.convert('L').point(lambda v: 255 if v < 128 else 0)
            y = expected.convert('L').point(lambda v: 255 if v < 128 else 0)
            union = sum(v > 0 for v in ImageChops.lighter(x, y).get_flattened_data())
            intersection = sum(v > 0 for v in ImageChops.darker(x, y).get_flattened_data())
            outside = sum(v > 0 for v in ImageChops.subtract(x, y.filter(ImageFilter.MaxFilter(3))).get_flattened_data()) + sum(v > 0 for v in ImageChops.subtract(y, x.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
            assert union and intersection / union >= .95 and outside / union < .005 and mean <= .5, (i, key, maximum, mean)
            # Byte equality is still required for uncropped pages. Independent raw-PDF
            # +/-1e-12 point controls reproduce the cropped Splash sampling seam;
            # do not bias product coordinates to compensate one renderer.
            if i != 2: assert maximum == 0, (i, key, maximum)
            report['pagePixels'].append({'page': i, 'renderer': key, 'maxChannelError': maximum, 'rgbMeanAbsoluteError': mean,
                                         'threshold': 128, 'iou': intersection / union, 'outsideOnePixelFraction': outside / union,
                                         'byteIdentical': maximum == 0, 'dimensions': [w, h]})
    # Source document selection and collisions in a real multi-DocBody container.
    combined = parts(work / 'source-a.ofd'); second = parts(work / 'source-b.ofd'); root = ET.fromstring(combined['OFD.xml'])
    body = ET.fromstring(second['OFD.xml']).find('o:DocBody', ns); body.find('o:DocRoot', ns).text = 'Doc_1/Document.xml'; root.append(body)
    combined['OFD.xml'] = ET.tostring(root)
    for n, b in second.items():
        if n != 'OFD.xml': combined[n.replace('Doc_0/', 'Doc_1/', 1)] = b
    save(work / 'multi.ofd', combined)
    edit({'document': 2, 'operations': [{'action': 'insert', 'source': 1, 'document': 1, 'pages': [4], 'before': 2}]}, 'multi-edited.ofd', ('multi.ofd',))
    assert labels(read(work / 'multi-edited.ofd')[1]) == ['测试A', '中文D', '测试B']
    edit({'operations': [{'action': 'reorder', 'pages': [4, 2, 1, 3]}], 'metadata': {'author': None}}, 'reordered.ofd', ('source-a.ofd',))
    ri, rp, _, _ = read(work / 'reordered.ofd'); assert labels(rp) == ['中文D', '中文B', '中文A', '中文C'] and ri.find('o:Author', ns) is None
    run(['convert-pdf', 'multi-edited.ofd', 'multi-edited.pdf'])
    cp = pathlib.Path(a.java_classpath).read_text().strip()
    r = run(['java', '-Duser.home=' + str(work / 'java-home'), '-Djava.awt.headless=true', '-cp', cp, 'ReferenceRead', work / 'edited.ofd', work / 'multi-edited.ofd', work / 'reordered.ofd'], native=False)
    entries = [l.split('\t') for l in r.stdout.splitlines() if l.startswith('OK\t')]
    assert [int(e[2]) for e in entries] == [6, 3, 4]
    for e, path in zip(entries, ['edited.ofd', 'multi-edited.ofd', 'reordered.ofd']): assert base64.b64decode(e[3]).decode().replace('|', '') == ''.join(labels(read(work / path)[1]))
    report['javaReference'] = {'stdout': r.stdout, 'scope': 'pinned Java reader pages/literal text/resources/ImageIO; not complete Java rendering'}
    bad = [
        {'action': 'remove', 'pages': [0]}, {'action': 'remove', 'pages': [1, 1]}, {'action': 'remove', 'pages': [1, 2, 3, 4]},
        {'action': 'move', 'page': 1, 'to': 5}, {'action': 'reorder', 'pages': [1, 2, 3, 3]},
        {'action': 'duplicate', 'page': 5, 'before': 1}, {'action': 'insert', 'source': 3, 'before': 1},
        {'action': 'insert', 'source': 2, 'document': 0, 'before': 1}, {'action': 'insert', 'source': 2, 'pages': [3], 'before': 1},
        {'action': 'crop', 'page': 1, 'box': [0, 0, 80, 50]}, {'action': 'crop', 'page': 1, 'box': [20, 30, 3, 3]},
        {'action': 'crop', 'page': 1, 'box': [30, 40, 0, 50]}, {'action': 'rotate', 'page': 1},
        {'action': 'remove', 'pages': [1], 'page': 2}, {'action': 'remove', 'pages': None}, {'action': None},
        {'action': 'move', 'page': '1', 'to': 2}, {'action': 'crop', 'page': 1, 'box': [30, 40, 80]}, {}]
    for operation in bad:
        edit({'operations': [operation]}, 'bad.ofd', expected=1); assert not (work / 'bad.ofd').exists()
    for invalid in [{'document': 0, 'operations': []}, {'operations': [], 'unknown': True}, {'operations': [], 'metadata': {'docId': 'x'}}, {'operations': [], 'metadata': {'creationDate': '2023-7-2'}}, {'operations': None}]:
        edit(invalid, 'bad.ofd', expected=1); assert not (work / 'bad.ofd').exists()
    for raw in ['{"operations":[],"operations":[]}', '{"operations":[{"action":"move","page":1,"page":2,"to":2}]}', '{"operations":[],"metadata":{"title":"x","title":"y"}}', '[]', 'null', '{']:
        (work / 'bad.json').write_text(raw); run(['edit-ofd', 'bad.json', 'bad.ofd', 'source-a.ofd'], 1); assert not (work / 'bad.ofd').exists()
    (work / 'bad.json').write_bytes(b'\xff'); run(['edit-ofd', 'bad.json', 'bad.ofd', 'source-a.ofd'], 1)
    (work / 'bad.json').write_bytes(b' ' * (1024 * 1024 + 1)); run(['edit-ofd', 'bad.json', 'bad.ofd', 'source-a.ofd'], 1)
    for label, part, mutate in [
        ('signed', 'OFD.xml', lambda r: ET.SubElement(r.find('o:DocBody', ns), q('Signatures')).__setattr__('text', 'Signs.xml')),
        ('actions', 'Doc_0/Document.xml', lambda r: ET.SubElement(r, q('Actions'))),
        ('traversal', 'Doc_0/Document.xml', lambda r: r.find('o:Pages/o:Page', ns).set('BaseLoc', '../../outside.xml'))]:
        badparts = parts(work / 'source-a.ofd'); change(badparts, part, mutate); save(work / (label + '.ofd'), badparts)
        edit({'operations': []}, 'bad.ofd', (label + '.ofd',), 1); assert not (work / 'bad.ofd').exists()
    # Even an explicitly supplied but unused signed source is refused by the CLI.
    edit({'operations': []}, 'bad.ofd', ('source-a.ofd', 'signed.ofd'), 1)
    (work / 'invalid.ofd').write_bytes(b'not a ZIP'); edit({'operations': []}, 'bad.ofd', ('invalid.ofd',), 1)
    save(work / 'entity.ofd', {'OFD.xml': b'<!DOCTYPE OFD [<!ENTITY x SYSTEM "file:///invalid-test">]><OFD xmlns="http://www.ofdspec.org/2016">&x;</OFD>'})
    edit({'operations': []}, 'bad.ofd', ('entity.ofd',), 1)
    (work / 'protected.ofd').write_bytes(b'protected'); edit(plan, 'protected.ofd', expected=1); assert (work / 'protected.ofd').read_bytes() == b'protected'
    assert hashes == {n: digest(work / n) for n in hashes} and not (work / 'bad.ofd').exists()
    report['sourceHashesUnchanged'] = hashes; report['passed'] = True
except Exception as e:
    report['passed'] = False; report['failure'] = repr(e); raise
finally:
    (work / 'acceptance.json').write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n')
    print(json.dumps({'passed': report.get('passed'), 'checks': len(report['checks']), 'report': str(work / 'acceptance.json')}))
