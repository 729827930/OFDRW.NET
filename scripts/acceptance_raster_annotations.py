#!/usr/bin/env python3
"""Published image-annotation workflow; source bytes/metadata and strict paint controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,base64,io,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image,__version__ as pillow_version
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],references=[],structures=[],pairs=[],pdfImages=[],pillowVersion=pillow_version,browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pixels(path):
 with Image.open(path)as im:return im.convert('RGBA')
def pair(actual,control,label):
 x=pixels(actual);y=pixels(control);assert x.size==y.size;ds=[abs(v-u)for v,u in zip(x.tobytes(),y.tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(row);assert not any(ds),row

def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def resolve(base,loc):return posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc))
def media(data):
 rows={};ofd=E.fromstring(data['OFD.xml']);document=resolve('',ofd.find(q+'DocBody/'+q+'DocRoot').text);doc=E.fromstring(data[document]);common=doc.find(q+'CommonData')
 for pointer in common:
  if pointer.tag not in [q+'PublicRes',q+'DocumentRes']:continue
  name=resolve(posixpath.dirname(document),pointer.text);root=E.fromstring(data[name]);assert root.tag==q+'Res';base=resolve(posixpath.dirname(name),root.attrib.get('BaseLoc','.'))
  for node in root.iter(q+'MultiMedia'):
   loc=resolve(base,node.find(q+'MediaFile').text);key=node.attrib['ID'];assert key not in rows;rows[key]=(node.attrib['Format'],loc,data[loc])
 return rows

def svg_structure(actual,control,source,source_control,label):
 aa=validate(actual.read_bytes());bb=validate(control.read_bytes());am=aa.find(s+'metadata');bm=bb.find(s+'metadata');a_meta=json.loads(am.text);b_meta=json.loads(bm.text);da=E.fromstring(a_meta.pop('DocInfoXML'));db=E.fromstring(b_meta.pop('DocInfoXML'));assert a_meta==b_meta
 ids=[]
 for info,ofd in [(da,source),(db,source_control)]:
  root=E.fromstring(parts(ofd)['OFD.xml']);expected=root.find(q+'DocBody/'+q+'DocInfo/'+q+'DocID').text;node=info.find(q+'DocID');assert node.text==expected;ids.append(node.text);info.remove(node)
 assert ids[0]!=ids[1]and E.tostring(da)==E.tostring(db);aa.remove(am);bb.remove(bm);assert E.tostring(aa)==E.tostring(bb);report['structures'].append(dict(label=label,paintTreeExact=True,allOtherMetadataExact=True,inputSpecificDocIdsValidated=True,rawSvgBytesEqual=actual.read_bytes()==control.read_bytes(),rawDifference='DocInfoXML/DocID only'))

def check_pdf_images(pdf,expected,label):
 seen=set();rows=[]
 def walk(resources):
  for ref in resources.get('/XObject',{}).get_object().values()if '/XObject'in resources else []:
   obj=ref.get_object();key=(ref.idnum,ref.generation)if hasattr(ref,'idnum')else id(obj)
   if key in seen:continue
   seen.add(key)
   if obj.get('/Subtype')=='/Form':walk(obj.get('/Resources',{}))
   elif obj.get('/Subtype')=='/Image'and obj.get('/ColorSpace')=='/DeviceRGB':
    width=int(obj['/Width']);height=int(obj['/Height']);raw=obj.get_data();assert len(raw)==width*height*3;alpha=obj['/SMask'].get_object().get_data()if '/SMask'in obj else bytes([255])*(width*height);assert len(alpha)==width*height;rgba=bytes(v for i in range(width*height)for v in [*raw[i*3:i*3+3],alpha[i]]);assert any(im.size==(width,height)and im.tobytes()==rgba for im in expected);rows.append(dict(width=width,height=height,decodedRgbaExact=True))
 for page in pdf.pages:walk(page['/Resources'])
 assert len(rows)==4;report['pdfImages'].append(dict(label=label,images=rows))
try:
 names=['rgb565.bmp','palette.bmp','transparent.gif','deflate.tif'];inputs=[a.assets/('annotation-'+n)for n in names];refs=[a.assets/('annotation-'+n+'-reference.png')for n in names];expected=[pixels(v)for v in refs]
 for name,source,reference in zip(names,inputs,refs):
  x=pixels(source);y=pixels(reference);assert x.size==y.size;ds=[abs(v-u)for v,u in zip(x.tobytes(),y.tobytes())];row=dict(input=name,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['references'].append(row);assert not any(ds),row
 operations=[]
 for i in range(4):
  for page in [1,2]:operations.append(dict(Action='add-image',Page=page,Image=i+1,Boundary=[12+20*i,24,18,24],Alpha=165 if page==1 else 255,Creator='owned',LastModDate='2026-11-04',ReadOnly=False,Rotation=(i if page==1 else(i+1)%4)*90,Viewport=[15,25,75,25]))
 (w/'add.json').write_text(json.dumps(dict(ModificationDate='2026-11-04',Operations=operations),indent=2)+'\n');source=a.assets/'raster-annotation-source.ofd';ids={}
 for label,images in [('actual',inputs),('control',refs)]:
  v=run(['edit-annots',w/'add.json',w/(label+'.ofd'),source,*images]);ids[label]=json.loads(v.stdout)['AddedIds'];assert len(ids[label])==8
  wraps=dict(ModificationDate='2026-11-04',Operations=[dict(Action='wrap-blocks',Page=1,Id=ids[label][0],Depth=2)]);(w/(label+'-wrap.json')).write_text(json.dumps(wraps)+'\n');run(['edit-annots',w/(label+'-wrap.json'),w/(label+'-grouped.ofd'),w/(label+'.ofd')]);json.loads(run(['inspect-annots',w/(label+'-grouped.ofd')]).stdout)
 actual=w/'actual-grouped.ofd';control=w/'control-grouped.ofd';resources=media(parts(actual));assert len(resources)==4
 for f,loc,raw in resources.values():assert any(raw==v.read_bytes()for v in inputs)and loc.endswith(dict(BMP='.bmp',GIF='.gif',TIFF='.tif')[f])
 for label,ofd in [('actual',actual),('control',control)]:
  run(['convert-pdf',ofd,w/(label+'.pdf'),'--flatten-annotations']);pdf=PdfReader(w/(label+'.pdf'),strict=True);assert len(pdf.pages)==2 and all('中文表单'in''.join(pg.extract_text().split())for pg in pdf.pages);check_pdf_images(pdf,expected,label)
  for page in [1,2]:
   run(['render',ofd,page,200,160,w/f'{label}-{page}.png']);run(['export-svg',ofd,page,2,w/f'{label}-{page}.svg','--flatten-annotations']);render(w/f'{label}-{page}.svg',w/f'{label}-{page}-svg.png');v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-{page}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  svg_structure(w/f'actual-{page}.svg',w/f'control-{page}.svg',actual,control,f'page{page}')
  for suffix,backend in [('.png','Native'),('-cairo.png','Cairo'),('-svg.png','RSVG')]:pair(w/f'actual-{page}{suffix}',w/f'control-{page}{suffix}',f'{backend} page{page}')
 update=dict(ModificationDate='2026-11-04',Operations=[dict(Action='update-image',Page=1,Id=ids['actual'][0],Image=1,Boundary=[12,24,18,24],Creator='owned',LastModDate='2026-11-04',ReadOnly=False)]);(w/'update.json').write_text(json.dumps(update)+'\n');run(['edit-annots',w/'update.json',w/'updated.ofd',actual,inputs[3]]);updated=parts(w/'updated.ofd');updated_media=media(updated);selected=[n for part,raw in updated.items()if part.endswith('.xml')for n in E.fromstring(raw).iter(q+'Annot')if n.attrib.get('ID')==str(ids['actual'][0])];assert len(selected)==1;image=selected[0].find('.//'+q+'ImageObject');f,_,raw=updated_media[image.attrib['ResourceID']];assert f=='TIFF'and raw==inputs[3].read_bytes()
 context=a.assets/'raster-annotation-context.ofd';edit=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'edit.json').write_text(json.dumps(edit)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',context]);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations','--embed-attachments']);pdf=PdfReader(w/'merged.pdf',strict=True);assert len(pdf.pages)==5 and len(pdf.named_destinations)==1 and[v for vv in pdf.attachments.values()for v in vv]==[b'owned payload191']
 data=parts(actual);gif=next(loc for f,loc,raw in media(data).values()if f=='GIF');data[gif]=data[gif][:-1]
 for name,raw in list(data.items()):
  if not name.endswith('.xml'):continue
  x=E.fromstring(raw)
  if x.tag==q+'PageAnnot':
   for note in x:note.set('Visible','false')
   data[name]=E.tostring(x,encoding='utf-8')
 with zipfile.ZipFile(w/'hidden-bad.ofd','x',zipfile.ZIP_DEFLATED)as z:
  for n,raw in data.items():z.writestr(n,raw)
 bad=inputs[3].read_bytes()[:-1];(w/'bad.tif').write_bytes(bad)
 for kind in ['hidden','add']:
  target=w/('refused-'+kind+('.pdf'if kind=='hidden'else'.ofd'))
  for existing in [False,True]:
   if existing:target.write_bytes(b'preserved-target')
   args=['convert-pdf',w/'hidden-bad.ofd',target,'--flatten-annotations']if kind=='hidden'else['edit-annots',w/'add.json',target,source,w/'bad.tif',*inputs[1:]];run(args,1);assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 assert not list((w/'clean').iterdir());report.update(functionalPassed=True,originalImageBytesRetained=True,contextNavigationAndAttachmentRetained=True,scope='Selected existing codecs and Watermark appearance only. Input-specific DocID verified separately; no whole SVG/PDF byte equality or all-renderer equivalence. Original JPEG/GIF/TIFF/visual false and HTML restriction unchanged.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],cliCalls=len(report['calls']),references=len(report['references']),sameBackendPairs=len(report['pairs']))))
