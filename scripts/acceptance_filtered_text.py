#!/usr/bin/env python3
"""Real host/PageBlock source text selection, document scopes and read-only rendering controls."""
from pathlib import Path
import argparse,subprocess,json,os,zipfile,posixpath,hashlib,copy,struct,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');q='{http://www.ofdspec.org/2016}';report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,OCRorRedaction=False,WindowsTested=False,macOSTested=False)
def run(args,expected=0):
 v=subprocess.run([str(exe),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);report['checks'].append(dict(command=list(map(str,args)),actualExitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr.decode()));assert v.returncode==expected and b'Unhandled exception'not in v.stderr,(args,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1
 return v

def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def resolve(base,loc):return loc.lstrip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(base),loc))
def page_entries(data,doc=0):
 root=E.fromstring(data['OFD.xml']);dp=root.findall(q+'DocBody')[doc].find(q+'DocRoot').text;d=E.fromstring(data[dp]);return[(resolve(dp,p.attrib['BaseLoc']),E.fromstring(data[resolve(dp,p.attrib['BaseLoc'])]))for p in d.find(q+'Pages')]
def selected(data,ids=None,pages=None,doc=0):
 entries=page_entries(data,doc);out=[]
 for i in pages if pages is not None else range(len(entries)):
  content=entries[i][1].find(q+'Content')
  for text in content.iter(q+'TextObject')if content is not None else[]:
   for c in text.findall(q+'TextCode'):
    value=c.text or''
    if ids is None or text.attrib['ID']in ids and any(ord(x)>32 for x in value):out.append(value+'\n')
 return ''.join(out).encode('utf-8')
def write_zip(p,data):
 with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def export(source,name,ids=None,pages=None,doc=0):
 args=['export-text',source,w/name]
 if pages is not None:args.append(','.join(str(i+1)for i in pages))
 if ids is not None:args+=['--objects',','.join(sorted(ids,key=int))]
 if doc:args+=['--document',doc+1]
 run(args);expected=selected(parts(source),ids,pages,doc);assert(w/name).read_bytes()==expected;return len(expected)
try:
 source=r/'samples/documents/plain-text/source.ofd';original=source.read_bytes();data=parts(source);entries=page_entries(data);ids={next(entries[i][1].iter(q+'TextObject')).attrib['ID']for i in [0,1]};assert len(ids)==2
 sizes=[export(source,'all.txt'),export(source,'selected.txt',ids),export(source,'ordered.txt',ids,[1,0,1]),export(source,'none.txt',{'999999'})];assert sizes[-1]==0
 # Same source IDs and source order through nested PageBlock; Visible=false remains source text.
 nested=copy.deepcopy(data);path,page=entries[0];layer=page.find(q+'Content/'+q+'Layer');first=next(layer.iter(q+'TextObject'));layer.remove(first);block=E.Element(q+'PageBlock');block.append(first);layer.insert(0,block);first.set('Visible','false');nested[path]=E.tostring(page,encoding='utf-8',xml_declaration=True);write_zip(w/'nested-hidden.ofd',nested);export(w/'nested-hidden.ofd','nested-selected.txt',ids);assert(w/'nested-selected.txt').read_bytes()==selected(data,ids)
 # Two real DocBody scopes reuse every numeric resource/object ID but different literal content.
 multi=copy.deepcopy(data);ofd=E.fromstring(multi['OFD.xml']);second=copy.deepcopy(ofd.find(q+'DocBody'));second.find(q+'DocRoot').text='Doc_1/Document.xml';second.find(q+'DocInfo/'+q+'DocID').text='FILTER85DOC2';ofd.append(second);multi['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True)
 for n,b in data.items():
  if not n.startswith('Doc_0/'):continue
  if n.endswith('.xml'):
   xml=E.fromstring(b)
   for code in xml.iter(q+'TextCode'):code.text='Z'*len(code.text or'')
   b=E.tostring(xml,encoding='utf-8',xml_declaration=True)
  multi[n.replace('Doc_0/','Doc_1/',1)]=b
 write_zip(w/'multi.ofd',multi);export(w/'multi.ofd','doc1.txt',ids,doc=0);export(w/'multi.ofd','doc2.txt',ids,doc=1);assert(w/'doc1.txt').read_bytes()!=(w/'doc2.txt').read_bytes()
 # Extraction preserves exact source and existing independently parsed/rendered PDF.
 run(['convert-pdf',source,w/'source.pdf']);assert(w/'source.pdf').read_bytes()==(r/'samples/documents/plain-text/source.pdf').read_bytes();assert len(PdfReader(w/'source.pdf').pages)==7
 run(['render',source,1,400,300,w/'native.png'])
 with Image.open(w/'native.png')as x,Image.open(r/'samples/documents/plain-text/preview.png')as y:assert x.size==y.size and x.convert('RGB').tobytes()==y.convert('RGB').tobytes()
 plan=dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=8)]);(w/'edit.json').write_text(json.dumps(plan,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf').pages)==15
 for name in ['edited','merged']:
  current=parts(w/(name+'.ofd'));currentids={next(page_entries(current)[0][1].iter(q+'TextObject')).attrib['ID']};export(w/(name+'.ofd'),name+'-selected.txt',currentids)
 # Passive signed source extraction never reads payload and never claims signature validation.
 signed=copy.deepcopy(data);ofd=E.fromstring(signed['OFD.xml']);E.SubElement(ofd.find(q+'DocBody'),q+'Signatures').text='opaque-signature.xml';signed['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True);signed['opaque-signature.xml']=b'not-authenticated-not-XML';write_zip(w/'signed.ofd',signed);export(w/'signed.ofd','signed.txt',ids);assert(w/'signed.txt').read_bytes()==selected(data,ids);run(['convert-pdf',w/'signed.ofd',w/'signed.pdf'],1);assert not(w/'signed.pdf').exists()
 for i,args in enumerate([['--objects','0'],['--objects','abc'],['--objects',','.join([next(iter(ids))]*2)],['--objects','1,'],['--objects',','.join(str(i+1)for i in range(1025))],['--objects','1','--objects','2'],['--document','0'],['--unknown','1']]):
  target=w/f'bad-plan-{i}.txt';run(['export-text',w/'does-not-exist.ofd',target,*args],1);assert not target.exists()
 run(['export-text',source,w/'selected.txt','--objects',','.join(ids)],1);assert(w/'selected.txt').read_bytes()==selected(data,ids)
 for i,extra in enumerate([['1,999'],[','.join(['1']*129)]]):
  target=w/f'bad-pages-{i}.txt';run(['export-text',source,target,*extra,'--objects',','.join(ids)],1);assert not target.exists()
 denied=copy.deepcopy(data);document=E.fromstring(denied['Doc_0/Document.xml']);permission=E.SubElement(document,q+'Permissions');E.SubElement(permission,q+'Export').text='false';denied['Doc_0/Document.xml']=E.tostring(document,encoding='utf-8',xml_declaration=True);write_zip(w/'restricted.ofd',denied);run(['export-text',w/'restricted.ofd',w/'denied.txt','--objects',','.join(ids)],1);assert not(w/'denied.txt').exists()
 # Deliberate ZIP CRC mismatch in an actual page: no output and no crash.
 raw=bytearray(original)
 with zipfile.ZipFile(source)as z:info=z.getinfo(entries[0][0]);at=info.header_offset+30+len(info.filename.encode())+len(info.extra);raw[at+info.compress_size//2]^=1
 (w/'bad-crc.ofd').write_bytes(raw);run(['export-text',w/'bad-crc.ofd',w/'bad-crc.txt','--objects',','.join(ids)],1);assert not(w/'bad-crc.txt').exists()
 assert source.read_bytes()==original and not list(clean.iterdir())and not list(w.glob('*.tmp'));report.update(functionalPassed=True,selectedObjectIDs=sorted(ids,key=int),sourceEditedMergedPages=[7,8,15],independentXMLSelections=10,orderedRepeatedPagesPreserved=True,nestedHiddenSourceRetained=True,sameIDsTwoDocumentScopesIsolated=True,sourcePDFBytesAndNativePixelsUnchanged=True,originalSourceBytesUnchanged=True,NOT_VERIFIEDNotSignatureAuthentication=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
