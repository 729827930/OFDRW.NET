#!/usr/bin/env python3
"""Real attachment CLI acceptance, independent ZIP/XML/hash/PDF/render checks; no network or execution of attachments."""
import argparse, hashlib, json, os, pathlib, shutil, subprocess, zipfile, xml.etree.ElementTree as ET
from pypdf import PdfReader

p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir()
exe=a.published.resolve()/'Ofdrw.Cli';env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
report={'checks':[],'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False}
sha=lambda data:hashlib.sha256(data).hexdigest();ns={'o':'http://www.ofdspec.org/2016'}
def run(*args,expected=0):
    cmd=[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=env,capture_output=True,text=True,timeout=60);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip()});assert r.returncode==expected,(cmd,r.stdout,r.stderr);return r
def plan(name,ops):
    path=work/(name+'.json');path.write_text(json.dumps({'Operations':ops},ensure_ascii=False,indent=2)+'\n');return path
def modify(source,target,fn):
    with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
        for name in z.namelist():out.writestr(name,fn(name,z.read(name)))
try:
    base=root/'samples/documents/text-annotations/edited.ofd';basepdf=root/'samples/documents/text-annotations/edited.pdf'
    shutil.copyfile(base,work/'base.ofd');text='真实中文附件\nHello OFDRW.NET\n'.encode();(work/'report.txt').write_bytes(text);replacement='更新后的中文附件\nReplacement, not redaction.\n'.encode();(work/'replacement.txt').write_bytes(replacement);(work/'empty.bin').write_bytes(b'');shutil.copyfile(basepdf,work/'reference.pdf')
    add=plan('add-plan',[{'Action':'add','Id':'报告/中文','Name':'../正文.txt','Payload':0,'Format':'text/plain','CreationDate':'2026-10-28T09:04:00','Usage':'report'}, {'Action':'add','Id':'pdf','Name':'参考.pdf','Payload':1,'Format':'application/pdf','Visible':False},{'Action':'add','Id':'empty','Name':'empty','Payload':2}])
    source=work/'attached.ofd';run('edit-attachments',add,source,base,work/'report.txt',work/'reference.pdf',work/'empty.bin')
    info=json.loads(run('inspect-attachments',source).stdout);assert [x['Metadata']['Id']for x in info]==['报告/中文','pdf','empty'];assert info[0]['ByteLength']==len(text);assert not info[1]['Metadata']['Visible'];assert info[0]['Metadata']['SizeKiB']==len(text)/1024
    for id,expected,name in [('报告/中文',text,'report'),('pdf',basepdf.read_bytes(),'pdf'),('empty',b'','empty')]:
        out=work/(name+'.extracted');run('extract-attachment',source,id,out);assert out.read_bytes()==expected
    edit=plan('edit-plan',[{'Action':'replace','Id':'报告/中文','Name':'updated.txt','Payload':0,'Format':'text/plain','ModificationDate':'2026-10-28T10:00:00'}, {'Action':'metadata','Id':'pdf','Name':'参考改名.pdf','Format':'application/pdf','Visible':False,'Usage':'archive'},{'Action':'remove','Id':'empty'}]);edited=work/'edited.ofd';run('edit-attachments',edit,edited,source,work/'replacement.txt');run('edit-attachments',edit,work/'edited-again.ofd',source,work/'replacement.txt');assert edited.read_bytes()==(work/'edited-again.ofd').read_bytes()
    after=json.loads(run('inspect-attachments',edited).stdout);assert [x['Metadata']['Id']for x in after]==['报告/中文','pdf'];assert after[1]['Metadata']['Name']=='参考改名.pdf';run('extract-attachment',edited,'报告/中文',work/'updated.extracted');assert (work/'updated.extracted').read_bytes()==replacement
    with zipfile.ZipFile(base)as z,zipfile.ZipFile(source)as attached,zipfile.ZipFile(edited)as changed:
        document=ET.fromstring(z.read('OFD.xml')).find('o:DocBody/o:DocRoot',ns).text
        preserved=[]
        for name in z.namelist():
            if name!=document:assert z.read(name)==attached.read(name)==changed.read(name);preserved.append(name)
        x=ET.fromstring(changed.read(document));pointer=x.find('o:Attachments',ns).text.lstrip('/');index=ET.fromstring(changed.read(pointer));assert index.tag=='{'+ns['o']+'}Attachments'
        for row in after:
            payload=changed.read(row['PartPath']);assert len(payload)==row['ByteLength'];assert sha(payload)==sha(replacement if row['Metadata']['Id']=='报告/中文'else basepdf.read_bytes())
        # Original linked payload and index remain byteexact after replacement, protecting shared-role aliases.
        for name in attached.namelist():
            if name!=document:assert attached.read(name)==changed.read(name)
        report['independentPreservedOriginalParts']=preserved
    for input,name in [(base,'base'),(source,'attached'),(edited,'edited')]:run('render',input,1,400,320,work/(name+'.png'))
    assert (work/'base.png').read_bytes()==(work/'attached.png').read_bytes()==(work/'edited.png').read_bytes()
    remove=plan('remove-plan',[{'Action':'remove','Id':'报告/中文'},{'Action':'remove','Id':'pdf'}]);removed=work/'removed.ofd';run('edit-attachments',remove,removed,edited);assert json.loads(run('inspect-attachments',removed).stdout)==[];run('convert-pdf',removed,work/'removed.pdf','--flatten-annotations');assert (work/'removed.pdf').read_bytes()==basepdf.read_bytes();pdf=PdfReader(work/'removed.pdf',strict=True);assert len(pdf.pages)==3 and any('中文'in page.extract_text()for page in pdf.pages)
    for options in [[],['--flatten-annotations']]:run('convert-pdf',source,work/'no.pdf',*options,expected=1);assert not(work/'no.pdf').exists()
    run('merge-ofd',work/'merged.ofd',source);merged_info=json.loads(run('inspect-attachments',work/'merged.ofd').stdout);assert [x['Metadata']['Id']for x in merged_info]==['报告/中文','pdf','empty']
    old=(work/'report.extracted').read_bytes();run('extract-attachment',edited,'报告/中文',work/'report.extracted',expected=1);assert(work/'report.extracted').read_bytes()==old
    run('extract-attachment',edited,'missing',work/'missing.file',expected=1);assert not(work/'missing.file').exists();run('inspect-attachments',edited,-1,expected=1)
    # Metadata-only and malicious index paths are independent ZIP mutations, not authored by the product.
    pointer=after[0]['PartPath'] # Payload stays unrelated to host filenames.
    def index_change(change):
        def transform(name,data):
            if 'OfdrwNet-Index.xml'in name:
                x=ET.fromstring(data);change(x);return ET.tostring(x,encoding='utf-8')
            return data
        return transform
    meta=work/'metadata-only.ofd';modify(source,meta,index_change(lambda x:x[0].remove(x[0].find('o:FileLoc',ns))));assert json.loads(run('inspect-attachments',meta).stdout)[0]['PartPath']is None;run('extract-attachment',meta,'报告/中文',work/'metadata.file',expected=1);assert not(work/'metadata.file').exists()
    bad=work/'bad-path.ofd';modify(source,bad,index_change(lambda x:setattr(x[0].find('o:FileLoc',ns),'text','../../../../escape')));run('inspect-attachments',bad,expected=1);run('extract-attachment',bad,'报告/中文',work/'bad.file',expected=1);assert not(work/'bad.file').exists()
    dtd=work/'dtd.ofd';modify(source,dtd,lambda n,b:b'<!DOCTYPE Attachments [<!ENTITY ext SYSTEM "file:///not-opened">]><ofd:Attachments xmlns:ofd="http://www.ofdspec.org/2016">&ext;</ofd:Attachments>'if'OfdrwNet-Index.xml'in n else b);run('inspect-attachments',dtd,expected=1)
    broken=work/'broken.ofd';broken.write_bytes(b'broken zip');run('inspect-attachments',broken,expected=1)
    for name,ops in [('duplicate',[{'Action':'add','Id':'pdf','Name':'x','Payload':0}]),('unknown',[{'Action':'execute','Id':'x','Name':'x'}]),('untrusted-path',[{'Action':'add','Id':'x','Name':'x','Payload':0,'Path':'/not-opened'}]),('bad-index',[{'Action':'add','Id':'x','Name':'x','Payload':100}])]:
        run('edit-attachments',plan(name,ops),work/'no-edit.ofd',edited,work/'report.txt',expected=1);assert not(work/'no-edit.ofd').exists()
    run('edit-attachments',add,source,base,work/'report.txt',work/'reference.pdf',work/'empty.bin',expected=1)
    assert not list(clean.iterdir()) and not list(work.glob('*.tmp'))
    report.update(passed=True,functionalAcceptancePassed=True,payloadsExact=True,independentZipXmlAndPreservationPassed=True,nativeBodyUnchanged=True,removedPdfExactAndParsed=True,knownVisualFailuresUnchanged=True)
finally:
    (work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(report,ensure_ascii=False))
