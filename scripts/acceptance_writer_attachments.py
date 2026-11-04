#!/usr/bin/env python3
"""New-document attachments: independent ZIP/XML/PDF bytes and pinned original name semantics."""
import argparse,base64,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from pypdf import PdfReader

p=argparse.ArgumentParser()
for arg in ['published','old-published','java-control','java-stdout','output']:p.add_argument('--'+arg,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
r=dict(passed=False,checks=[],originalVisualFailureGatesInherited=True,fullLibraryVisualAcceptancePassed=False,signatureStatus='NOT_VERIFIED',WindowsTested=False,macOSTested=False,GUIValidated=False)
def run(*args,exit=0,old=False):
 exe=(a.old_published if old else a.published).resolve()/'Ofdrw.Cli';s=subprocess.run([str(exe),*map(str,args)],cwd=out/'clean',env=env,capture_output=True,text=True,timeout=120)
 r['checks'].append(dict(arguments=list(map(str,args)),oldPublication=old,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(args,s.stdout,s.stderr)
 return s
def plan(name,value):
 path=out/(name+'.json');path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
def row(name,index,dup=False,**meta):return dict(Metadata=dict(Name=name,**meta),Payload=index,AllowDuplicateName=dup)
def files(path,exact_sizes=True):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;ofd=E.fromstring(z.read('OFD.xml'));docroot=ofd.find('.//'+q+'DocRoot').text;doc=E.fromstring(z.read(docroot));pointer=doc.find(q+'Attachments')
  if pointer is None:return[]
  resolve=lambda base,x:x[1:]if x.startswith('/')else base+x
  index=resolve(docroot.rsplit('/',1)[0]+'/',pointer.text);rows=E.fromstring(z.read(index));result=[]
  for e in rows:
   target=resolve(index.rsplit('/',1)[0]+'/',e.find(q+'FileLoc').text);payload=z.read(target)
   if exact_sizes:assert float(e.attrib['Size'])==len(payload)/1024
   result.append((dict(e.attrib),target,payload))
  return result
def pdf(path,expected):
 reader=PdfReader(path,strict=True);names=reader.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'];assert len(names)==len(expected)*2
 values=[]
 for i,(_,_,wanted)in enumerate(expected):
  spec=names[i*2+1].get_object();meta=spec['/OfdAttachment'];attrs=E.fromstring(str(meta['/XML'])).attrib
  assert attrs==expected[i][0]and int(meta['/Order'])==i+1
  actual=spec['/EF']['/F'].get_object().get_data();assert actual==wanted;values.append(hashlib.sha256(actual).hexdigest())
 assert sum(len(v)for v in reader.attachments.values())==len(expected)
 return reader,values
try:
 # Original Java default replaces only the first equal name after an explicit duplicate.
 java=files(a.java_control,exact_sizes=False);assert [e[0]['Name']for e in java]==['same','same','空文件.txt']and[e[2]for e in java]==[b'\x02',b'\x03',b'']
 assert [e[0]['Size']for e in java]==['0.000976','0.000976','0']
 r['originalJavaInformationalSizePrecisionDifference']=dict(declaredKiB=java[0][0]['Size'],actualKiB=len(java[0][2])/1024,source='Pinned CT_Attachment.setSize calls STBase.fmt; managed output retains actual bytes/1024 instead of this lexical truncation.')
 assert java[1][0]['Visible']=='false'and java[1][0]['Usage']=='invoice'and java[1][0]['Format']=='bin'and java[1][0]['ModDate']=='2026-11-03T04:05:06'
 lines=a.java_stdout.read_text().splitlines();raw=E.fromstring(base64.b64decode(lines[0]));assert raw.attrib['CreationDate']=='2026-11-04T01:02:03'and raw.attrib['ModDate']=='2026-11-03T04:05:06'
 assert lines[1:] == ['MOD_GETTER_RETURNS_CREATION_DATE','ORIGINAL_WRITER_COMPLETE'];r['originalJavaModificationGetterMismatchRetained']=True
 payloads=[]
 for name,data in [('first.bin',b'\x01'),('second.bin',b'\x02'),('third.bin',b'\x03'),('empty.txt',b''),('明细.csv','编号,名称,数量\n1,中文,2\n'.encode())]:
  f=out/name;f.write_bytes(data);payloads.append(f)
 items=[row('same',0),row('same',1,True),row('same',2,Format='bin',Visible=False,Usage='invoice',ModificationDate='2026-11-03T04:05:06'),row('空文件.txt',3),row('../中文明细.csv',4,Format='text/csv',CreationDate='2026-11-04T01:02:03',ModificationDate='2026-11-03T04:05:06'),row('同载荷.csv',4)]
 from fontTools.ttLib import TTFont
 with TTFont(font)as f:assert all(ord(c)in f.getBestCmap()for c in '中文表单 Attachments中文测试 Files')
 good=plan('input',dict(Attachments=items));source=out/'中文附件.ofd';created=json.loads(run('create-attached-document',font,good,source,*payloads).stdout);data=files(source)
 assert [e[0]['Name']for e in data]==['same','same','空文件.txt','../中文明细.csv','同载荷.csv']and[e[2]for e in data[:3]]==[e[2]for e in java]
 assert [e[2]for e in data[3:]]==[payloads[4].read_bytes()]*2
 assert len({e[1]for e in data})==5 and all(e[1].startswith('Doc_0/Attachments/Payload-')for e in data)
 assert created['usage']['Attachments']==5 and created['usage']['PayloadBytes']==sum(len(e[2])for e in data)
 with zipfile.ZipFile(source)as z:assert not any('Payload-'+created['assignedIds'][0]+'.bin' in n for n in z.namelist())
 run('inspect',source);run('inspect-attachments',source)
 for meta,_,wanted in data:
  target=out/('extracted-'+meta['ID']+'.bin');run('extract-attachment',source,meta['ID'],target);assert target.read_bytes()==wanted
 run('convert-pdf',source,out/'no-consent.pdf',exit=1);assert not(out/'no-consent.pdf').exists()
 run('convert-pdf',source,out/'中文附件.pdf','--embed-attachments');reader,hashes=pdf(out/'中文附件.pdf',data);assert len(reader.pages)==2 and all('中文'in p.extract_text()for p in reader.pages)
 remove=plan('remove',dict(Operations=[dict(Action='remove',Id=e[0]['ID'])for e in data]));body=out/'body.ofd';run('edit-attachments',remove,body,source);assert files(body)==[]
 run('convert-pdf',body,out/'body.pdf');bodypdf=PdfReader(out/'body.pdf',strict=True);assert all(p.get_contents().get_data()==b.get_contents().get_data()for p,b in zip(reader.pages,bodypdf.pages))
 for page in[1,2]:
  for label,path in[('attached',source),('body',body)]:run('render',path,page,240,300,out/(label+str(page)+'.png'))
  assert(out/('attached'+str(page)+'.png')).read_bytes()==(out/('body'+str(page)+'.png')).read_bytes()
 edited=out/'edited.ofd';edit=plan('edit',dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=2)]));run('edit-ofd',edit,edited,source);assert[(x[0],x[2])for x in files(edited)]==[(x[0],x[2])for x in data]
 run('convert-pdf',edited,out/'edited.pdf','--embed-attachments');ep,_=pdf(out/'edited.pdf',files(edited));assert len(ep.pages)==3
 # Old two-argument writer without attachments retains its original generated ZIP bytes.
 for label,old in[('old',True),('new',False)]:run('create-writer-links',font,out/(label+'.ofd'),'--body-only',old=old)
 assert(out/'old.ofd').read_bytes()==(out/'new.ofd').read_bytes();r['oldWriterWithoutAttachmentsBytesUnchanged']=True
 merged=out/'merged.ofd';run('merge-ofd',merged,out/'new.ofd',source);assert[e[2]for e in files(merged)]==[e[2]for e in data]
 run('convert-pdf',merged,out/'merged.pdf','--embed-attachments');mp,_=pdf(out/'merged.pdf',files(merged));assert len(mp.pages)==4
 run('merge-ofd',out/'collision.ofd',source,source,exit=1);assert not(out/'collision.ofd').exists()
 bads=[{},dict(Attachments=None),dict(Attachments=[{}]),dict(Attachments=[dict(Metadata={},Payload=0)]),dict(Attachments=[dict(Metadata=dict(Name='x'))]),dict(Attachments=[row('x',-1)]),dict(Attachments=[row('x',999)]),dict(Attachments=[row('x',0,CreationDate='2026-11-04Z')]),dict(Attachments=[row('x',0)],Unknown=True),dict(Attachments=[dict(Metadata=dict(Name='x',Unknown=1),Payload=0)]),dict(Attachments=[row('x',0),row('late-invalid',999)])]
 for i,value in enumerate(bads):
  target=out/('bad'+str(i)+'.ofd');run('create-attached-document',font,plan('bad'+str(i),value),target,*payloads,exit=1);assert not target.exists()
 duplicate=out/'duplicate.json';duplicate.write_text('{"Attachments":[],"Attachments":[]}');run('create-attached-document',font,duplicate,out/'duplicate.ofd',*payloads,exit=1);assert not(out/'duplicate.ofd').exists()
 tiny=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
 run('create-attached-document',tiny,good,out/'missing-glyph.ofd',*payloads,exit=1);assert not(out/'missing-glyph.ofd').exists()
 oversized=out/'oversized.bin'
 with oversized.open('wb')as f:f.truncate(16*1024*1024+1)
 run('create-attached-document',font,plan('oversized',dict(Attachments=[row('x',0)])),out/'oversized.ofd',oversized,exit=1);assert not(out/'oversized.ofd').exists();oversized.unlink()
 sentinel=out/'existing.ofd';sentinel.write_bytes(b'preserve-existing');run('create-attached-document',font,good,sentinel,*payloads,exit=1);assert sentinel.read_bytes()==b'preserve-existing'
 assert not list(out.glob('.*.tmp'))and not list((out/'clean').iterdir())
 r.update(passed=True,sourceAttachments=len(data),originalJavaFinalAttachments=len(java),firstOnlyReplacementMatchesOriginal=True,extractedPdfPayloadSha256=hashes,pdfPages=dict(source=2,edited=3,merged=4),nativePagesByteEqual=2,defaultPdfOmissionRefused=True,generatedPathsIndependentOfDisplayNames=True,explicitPdfEmbeddingBytesPreserved=True,expectedNonzeroCalls=sum(x['expectedExitCode']!=0 for x in r['checks']),noFullRecoveryOrBundleCreated=True)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k!='checks'},ensure_ascii=False))
