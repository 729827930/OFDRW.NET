#!/usr/bin/env python3
"""Independent ZIP/XML split-object control, FontTools mapping, published PDF/native/SVG checks.
No browser, downloads or SDK calls. Run MultiCodeAnnotationTests first.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,hashlib,importlib.metadata,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'multi-code-annotations';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));N='{http://www.ofdspec.org/2016}'
r=dict(passed=False,calls=[],pairs=[],pdfPages=0,codes=[],wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n)for n in ['fonttools','Pillow','pypdf']})
def run(args,ok=True):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expectedSuccess=ok,stderr=v.stderr));assert(v.returncode==0)==ok,(args,v.stdout,v.stderr);return v.stdout
def resolve(base,part):return posixpath.normpath(posixpath.join(posixpath.dirname(base),part)).lstrip('/')
def read(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(p,rows):
 with zipfile.ZipFile(p,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in rows.items():z.writestr(n,b)
def compare(label,x,y):
 with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
 with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
 assert sx==sy;diff=[abs(i-j)for i,j in zip(bx,by)];row=dict(label=label,differentChannels=sum(d!=0 for d in diff),maxChannelError=max(diff),tolerance=0);r['pairs'].append(row)
try:
 source=read(assets/'source.ofd');docpath=E.fromstring(source['OFD.xml']).find('.//'+N+'DocRoot').text;doc=E.fromstring(source[docpath]);refs=list(doc.find(N+'Pages'));index=resolve(docpath,doc.find(N+'Annotations').text);note_paths={p.attrib['PageID']:resolve(index,p.find(N+'FileLoc').text)for p in E.fromstring(source[index])}
 control=dict(source);maximum=doc.find(N+'CommonData/'+N+'MaxUnitID');nextid=int(maximum.text);fpath=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';font=TTFont(fpath);assert fpath.read_bytes()in source.values()
 for page,ref in enumerate(refs,1):
  target=resolve(docpath,ref.attrib['BaseLoc']);body=E.fromstring(source[target]);notes=E.fromstring(source[note_paths[ref.attrib['ID']]])
  for note in notes:
   appearance=note.find(N+'Appearance');g=appearance.find('.//'+N+'TextObject');assert g is not None;codes=list(g.findall(N+'TextCode'));assert len(codes)==3;assert float(g.attrib['Size'])==4
   for j,(code,text,x,y)in enumerate(zip(codes,['中文测试','中文表单','中文'],[1,5,2],[7,14,21])):
    assert code.text==text and float(code.attrib['X'])==x and float(code.attrib['Y'])==y
    delta=list(map(float,code.attrib['DeltaX'].split()));assert delta==[4]*(len(text)-1)
    glyphs=[font.getBestCmap()[ord(c)]for c in text];assert all(font.getGlyphID(n)>0 for n in glyphs)
    r['codes'].append(dict(page=page,index=j,text=text,x=x,y=y,deltaX=delta,glyphIDs=[font.getGlyphID(n)for n in glyphs],nominalWidths=[font['hmtx'][n][0]*4/font['head'].unitsPerEm for n in glyphs]))
    # Independent control splits one annotation TextObject into separate ordinary body TextObjects.
    part=copy.deepcopy(g);part.set('Boundary',appearance.attrib['Boundary']);nextid+=1;part.set('ID',str(nextid))
    for c in list(part.findall(N+'TextCode')):part.remove(c)
    part.append(copy.deepcopy(code));nextid+=1;layer=E.SubElement(body.find(N+'Content'),N+'Layer',{'ID':str(nextid),'Type':'Body'});layer.append(part)
  control[target]=E.tostring(body,encoding='utf-8',xml_declaration=True)
 maximum.text=str(nextid);doc.remove(doc.find(N+'Annotations'));control[docpath]=E.tostring(doc,encoding='utf-8',xml_declaration=True);write(w/'control.ofd',control)
 inspect=json.loads(run(['inspect-annots',assets/'source.ofd']));assert len(inspect)==1
 for p in inspect[0]['Pages']:
  n=p['Annotations'][0];assert len(n['TextCodes'])==3 and n['FontID']>0 and n['TextCodes'][2]['Text']=='中文';assert 'Text'not in n
 plan=w/'fit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='fit-page',page=1,box=[0,0,160,120]),dict(action='rotate',page=2,degrees=90)])))
 run(['edit-ofd',plan,w/'control-edited.ofd',w/'control.ofd'])
 # Exact per-code transformed XML, not just raster acceptance.
 edited=read(assets/'edited.ofd');edp=E.fromstring(edited['OFD.xml']).find('.//'+N+'DocRoot').text;edoc=E.fromstring(edited[edp]);ei=resolve(edp,edoc.find(N+'Annotations').text);erefs=list(edoc.find(N+'Pages'));enotes={p.attrib['PageID']:resolve(ei,p.find(N+'FileLoc').text)for p in E.fromstring(edited[ei])}
 for page,ref in enumerate(erefs,1):
  notes=E.fromstring(edited[enotes[ref.attrib['ID']]]);g=notes.find('.//'+N+'TextObject');scale=2 if page==1 else 1
  assert float(g.attrib['Size'])==4*scale
  for code,x,y,text in zip(g.findall(N+'TextCode'),[1,5,2],[7,14,21],['中文测试','中文表单','中文']):assert float(code.attrib['X'])==x*scale and float(code.attrib['Y'])==y*scale and code.text==text and all(float(d)==4*scale for d in code.attrib['DeltaX'].split())
  if page==2:assert list(map(float,g.attrib['CTM'].split()))==[0,1,-1,0,40,0]
 # Explicit flatten consent and malformed late-code failure must leave no PDF output.
 run(['convert-pdf',assets/'source.ofd',w/'unflattened.pdf'],False);assert not(w/'unflattened.pdf').exists()
 bad=dict(source);np=next(iter(note_paths.values()));notes=E.fromstring(bad[np]);notes.find('.//'+N+'TextObject').findall(N+'TextCode')[-1].set('X','39');bad[np]=E.tostring(notes);write(w/'overflow.ofd',bad)
 run(['convert-pdf',w/'overflow.ofd',w/'overflow.pdf','--flatten-annotations'],False);assert not(w/'overflow.pdf').exists()
 for name,path,pages in [('source',assets/'source.ofd',2),('control',w/'control.ofd',2),('edited',assets/'edited.ofd',2),('control-edited',w/'control-edited.ofd',2),('merged',assets/'merged.ofd',4)]:
  pdf=w/f'{name}.pdf';run(['convert-pdf',path,pdf,'--flatten-annotations']);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==pages
  for i,page in enumerate(reader.pages,1):
   body='中文表单'if i%2 else'中文测试';assert ''.join((page.extract_text()or'').split())==body+'中文测试中文表单中文',(name,i,page.extract_text());r['pdfPages']+=1
   run(['render',path,i,160,120,w/f'{name}-{i}.png'])
   svg=w/f'{name}-{i}.svg';run(['export-svg',path,i,2,svg,'--flatten-annotations']);data=svg.read_bytes();validate(data);render(svg,w/f'{name}-{i}-rsvg.png',160,120)
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','160','-scale-to-y','120',str(pdf),str(w/f'{name}-{i}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page in [1,2]:
  for suffix in ['', '-cairo','-rsvg']:
   compare(f'source/control/{page}{suffix}',w/f'source-{page}{suffix}.png',w/f'control-{page}{suffix}.png')
   compare(f'edited/control/{page}{suffix}',w/f'edited-{page}{suffix}.png',w/f'control-edited-{page}{suffix}.png')
 for page,other,index in [(1,'edited',1),(2,'edited',2),(3,'source',1),(4,'source',2)]:
  for suffix in ['', '-cairo','-rsvg']:compare(f'merge/{page}{suffix}',w/f'merged-{page}{suffix}.png',w/f'{other}-{index}{suffix}.png')
 assert not list((w/'clean').iterdir());r['passed']=all(row['differentChannels']==0 for row in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),codes=len(r['codes']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
