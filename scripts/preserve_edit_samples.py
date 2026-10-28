#!/usr/bin/env python3
"""Persist owned/OFL increment12 samples and honest diagnostics; retain all old entries.
Requires completed functional edit/rich gates, not a waiver of the rich visual failure.
No user file discovery, upload, tool installation or product dependency.
"""
import argparse, hashlib, json, pathlib, shutil, subprocess, zipfile

p = argparse.ArgumentParser()
for n in ['edit-dir', 'rich-dir', 'independent-dir']: p.add_argument('--' + n, required=True)
a = p.parse_args(); root = pathlib.Path(__file__).resolve().parent.parent
edit = pathlib.Path(a.edit_dir).resolve(); rich = pathlib.Path(a.rich_dir).resolve(); independent = pathlib.Path(a.independent_dir).resolve()
er = json.loads((edit / 'acceptance.json').read_text()); rr = json.loads((rich / 'acceptance.json').read_text())
assert er['passed'] and all(c['passed'] for c in er['checks'])
assert rr['functionalChecksPassed'] and len(rr['checks']) == 28 and all(c['passed'] for c in rr['checks'])
assert rr['passed'] == (not rr['unresolvedVisualDiagnostics'])
assert len(rr['oldEightCairo1x']) == 8 and all(c['passed'] for c in rr['oldEightCairo1x'])
target = root / 'artifacts/samples/increment-12'; target.mkdir(parents=True, exist_ok=True); files = []

def keep(source, name):
    dest = target / name; dest.parent.mkdir(parents=True, exist_ok=True); shutil.copyfile(source, dest); files.append(dest)

for name in ['edit-plan.json', 'source-a.ofd', 'source-b.ofd', 'edited.ofd', 'edited.pdf', 'multi-edited.ofd', 'multi-edited.pdf', 'reordered.ofd']:
    keep(edit / name, name)
keep(edit / 'acceptance.json', 'edit-acceptance.json'); keep(rich / 'acceptance.json', 'rich-acceptance.json')
for i in range(1, 7):
    for name in [f'edited-{i}.png', f'edited-{i}-cairo-{i}.png', f'edited-{i}-splash-{i}.png']: keep(edit / name, name)
# Original rich OFDs/JSON/FreeType images are already retained in increment11;
# preserve only new queue PDFs and current failure render for this stage.
for name in ['rich-narrow.pdf', 'rich-wide.pdf', 'rich-wide-splash-1.png']: keep(rich / name, name)
for name in ['checks.json', 'plain-pagination.json', 'rich-pagination.json', 'editor-model.json', 'coverage-diagnosis.json',
             'coverage.py', 'generic-grid-ties.pdf', 'generic-grid-ties.json', 'generic-grid-ties-cairo1x.png', 'generic-grid-ties-splash1x.png',
             'generic-inset.pdf', 'generic-inset.json', 'generic-inset-cairo1x.png', 'generic-inset-splash1x.png',
             'microrect.pdf', 'microrect.json', 'microrect-cairo1x.png', 'microrect-splash1x.png',
             'crop-geometry.json', 'crop-exact-phase.json', 'crop_geometry.py', 'crop_phase_exact.py',
             'crop-exact-phase-zero.pdf', 'crop-exact-phase-zero.png',
             'crop-exact-phase-minus1e-12.pdf', 'crop-exact-phase-minus1e-12.png',
             'crop-exact-phase-plus1e-12.pdf', 'crop-exact-phase-plus1e-12.png']:
    keep(independent / name, 'diagnostics/' + name)
for name in ['OFL.txt', 'COPYRIGHT.txt', 'provenance.json']: keep(root / 'tests/Ofdrw.Tests/Fixtures/LayoutFont' / name, 'licenses/' + name)
keep(root / 'LICENSE', 'licenses/CODE-MIT-LICENSE')
keep(root / 'docs/verification/increment-03-test-tool-notices/fonts-liberation/copyright', 'licenses/Liberation-copyright-OFL.txt')
keep(root / 'docs/verification/increment-12-initial-crop-exact-failure.json', 'diagnostics/initial-crop-exact-failure.json')
manifest = {'sourceBaseCommit': subprocess.check_output(['git', '-C', str(root), 'rev-parse', 'HEAD'], text=True).strip(),
            'sourceStage': 'increment-12; exact finalized source commit is in the outer recovery receipt',
            'scope': 'Owned unsigned CJK page editing and vector PDF text-queue outputs; retained OFL notices. Crop/delete are not redaction. Original rich source/reference files stay unchanged in increment11. Current wide-rich Splash1x remains failed at original .95 gate; independent generic coverage and crop numerical phase controls are diagnostics, not pass certificates.',
            'editAcceptancePassed': er['passed'], 'richVisualAcceptancePassed': rr['passed'], 'unresolvedVisualDiagnostics': rr['unresolvedVisualDiagnostics'], 'files': []}
for f in sorted(files): manifest['files'].append({'path': f.relative_to(target).as_posix(), 'bytes': f.stat().st_size, 'sha256': hashlib.sha256(f.read_bytes()).hexdigest()})
(target / 'manifest.json').write_text(json.dumps(manifest, ensure_ascii=False, indent=2) + '\n'); files.append(target / 'manifest.json')
archive = root / 'artifacts/OFDRW.NET.samples.zip'; old = {}
with zipfile.ZipFile(archive) as z:
    assert z.testzip() is None
    for n in z.namelist():
        path = pathlib.PurePosixPath(n)
        assert not path.is_absolute() and '..' not in path.parts and '\\' not in n
        assert path.parts[0] in ['increment-05', 'increment-06', 'increment-07', 'increment-08', 'increment-09', 'increment-10', 'increment-11', 'increment-12', 'licenses']
        old[n] = z.read(n)
previous = {n: hashlib.sha256(b).hexdigest() for n, b in old.items() if not n.startswith('increment-12/')}
for f in files: old['increment-12/' + f.relative_to(target).as_posix()] = f.read_bytes()
temp = archive.with_suffix('.zip.tmp')
with zipfile.ZipFile(temp, 'w', zipfile.ZIP_DEFLATED) as z:
    for n, b in sorted(old.items()): z.writestr(n, b)
with zipfile.ZipFile(temp) as z:
    assert z.testzip() is None
    for n, sha in previous.items(): assert hashlib.sha256(z.read(n)).hexdigest() == sha
    for e in manifest['files']: assert hashlib.sha256(z.read('increment-12/' + e['path'])).hexdigest() == e['sha256']
temp.replace(archive)
print(json.dumps({'priorEntriesPreserved': len(previous), 'newManifestFiles': len(manifest['files']), 'archiveEntries': len(old), 'richVisualAcceptancePassed': rr['passed'], 'sha256': hashlib.sha256(archive.read_bytes()).hexdigest()}))
