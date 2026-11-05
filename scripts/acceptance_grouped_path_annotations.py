#!/usr/bin/env python3
"""Offline independent checks for multi-path annotation appearances.
Same-backend comparisons use independent XML flattening of ID-only groups.
This does not replace the original244 body-CTM comparisons or clear their six failures.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'grouped-path-annotations';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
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
   page=doc.pages[n-1];assert '中文'in page.extract_text();assert not page.get('/Annots');assert abs(float(page.mediabox.width)-box[2]*72/25.4)<1e-6;assert abs(float(page.mediabox.height)-box[3]*72/25.4)<1e-6
 for n in range(1,len(pages)+1):
  assert ''.join(docs['actual'].pages[n-1].extract_text().split())==''.join(docs['control'].pages[n-1].extract_text().split())
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-pdf.png','Cairo')]:
   with Image.open(w/f'{label}-actual-{n}{suffix}')as x,Image.open(w/f'{label}-control-{n}{suffix}')as y:
    x=x.convert('RGB');y=y.convert('RGB');assert x.size==y.size;delta=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{n}',backend=backend,differentChannels=sum(v!=0 for v in delta),maxChannelError=max(delta),tolerance=0))
def control(source,target):
 # Independent DFS serialization: remove only transparent PageBlock wrappers; retain all original leaves.
 with zipfile.ZipFile(source)as z:
  blobs={n:z.read(n)for n in z.namelist()}
 for n,b in blobs.items():
  if not n.endswith('.xml'):continue
  xml=E.fromstring(b)
  if xml.tag!=N+'PageAnnot':continue
  for note in xml:
   app=note.find(N+'Appearance');leaves=list(app.iter(N+'PathObject'))
   assert len(leaves)==4
   for block in app.iter(N+'PageBlock'):assert set(block.attrib)=={'ID'}
   for child in list(app):app.remove(child)
   app.extend(leaves)
  blobs[n]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
 with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in blobs.items():z.writestr(n,b)
 return target

def structure(source,pages_expected):
 pages,_=parse(source);assert len(pages)==pages_expected;ids=[]
 def shape(node):return (node.tag,tuple(shape(c)for c in node if c.tag in[N+'PathObject',N+'PageBlock']))
 for _,notes in pages:
  for note in notes:
   app=note.find(N+'Appearance');blocks=list(app.iter(N+'PageBlock'));leaves=list(app.iter(N+'PathObject'))
   assert len(blocks)==4 and len(leaves)==4 and leaves[3].attrib.get('Visible')=='false'
   ids.extend([note.attrib['ID']]+[e.attrib['ID']for e in app.iter()if 'ID'in e.attrib])
   assert shape(app)==shape(parse(assets/'source.ofd')[0][0][1][0].find(N+'Appearance'))
 assert len(ids)==pages_expected*9 and len(ids)==len(set(ids));r['identityChecks']=r.get('identityChecks',0)+len(ids)

def spaces(path):
 with zipfile.ZipFile(path)as z:
  return {e.attrib['ID']:(e.attrib.get('Type','RGB'),e.attrib.get('BitsPerComponent','8')) for n in z.namelist() if n.endswith('.xml') for e in E.fromstring(z.read(n)).iter(N+'ColorSpace') if 'ID'in e.attrib}

def geometry(source,edited):
 old,binary=parse(source);new,other=parse(edited);assert binary==other;oldspaces=spaces(source);newspaces=spaces(edited)
 for ordinal,((_,before),(_,after))in enumerate(zip(old,new)):
  assert len(before)==len(after)==1
  x,y=before[0],after[0];ox=x.find(N+'Appearance');ny=y.find(N+'Appearance');assert len(list(ox.iter(N+"PathObject")))==len(list(ny.iter(N+"PathObject")))==4
  b=list(map(float,ox.attrib['Boundary'].split()));expected=[160-2*(b[1]+b[3]),2*b[0],2*b[3],2*b[2]] if ordinal==0 else b
  assert list(map(float,ny.attrib['Boundary'].split()))==expected
  for a,b in zip(ox.iter(N+"PathObject"),ny.iter(N+"PathObject")):
   for k in ['Alpha','Visible','Stroke','Fill']:assert a.attrib.get(k)==b.attrib.get(k)
   for color in ['FillColor','StrokeColor']:
    left=a.find(N+color);right=b.find(N+color)
    if left is not None:
     assert {k:v for k,v in left.attrib.items()if k!='ColorSpace'}=={k:v for k,v in right.attrib.items()if k!='ColorSpace'}
     assert oldspaces.get(left.attrib.get('ColorSpace'),('RGB','8'))==newspaces.get(right.attrib.get('ColorSpace'),('RGB','8'))==('RGB','8')
   at=a.find(N+'AbbreviatedData').text.split();bt=b.find(N+'AbbreviatedData').text.split();assert len(at)==len(bt);j=0
   while j<len(at):
    if at[j] in ['M','L','Q','B','C']:assert at[j]==bt[j];j+=1;continue
    x0,y0=map(float,at[j:j+2]);want=[2*(45-y0),2*x0]if ordinal==0 else[x0,y0];assert list(map(float,bt[j:j+2]))==want;j+=2
   if 'LineWidth'in a.attrib:assert float(b.attrib['LineWidth'])==float(a.attrib['LineWidth'])*(2 if ordinal==0 else 1)
   r['geometryChecks']+=1
try:
 source=assets/'source.ofd';flat=control(source,w/'flat.ofd');structure(source,2);compare('source',source,flat)
 ops=[dict(action='fit-page',page=1,box=[0,0,200,160]),dict(action='rotate',page=1,degrees=90)]
 edited=transformed('edited',ops,source);editedflat=transformed('edited-flat',ops,flat);geometry(source,edited);structure(edited,2);compare('edited',edited,editedflat)
 cropops=[dict(action='crop',page=1,box=[20,25,45,35]),dict(action='duplicate',page=1,before=3)]
 crop=transformed('crop',cropops,source);cropflat=transformed('crop-flat',cropops,flat);structure(crop,3);compare('crop',crop,cropflat)
 for name,file,donor in [('actual',edited,source),('control',editedflat,flat)]:run(['merge-ofd',w/f'merged-{name}.ofd',file,donor])
 structure(w/'merged-actual.ofd',4);compare('merged',w/'merged-actual.ofd',w/'merged-control.ofd')
 inspection=json.loads(run(['inspect-annots',source]));assert all(n['AppearanceKind']=='PathCollection'and n['PathCount']==4 and n['GroupBlocks']==4 for d in inspection for pg in d['Pages']for n in pg['Annotations'])
 noteid=int(parse(source)[0][0][1][0].attrib['ID'])
 def annotation_edit(name,operations,src):
  plan=w/(name+'.json');plan.write_text(json.dumps(dict(ModificationDate='2026-11-05',Operations=operations)));out=w/(name+'.ofd');run(['edit-annots',plan,out,src]);return out
 wrapped=annotation_edit('wrapped',[dict(Action='wrap-blocks',Page=1,Id=noteid,Depth=2)],source)
 wrappedinfo=json.loads(run(['inspect-annots',wrapped]));assert wrappedinfo[0]['Pages'][0]['Annotations'][0]['GroupBlocks']==6
 unwrapped=annotation_edit('unwrapped',[dict(Action='unwrap-blocks',Page=1,Id=noteid)],wrapped);compare('unwrapped',unwrapped,flat)
 moved=annotation_edit('moved',[dict(Action='move',Page=1,Id=noteid,Destination=2)],source);assert [len(p[1])for p in parse(moved)[0]]==[0,2]
 run(['convert-pdf',source,w/'unconsented.pdf'],1);assert not(w/'unconsented.pdf').exists()
 # Malformed hidden content must not be ignored, and output is not created.
 invalid=w/'invalid.ofd'
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(invalid,'w',zipfile.ZIP_DEFLATED)as out:
  for n in z.namelist():
   b=z.read(n)
   if n.endswith('.xml'):
    xml=E.fromstring(b)
    if xml.tag==N+'PageAnnot':xml.find('.//'+N+'PageBlock').set('Alpha','0');b=E.tostring(xml)
   out.writestr(n,b)
 run(['convert-pdf',invalid,w/'invalid.pdf','--flatten-annotations'],1);assert not(w/'invalid.pdf').exists()
 r['semanticPassed']=True;r['passed']=all(p['differentChannels']==0 for p in r['pairs']);r['scope']='Independent raw XML removal of transparent groups; same-backend equality only. Original244 six body-CTM failures and all other historical failures inherited, not rerun or cleared.'
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],geometryChecks=r['geometryChecks'],identityChecks=r.get('identityChecks'),pairs=len(r['pairs']))));sys.exit(0 if r['passed']else 1)
