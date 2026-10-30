#!/usr/bin/env python3
"""Compare real clean Git builds: never rewrites/normalizes output bytes.

Requires the recorded SDK, platform and explicit safe caller environment. Work
is retained for inspection. SourceLink is disabled; Git informational versions
remain real. Equal outputs are claimed only for identical committed inputs.
"""
import argparse
import hashlib
import json
import os
from pathlib import Path
import shutil
import subprocess
import time


def main():
    if not __debug__:
        raise RuntimeError('Do not disable reproducibility assertions with python -O')
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--dotnet', required=True, type=Path)
    parser.add_argument('--work-dir', required=True, type=Path)
    a = parser.parse_args()
    root = Path(__file__).resolve().parent.parent
    dotnet = a.dotnet.resolve(strict=True)
    guard = Path('/tmp/ofdrw-env42.sh')
    sha = lambda p: hashlib.sha256(p.read_bytes()).hexdigest()
    assert sha(guard) == '8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
    assert os.environ.get('DOTNET_CLI_HOME') == '/tmp/ofdrw-dotnet-home'
    assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE') == 'false'
    work = a.work_dir.absolute()
    assert not work.exists() and not work.is_symlink()
    reserve = 128 * 1024**2
    work.mkdir()
    calls = []
    def capacity(needed):
        assert shutil.disk_usage(work).free > reserve + needed, 'Insufficient scratch capacity with128MiB reserve'
    def run(args, cwd=root, env=None):
        actual = list(map(str, args))
        if actual[0] == 'git':
            actual[1:1] = ['-c', 'core.hooksPath=/dev/null', '-c', 'protocol.allow=never',
                           '-c', 'protocol.file.allow=always', '-c', 'core.autocrlf=false']
            env = dict(os.environ if env is None else env, GIT_CONFIG_GLOBAL='/dev/null',
                       GIT_CONFIG_NOSYSTEM='1', GIT_TERMINAL_PROMPT='0', GIT_OPTIONAL_LOCKS='0')
        result = subprocess.run(actual, cwd=cwd, env=env, capture_output=True, text=True, timeout=300)
        number = len(calls)
        (work / f'call-{number}.log').write_text(result.stdout + result.stderr)
        calls.append({'command': actual, 'cwd': str(cwd), 'exitCode': result.returncode,
                      'log': f'call-{number}.log'})
        assert result.returncode == 0, (actual, result.returncode, result.stdout[-2000:], result.stderr[-2000:])
        return result.stdout
    report = {'passed': False, 'binaryBytesPostprocessed': False, 'calls': calls,
              'guardSHA256': sha(guard), 'platform': os.uname().sysname + '-' + os.uname().machine,
              'SDKEnvironment': {k: os.environ.get(k) for k in ['DOTNET_CLI_HOME', 'DOTNET_GENERATE_ASPNET_CERTIFICATE']}}
    try:
        assert not run(['git', 'status', '--porcelain']), 'Canonical builds require a clean committed snapshot'
        commit = run(['git', 'rev-parse', 'HEAD']).strip()
        tree = run(['git', 'rev-parse', 'HEAD^{tree}']).strip()
        paths = [p for p in run(['git', 'ls-files', '-z']).split('\0') if p]
        source_bytes = sum((root / name).stat().st_size for name in paths)
        build_allowance = 96 * 1024**2
        planned_peak = 2 * source_bytes + 3 * 16 * 1024**2 + 2 * build_allowance
        capacity(planned_peak)
        report.update(sourceBytes=source_bytes, plannedPeakBytes=planned_peak,
                      reserveBytes=reserve, temporaryFreeBeforeBytes=shutil.disk_usage(work).free)
        report.update(commit=commit, tree=tree, sourceFiles=len(paths), sourceSHA256={n: sha(root / n) for n in paths})
        assert run([dotnet, '--version']).strip() == '10.0.403'
        report['SDK'] = '10.0.403'
        report['dotnetSHA256'] = sha(dotnet)
        compiler = dotnet.parent / 'sdk/10.0.403/Roslyn/bincore/csc.dll'
        report['compilerSHA256'] = sha(compiler)
        bundle = work / 'source.bundle'
        run(['git', 'bundle', 'create', bundle, 'HEAD'])
        outputs = []
        for index, label in enumerate(['short', 'longer checkout,with=punctuation']):
            capacity((2 - index) * (source_bytes + build_allowance + 16 * 1024**2))
            checkout = work / label
            # Origins intentionally differ (local repository versus immutable bundle).
            source = root if index == 0 else bundle
            run(['git', '-c', 'core.hooksPath=/dev/null', 'clone', '--no-local', '--no-hardlinks', '--no-checkout', '--no-recurse-submodules', source, checkout])
            run(['git', '-C', checkout, '-c', 'core.hooksPath=/dev/null', 'checkout', '--detach', commit])
            run(['git', '-C', checkout, 'fsck', '--full'])
            assert run(['git', '-C', checkout, 'rev-parse', 'HEAD^{tree}']).strip() == tree
            epoch = 978307200 if index == 0 else 1893456000
            for name in paths:
                assert sha(checkout / name) == report['sourceSHA256'][name]
                os.utime(checkout / name, (epoch, epoch))
            env = dict(os.environ, TZ='UTC' if index == 0 else 'Asia/Shanghai',
                       SOURCE_DATE_EPOCH=str(epoch), DOTNET_GENERATE_ASPNET_CERTIFICATE='false',
                       DOTNET_ADD_GLOBAL_TOOLS_TO_PATH='false', DOTNET_ROOT=str(dotnet.parent))
            published = checkout / 'artifacts/repro-published'
            # dotnet --output forwards an unescaped MSBuild property: a comma
            # in the checkout can silently truncate PublishDir. Escape the
            # property list separators before MSBuild unescapes the path.
            publish_property = str(published) + os.sep
            for character, escaped in [('%', '%25'), (';', '%3B'), (',', '%2C')]:
                publish_property = publish_property.replace(character, escaped)
            started = time.time()
            run([dotnet, 'publish', 'samples/Ofdrw.Cli', '-c', 'Release', '--self-contained', 'false',
                 '--disable-build-servers', '-p:UseSharedCompilation=false', '-p:BuildInParallel=false',
                 '--nologo', '-p:PublishDir=' + publish_property], cwd=checkout, env=env)
            inventory = {p.relative_to(published).as_posix(): {'bytes': p.stat().st_size, 'sha256': sha(p)}
                         for p in sorted(published.rglob('*')) if p.is_file()}
            dlls = [n for n in inventory if n.endswith('.dll')]
            pdbs = [n for n in inventory if n.endswith('.pdb')]
            assert len(dlls) == len(pdbs) == 11
            for name in dlls:
                assert ('0.1.0+' + commit).encode() in (published / name).read_bytes(), 'Missing actual commit provenance'
            for name in dlls + pdbs:
                assert str(checkout).encode() not in (published / name).read_bytes(), 'Checkout path leaked into output'
            assert not run(['git', '-C', checkout, 'status', '--porcelain'])
            outputs.append({'label': label, 'checkout': str(checkout), 'published': str(published),
                            'trackedInputMtime': epoch, 'TZ': env['TZ'], 'SOURCE_DATE_EPOCH': env['SOURCE_DATE_EPOCH'],
                            'elapsedSeconds': time.time() - started, 'files': inventory,
                            'DLLs': dlls, 'PDBs': pdbs, 'actualCommitProvenancePresentInAllDLLs': True,
                            'checkoutPathRawUTF8ScanOnlyPassed': True})
            capacity(0)
        report['builds'] = outputs
        report['allPublishedFilesByteExact'] = outputs[0]['files'] == outputs[1]['files']
        report['DLLByteExactCount'] = sum(outputs[0]['files'][n] == outputs[1]['files'].get(n) for n in outputs[0]['DLLs'])
        report['PDBByteExactCount'] = sum(outputs[0]['files'][n] == outputs[1]['files'].get(n) for n in outputs[0]['PDBs'])
        assert report['allPublishedFilesByteExact'] and report['DLLByteExactCount'] == report['PDBByteExactCount'] == 11
        report['passed'] = True
        report['temporaryFreeAfterBytes'] = shutil.disk_usage(work).free
    except BaseException as error:
        report['error'] = type(error).__name__ + ': ' + str(error)
        raise
    finally:
        (work / 'report.json').write_text(json.dumps(report, indent=2) + '\n')


if __name__ == '__main__': main()
