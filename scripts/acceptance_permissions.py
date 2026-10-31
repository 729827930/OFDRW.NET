#!/usr/bin/env python3
"""Bounded permission declarations, safe admission, independent ZIP/XML/PDF and pixels.
No DRM, clock, auth, print counter or screenshot enforcement; original visual failures stay.
"""
from pathlib import Path
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Optimized acceptance is forbidden')
p=argparse.ArgumentParser()
for k in ['published','dotnet-root','work-dir']:p.add_argument('--'+k,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir()
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';source=root/'samples/documents/planar-tiff/source.ofd'
r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,DRMOrAuthorizationEnforced=False,checks=[],nativePairs=[],PDFPairs=[],PDFMetadata=[],pixelTolerance=0)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v

def plan(name,data):
 p=w/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return p

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def document(path):return E.fromstring(parts(path)['Doc_0/Document.xml'])
def signature(e):return None if e is None else(e.tag,sorted(e.attrib.items()),e.text if len(e)==0 else None,[signature(c)for c in e])
def permission(path):return document(path).find(q+'Permissions')
def mutate(name,node):
 data=parts(source);doc=E.fromstring(data['Doc_0/Document.xml']);doc.insert(1,node);data['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8');p=w/(name+'.ofd')
 with zipfile.ZipFile(p,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
 return p

def transform_pair(label,base,permitted):
 data=dict(modificationDate='2026-10-31',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)])
 edit=plan('edit',data);out=[]
 for n,p in [(label+'-control',base),(label,permitted)]:
  edited=w/(n+'-edited.ofd');merged=w/(n+'-merged.ofd');run(['edit-ofd',edit,edited,p]);run(['merge-ofd',merged,edited,source if label=='combo'else p]);out.append((n,p,edited,merged))
 for index,kind,count in [(1,'source',4),(2,'edited',5),(3,'merged',9)]:
  paths=[v[index]for v in out];readers=[]
  for n,path in zip([label+'-control',label],paths):
   target=w/(n+'-'+kind+'.pdf');run(['convert-pdf',path,target,'--flatten-annotations','--embed-attachments']);pr=PdfReader(target);assert len(pr.pages)==count;readers.append(pr)
   with zipfile.ZipFile(path)as z:
    ofd=E.fromstring(z.read('OFD.xml'));documents=[E.fromstring(z.read(d.find(q+'DocRoot').text))for d in ofd.findall(q+'DocBody')]
   for i,doc in enumerate(documents):
    node=doc.find(q+'Permissions');raw=pr.metadata.get('/OfdPermissions'+str(i));assert(raw is None)==(node is None)
    if node is not None:assert signature(E.fromstring(raw))==signature(node)
   r['PDFMetadata'].append(dict(file=target.name,pages=count,permissionMetadataMatchesOFD=True))
  assert[''.join((p.extract_text()or'').split())for p in readers[0].pages]==[''.join((p.extract_text()or'').split())for p in readers[1].pages];assert any('中文'in(p.extract_text()or'')for p in readers[1].pages)
  assert readers[0].attachments==readers[1].attachments
  for page in [1,2,count]:
   size=(180,200)if kind!='source'and page==2 else(200,180);outputs=[]
   for n,path in zip([label+'-control',label],paths):
    png=w/(n+'-'+kind+'-'+str(page)+'.png');run(['render',path,page,*size,png]);outputs.append(Image.open(png).convert('RGB'))
   assert outputs[0].size==outputs[1].size and outputs[0].tobytes()==outputs[1].tobytes();r['nativePairs'].append([label,kind,page])
  for tool in ['pdftoppm','pdftocairo']:
   outputs=[]
   for n in[label+'-control',label]:
    target=w/(n+'-'+kind+'-'+tool);run(['/usr/bin/'+tool,'-f','1','-l','1','-png','-singlefile','-scale-to-x','200','-scale-to-y','180',w/(n+'-'+kind+'.pdf'),target],external=True);outputs.append(Image.open(target.with_suffix('.png')).convert('RGB'))
   assert outputs[0].tobytes()==outputs[1].tobytes();r['PDFPairs'].append([label,kind,tool])
  assert permission(paths[0])is None and signature(permission(paths[1]))==signature(permission(permitted))
 return out
