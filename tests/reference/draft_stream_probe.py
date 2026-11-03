#!/usr/bin/env python3
"""Actual stdin/file -> draft import -> ZIP/CRC/PDF/native/editmerge, no browser."""
import argparse,base64,hashlib,json,os,shutil,subprocess,zipfile,zlib
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    font=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0,data=None):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,input=data,capture_output=True,timeout=180)
        (out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected,stdinBytes=len(data)if data is not None else None));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
        return p.stdout
    def parts(path):
        with zipfile.ZipFile(path)as z:
            assert z.testzip()is None;raw={}
            for e in z.infolist():
                b=z.read(e);assert len(b)==e.file_size and zlib.crc32(b)==e.CRC and e.filename not in raw;raw[e.filename]=b
            return raw
    call('source',['create-container-sample',font,out/'before.ofd']);before=parts(out/'before.ofd');assert 'Extra/Empty/'in before
    res=E.fromstring(before['Doc_0/DocumentRes.xml']);m=list(res.iter(N+'MultiMedia'));assert len(m)==1;name=m[0].find(N+'MediaFile').text;target='Doc_0/Res/'+name
    im=Image.new('RGB',(2,1));im.putdata([(220,30,40),(60,90,230)]);im.save(out/'image.png');payload=(out/'image.png').read_bytes()
    report=json.loads(call('stdin',['import-part',out/'before.ofd','Doc_0/Res',name,'-',out/'after.ofd'],data=payload));assert report['scope']=='UNSIGNED_UNRESTRICTED_RAW_DRAFT_IMPORT'and report['sourceIsStandardInput']
    assert report['part']==dict(Location=target,Bytes=len(payload),Sha256=hashlib.sha256(payload).hexdigest())and not report['arbitraryOFDGraphValidated']and not report['fileContentSafetyChecked']and report['cryptographicSignatureStatus']=='NOT_VERIFIED'
    after=parts(out/'after.ofd');assert before.keys()==after.keys()and after[target]==payload
    for n,b in before.items():
        if n!=target:assert after[n]==b,n
    file=json.loads(call('file',['import-part',out/'before.ofd','Doc_0/Res',name,out/'image.png',out/'file.ofd','--max-bytes',len(payload)]));assert file['part']==report['part']and not file['sourceIsStandardInput'];assert(out/'file.ofd').read_bytes()==(out/'after.ofd').read_bytes()
    repeat=json.loads(call('repeat',['import-part',out/'after.ofd','Doc_0/Res',name,'-',out/'repeat.ofd'],data=payload));assert repeat['part']==report['part']and(out/'repeat.ofd').read_bytes()==(out/'after.ofd').read_bytes()
    opaque='中文原始载荷\n'.encode()+bytes([0,255,128,0]);raw=json.loads(call('opaque',['import-part',out/'after.ofd','Extra','中文.bin','-',out/'opaque.ofd'],data=opaque));assert raw['part']['Sha256']==hashlib.sha256(opaque).hexdigest();assert parts(out/'opaque.ofd')['Extra/中文.bin']==opaque
    empty=json.loads(call('empty',['import-part',out/'opaque.ofd','Extra','empty.bin','-',out/'empty.ofd','--max-bytes','0'],data=b''));assert empty['part']['Bytes']==0 and empty['part']['Sha256']==hashlib.sha256(b'').hexdigest();assert parts(out/'empty.ofd')['Extra/empty.bin']==b''
    export=json.loads(call('export',['export-part',out/'opaque.ofd','Extra/中文.bin',out/'roundtrip.bin']));assert(out/'roundtrip.bin').read_bytes()==opaque and export['Sha256']==raw['part']['Sha256']
    checks=[]
    for label in ['before','after']:
        call(label+'-pdf',['convert-pdf',out/(label+'.ofd'),out/(label+'.pdf')]);p=PdfReader(out/(label+'.pdf'));assert len(p.pages)==2;assert[''.join((x.extract_text()or'').split())for x in p.pages]==['中文测试','中文'];p.close()
        call(label+'-native',['render',out/(label+'.ofd'),1,480,320,out/(label+'.png')])
        if not smoke:
            for renderer,tool in [('Cairo','pdftocairo'),('Splash','pdftoppm')]:
                q=subprocess.run([shutil.which(tool),'-f','1','-l','1','-singlefile','-png','-scale-to-x','480','-scale-to-y','320',str(out/(label+'.pdf')),str(out/(label+'-'+renderer))],capture_output=True,timeout=120);(out/(label+'-'+renderer+'.stderr')).write_bytes(q.stderr);assert q.returncode==0
        for x,color in zip([35,65],[(0,0,255),(255,255,0)]if label=='before'else[(220,30,40),(60,90,230)]):
            values={}
            for renderer in ['native']+([]if smoke else['Cairo','Splash']):
                image=Image.open(out/(label+('.png'if renderer=='native'else'-'+renderer+'.png'))).convert('RGB');assert image.size==(480,320);patch=[image.getpixel((x*4+dx,50*4+dy))for dx in [-1,0,1]for dy in [-1,0,1]];values[renderer]=all(v==color for v in patch)
            checks.append(dict(document=label,mm=[x,50],expected=color,exact3x3=values));assert all(values.values()),checks[-1]
    # PDF decoded image bytes equal the original submitted PNG, not just its digest.
    p=PdfReader(out/'after.pdf');found=[];seen=set()
    def visit(res):
        for v in res.get('/XObject',{}).values():
            k=(v.idnum,v.generation)
            if k in seen:continue
            seen.add(k);o=v.get_object()
            if o.get('/Subtype')=='/Form':visit(o['/Resources'])
            elif o.get('/Subtype')=='/Image':found.append(o.get_data())
    for page in p.pages:visit(page['/Resources'])
    assert found==[Image.open(out/'image.png').tobytes()];p.close()
    edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-03',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
    call('edit',['edit-ofd',edit,out/'edited.ofd',out/'after.ofd']);call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf'])
    for n in [1,3]:call('edit-native'+str(n),['render',out/'edited.ofd',n,320,480,out/f'edit{n}.png'])
    assert Image.open(out/'after.png').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(out/'edit1.png').tobytes()==Image.open(out/'edit3.png').tobytes()
    call('merge',['merge-ofd',out/'merged.ofd',out/'after.ofd',out/'edited.ofd']);call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==5
    # Raw input is not validated as XML or executable content: opaque bytes stay opaque.
    opaque_report=json.loads(call('opaque-xml',['import-part',out/'before.ofd','Extra','opaque.xml','-',out/'opaque-xml.ofd'],data=b'\0\xffnot XML'));assert parts(out/'opaque-xml.ofd')['Extra/opaque.xml']==b'\0\xffnot XML'and not opaque_report['arbitraryOFDGraphValidated']
    def refuse(label,directory,filename,source='-',flags=[],data=payload,package='before.ofd'):
        dest=out/(label+'.ofd');call(label,['import-part',out/package,directory,filename,source,dest,*flags],1,data if source=='-'else None);assert not dest.exists()
    refuse('cap','Doc_0/Res',name,flags=['--max-bytes',str(len(payload)-1)]);refuse('zero-cap','Extra','x',flags=['--max-bytes','0']);refuse('negative-cap','Extra','x',flags=['--max-bytes','-1']);refuse('missing-directory','missing','x');refuse('file-collision','','Extra');refuse('traversal','Extra','../escape');refuse('URI-name','Extra','https:');refuse('missing-file','Extra','x',str(out/'missing.bin'))
    # Admission rejects signed/restricted input without following any declaration target.
    for label,update in [('signed',lambda d:E.SubElement(d.find(N+'DocBody'),N+'Signatures').__setattr__('text','must-not-follow'))]:
        changed=dict(before);x=E.fromstring(changed['OFD.xml']);update(x);changed['OFD.xml']=E.tostring(x)
        with zipfile.ZipFile(out/(label+'.ofd'),'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in changed.items():z.writestr(n,b)
        refuse('refuse-'+label,'Extra','x',source=str(out/'missing.bin'),package=label+'.ofd')
    damaged=dict(before);x=E.fromstring(damaged['Doc_0/Document.xml']);perm=E.Element(N+'Permissions');E.SubElement(perm,N+'Edit').text='false';x.insert(1,perm);damaged['Doc_0/Document.xml']=E.tostring(x)
    with zipfile.ZipFile(out/'restricted.ofd','x',zipfile.ZIP_DEFLATED)as z:
        for n,b in damaged.items():z.writestr(n,b)
    refuse('refuse-permissions','Extra','x',source=str(out/'missing.bin'),package='restricted.ofd')
    assert b'declared signatures'in(out/'refuse-signed.stderr').read_bytes()and b'missing.bin'not in(out/'refuse-signed.stderr').read_bytes()
    assert b'restrictive Permissions'in(out/'refuse-permissions.stderr').read_bytes()and b'missing.bin'not in(out/'refuse-permissions.stderr').read_bytes()
    original=(out/'after.ofd').read_bytes();call('no-overwrite',['import-part',out/'before.ofd','Extra','x','-',out/'after.ofd'],1,payload);assert(out/'after.ofd').read_bytes()==original
    assert not list(out.glob('.*.tmp'))and parts(out/'before.ofd')==before
    samples=root/'samples/documents/draft-stream';replay=json.loads((samples/'replay.json').read_text())
    fontrow=replay['inputFont'];fontbytes=(root/fontrow['path']).read_bytes();assert len(fontbytes)==fontrow['bytes']and hashlib.sha256(fontbytes).hexdigest()==fontrow['sha256']
    assert len((out/'before.ofd').read_bytes())==replay['base']['bytes']and hashlib.sha256((out/'before.ofd').read_bytes()).hexdigest()==replay['base']['sha256']
    for row in replay['outputs']:
        data=(samples/row['path']).read_bytes();assert len(data)==row['bytes']and hashlib.sha256(data).hexdigest()==row['sha256']
    assert payload==(samples/'replacement.png').read_bytes()and(out/'after.ofd').read_bytes()==(samples/'imported.ofd').read_bytes()and(out/'after.pdf').read_bytes()==(samples/'imported.pdf').read_bytes()and(out/'after.png').read_bytes()==(samples/'preview.png').read_bytes()
    java=None
    if not smoke:
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        classes=out/'java-classes';classes.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in ['ofdrw-pkg','ofdrw-core'])
        source=upstream/'ofdrw-pkg/src/main/java/org/ofdrw/pkg/container/VirtualContainer.java'
        q=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(source),str(Path(__file__).with_name('DraftStreamOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        q=subprocess.run(['/usr/bin/java','-cp',str(classes)+os.pathsep+cp,'DraftStreamOracle',str(out/'java-original')],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(q.stdout);(out/'java.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        rows={}
        for line in q.stdout.decode().splitlines():
            key,value,closed,at=line.split(' ');rows[key]=dict(bytes=base64.b64decode(value).hex(),closed=closed=='true',consumed=int(at))
        assert rows=={'normal':dict(bytes='000102ff003c26',closed=False,consumed=7),'empty':dict(bytes='',closed=False,consumed=0),'putFile':dict(bytes='090807',closed=False,consumed=3),'failedPrefix':dict(bytes='0102',closed=False,consumed=2)}
        java=dict(actualPinnedVirtualContainerCompiled=True,results=rows,successfulBytesOwnershipAndEmptyMatch=True,originalIOFailureLeavesPartialPrefix=True,managedAtomicDraftFailureIsIntentionalStricterBehavior=True)
        (out/'java-comparison.json').write_text(json.dumps(java,indent=2)+'\n')
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,realNonseekableStdinAndFileOutputsRawEqual=True,partReportLengthAndSHAAndIndependentZIPCRCVerified=True,allOtherPartsAndEmptyDirectoryBytesUnchanged=True,emptyAndOpaqueBytesPreserved=True,ChineseTwoPagePDFAndOriginalImageBytesVerified=True,exactInteriorPixels=checks,editedRotationAndDuplicateFullRasterExact=True,fivePageMergePDFVerified=True,sourceUnchangedAndNoTemporaryLeaks=True,unsignedAndPermissionRefusalsVerified=True,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,scope='raw detached bounded draft bytes only, not XML/OFD/content safety/authentication',fullVisualAcceptancePassed=False,olderVisualFailuresInheritedNotRerun=True,signatureStatus='NOT_VERIFIED',browserCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
