#!/usr/bin/env python3
"""Append owned clipping diagnostics; preserve every earlier archive payload."""
import argparse, hashlib, json, pathlib, shutil, zipfile

p = argparse.ArgumentParser()
p.add_argument('--base', type=pathlib.Path, required=True)
a = p.parse_args(); root = pathlib.Path(__file__).resolve().parent.parent; base = a.base.resolve()
report = json.loads((base/'diagnostic-delivery/diagnosis.json').read_text())
assert report['diagnosticCompleted'] and report['passed'] is False and report['originalTolerance'] == 1
assert report['productPdfByteExactBaseline'] and report['hardClipFallback'] is False
assert report['fullLibraryVisualAcceptancePassed'] is False
assert report['runtimeChanged'] is False and report['coordinateBiasApplied'] is False
assert len(report['calls']) == 27 and len(report['diagnostics']) == 180 and len(report['originalGates']) == 8
for backend, maximum, passed in [('pdftoppm',29,False), ('pdftocairo',0,True)]:
    rows = [r for r in report['originalGates'] if r['backend'] == backend]
    assert [r['originalPage'] for r in rows] == [1,2,3,4]
    assert all(r['size'] == 120 and r['kind'] == 'product' and r['tolerance'] == 1
               and r['maxChannelError'] == maximum and r['passed'] is passed for r in rows)
native = [r for r in report['diagnostics'] if r['kind'] == 'native']
assert len(native) == 12 and {(r['size'],r['page']) for r in native} == {(s,p) for s in [120,240,480] for p in [1,2,3,4]}
assert all(r['maxChannelError'] == 0 and r['passed'] for r in native)
review = json.loads((base/'independent/final-review.json').read_text())
assert review['complete'] is True and not review['pending'] and review['boundedScopeSignoff']
assert review['fullLibraryVisualAcceptancePassed'] is False
functional = json.loads((base/'composites-regression/acceptance.json').read_text())
assert functional['passed'] and len(functional['checks']) == 125
target = root/'artifacts/samples/increment-32'; target.mkdir(parents=True, exist_ok=True)
files = {}

def keep(source, name):
    dest = target/name; dest.parent.mkdir(parents=True, exist_ok=True)
    shutil.copyfile(source, dest); files[name] = dest

# Include only owned probe/evidence formats. No downloaded GPL Poppler source,
# shared library, private ABI preload binary, build/cache output or full restores.
for folder in ['diagnostic-delivery', 'system-poppler', 'independent', 'upstream']:
    for f in sorted((base/folder).rglob('*')):
        rel = f.relative_to(base/folder)
        if not f.is_file() or any(x in ['bin','obj','classes','empty-path','home','cache','__pycache__'] for x in rel.parts): continue
        if f.name == 'GPL-2.txt' or f.name.endswith('.disassembly.txt'): continue
        if f.suffix in ['.pdf','.ofd','.png','.json','.py','.log','.txt','.md','.rgb','.c'] and f.stat().st_size <= 2*1024*1024:
            keep(f, folder+'/'+rel.as_posix())
for name in ['runtime-unchanged.json', 'tool-versions.json', 'coverage.json', 'delivery-scan.json', 'harness-notes.json']:
    keep(base/name, 'diagnostics/'+name)
for name in ['acceptance.json','tests.xml']:
    keep(base/'packaged'/name, 'publish/'+name)
keep(base/'composites-regression/acceptance.json', 'regressions/composites.json')
for f in sorted((root/'samples/documents/composite-clipping').iterdir()):
    if f.is_file(): keep(f, 'public-sample/'+f.name)
keep(root/'LICENSE','licenses/MIT-LICENSE')
for name in ['recovery-manifest.json','OFDRW.NET.recovery.tar.gz.sha256']:
    keep(root/'artifacts'/name, 'previous/'+name)
manifest = {'sourceStage':'increment32 diagnostic-only; no runtime changes or visual fix',
            'originalTolerance':1, 'independentFourSplashPassed':False, 'independentFourSplashMax':[29]*4,
            'publicSamplesAffected':True, 'fullLibraryVisualAcceptancePassed':False,
            'runtimeSourceUnchangedFrom':'026cf055ebfcfcf31cf892ebc9f069872283be05',
            'files':[{'path':name,'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()} for name,f in sorted(files.items())]}
(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n'); files['manifest.json'] = target/'manifest.json'
archive = root/'artifacts/OFDRW.NET.samples.zip'
with zipfile.ZipFile(archive) as z:
    assert z.testzip() is None
    old = {n:z.read(n) for n in z.namelist()}
previous = {n:hashlib.sha256(b).hexdigest() for n,b in old.items() if not n.startswith('increment-32/')}
for n in old:
    q = pathlib.PurePosixPath(n); assert not q.is_absolute() and '..' not in q.parts and '\\' not in n
for name,f in files.items(): old['increment-32/'+name] = f.read_bytes()
temporary = archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temporary,'w',zipfile.ZIP_DEFLATED) as z:
    for name,data in sorted(old.items()): z.writestr(name,data)
with zipfile.ZipFile(temporary) as z:
    assert z.testzip() is None
    for name,h in previous.items(): assert hashlib.sha256(z.read(name)).hexdigest() == h
    for f in manifest['files']: assert hashlib.sha256(z.read('increment-32/'+f['path'])).hexdigest() == f['sha256']
temporary.replace(archive)
print(json.dumps({'priorEntriesPreserved':len(previous),'newManifestPayloads':len(manifest['files']),
                  'archiveEntries':len(old),'sha256':hashlib.sha256(archive.read_bytes()).hexdigest(),
                  'originalFourSplashPassed':False,'fullLibraryVisualAcceptancePassed':False}))
