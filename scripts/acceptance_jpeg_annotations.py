#!/usr/bin/env python3
"""Published JPEG annotation workflow; raw OFD, Pillow, pypdf and unchanged zero-error controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],push=False,deployment=False,browserCalls=0)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def plan(name,ops):
 f=w/(name+'.json');f.write_text(json.dumps(dict(ModificationDate='2026-11-04',Operations=ops),ensure_ascii=False,indent=2)+'\n');return f
def images(pdf):
 found={};seen=set()
 def visit(res):
  for ref in res.get('/XObject',{}).get_object().values()if'/XObject'in res else[]:
   key=(ref.idnum,ref.generation)
   if key in seen:continue
   seen.add(key);x=ref.get_object()
   if x['/Subtype']=='/Image'and x.get('/Filter')=='/DCTDecode':found[hashlib.sha256(x._data).hexdigest()]=(int(x['/Width']),int(x['/Height']))
   if'/Resources'in x:visit(x['/Resources'])
 for page in pdf.pages:visit(page['/Resources'])
 return found
def pair(left,right,label):
 with Image.open(left)as x,Image.open(right)as y:
  assert x.size==y.size;ds=[abs(a-b)for a,b in zip(x.convert('RGB').tobytes(),y.convert('RGB').tobytes())];r=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(r);assert not any(ds),r
def body_control(source,target):
 with zipfile.ZipFile(source)as z:
  parts={n:z.read(n)for n in z.namelist()};doc=E.fromstring(parts['Doc_0/Document.xml']);common=doc.find(q+'CommonData');maximum=int(common.find(q+'MaxUnitID').text);index=doc.find(q+'Annotations');ind=index.text.lstrip('/');entries=E.fromstring(parts[ind]);page_paths={p.attrib['ID']:'Doc_0/'+p.attrib['BaseLoc']for p in doc.find(q+'Pages')}
  for item in entries:
   notes=E.fromstring(parts[item.find(q+'FileLoc').text.lstrip('/')]);path=page_paths[item.attrib['PageID']];page=E.fromstring(parts[path]);content=page.find(q+'Content')
   for note in notes:
    appearance=note.find(q+'Appearance');primitive=copy.deepcopy(appearance.find('.//'+q+'ImageObject'));primitive.attrib['Boundary']=appearance.attrib['Boundary'];maximum+=1;layer=E.SubElement(content,q+'Layer',dict(ID=str(maximum),Type='Foreground'));layer.append(primitive)
   parts[path]=E.tostring(page,encoding='utf-8')
  doc.remove(index);common.find(q+'MaxUnitID').text=str(maximum);parts['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8')
  with zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
   for n,data in parts.items():out.writestr(n,data)
try:
 # Authored nonuniform color JPEGs supplement, rather than replace, the retained minimal sequential/progressive cases.
 rgb=Image.new('RGB',(24,16));rgb.putdata([((x*17+y*3)%256,(x*5+y*19)%256,(x*11+y*7)%256)for y in range(16)for x in range(24)])
 for progressive,name in [(False,'color-sequential.jpg'),(True,'color-progressive.jpg')]:rgb.save(w/name,format='JPEG',quality=93,subsampling=0,progressive=progressive)
 for name in ['annotation-sequential.jpg','annotation-progressive.jpg']:
  with Image.open(a.assets/name)as im:assert set(im.convert('RGB').get_flattened_data())=={(128,128,128)}
 ops=[]
 for page,rotation,image in [(1,90,1),(2,270,2)]:ops.append(dict(Action='add-image',Page=page,Boundary=[12,20,32,24],Alpha=165,Creator='owned',LastModDate='2026-11-04',Remark='中文图片批注',ReadOnly=False,Viewport=[16,24,24,16],Rotation=rotation,Image=image))
 v=run(['edit-annots',plan('add',ops),w/'ungrouped.ofd',a.assets/'jpeg-annotation-source.ofd',w/'color-sequential.jpg',w/'color-progressive.jpg']);ids=json.loads(v.stdout)['AddedIds'];run(['edit-annots',plan('groups',[dict(Action='wrap-blocks',Page=1,Id=ids[0],Depth=3)]),w/'annotated.ofd',w/'ungrouped.ofd']);inspection=json.loads(run(['inspect-annots',w/'annotated.ofd']).stdout);assert len(inspection[0]['Pages'])==2
 with zipfile.ZipFile(w/'annotated.ofd')as z:
  resources=[e for n in z.namelist()if n.endswith('.xml')for e in E.fromstring(z.read(n)).iter(q+'MultiMedia')];assert len(resources)==2
  for e,name in zip(resources,['color-sequential.jpg','color-progressive.jpg']):assert e.attrib['Format']=='JPEG'and z.read(e.find(q+'MediaFile').text.lstrip('/'))==(w/name).read_bytes()
 body_control(w/'annotated.ofd',w/'body-control.ofd')
 for name in ['annotated','body-control']:
  flags=['--flatten-annotations']if name=='annotated'else[];run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf'),*flags])
  pdf=PdfReader(w/(name+'.pdf'),strict=True);assert len(pdf.pages)==2;assert [''.join((p.extract_text()or'').split())for p in pdf.pages]==['中文表单','中文测试'];expected={hashlib.sha256((w/n).read_bytes()).hexdigest():(24,16)for n in ['color-sequential.jpg','color-progressive.jpg']};assert images(pdf)==expected
  for page in [1,2]:
   run(['render',w/(name+'.ofd'),page,200,160,w/(name+f'-native-{page}.png')]);v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(name+'.pdf')),str(w/(name+f'-cairo-{page}'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  for backend in ['native','cairo']:pair(w/f'annotated-{backend}-{page}.png',w/f'body-control-{backend}-{page}.png',f'{backend} page{page} annotation/body geometry alpha clip control')
 edit=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'edit.json').write_text(json.dumps(edit,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'annotated.ofd']);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',w/'annotated.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations']);assert len(PdfReader(w/'merged.pdf',strict=True).pages)==5
 run(['convert-pdf',a.assets/'jpeg-annotations-edited.ofd',w/'data.pdf','--flatten-annotations','--embed-attachments']);data=PdfReader(w/'data.pdf',strict=True);assert len(data.pages)==3 and list(data.named_destinations)==['图片'];assert[v for vv in data.attachments.values()for v in vv]==[b'owned payload']
 # Refusals are tested against both absent and existing destinations.
 (w/'truncated.jpg').write_bytes((w/'color-sequential.jpg').read_bytes()[:-2]);Image.new('CMYK',(8,8)).save(w/'unsupported-cmyk.jpg',format='JPEG')
 for name in ['truncated.jpg','unsupported-cmyk.jpg']:
  op=dict(ops[0],Image=1);f=plan('bad-'+name,[op]);target=w/('bad-'+name+'.ofd');run(['edit-annots',f,target,a.assets/'jpeg-annotation-source.ofd',w/name],1);assert not target.exists();target.write_bytes(b'preserved-target');run(['edit-annots',f,target,a.assets/'jpeg-annotation-source.ofd',w/name],1);assert target.read_bytes()==b'preserved-target'
 no=w/'no-consent.pdf';run(['convert-pdf',w/'annotated.ofd',no],1);assert not no.exists();no.write_bytes(b'preserved-target');run(['convert-pdf',w/'annotated.ofd',no],1);assert no.read_bytes()==b'preserved-target'
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,independentDctStreamsMatchOriginal=True,independentPillowMinimalJpegsExact128=True,independentPdfUnicodeNavigationAttachments=True,scope='PNG and bounded JPEG Watermark primitives only; body-control equivalence within each backend, not cross-backend pixel equality or a certified digital seal.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],calls=len(report['calls']),pixelPairs=len(report['pairs']))))
