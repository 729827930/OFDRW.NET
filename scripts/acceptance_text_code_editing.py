#!/usr/bin/env python3
"""Offline independent checks for multi-path annotation appearances.
Same-backend comparisons use explicit body-object controls, not self round trips.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'text-code-editing';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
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
   page=doc.pages[n-1];assert '中文'in page.extract_text()or not notes;assert not page.get('/Annots');assert abs(float(page.mediabox.width)-box[2]*72/25.4)<1e-6;assert abs(float(page.mediabox.height)-box[3]*72/25.4)<1e-6
 for n in range(1,len(pages)+1):
  assert ''.join(docs['actual'].pages[n-1].extract_text().split())==''.join(docs['control'].pages[n-1].extract_text().split())
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-pdf.png','Cairo')]:
   with Image.open(w/f'{label}-actual-{n}{suffix}')as x,Image.open(w/f'{label}-control-{n}{suffix}')as y:
    x=x.convert('RGB');y=y.convert('RGB');assert x.size==y.size;delta=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{n}',backend=backend,differentChannels=sum(v!=0 for v in delta),maxChannelError=max(delta),tolerance=0))

from fontTools.ttLib import TTFont
import io
try:
 source=assets/'source.ofd';pages,binary=parse(source);note=pages[0][1][0];noteid=int(note.attrib['ID']);graphic=note.find('.//'+N+'TextObject');font=int(graphic.attrib['Font'])
 common=dict(Page=1,Id=noteid,Boundary=[10,15,60,30],Color=[10,30,80,255],Creator='owned',LastModDate='2026-11-06',ReadOnly=False,Font=font,Size=4)
 codes=[dict(Text='表单',X=1,Y=7),dict(Text='中文',X=1,Y=17)]
 def edit(name,operations,src=source,expected=0):
  plan=w/(name+'.json');plan.write_text(json.dumps(dict(ModificationDate='2026-11-06',Operations=operations)));out=w/(name+'.ofd');run(['edit-annots',plan,out,src],expected);return out
 updated=edit('updated',[dict(common,Action='update-text-codes',Codes=codes)])
 # Independent ZIP/XML reference updates text, positions and advances using FontTools metrics.
 with zipfile.ZipFile(source)as z:blobs={n:z.read(n)for n in z.namelist()}
 fontbytes=next(b for b in blobs.values()if b[:4]in[b'OTTO',b'\x00\x01\x00\x00']);ft=TTFont(io.BytesIO(fontbytes));cmap=ft.getBestCmap();units=ft['head'].unitsPerEm
 for n,b in blobs.items():
  if not n.endswith('.xml'):continue
  x=E.fromstring(b)
  if x.tag!=N+'PageAnnot':continue
  for ann in x:
   if int(ann.attrib['ID'])!=noteid:continue
   g=ann.find('.//'+N+'TextObject');old=g.findall(N+'TextCode');assert len(old)==2
   for code,c in zip(old,codes):
    code.text=c['Text'];code.set('X',str(c['X']));code.set('Y',str(c['Y']));code.set('DeltaX',' '.join(str(ft['hmtx'].metrics[cmap[ord(ch)]][0]*4/units)for ch in c['Text'][:-1]))
  blobs[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 control=w/'control.ofd'
 with zipfile.ZipFile(control,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in blobs.items():z.writestr(n,b)
 compare('updated',updated,control)
 # Preserve all group and graphic identities; text and metrics are independently inspected.
 before=parse(source)[0][0][1][0];after=parse(updated)[0][0][1][0];assert [e.attrib['ID']for e in before.iter()if 'ID'in e.attrib]==[e.attrib['ID']for e in after.iter()if 'ID'in e.attrib]
 with zipfile.ZipFile(updated)as z:
  payloads=0
  for n,b in blobs.items():
   try:E.fromstring(b)
   except E.ParseError:assert z.read(n)==b;payloads+=1
  assert payloads>0
 info=json.loads(run(['inspect-annots',updated]));assert [c['Text']for c in info[0]['Pages'][0]['Annotations'][0]['TextCodes']]==['表单','中文']
 three=edit('three',[dict(common,Action='update-text-codes',Codes=codes+[dict(Text='表单',X=1,Y=27)])]);assert len(parse(three)[0][0][1][0].findall('.//'+N+'TextCode'))==3
 added=edit('added',[dict(common,Action='add-text-codes',Id=None,Page=2,Codes=codes)]);assert len(parse(added)[0][1][1])==1
 for label,cc,extra in [('missing-y',[dict(Text='中文',X=1),codes[1]],{}),('overflow',[dict(Text='中文',X=59,Y=7),codes[1]],{}),('one',codes[:1],{}),('unicode',[dict(Text='😀',X=1,Y=7),codes[1]],{}),('ambiguous',codes,dict(Text='unused'))]:
  bad=edit(label,[dict(common,Action='update-text-codes',Codes=cc,**extra)],expected=1);assert not bad.exists()
 stray=edit('stray',[dict(Action='remove',Page=1,Id=noteid,Codes=codes)],expected=1);assert not stray.exists()
 ops=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]
 transformed_actual=transformed('transformed',ops,updated);transformed_control=transformed('transformed-control',ops,control);compare('transformed',transformed_actual,transformed_control)
 for name,pair in [('actual',transformed_actual),('control',transformed_control)]:run(['merge-ofd',w/(name+'-merged.ofd'),pair,source])
 compare('merged',w/'actual-merged.ofd',w/'control-merged.ofd')
 r['passed']=all(p['differentChannels']==0 for p in r['pairs']);r['scope']='Independent XML/FontTools text-code update controls; no claim of complex shaping/full annotation support; all previous strict failures inherited.'
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))));sys.exit(0 if r['passed']else 1)
