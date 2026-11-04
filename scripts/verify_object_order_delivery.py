#!/usr/bin/env python3
"""Local source-bundle recovery and same-commit/Linux publication verification.

No network, browser, upload or certificate operation. Source, evidence and
publications stay durable; only this invocation's closed, regenerable checkout
and SDK temporary files are eligible for retirement. Current source recovery
does not require deliberately retired historical replay carriers.
"""
import argparse, hashlib, json, os, shutil, stat, subprocess, sys, time
from pathlib import Path
import xml.etree.ElementTree as E
import fd_tree as ft

M=1024**2;ROOT=Path(__file__).resolve().parents[1]
from local_verification_process import run as managed_run, ManagedInterruption

def digest(p):
    h=hashlib.sha256()
    with p.open('rb')as f:
        for b in iter(lambda:f.read(M),b''):h.update(b)
    return h.hexdigest()

def save(p,value):
    raw=(json.dumps(value,ensure_ascii=False,sort_keys=True,indent=2)+'\n').encode()
    with p.open('xb')as f:f.write(raw);f.flush();os.fsync(f.fileno())

def allocation(root):
    count=0;total=0
    for base,dirs,files in os.walk(root,followlinks=False):
        for p in [Path(base),*(Path(base)/n for n in files)]:
            s=p.lstat();assert stat.S_ISDIR(s.st_mode)or stat.S_ISREG(s.st_mode)
            total+=s.st_blocks*512;count+=1
        assert not any((Path(base)/n).is_symlink()for n in dirs)
    return dict(allocatedBytes=total,entries=count)

def closed_retire(root,expected,receipt,reason,restorable):
    """Never select unknown roots; bind both directory and complete file state."""
    assert root.parent.is_dir()and root.name and not root.is_symlink()
    parent=os.open(root.parent,ft.FLAGS)
    try:
        fd=os.open(root.name,ft.FLAGS,dir_fd=parent)
        try:
            assert list(ft.identity(fd))==expected
            states={};dirs={};hashes={}
            def walk(current,prefix=''):
                dirs[prefix]=ft.identity(current)
                for n in os.listdir(current):
                    rel=prefix+'/'+n if prefix else n;s=os.stat(n,dir_fd=current,follow_symlinks=False)
                    if stat.S_ISDIR(s.st_mode):
                        child=os.open(n,ft.FLAGS,dir_fd=current)
                        try:assert ft.identity(child)==(s.st_dev,s.st_ino);walk(child,rel)
                        finally:os.close(child)
                    else:
                        assert stat.S_ISREG(s.st_mode)and s.st_nlink==1
                        assert Path(n).suffix.lower()not in{'.pfx','.p12','.pem','.key','.crt','.cer','.snk'}
                        data,saved=ft.read_owned(fd,rel,max_bytes=64*M)
                        states[rel]=saved;hashes[rel]=hashlib.sha256(data).hexdigest()
                        assert restorable(rel,hashes[rel]),'No verified recovery source for '+rel
            walk(fd)
            before=shutil.disk_usage(root).free
            # Proof is durable before deletion, and binds the exact own root.
            state_bytes=json.dumps(dict(states=states,dirs=dirs,hashes=hashes),sort_keys=True).encode()
            save(receipt.with_name(receipt.stem+'-plan.json'),dict(root=str(root),identity=expected,reason=reason,
                 knownChildrenReaped=True,noHistoricalOrUnknownRootsSelected=True,files=len(states),
                 completeStateSHA256=hashlib.sha256(state_bytes).hexdigest()))
            for rel,saved in states.items():
                with ft.parent(fd,rel,known=dirs)as(pfd,n):
                    assert ft.signature(os.stat(n,dir_fd=pfd,follow_symlinks=False))==saved
                    os.unlink(n,dir_fd=pfd)
            for rel,ident in sorted(dirs.items(),key=lambda x:len(x[0].split('/')),reverse=True):
                if not rel:continue
                with ft.parent(fd,rel,known=dirs)as(pfd,n):
                    s=os.stat(n,dir_fd=pfd,follow_symlinks=False);assert(s.st_dev,s.st_ino)==ident
                    os.rmdir(n,dir_fd=pfd)
            assert not os.listdir(fd)
            s=os.stat(root.name,dir_fd=parent,follow_symlinks=False);assert(s.st_dev,s.st_ino)==tuple(expected)
            os.rmdir(root.name,dir_fd=parent);os.fsync(parent)
            save(receipt,dict(passed=True,root=str(root),filesRemoved=len(states),freeBefore=before,
                 freeAfter=shutil.disk_usage(root.parent).free,volume='temporary'if str(root).startswith('/tmp/')else'persistent',
                 grossNotLongTermNetGain=True,allSelectedDataHasVerifiedRetainedSourceOrExactSavedBytes=True))
        finally:os.close(fd)
    finally:os.close(parent)

