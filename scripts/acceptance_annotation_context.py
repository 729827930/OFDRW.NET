#!/usr/bin/env python3
"""Published annotation edits on navigable/attached Chinese forms. No browser or remote write."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,json,os,struct,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def plan(name,ops):
 f=w/(name+'.json');f.write_text(json.dumps(dict(ModificationDate='2026-11-04',Operations=ops),ensure_ascii=False,indent=2)+'\n');return f
def pack(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def context(before,after):
 x=parts(before);y=parts(after);d=E.fromstring(x['Doc_0/Document.xml']);e=E.fromstring(y['Doc_0/Document.xml']);mut={'OFD.xml','Doc_0/Document.xml'};old=d.find(q+'Annotations')
 if old is not None:
  index=old.text.lstrip('/');mut.add(index)
  for page in E.fromstring(x[index]):mut.add(page.find(q+'FileLoc').text.lstrip('/'))
 assert all(y[n]==b for n,b in x.items()if n not in mut)
 for tag in ['Bookmarks','Outlines','Attachments']:
  assert E.tostring(d.find(q+tag))==E.tostring(e.find(q+tag)),tag
 pointer=d.find(q+'Attachments').text.lstrip('/');index=E.fromstring(x[pointer]);entry=index.find(q+'Attachment');payload=entry.find(q+'FileLoc').text.lstrip('/');assert entry.attrib['Visible']=='false'and x[payload]==y[payload]==b'owned payload';return mut
def near(x,y):assert abs(float(x)-float(y))<1e-10,(x,y)
def pdf(path,count=2,rotated=False):
 d=PdfReader(path,strict=True);assert len(d.pages)==count and set(d.named_destinations)=={'开始','横向','纵向','范围','结束'};assert[v for vv in d.attachments.values()for v in vv]==[b'owned payload'];point=d.named_destinations['开始'];near(point['/Left'],F(360,127)*(60 if rotated else 20));near(point['/Top'],F(360,127)*(80 if rotated else 60));near(point['/Zoom'],F(5,4));assert point['/Type']=='/XYZ';assert'中文表单'in''.join(d.pages[0].extract_text().split());return d
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;ds=[abs(v-u)for v,u in zip(aa.convert('RGB').tobytes(),bb.convert('RGB').tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(row);assert not any(ds),row
try:
 source=a.assets/'annotation-context-source.ofd';ins=json.loads(run(['inspect-annots',source]).stdout);old_id=ins[0]['Pages'][0]['Annotations'][0]['ID'];ops=[dict(Action='update',Page=1,Id=old_id,Boundary=[15,25,12,10],Color=[80,30,150,130],Creator='owned',LastModDate='2026-11-04',Remark='中文修改',ReadOnly=False),dict(Action='wrap-blocks',Page=1,Id=old_id,Depth=2),dict(Action='move',Page=1,Id=old_id,Destination=2),dict(Action='add-text',Page=1,Boundary=[35,25,50,14],Color=[20,100,40,255],Creator='owned',LastModDate='2026-11-04',ReadOnly=False,Text='中文测试',Font=1,Size=4,X=2,Y=7),dict(Action='add-image',Page=2,Boundary=[30,30,24,16],Alpha=165,Creator='owned',LastModDate='2026-11-04',ReadOnly=False,Rotation=270,Image=1)];f=plan('edits',ops)
 run(['edit-annots',f,w/'edited.ofd',source,a.assets/'annotation-progressive.jpg']);context(source,w/'edited.ofd');json.loads(run(['inspect-navigation',w/'edited.ofd']).stdout);json.loads(run(['inspect-attachments',w/'edited.ofd']).stdout);run(['extract-attachment',w/'edited.ofd','payload',w/'payload.txt']);assert(w/'payload.txt').read_bytes()==b'owned payload'
 # Remove only document context declarations in a separate control, retaining original opaque parts.
 control=parts(source);doc=E.fromstring(control['Doc_0/Document.xml'])
 for tag in ['Attachments','Bookmarks','Outlines']:doc.remove(doc.find(q+tag))
 control['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8');pack(w/'plain-control.ofd',control);run(['edit-annots',f,w/'paint-control.ofd',w/'plain-control.ofd',a.assets/'annotation-progressive.jpg'])
 for name in ['edited','paint-control']:
  flags=['--flatten-annotations']+(['--embed-attachments']if name=='edited'else[]);run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf'),*flags]);d=PdfReader(w/(name+'.pdf'),strict=True);assert len(d.pages)==2
  for page in [1,2]:
   run(['render',w/(name+'.ofd'),page,200,160,w/f'{name}-native-{page}.png']);v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(name+'.pdf')),str(w/f'{name}-cairo-{page}')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 pdf(w/'edited.pdf')
 for page in [1,2]:
  for backend in ['native','cairo']:pair(w/f'edited-{backend}-{page}.png',w/f'paint-control-{backend}-{page}.png',f'Context retained versus removed, {backend} page{page}')
 transform=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'transform.json').write_text(json.dumps(transform,indent=2)+'\n');run(['edit-ofd',w/'transform.json',w/'transformed.ofd',w/'edited.ofd']);run(['merge-ofd',w/'merged.ofd',w/'transformed.ofd',a.assets/'jpeg-annotation-source.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations','--embed-attachments']);pdf(w/'merged.pdf',5,True)
 original=parts(source);doc=E.fromstring(original['Doc_0/Document.xml']);ai=doc.find(q+'Attachments').text.lstrip('/');ni=doc.find(q+'Annotations').text.lstrip('/');np=E.fromstring(original[ni]).find(q+'Page/'+q+'FileLoc').text.lstrip('/')
 for number,payload in enumerate(['OFD.xml','Doc_0/Document.xml',ni,np]):
  data=dict(original);index=E.fromstring(data[ai]);index.find(q+'Attachment/'+q+'FileLoc').text='/'+payload;data[ai]=E.tostring(index,encoding='utf-8');bad=w/f'alias-{number}.ofd';pack(bad,data);target=w/f'refused-{number}.ofd'
  for existing in [False,True]:
   if existing:target.write_bytes(b'preserved-target')
   v=run(['edit-annots',f,target,bad,a.assets/'annotation-progressive.jpg'],1);assert'aliased'in v.stderr.lower();assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 # An attachment's corrupt ZIP CRC must fail during bounded copy, before a destination is published.
 bad=w/'corrupt-payload-crc.ofd';pack(bad,original)
 with zipfile.ZipFile(bad)as z:at=z.start_dir
 raw=bytearray(bad.read_bytes());payload=E.fromstring(original[ai]).find(q+'Attachment/'+q+'FileLoc').text.lstrip('/')
 while raw[at:at+4]==b'PK\x01\x02':
  n,e,c=struct.unpack_from('<HHH',raw,at+28);name=raw[at+46:at+46+n].decode('utf-8')
  if name==payload:raw[at+16]^=1;break
  at+=46+n+e+c
 else:raise AssertionError('Payload central header not found')
 bad.write_bytes(raw);target=w/'corrupt-refused.ofd'
 for existing in [False,True]:
  if existing:target.write_bytes(b'preserved-target')
  v=run(['edit-annots',f,target,bad,a.assets/'annotation-progressive.jpg'],1);assert('already exists'if existing else'crc')in v.stderr.lower();assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 for flags in [[],['--flatten-annotations']]:
  target=w/('missing-consent-'+str(len(flags))+'.pdf');run(['convert-pdf',w/'edited.ofd',target,*flags],1);assert not target.exists()
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,independentOriginalPartsAndNavigationExact=True,independentPdfPayloadAndDestination=True,scope='Existing supported document bookmarks/outlines and bounded passive attachment index/payloads retained through annotation editing. Links/opaque custom tags/signed or restricted inputs still refuse. Same-backend context controls are not cross-backend or GUI acceptance.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],calls=len(report['calls']),pixelPairs=len(report['pairs']))))
