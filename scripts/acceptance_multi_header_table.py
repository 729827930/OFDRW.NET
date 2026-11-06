#!/usr/bin/env python3
"""Offline independent checks for multi-path annotation appearances.
Same-backend comparisons use explicit body-object controls, not self round trips.
"""
if not __debug__:raise RuntimeError('Assertions required')
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'multi-header-table';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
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

try:
 ft=TTFont(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf');gs=ft.getGlyphSet();cmap=ft.getBestCmap();scale=4/ft['head'].unitsPerEm
 def metrics(text):
  advance=minx=maxx=0;up=max(0,ft['hhea'].ascent)*scale;down=max(0,-ft['hhea'].descent)*scale
  for c in text:
   g=cmap[ord(c)];pen=ControlBoundsPen(gs);gs[g].draw(pen);box=pen.bounds or(0,0,0,0);minx=min(minx,advance+min(0,box[0])*scale);maxx=max(maxx,advance+max(0,box[2])*scale);advance+=ft['hmtx'][g][0]*scale;up=max(up,box[3]*scale);down=max(down,-box[1]*scale)
  height=max(4*1.2,up+down+max(0,ft['hhea'].lineGap)*scale);return max(maxx,advance)-minx,height,up+(height-up-down)/2,-minx
 rows=[(['中文','表单']if row==0 else['表单','表单']if row==1 else['中文','中文'])for row in range(14)];expected=[];rects={};page=1;y=5
 def paint(row):
  global y
  h=max(metrics(t)[1]for t in rows[row])+3;rect=rects.setdefault(page,[])
  if row<2:rect.append([5,y,60,h])
  rect.extend([[5,y,60,.2],[5,y+h-.2,60,.2],[5,y,.2,h],[35,y,.2,h],[64.8,y,.2,h]])
  for col,text in enumerate(rows[row]):
   width,height,baseline,shift=metrics(text);expected.append(dict(Page=page,Row=row,Column=col,Header=row<2,Text=text,X=6.5+30*col+shift,Y=y+1.5,Width=width,Height=height,Baseline=y+1.5+baseline,box=[6.5+30*col,y+1.5,27,height],localX=shift,localY=baseline))
  y+=h
 paint(0);paint(1)
 for row in range(2,14):
  h=max(metrics(t)[1]for t in rows[row])+3
  if y+h>50+1e-9:page+=1;y=5;paint(0);paint(1)
  paint(row)
 trace=json.loads((assets/'flow.json').read_text());assert page==trace['PageCount']==4 and len(trace['Lines'])==len(expected)
 for want,got in zip(expected,trace['Lines']):
  for k in ['Page','Row','Column','Header','Text']:assert want[k]==got[k],(k,want,got)
  for k in ['X','Y','Width','Height','Baseline']:assert abs(want[k]-got[k])<1e-9,(k,want,got)
 r['independentLines']=len(expected);r['independentGridPaths']=sum(map(len,rects.values()))
 source=assets/'source.ofd'
 with zipfile.ZipFile(source)as z:blobs={n:z.read(n)for n in z.namelist()}
 for number in range(1,page+1):
  part=f'Doc_0/Pages/Page_{number-1}/Content.xml';xml=E.fromstring(blobs[part]);texts=list(xml.iter(N+'TextObject'));paths=list(xml.iter(N+'PathObject'));lines=[e for e in expected if e['Page']==number];assert len(texts)==len(lines)and len(paths)==len(rects[number])
  for obj,line in zip(texts,lines):
   assert ''.join(c.text or''for c in obj.findall(N+'TextCode'))==line['Text'];box=list(map(float,obj.attrib['Boundary'].split()));assert all(abs(x-y)<1e-9 for x,y in zip(box,line['box']));obj.set('Boundary',' '.join(format(v,'.17g')for v in line['box']));code=obj.find(N+'TextCode');assert abs(float(code.attrib['X'])-line['localX'])<1e-9 and abs(float(code.attrib['Y'])-line['localY'])<1e-9;code.set('X',format(line['localX'],'.17g'));code.set('Y',format(line['localY'],'.17g'))
  for obj,box in zip(paths,rects[number]):
   actual=list(map(float,obj.attrib['Boundary'].split()));assert all(abs(x-y)<1e-9 for x,y in zip(actual,box));obj.set('Boundary',' '.join(format(v,'.17g')for v in box))
  blobs[part]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
 control=w/'control.ofd'
 with zipfile.ZipFile(control,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in blobs.items():z.writestr(n,b)
 compare('source',source,control)
 for label in ['source-actual','source-control']:
  doc=PdfReader(w/(label+'.pdf'),strict=True)
  for n,p in enumerate(doc.pages,1):assert ''.join(p.extract_text().split())==''.join(e['Text']for e in expected if e['Page']==n)
 edited=transformed('edited',[dict(action='rotate',page=1,degrees=90)],source);editedcontrol=transformed('edited-control',[dict(action='rotate',page=1,degrees=90)],control);compare('edited',edited,editedcontrol)
 for name,file,donor in [('actual',edited,source),('control',editedcontrol,control)]:run(['merge-ofd',w/(name+'-merged.ofd'),file,donor])
 compare('merged',w/'actual-merged.ofd',w/'control-merged.ofd')
 r['passed']=all(p['differentChannels']==0 for p in r['pairs']);r['scope']='Independent FontTools line metrics and four-page header/body/grid planner; same-backend source/rotation/merge controls. Split/spanning modes covered by product tests, not this independent rectangular sample. Old failures inherited.'
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],lines=r.get('independentLines'),gridPaths=r.get('independentGridPaths'),calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))));sys.exit(0 if r['passed']else 1)