def main(a):
    assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'
    assert os.environ.get('DOTNET_CLI_HOME')=='/tmp/ofdrw-dotnet-home'
    assert digest(Path('/tmp/ofdrw-env42.sh'))=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'
    assert not a.output.exists()and not a.scratch.exists()
    assert a.output.is_relative_to(ROOT/'artifacts')and a.scratch.parent==Path('/tmp')
    assert a.bundle.is_relative_to(ROOT/'artifacts')and digest(a.bundle)==a.sha256
    assert len(a.commit)==40 and all(c in'0123456789abcdef'for c in a.commit)
    a.output.mkdir(mode=0o700);a.scratch.mkdir(mode=0o700)
    identities={str(a.output):[a.output.stat().st_dev,a.output.stat().st_ino],str(a.scratch):[a.scratch.stat().st_dev,a.scratch.stat().st_ino]}
    env=dict(os.environ,DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',
             GIT_CONFIG_NOSYSTEM='1',GIT_CONFIG_GLOBAL='/dev/null',GIT_TERMINAL_PROMPT='0',
             MSBUILDDISABLENODEREUSE='1',DOTNET_CLI_USE_MSBUILD_SERVER='0',UseSharedCompilation='false',BuildInParallel='false')
    report=dict(passed=False,commit=a.commit,bundleSHA256=a.sha256,allSDKEnv42FalseExistingHome=True,
                historicalCarrierDependencyRequiredForSourceBuild=False,
                outputIdentity=identities[str(a.output)],scratchIdentity=identities[str(a.scratch)],stages=[])
    began=time.monotonic()
    def admit():
        # Fixed conservative per-stage envelopes include both 128MiB reserves.
        p=allocation(a.output)['allocatedBytes'];t=allocation(a.scratch)['allocatedBytes']
        assert p<256*M and t<256*M
        # Deduct only this invocation's actual, already allocated bytes from its
        # original fixed envelope; no prior caches/reclaim/unknown work get credit.
        assert shutil.disk_usage(ROOT).free>max(128*M,512*M-p)
        assert shutil.disk_usage('/tmp').free>max(128*M,384*M-t)
    def call(name,command,cwd,extra=None):
        admit();interruption=None
        try:r=managed_run(list(map(str,command)),cwd=cwd,env=dict(env,**(extra or{})),timeout=1800)
        except ManagedInterruption as e:r=e.result;interruption=e
        for stream in['stdout','stderr']:
            with(a.output/(name+'.'+stream)).open('xb')as f:f.write(r.pop(stream));f.flush();os.fsync(f.fileno())
        save(a.output/(name+'-result.json'),r);report['stages'].append(dict(name=name,**r))
        if interruption is not None:raise interruption
        assert r['returncode']==0,name
        admit();print(name+' passed',flush=True)
        return(a.output/(name+'.stdout')).read_bytes()
    def source_files(source,label):
        raw=call('files-'+label,['git','ls-files','-z'],source)
        rows={}
        for name in raw.decode().rstrip('\0').split('\0'):
            ft.parts(name);p=source/name;assert p.is_file()and not p.is_symlink()
            rows[name]=dict(bytes=p.stat().st_size,sha256=digest(p))
        return rows
    try:
        call('bundle-verify',['git','bundle','verify',a.bundle],ROOT)
        assert call('sdk-version',['/workspace/.toolchains/dotnet/dotnet','--version'],ROOT).decode().strip()=='10.0.403'
        original=source_files(ROOT,'initial')
        assert call('head',['git','rev-parse','HEAD'],ROOT).decode().strip()==a.commit
        assert not call('status',['git','status','--porcelain'],ROOT)
        save(a.output/'source-files.json',original)
        pub_inventory=None
        for label,epoch,tz in[('main',None,'UTC'),('short',978307200,'UTC'),('long',1893456000,'Asia/Shanghai')]:
            stage=a.output/label;stage.mkdir(mode=0o700)
            sdk=stage/'sdk-temp';sdk.mkdir(mode=0o700);sdkid=[sdk.stat().st_dev,sdk.stat().st_ino]
            extra=dict(TMPDIR=str(sdk),TMP=str(sdk),TEMP=str(sdk),TZ=tz)
            if epoch is not None:extra['SOURCE_DATE_EPOCH']=str(epoch)
            source=ROOT
            if label!='main':
                source=a.scratch/('recovered-'+label+'-different-source-path');assert not source.exists()
                call(label+'-clone',['git','clone','--no-hardlinks',a.bundle,source],a.scratch)
                sourceid=[source.stat().st_dev,source.stat().st_ino]
                assert call(label+'-head',['git','rev-parse','HEAD'],source).decode().strip()==a.commit
                assert source_files(source,label+'-before')==original
                call(label+'-fsck',['git','fsck','--full','--no-reflogs'],source)
                for name in original:os.utime(source/name,(epoch,epoch),follow_symlinks=False)
            pub=stage/'published'
            if label=='main':
                call('acceptance',[sys.executable,'-B',source/'scripts/acceptance.py','--dotnet','/workspace/.toolchains/dotnet/dotnet','--work-dir',stage/'acceptance'],source,extra)
                acc=json.loads((stage/'acceptance/acceptance.json').read_bytes());tests=E.parse(stage/'acceptance/tests.xml').getroot()
                assert acc['passed']and len(acc['checks'])==23 and tests.attrib['tests']==str(a.expected_tests)and tests.attrib['failures']=='0'
                pub=stage/'acceptance/published';report.update(standaloneTests=a.expected_tests,standaloneFailures=0,publishChecks=23)
            else:
                call(label+'-publish',['/workspace/.toolchains/dotnet/dotnet','publish','samples/Ofdrw.Cli','-c','Release','--self-contained','false','--disable-build-servers','-p:UseSharedCompilation=false','-p:BuildInParallel=false','--nologo','-p:PublishDir='+str(pub)+'/'],source,extra)
            files={p.relative_to(pub).as_posix():dict(bytes=p.stat().st_size,sha256=digest(p))for p in pub.rglob('*')if p.is_file()}
            assert len(files)==27 and sum(n.endswith('.dll')for n in files)==11 and sum(n.endswith('.pdb')for n in files)==11
            if pub_inventory is None:pub_inventory=files
            else:assert files==pub_inventory,'Raw publication bytes differ; no postprocessing allowed'
            save(stage/'publication-files.json',files)
            probes=['object-order']+(['font-embedding']if a.feature in['font-embedding','document-info']else[])+(['document-info']if a.feature=='document-info'else[])+(['vector-canvas']if a.feature in['vector-canvas','canvas-images','canvas-reuse','canvas-text','canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment']else[])+(['canvas-clip']if a.feature=='canvas-clip'else[])+(['image-mask']if a.feature=='image-mask'else[])+(['positioned-paragraph']if a.feature in['positioned-paragraph','positioned-underline']else[])+(['positioned-underline']if a.feature=='positioned-underline'else[])+(['positioned-images']if a.feature in['positioned-images','flow-images']else[])+(['canvas-pen']if a.feature in['canvas-pen','visual-precision','stroke-boundaries']else[])+(['visual-precision']if a.feature in['visual-precision','stroke-boundaries']else[])+(['stroke-boundaries']if a.feature=='stroke-boundaries'else[])+(['png-background']if a.feature in['png-background','bmp-export']else[])+(['flow-images']if a.feature=='flow-images'else[])+(['draft-stream']if a.feature=='draft-stream'else[])+(['page-search']if a.feature=='page-search'else[])+(['text-traversal']if a.feature=='text-traversal'else[])+(['bmp-export']if a.feature=='bmp-export'else[])+(['canvas-images']if a.feature in['canvas-images','canvas-reuse','canvas-text','canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment']else[])+(['canvas-reuse']if a.feature in['canvas-reuse','canvas-text','canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment']else[])+(['canvas-text']if a.feature in['canvas-text','canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment']else[])+(['canvas-glyph-isolation']if a.feature in['canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment']else[])+(['pdf-redundant-clip']if a.feature in['pdf-redundant-clip','canvas-text-alignment']else[])+(['canvas-text-alignment']if a.feature=='canvas-text-alignment'else[])+(['png-adam7']if a.feature in['png-adam7','png-normalization']else[])+(['png-normalization']if a.feature=='png-normalization'else[])
            for feature in probes:
                args=[sys.executable,'-B',source/('tests/reference/'+feature.replace('-','_')+'_probe.py'),'--published',pub,'--output',stage/feature]
                if label=='main':args+=['--java-root',ROOT/'artifacts/local-increment-12/tools/java']
                else:args+=['--smoke']
                call(label+'-'+feature,args,source,extra)
                proof=json.loads((stage/feature/'report.json').read_bytes());assert proof['passed']and proof['actualCleanPublishedCLI']
            if label!='main':
                assert not call(label+'-status',['git','status','--porcelain'],source)
                assert source_files(source,label+'-after')==original
                projects={str(Path(n).parent)for n in original if n.endswith('.csproj')}
                def checkout_recovery(n,h):
                    if n in original:return h==original[n]['sha256']
                    if n.startswith('.git/'):return True # This fresh local clone's Git metadata only; bundle+fsck checked.
                    return any(n.startswith(p+'/'+cache+'/')for p in projects for cache in['bin','obj'])
                closed_retire(source,sourceid,stage/'own-checkout-retired.json','Exact retained source bundle was actually cloned/built/exercised; allow only unchanged source, this fresh clone Git metadata and known project bin/obj. All other files refuse retirement.',checkout_recovery)
            # All managed children have returned normally; interruption skips retirement.
            # Tests can put unique products in TMPDIR. Save and verify those exact
            # bytes, rather than misclassifying everything in SDK temp as cache.
            saved=stage/'sdk-saved';saved.mkdir(mode=0o700);saved_rows={};sfd=os.open(sdk,ft.FLAGS)
            try:
                for base,dirs,names in os.walk(sdk,followlinks=False):
                    assert not any((Path(base)/n).is_symlink()for n in dirs)
                    for name in names:
                        rel=(Path(base)/name).relative_to(sdk).as_posix()
                        assert Path(name).suffix.lower()not in{'.pfx','.p12','.pem','.key','.crt','.cer','.snk'}
                        data,_=ft.read_owned(sfd,rel,max_bytes=64*M)
                        target=saved/rel;target.parent.mkdir(mode=0o700,parents=True,exist_ok=True)
                        with target.open('xb')as f:f.write(data);f.flush();os.fsync(f.fileno())
                        h=hashlib.sha256(data).hexdigest();assert digest(target)==h
                        saved_rows[rel]=dict(bytes=len(data),sha256=h)
                        assert sum(v['bytes']for v in saved_rows.values())<64*M
            finally:os.close(sfd)
            save(stage/'sdk-saved-files.json',saved_rows)
            closed_retire(sdk,sdkid,stage/'own-sdk-temp-retired.json','Only this stage used this fresh temporary root. Every actual file, including test products, has exact durable saved bytes checked before deletion.',lambda n,h:n in saved_rows and h==saved_rows[n]['sha256']and digest(saved/n)==h)
        report.update(passed=True,sourceFiles=len(original),actualFreshSourceBundleRecoveryPassed=True,
                      rawPublicationFiles=27,sameCommitSDK10_0_403LinuxThreeBuildsRawEqual=True,
                      cacheByteRestorationClaimed=False,fullVisualAcceptancePassed=False,GUIValidated=False,
                      HTMLProbeCalls=0,browserCalls=0,pushAttempted=False,SDK='10.0.403',
                      noPermanentFullCheckoutCopies=True,elapsedSeconds=time.monotonic()-began,
                      persistentFree=shutil.disk_usage(ROOT).free,temporaryFree=shutil.disk_usage('/tmp').free)
        assert not any(a.scratch.iterdir());os.rmdir(a.scratch)
    except BaseException as e:
        report.update(error=type(e).__name__+': '+str(e),elapsedSeconds=time.monotonic()-began,
                      preserveUnclosedOrUnverifiedWorkspaces=True)
        raise
    finally:save(a.output/'result.json',report)

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--bundle',type=Path,required=True);p.add_argument('--sha256',required=True)
    p.add_argument('--commit',required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--scratch',type=Path,required=True)
    p.add_argument('--expected-tests',type=int,default=1048);p.add_argument('--feature',choices=['object-order','font-embedding','document-info','vector-canvas','canvas-clip','image-mask','positioned-paragraph','positioned-images','canvas-pen','visual-precision','stroke-boundaries','png-background','flow-images','draft-stream','page-search','text-traversal','bmp-export','canvas-images','canvas-reuse','canvas-text','canvas-glyph-isolation','pdf-redundant-clip','canvas-text-alignment','png-adam7','png-normalization','positioned-underline'],default='object-order')
    a=p.parse_args();a.bundle=a.bundle.resolve();a.output=a.output.resolve();a.scratch=a.scratch.resolve();main(a)
