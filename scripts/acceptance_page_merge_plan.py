#!/usr/bin/env python3
"""Explicit interleaved OFD pages: independent XML text/order, PDF, native images and CLI failures."""
from pathlib import Path
import argparse,copy,hashlib,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIUnverified=True)
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def run(args,expected=0):
 v=subprocess.run([str(exe),*map(str,args)],cwd=clean,env=env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=list(map(str,args)),exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and'Unhandled exception'not in v.stderr,(args,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1;assert not v.stdout
 return v

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def pages(path,doc=0):
 data=parts(path);ofd=E.fromstring(data['OFD.xml']);dp=ofd.findall(q+'DocBody')[doc].find(q+'DocRoot').text;document=E.fromstring(data[dp]);result=[]
 for page in document.find(q+'Pages'):
  loc=page.attrib['BaseLoc'];loc=loc.lstrip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(dp),loc));node=E.fromstring(data[loc]);result.append(''.join(c.text or''for c in node.iter(q+'TextCode')))
 return result

def merge(name,plan,inputs):
 file=w/(name+'.json');file.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n');output=w/(name+'.ofd');v=run(['merge-pages',file,output,*inputs]);return output,json.loads(v.stdout)
def text(s):return''.join(s.split())
try:
 left=w/'left';right=w/'right';left.mkdir();right.mkdir();source=r/'samples/documents/plain-text/source.ofd';left_source=left/'shared.ofd';left_source.write_bytes(source.read_bytes());data=parts(source);assert not any(list(E.fromstring(b).iter(q+'CGTransform'))for n,b in data.items()if n.endswith('.xml'))
 for n,b in list(data.items()):
  if n.endswith('.xml'):
   node=E.fromstring(b)
   for code in node.iter(q+'TextCode'):code.text='Z'*len(code.text or'')
   if n=='OFD.xml':
    node.find(q+'DocBody/'+q+'DocInfo/'+q+'DocID').text='PAGE-MERGE-B';info=node.find(q+'DocBody/'+q+'DocInfo');title=info.find(q+'Title')
    if title is None:title=E.SubElement(info,q+'Title')
    title.text='Chosen source B'
   data[n]=E.tostring(node,encoding='utf-8',xml_declaration=True)
 right_source=right/'shared.ofd';write(right_source,data);before=[sha(left_source),sha(right_source)];inputs=[left_source,right_source];original=[pages(p)for p in inputs]
 plan=dict(selections=[dict(source=1,pages=[3,1]),dict(source=2,pages=[2]),dict(source=1,pages=[3])],metadataSource=dict(source=2))
 out,meta=merge('selected',plan,inputs);expected=[original[0][2],original[0][0],original[1][1],original[0][2]];assert pages(out)==expected and meta['PageCount']==4 and meta['Selections']==3
 xml=E.fromstring(parts(out)['OFD.xml']);assert xml.find(q+'DocBody/'+q+'DocInfo/'+q+'Title').text=='Chosen source B';run(['convert-pdf',out,w/'selected.pdf']);pdf=PdfReader(w/'selected.pdf');assert len(pdf.pages)==4
 for page,expected_text in zip(pdf.pages,expected):assert text(page.extract_text())==text(expected_text)
 # Duplicate source occurrences preserve visible content, fonts and exact existing native scene.
 for i,(source,page)in enumerate([(left_source,3),(left_source,1),(right_source,2),(left_source,3)],1):
  run(['render',source,page,320,240,w/f'input-{i}.png']);run(['render',out,i,320,240,w/f'output-{i}.png'])
  with Image.open(w/f'input-{i}.png')as a1,Image.open(w/f'output-{i}.png')as b1:assert a1.size==b1.size and a1.convert('RGB').tobytes()==b1.convert('RGB').tobytes()
 again,_=merge('again',plan,inputs);assert out.read_bytes()==again.read_bytes()
 all_out,all_meta=merge('all',dict(selections=[dict(source=1,pages=[]),dict(source=2,pages=None)]),inputs);assert all_meta['PageCount']==14 and pages(all_out)==original[0]+original[1]
 # Two DocBody scopes reuse all numeric IDs with different source literal values.
 multi=parts(left_source);ofd=E.fromstring(multi['OFD.xml']);second=copy.deepcopy(E.fromstring(data['OFD.xml']).find(q+'DocBody'));second.find(q+'DocRoot').text='Doc_1/Document.xml';ofd.append(second);multi['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True)
 for n,b in data.items():
  if n.startswith('Doc_0/'):multi[n.replace('Doc_0/','Doc_1/',1)]=b
 write(w/'multi.ofd',multi);multi_out,mm=merge('multi-selected',dict(selections=[dict(source=1,document=2,pages=[2]),dict(source=1,document=1,pages=[1]),dict(source=1,document=2,pages=[2])],metadataSource=dict(source=1,document=2)),[w/'multi.ofd']);assert pages(multi_out)==[original[1][1],original[0][0],original[1][1]] and mm['PageCount']==3;run(['convert-pdf',multi_out,w/'multi-selected.pdf']);assert[text(p.extract_text())for p in PdfReader(w/'multi-selected.pdf').pages]==list(map(text,pages(multi_out)))
 # Existing navigation must not silently dangle when a target is omitted.
 nav=r/'samples/documents/rectangle-navigation/source.ofd';nav_out,nm=merge('navigation',dict(selections=[dict(source=1,pages=[2,1,2])]),[nav]);assert nm['PageCount']==3;run(['convert-pdf',nav_out,w/'navigation.pdf','--flatten-annotations','--embed-attachments']);navpdf=PdfReader(w/'navigation.pdf');assert len(navpdf.pages)==3
 # Actual typed links remain PDF annotations after selection/repetition.
 annots=[(i,a.get_object())for i,page in enumerate(navpdf.pages)for a in page.get('/Annots',[])];assert annots and all(v['/Subtype']=='/Link'for i,v in annots)
 target_refs={page.indirect_reference.idnum:i for i,page in enumerate(navpdf.pages)}
 for i,annot in annots:
  dest=annot.get('/Dest')or annot.get('/A',{}).get('/D');assert dest is not None and dest[0].idnum in target_refs
 targets=[[target_refs[(a.get('/Dest')or a.get('/A',{}).get('/D'))[0].idnum]for a in [x.get_object()for x in page.get('/Annots',[])]]for page in navpdf.pages];assert list(map(sorted,targets))==[[1],[0,1],[1]]
 navdata=parts(nav);attachment_index=E.fromstring(navdata['Doc_0/Attachments/OfdrwNet-Index.xml']);original_payloads=[]
 for item in attachment_index:
  loc=item.find(q+'FileLoc').text;loc=loc.lstrip('/')if loc.startswith('/')else posixpath.normpath(posixpath.join('Doc_0/Attachments',loc));original_payloads.append(hashlib.sha256(navdata[loc]).hexdigest())
 decoded_payloads=[hashlib.sha256(payload).hexdigest()for values in navpdf.attachments.values()for payload in values];assert sorted(decoded_payloads)==sorted(original_payloads)
 missing=w/'missing-navigation-target.json';missing.write_text(json.dumps(dict(selections=[dict(source=1,pages=[1])])));run(['merge-pages',missing,w/'dangling.ofd',nav],1);assert not(w/'dangling.ofd').exists()
 # All invalid plans below must refuse before the missing explicit file is opened.
 invalid=[{},dict(selections=[]),dict(selections=[dict(source=0)]),dict(selections=[dict(source=2)]),dict(selections=[dict(source=1,document=0)]),dict(selections=[dict(source=1,pages=[0])]),dict(selections=[dict(source=1,pages='1')]),dict(selections=[dict(source=1,path='unrequested.ofd')]),dict(selections=[dict(source=1)]*129),dict(selections=[dict(source=1,pages=[1]*1001)]),dict(selections=[dict(source=1)],metadataSource=dict(source=1,document=2))]
 for i,bad in enumerate(invalid):
  p=w/f'bad-plan-{i}.json';p.write_text(json.dumps(bad));target=w/f'bad-plan-{i}.ofd';failure=run(['merge-pages',p,target,w/'missing.ofd'],1);assert not target.exists()and'Could not find'not in failure.stderr
 p=w/'duplicate-property.json';p.write_text('{"selections":[{"source":1,"source":1}]}');run(['merge-pages',p,w/'duplicate-property.ofd',w/'missing.ofd'],1);assert not(w/'duplicate-property.ofd').exists()
 for name,bad in [('bad-page',dict(selections=[dict(source=1,pages=[1,9999])])),('bad-document',dict(selections=[dict(source=1,document=9,pages=[1])]))]:
  p=w/(name+'.json');p.write_text(json.dumps(bad));target=w/(name+'.ofd');run(['merge-pages',p,target,left_source],1);assert not target.exists()
 # Signed source appearance/authentication is not faked by selected-page copying.
 signed=parts(left_source);ofd=E.fromstring(signed['OFD.xml']);E.SubElement(ofd.find(q+'DocBody'),q+'Signatures').text='not-read.xml';signed['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True);write(w/'signed.ofd',signed);p=w/'one-page.json';p.write_text(json.dumps(dict(selections=[dict(source=1,pages=[1])])));run(['merge-pages',p,w/'signed-out.ofd',w/'signed.ofd'],1);assert not(w/'signed-out.ofd').exists();(w/'broken.ofd').write_bytes(b'PKbroken');run(['merge-pages',p,w/'broken-out.ofd',w/'broken.ofd'],1);assert not(w/'broken-out.ofd').exists()
 run(['merge-pages',w/'selected.json',out,*inputs],1);assert pages(out)==expected and[sha(left_source),sha(right_source)]==before;assert not list(clean.iterdir())and not list(w.glob('*.tmp'))
 report.update(functionalPassed=True,sourcePages=[7,7],selectedPages=4,multiDocumentSelectedPages=3,allPagesOutput=14,nativeExactPairs=4,independentPDFSourceTextPages=7,sameBasenameIndependentSourcesPreserved=True,navigationAnnotations=len(annots),exactPDFLinkTargets=targets,independentPDFAttachmentPayloads=len(decoded_payloads),missingNavigationTargetRefused=True,sourceInputsBytesUnchanged=True,signedInputRefused=True,allChildProcessesAndReadHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
