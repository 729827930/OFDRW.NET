#!/usr/bin/env python3
"""Offline independent checks for uniformly fitted annotation appearances.
Same-backend comparisons use explicit body-object controls, not self round trips.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'annotation-fit';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));N='{http://www.ofdspec.org/2016}';r=dict(passed=False,calls=[],pairs=[],pdfPages=0,geometryChecks=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr)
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

def inspect_geometry(source,fit):
 before,binary=parse(source);after,other=parse(fit);assert binary==other
 for i,((_,old),(_,new))in enumerate(zip(before,after)):
  assert len(old)==len(new)==5
  for x,y in zip(old,new):
   for key in ['Creator','LastModDate','Type','Visible','ReadOnly']:assert x.attrib.get(key)==y.attrib.get(key)
   assert x.find(N+'Remark').text==y.find(N+'Remark').text
   b=list(map(float,x.find(N+'Appearance').attrib['Boundary'].split()));expected=[2*(b[0]-10),2*(b[1]-20),2*b[2],2*b[3]]
   if i==1:expected=[160-expected[1]-expected[3],expected[0],expected[3],expected[2]]
   assert list(map(float,y.find(N+'Appearance').attrib['Boundary'].split()))==expected
   og=next(e for e in x.find(N+'Appearance').iter()if e.tag in [N+'TextObject',N+'ImageObject',N+'PathObject']);ng=next(e for e in y.find(N+'Appearance').iter()if e.tag==og.tag)
   assert og.attrib.get('Alpha')==ng.attrib.get('Alpha')
   for color in ['FillColor','StrokeColor']:
    l=og.find(N+color);q=ng.find(N+color)
    if l is not None:assert l.attrib.get('Value')==q.attrib.get('Value')and l.attrib.get('Alpha')==q.attrib.get('Alpha')
   if og.tag==N+'TextObject':
    assert float(ng.attrib['Size'])==2*float(og.attrib['Size']);oc=og.find(N+'TextCode');nc=ng.find(N+'TextCode');assert oc.text==nc.text
    for key in ['X','Y','DeltaX']:assert list(map(float,nc.attrib.get(key,'').split()))==[2*v for v in map(float,oc.attrib.get(key,'').split())]
   if og.tag==N+'PathObject':
    if og.attrib.get('Stroke','true').lower()=='true':assert float(ng.attrib['LineWidth'])==2*float(og.attrib['LineWidth'])
    # Independent numeric affine check, including Q/B control points.
    ot=og.find(N+'AbbreviatedData').text.split();nt=ng.find(N+'AbbreviatedData').text.split();assert len(ot)==len(nt);j=0
    if x.find(N+'Remark').text=='rectangle':j=len(ot) # Canonical rectangle rebuild may choose a different first vertex.
    while j<len(ot):
     if ot[j]in ['M','S','L','Q','B','C']:assert ot[j]==nt[j];j+=1;continue
     x0,y0=map(float,ot[j:j+2]);point=[2*x0,2*y0]if i==0 else[2*(b[3]-y0),2*x0];assert list(map(float,nt[j:j+2]))==point;j+=2
   assert len(list(x.iter(N+'PageBlock')))==len(list(y.iter(N+'PageBlock')));r['geometryChecks']+=1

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
try:
 source=assets/'source.ofd';control=assets/'control.ofd';compare('source',source,control)
 ops=[dict(action='fit-page',page=n,box=[0,0,200,160])for n in [1,2]]+[dict(action='rotate',page=2,degrees=90)]
 fit=transformed('fitted',ops,source);body=transformed('fitted-control',ops,control);assert fit.read_bytes()==(assets/'fitted.ofd').read_bytes();inspect_geometry(source,fit);compare('fitted',fit,body)
 cropops=[dict(action='crop',page=1,box=[20,30,70,60]),dict(action='fit-page',page=1,box=[0,0,35,30]),dict(action='fit-page',page=2,box=[0,0,50,40])]
 crop=transformed('crop',cropops,source);cropbody=transformed('crop-control',cropops,control);compare('crop',crop,cropbody)
 for name,file,donor in [('actual',fit,source),('control',body,control)]:
  dup=transformed('duplicate-'+name,[dict(action='duplicate',page=2,before=3)],file);run(['merge-ofd',w/f'merged-{name}.ofd',dup,donor])
 compare('merged',w/'merged-actual.ofd',w/'merged-control.ofd')
 run(['convert-pdf',fit,w/'no-consent.pdf'],1);assert not(w/'no-consent.pdf').exists()
 bad=w/'lossy.json';bad.write_text(json.dumps(dict(operations=[dict(action='fit-page',page=1,box=[0,0,130,104])])));run(['edit-ofd',bad,w/'lossy.ofd',source],1);assert not(w/'lossy.ofd').exists()
 r['passed']=all(x['differentChannels']==0 for x in r['pairs'])
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],geometryChecks=r['geometryChecks'],pairs=r['pairs'])));sys.exit(0 if r['passed']else 1)
