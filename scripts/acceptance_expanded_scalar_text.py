#!/usr/bin/env python3
"""Offline independent checks for multi-path annotation appearances.
Same-backend comparisons use explicit body-object controls, not self round trips.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
import io
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'expanded-scalar-text';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));N='{http://www.ofdspec.org/2016}';r=dict(passed=False,calls=[],pairs=[],pdfPages=0,geometryChecks=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr);return v.stdout
def parse(path):
 with zipfile.ZipFile(path)as z:
  resolve=lambda base,part:posixpath.normpath(posixpath.join(posixpath.dirname(base),part)).lstrip('/')
  dp=E.fromstring(z.read('OFD.xml')).find('.//'+N+'DocRoot').text;doc=E.fromstring(z.read(dp));default=doc.find(N+'CommonData/'+N+'PageArea/'+N+'PhysicalBox');refs=list(doc.find(N+'Pages'));notes={};pointer=doc.find(N+'Annotations')
  if pointer is not None:
   index=resolve(dp,pointer.text)
   for page in E.fromstring(z.read(index)):
    loc=resolve(index,page.find(N+'FileLoc').text);notes[page.attrib['PageID']]=list(E.fromstring(z.read(loc)))
  pages=[]
  for ref in refs:
   page=E.fromstring(z.read(resolve(dp,ref.attrib['BaseLoc'])));box=page.find(N+'Area/'+N+'PhysicalBox');box=box if box is not None else default;pages.append((list(map(float,box.text.split())),notes.get(ref.attrib['ID'],[])))
  binary=sorted(hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.endswith('.xml'))
  return pages,binary

def transformed(name,operations,source):
 plan=w/(name+'.json');plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=operations)));out=w/(name+'.ofd');run(['edit-ofd',plan,out,source]);return out

def compare(label,source,control):
 pages,_=parse(source);assert len(pages)==len(parse(control)[0]);docs={}
 for kind,file in [('actual',source),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',file,pdf,'--flatten-annotations']);doc=PdfReader(pdf,strict=True);docs[kind]=doc;assert len(doc.pages)==len(pages);r['pdfPages']+=len(pages)
  for n,(box,notes)in enumerate(pages,1):
   width=int(box[2]*2);height=int(box[3]*2);prefix=w/f'{label}-{kind}-{n}';run(['render',file,n,width,height,prefix.with_suffix('.png')]);svg=prefix.with_suffix('.svg');run(['export-svg',file,n,2,svg,'--flatten-annotations']);validate(svg.read_bytes());render(svg,w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(n),'-l',str(n),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-pdf'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
   page=doc.pages[n-1];assert page.extract_text()is not None;assert not page.get('/Annots');assert abs(float(page.mediabox.width)-box[2]*72/25.4)<1e-6;assert abs(float(page.mediabox.height)-box[3]*72/25.4)<1e-6
 for n in range(1,len(pages)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-pdf.png','Cairo')]:
   with Image.open(w/f'{label}-actual-{n}{suffix}')as x,Image.open(w/f'{label}-control-{n}{suffix}')as y:
    x=x.convert('RGB');y=y.convert('RGB');assert x.size==y.size;delta=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{n}',backend=backend,differentChannels=sum(v!=0 for v in delta),maxChannelError=max(delta),tolerance=0))
def texts(path):
 with zipfile.ZipFile(path)as z:
  resolve=lambda base,part:posixpath.normpath(posixpath.join(posixpath.dirname(base),part)).lstrip('/')
  dp=E.fromstring(z.read('OFD.xml')).find('.//'+N+'DocRoot').text;doc=E.fromstring(z.read(dp));return [''.join(c.text or '' for o in E.fromstring(z.read(resolve(dp,p.attrib['BaseLoc']))).iter(N+'TextObject') for c in o.findall(N+'TextCode'))for p in doc.find(N+'Pages')]
def checktext(label,source,control):
 for kind,file in [('actual',source),('control',control)]:
  expected=texts(file);pdf=w/f'{label}-{kind}.pdf';doc=PdfReader(pdf,strict=True);assert len(expected)==len(doc.pages)
  for i,(want,page)in enumerate(zip(expected,doc.pages),1):
   actual=page.extract_text();v=subprocess.run(['pdftotext','-f',str(i),'-l',str(i),'-layout',str(pdf),'-'],capture_output=True,text=True,timeout=60);assert v.returncode==0,v.stderr
   normalize=lambda t:''.join(t.split());assert normalize(actual)==normalize(want),(label,kind,i,want,actual);assert normalize(v.stdout)==normalize(want),(label,kind,i,want,v.stdout);r.setdefault('textChecks',[]).append(dict(label=label,kind=kind,page=i,source=want,pypdf=actual,poppler=v.stdout))
def control(source,target):
 with zipfile.ZipFile(source)as z:blobs={n:z.read(n)for n in z.namelist()}
 fonts={}
 for n,b in blobs.items():
  if n.endswith('.ttf')or n.endswith('.otf'):
   ft=TTFont(io.BytesIO(b));fonts[hashlib.sha256(b).hexdigest()]=ft
 # Owned composition font has unique glyph names/nominal V mapping; CJK is not remapped.
 ft=next(f for f in fonts.values()if 'V'in f.getBestCmap().values());units=ft['head'].unitsPerEm;reverse={ft.getGlyphID(name):chr(cp)for cp,name in ft.getBestCmap().items()};objects=0
 for name,data in list(blobs.items()):
  if not name.endswith('Content.xml'):continue
  xml=E.fromstring(data)
  for obj in xml.iter(N+'TextObject'):
   mappings=obj.findall(N+'CGTransform');codes=obj.findall(N+'TextCode')
   if not mappings:continue
   at=0;by={int(m.attrib['CodePosition']):m for m in mappings};newat=0;changed=False
   for code in codes:
    value=code.text or '';length=len(value.encode('utf-16-le'))//2;m=by.get(at);at+=length
    if m is not None:
     ids=list(map(int,m.find(N+'Glyphs').text.split()));m.set('CodePosition',str(newat))
     if len(ids)>1:
      assert len(value)==1 and len(ids)<=256 and int(m.attrib['CodeCount'])==length
      dx=list(map(float,code.attrib['DeltaX'].split()));assert len(dx)==len(ids)-1
      size=float(obj.attrib['Size']);hs=float(obj.attrib.get('HScale','1'));want=[ft['hmtx'][ft.getGlyphName(g)][0]*(size/units)*hs for g in ids[:-1]];assert dx==want,(dx,want)
      replacement=''.join(reverse[g]for g in ids);assert replacement=='VV';code.text=replacement;length=2;m.set('CodeCount','2');changed=True;r.setdefault('wireChecks',[]).append(dict(source=value,glyphs=ids,deltaX=dx,fontToolsExact=True))
    newat+=length
   if changed:objects+=1
  blobs[name]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
 with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in blobs.items():z.writestr(n,b)
 assert objects>0;return target
try:
 source=assets/'source.ofd';body=control(source,w/'control.ofd');compare('source',source,body);checktext('source',source,body)
 ops=[dict(action='rotate',page=1,degrees=90)]
 edited=transformed('edited',ops,source);editedbody=transformed('edited-control',ops,body);compare('edited',edited,editedbody);checktext('edited',edited,editedbody)
 for name,file,donor in [('actual',edited,source),('control',editedbody,body)]:run(['merge-ofd',w/f'merged-{name}.ofd',file,donor])
 compare('merged',w/'merged-actual.ofd',w/'merged-control.ofd');checktext('merged',w/'merged-actual.ofd',w/'merged-control.ofd')
 for label in ['minimal','supplementary']:
  actual=assets/(label+'.ofd');nominal=control(actual,w/(label+'-control.ofd'));compare(label,actual,nominal);checktext(label,actual,nominal)
 fixtures=root/'tests/Ofdrw.Tests/Fixtures/Composition';textfile=w/'input.txt';textfile.write_text('A');out=w/'accepted.ofd';run(['layout-text',fixtures/'multiple.ttf',textfile,out,55,42,'--shape-simple','latn']);pdf=w/'accepted.pdf';run(['convert-pdf',out,pdf]);assert ''.join(p.extract_text()for p in PdfReader(pdf).pages).strip()=='A'
 for font,value in [('non-nominal','A'),('overlap','AV')]:
  textfile.write_text(value);target=w/(font+'-refused.ofd');run(['layout-text',fixtures/(font+'.ttf'),textfile,target,55,42,'--shape-simple','latn'],1);assert not target.exists();target.write_bytes(b'caller sentinel');run(['layout-text',fixtures/(font+'.ttf'),textfile,target,55,42,'--shape-simple','latn'],1);assert target.read_bytes()==b'caller sentinel'
 with zipfile.ZipFile(assets/'minimal.ofd')as z:original={n:z.read(n)for n in z.namelist()}
 for kind in ['missing','bad','direction']:
  blobs=dict(original)
  for n,b in list(blobs.items()):
   if not n.endswith('Content.xml'):continue
   xml=E.fromstring(b);obj=next(xml.iter(N+'TextObject'));code=obj.find(N+'TextCode')
   if kind=='direction':obj.set('CharDirection','90')
   elif kind=='missing':del code.attrib['DeltaX']
   else:code.set('DeltaX','1')
   blobs[n]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
  bad=w/(kind+'.ofd')
  with zipfile.ZipFile(bad,'w',zipfile.ZIP_DEFLATED)as z:
   for n,b in blobs.items():z.writestr(n,b)
  output=w/(kind+'.pdf');run(['convert-pdf',bad,output],1);assert not output.exists();output.write_bytes(b'caller sentinel');run(['convert-pdf',bad,output],1);assert output.read_bytes()==b'caller sentinel'
 r['passed']=all(p['differentChannels']==0 for p in r['pairs']);r['scope']='Whole single Unicode scalar to explicit nominal horizontal output glyphs. Independent ZIP nominal VV controls, FontTools hmtx, pypdf and Poppler original source once. Same-backend pixel equality, not cross-backend equivalence; older failures inherited.'
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']),textChecks=len(r.get('textChecks',[])),wireChecks=len(r.get('wireChecks',[])))));sys.exit(0 if r['passed']else 1)