try:
 allow=plan('allow',dict(permissions=dict(edit=True,annot=True,export=True,signature=True,watermark=True,printScreen=True,print=dict(printable=True,copies=-1))))
 clear=plan('clear',dict(permissions=None));permitted=w/'source.ofd';run(['edit-permissions',allow,permitted,source]);original=parts(source);updated=parts(permitted);assert original.keys()==updated.keys()
 assert all(original[n]==updated[n]for n in original if n!='Doc_0/Document.xml')
 for n in['Pages','CommonData']:assert signature(document(source).find(q+n))==signature(document(permitted).find(q+n))
 inspect=json.loads(run(['inspect-permissions',permitted]).stdout);assert inspect['Present']and inspect['Effective']['IsUnrestricted']
 repeated=w/'repeated.ofd';run(['edit-permissions',allow,repeated,permitted]);assert parts(repeated)==updated
 cleared=w/'cleared.ofd';run(['edit-permissions',clear,cleared,permitted]);assert permission(cleared)is None
 transform_pair('plain',source,permitted)
 # Composition with supported annotation, attachment and navigation subset in dependency order.
 ap=plan('annot',dict(ModificationDate='2026-10-31',Operations=[dict(Action='add',Page=1,Boundary=[2,2,12,8],Color=[30,90,180,255],Creator='OFD sample',LastModDate='2026-10-31',Remark='中文 permission control')]))
 aa=w/'annotated.ofd';run(['edit-annots',ap,aa,source]);payload=w/'payload.txt';payload.write_text('中文 OFD attachment\n');at=plan('attach',dict(Operations=[dict(Action='add',Id='note',Name='中文.txt',Payload=0,Format='text/plain')]))
 ab=w/'attached.ofd';run(['edit-attachments',at,ab,aa,payload]);nav=plan('navigation',dict(Bookmarks=[dict(Name='起点',Page=1)],Outlines=[dict(Title='中文 OFD',Bookmark='起点')]))
 combo=w/'combo-control.ofd';run(['edit-navigation',nav,combo,ab]);cp=w/'combo.ofd';run(['edit-permissions',allow,cp,combo]);transform_pair('combo',combo,cp)
 for path in[w/'combo-source.pdf',w/'combo-edited.pdf',w/'combo-merged.pdf']:
  pr=PdfReader(path);assert any(b==payload.read_bytes()for values in pr.attachments.values()for b in values)and pr.outline
 # Original restrictive inputs remain refusal inputs; every gate must leave no target.
 variants=[('flag-'+n,dict(permissions={n:False}))for n in['edit','annot','export','signature','watermark','printScreen']]+[('print',dict(permissions=dict(print=dict(printable=False)))),('copies0',dict(permissions=dict(print=dict(copies=0)))),('copies1',dict(permissions=dict(print=dict(copies=1)))),('period',dict(permissions=dict(validPeriod={}))),('dated',dict(permissions=dict(validPeriod=dict(startDate='2020-01-01T00:00:00',endDate='2021-01-01T00:00:00'))))]
 for name,value in variants:
  rp=w/(name+'.ofd');run(['edit-permissions',plan(name,value),rp,source]);assert not json.loads(run(['inspect-permissions',rp]).stdout)['Effective']['IsUnrestricted']
  for kind,args in [('pdf',['convert-pdf',rp,w/'denied.pdf']),('native',['render',rp,1,20,20,w/'denied.png']),('clear',['edit-permissions',clear,w/'denied.ofd',rp]),('edit',['edit-ofd',w/'edit.json',w/'denied.ofd',rp]),('merge',['merge-ofd',w/'denied.ofd',rp,source]),('text',['extract-region',rp,1,0,0,100,90])]:
   v=run(args,1);assert 'Unsupported:'in v.stderr
   assert not any((w/n).exists()for n in['denied.pdf','denied.png','denied.ofd'])
 malformed=['{"permissions":{},"permissions":null}','{"permissions":{"unknown":true}}','{"permissions":{"edit":1}}','{"permissions":{"validPeriod":{"startDate":"2023-02-29T00:00:00"}}}','{"permissions":{"validPeriod":{"startDate":"2024-01-01T24:00:00"}}}','{"permissions":{"print":{"copies":2147483648}}}','{"permissions":{"validPeriod":{"startDate":"2024-01-01T00:00:00Z"}}}','{"permissions":{"validPeriod":{"startDate":"2024-01-01T00:00:01","endDate":"2024-01-01T00:00:00"}}}']
 for i,text in enumerate(malformed):
  p=w/('bad'+str(i)+'.json');p.write_text(text);run(['edit-permissions',p,w/'denied.ofd',w/'missing-source.ofd'],1);assert not(w/'denied.ofd').exists()
 for name,xml in [('duplicate','<Permissions/><Permissions/>'),('foreign','<Permissions xmlns="urn:unknown"/>'),('unknown','<Permissions><Future/></Permissions>'),('huge','<Permissions><Edit>'+('x'*8193)+'</Edit></Permissions>')]:
  data=parts(source);doc=E.fromstring(data['Doc_0/Document.xml']);container=E.fromstring('<x xmlns="http://www.ofdspec.org/2016">'+xml+'</x>')
  for node in container:doc.insert(1,node)
  data['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8');path=w/(name+'.ofd')
  with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
   for n,b in data.items():z.writestr(n,b)
  run(['inspect-permissions',path],1)
 assert not list(clean.iterdir());r.update(functionalPassed=True,sourceEditedMergedPages=[4,5,9],expectedRefusals=sum(v['expectedExitCode']!=0 for v in r['checks']),allOtherPartsRawIdentical=True,existingRestrictedDeclarationCannotBeCleared=True,anyValidPeriodRefusesTransform=True,independentZIPAndXMLRead=True,orderedUnicodeAndAttachmentBytesAndNavigationPreserved=True)
finally:(w/'report.json').write_text(json.dumps(r,indent=2,ensure_ascii=False)+'\n')
print(json.dumps({k:v for k,v in r.items()if k!='checks'},ensure_ascii=False))
