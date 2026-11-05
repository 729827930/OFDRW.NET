#!/usr/bin/env python3
"""Highlight type/resource/opacity preservation and same-backend plain-body controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+name,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';r=dict(semanticWorkflowsPassed=False,strictPairsPassed=False,calls=[],pairs=[],pages=[],browserCalls=0,push=False,deployment=False,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def notes(source):
 with zipfile.ZipFile(source)as z:
  resolve=lambda base,loc:posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc));root=E.fromstring(z.read('OFD.xml'));docpath=resolve('',root.find(q+'DocBody/'+q+'DocRoot').text);doc=E.fromstring(z.read(docpath));pages={x.attrib['ID']:i for i,x in enumerate(doc.find(q+'Pages'),1)};ref=doc.find(q+'Annotations');result={i:[]for i in pages.values()};ids=[]
  if ref is None:return result
  color_ids=set()
  for role in ['PublicRes','DocumentRes']:
   for entry in doc.find(q+'CommonData').findall(q+role):
    location=resolve(posixpath.dirname(docpath),entry.text);resource=E.fromstring(z.read(location))
    for cs in resource.findall(q+'ColorSpaces/'+q+'ColorSpace'):
     if cs.get('Type')=='RGB'and cs.get('BitsPerComponent','8')=='8'and cs.get('Profile')is None and cs.find(q+'Palette')is None:color_ids.add(cs.attrib['ID'])
  indexpath=resolve(posixpath.dirname(docpath),ref.text);index=E.fromstring(z.read(indexpath))
  for page in index:
   ordinal=pages[page.attrib['PageID']];part=resolve(posixpath.dirname(indexpath),page.find(q+'FileLoc').text)
   for annot in E.fromstring(z.read(part)):
    assert annot.attrib['Type'].lower()=='highlight';app=annot.find(q+'Appearance');paths=list(app.iter(q+'PathObject'));assert len(paths)==1;p=paths[0];assert p.find(q+'FillColor').get('ColorSpace')in color_ids;groups=[int(x.attrib['ID'])for x in app.iter(q+'PageBlock')];ident=int(annot.attrib['ID']);gid=int(p.attrib['ID']);ids.extend([ident,gid,*groups]);result[ordinal].append(dict(id=ident,graphicID=gid,type=annot.attrib['Type'],date=annot.attrib['LastModDate'],groups=groups,boundary=list(map(float,app.attrib['Boundary'].split())),colorSpace=p.find(q+'FillColor').get('ColorSpace'),shapeAlpha=int(p.attrib.get('Alpha','255')),colorAlpha=int(p.find(q+'FillColor').attrib.get('Alpha','255')),data=p.find(q+'AbbreviatedData').text))
  assert len(ids)==len(set(ids));return result

def inspect(source):
 d=json.loads(run(['inspect-annots',source]).stdout);items=[x for doc in d for page in doc['Pages']for x in page['Annotations']];assert all(x['Type']=='Highlight'and x['AppearanceKind']=='PathObject'and x['PathCommands']==5 and'PathBoundary'in x and'Rectangle'not in x for x in items);return items

def pair(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size,(label,x.size,y.size);d=[abs(v-u)for v,u in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def text(pdf,page):return''.join(pdf.pages[page-1].extract_text().split())
try:
 original_source=a.assets/'highlight.ofd';control=a.assets/'highlight-control.ofd';r['originalSourceSHA256']=hashlib.sha256(original_source.read_bytes()).hexdigest();source=w/'highlight-scoped.ofd'
 # Independent fixture variant explicitly binds paints to the existing document RGB resource.
 # No runtime or reference output is patched; every later CLI sees this actual OFD input.
 with zipfile.ZipFile(original_source)as z:
  color_ids=[]
  for name in z.namelist():
   if name.endswith('.xml'):
    root=E.fromstring(z.read(name))
    if root.tag==q+'Res':color_ids.extend(cs.attrib['ID']for cs in root.findall(q+'ColorSpaces/'+q+'ColorSpace')if cs.get('Type')=='RGB'and cs.get('BitsPerComponent','8')=='8')
  assert len(color_ids)==1
  with zipfile.ZipFile(source,'x',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    raw=z.read(name)
    if name.endswith('.xml'):
     root=E.fromstring(raw)
     if root.tag==q+'PageAnnot':
      for fill in root.iter(q+'FillColor'):fill.set('ColorSpace',color_ids[0])
      raw=E.tostring(root,encoding='utf-8')
    out.writestr(name,raw)
 r['sourceSHA256']=hashlib.sha256(source.read_bytes()).hexdigest();r['controlSHA256']=hashlib.sha256(control.read_bytes()).hexdigest();original=notes(source);assert[len(v)for v in original.values()]==[2,2];assert all([x['type']for x in v]==['Highlight','hIgHlIgHt']for v in original.values());assert all([(x['shapeAlpha'],x['colorAlpha'])for x in v]==[(128,128),(201,173)]for v in original.values());inspect(source)
 move=w/'move.json';move.write_text(json.dumps(dict(ModificationDate='2026-11-06',Operations=[dict(Action='wrap-blocks',Page=1,Id=original[1][0]['id'],Depth=2),dict(Action='move',Page=1,Id=original[1][0]['id'],Destination=2)])));run(['edit-annots',move,w/'moved.ofd',source]);moved=notes(w/'moved.ofd');assert[len(v)for v in moved.values()]==[1,3];assert moved[2][-1]['type']=='Highlight'and moved[2][-1]['date']=='2026-11-06'and len(moved[2][-1]['groups'])==2;inspect(w/'moved.ofd');r['movedTypeDateGroupsPassed']=True
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-06',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,path in [('actual',source),('control',control)]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',path])
 run(['merge-ofd',w/'merged.ofd',w/'edited-actual.ofd',source]);merged=notes(w/'merged.ofd');assert len(merged)==5 and all([x['type']for x in v]==['Highlight','hIgHlIgHt']for v in merged.values());assert all([(x['shapeAlpha'],x['colorAlpha'])for x in v]==[(128,128),(201,173)]for v in merged.values());inspect(w/'merged.ofd')
 for name,path in [('source',source),('control',control),('edited-control',w/'edited-control.ofd'),('merged',w/'merged.ofd')]:run(['convert-pdf',path,w/(name+'.pdf'),'--flatten-annotations'])
 pdfs={name:PdfReader(w/(name+'.pdf'),strict=True)for name in ['source','control','edited-control','merged']};assert len(pdfs['merged'].pages)==5
 rows=[('source',source,1,control,1,'control',80,70),('source',source,2,control,2,'control',80,70)]
 for i,(page,width,height)in enumerate([(1,70,80),(2,80,70),(3,70,80),(1,80,70),(2,80,70)],1):rows.append(('merged',w/'merged.ofd',i,w/'edited-control.ofd'if i<=3 else control,page,'edited-control'if i<=3 else'control',width,height))
 for label,actual,page,ref,ref_page,pdf_ref,mmw,mmh in rows:
  prefix=f'{label}-{page}';expected_text=text(pdfs[pdf_ref],ref_page);assert'中文表单'in expected_text;assert text(pdfs[label],page)==expected_text
  for doc,n in [(pdfs[label],page),(pdfs[pdf_ref],ref_page)]:
   box=doc.pages[n-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
  width,height=mmw*2,mmh*2
  for item,n,name in [(actual,page,'actual'),(ref,ref_page,'control')]:
   path=w/f'{prefix}-{name}';run(['render',item,n,width,height,path.with_suffix('.png')]);run(['export-svg',item,n,2,path.with_suffix('.svg'),'--flatten-annotations']);validate(path.with_suffix('.svg').read_bytes());render(path.with_suffix('.svg'),w/f'{prefix}-{name}-svg.png')
  pair(w/f'{prefix}-actual.png',w/f'{prefix}-control.png',prefix+' Native');cairo(w/(label+'.pdf'),page,width,height,w/f'{prefix}-actual-cairo');cairo(w/(pdf_ref+'.pdf'),ref_page,width,height,w/f'{prefix}-control-cairo');pair(w/f'{prefix}-actual-cairo.png',w/f'{prefix}-control-cairo.png',prefix+' Cairo');pair(w/f'{prefix}-actual-svg.png',w/f'{prefix}-control-svg.png',prefix+' RSVG');r['pages'].append(dict(label=prefix,reference=pdf_ref,referencePage=ref_page,physicalMM=[mmw,mmh],unicode=expected_text))
 with Image.open(w/'source-1-actual.png')as image:
  value=image.convert('RGB').getpixel((25,45));expected=tuple((v*128*128+32512)//65025 for v in [253,120,30]);assert value==expected and value[0]==64;assert(253*64+127)//255==63;r['independentAlphaPixel']=dict(expected=expected,actual=value,prequantizedRedWouldBe=63)
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'unsupported.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):
    x=E.fromstring(raw)
    if x.tag==q+'PageAnnot':x[0].set('Visible','false');x[0].set('BlendMode','Multiply')
    raw=E.tostring(x,encoding='utf-8')
   out.writestr(name,raw)
 for mode in ['pdf-consent','svg-consent','unsupported']:
  for existing in [False,True]:
   out=w/f'refused-{mode}-{existing}.bin'
   if existing:out.write_bytes(b'preserved')
   args=['convert-pdf',source,out]if mode=='pdf-consent'else['export-svg',source,1,2,out]if mode=='svg-consent'else['export-svg',w/'unsupported.ofd',1,2,out,'--flatten-annotations']
   run(args,1);assert out.read_bytes()==b'preserved'if existing else not out.exists()
 assert not list((w/'clean').iterdir());r.update(semanticWorkflowsPassed=True,allPageUnicodePassed=True,typeResourceAlphaPreserved=True,strictPairsPassed=all(v['differentChannels']==0 for v in r['pairs']),scope='Static single strict Path Highlight appearance only.21 Native/Cairo/RSVG same-backend body controls over2source+5merged pages; source type spellings and independent Alpha fields retained; no selection semantics/special blend/interactive PDF annotation/full parity. Existing visual failures remain.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(semanticPassed=r['semanticWorkflowsPassed'],strictPairsPassed=r['strictPairsPassed'],calls=len(r['calls']),pairs=len(r['pairs']))))
if not r['semanticWorkflowsPassed']or not r['strictPairsPassed']:raise SystemExit(1)
