#!/usr/bin/env python3
"""Independent no-ink/source-text checks. Uses installed PDF/SVG tools, no browser.
Comparisons are against the same document without unpainted objects, within each
backend. This does not claim cross-backend visual equivalence or redaction.
"""
if not __debug__: raise RuntimeError('Assertions required')
import argparse,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'unpainted-text';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false' and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,calls=[],blankPages=[],pagePairs=[],sourceMetadata=[],pdfText=[],atomicRejections=[],wholeLibraryVisualPassed=False)
O='{http://www.ofdspec.org/2016}';S='{http://www.w3.org/2000/svg}'
def cli(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr)
def img(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def diff(x,y,label):
 assert x.size==y.size,(label,x.size,y.size);d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0)
def pdf_render(pdf,page,width,height,prefix,backend='pdftocairo'):
 v=subprocess.run([backend,'-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(prefix)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 return prefix.with_suffix('.png')
def text(pdf,page,required,forbidden=()):
 reader=PdfReader(pdf,strict=True);pg=reader.pages[page-1];value=''.join(pg.extract_text().split());assert all(t in value for t in required),(str(pdf),page,value,required);assert all(t not in value for t in forbidden),(value,forbidden)
 modes=[];mode=0;stack=[]
 for operands,op in ContentStream(pg['/Contents'],reader).operations:
  if op==b'q':stack.append(mode)
  elif op==b'Q':mode=stack.pop()
  elif op==b'Tr':mode=int(operands[0])
  elif op in [b'Tj',b'TJ',b"'",b'"']:modes.append(mode)
 assert not stack and modes and all(x==3 for x in modes),modes
 r['pdfText'].append(dict(file=pdf.name,page=page,text=value,required=list(required),renderingModes=modes));return pg

def document(label,actual,control,dimensions):
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';cli(['convert-pdf',ofd,pdf]);assert len(PdfReader(pdf,strict=True).pages)==len(dimensions)
  for i,(width,height)in enumerate(dimensions,1):
   text(pdf,i,['中文表单','AB']+(['中文A','中文B','中文C']if kind=='actual'else[]),['中文A','中文B','中文C']if kind=='control'else[])
   prefix=w/f'{label}-{kind}-{i}';cli(['render',ofd,i,width,height,prefix.with_suffix('.png')]);cli(['export-svg',ofd,i,2,prefix.with_suffix('.svg')]);svg=validate(prefix.with_suffix('.svg').read_bytes());hidden=[e for e in svg.iter()if e.get('data-ofd-source-text')in['中文A','中文B','中文C']];assert len(hidden)==(3 if kind=='actual'else 0);assert all(len(e)==0 for e in hidden);r['sourceMetadata'].append(dict(label=label,kind=kind,page=i,unpaintedObjects=len(hidden),emptyGlyphGroups=True));render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'));pdf_render(pdf,i,width,height,w/(prefix.name+'-cairo'))
 for i in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:r['pagePairs'].append(diff(img(w/f'{label}-actual-{i}{suffix}'),img(w/f'{label}-control-{i}{suffix}'),f'{label}/{i}/{backend}'))
try:
 r['externalVersions']={tool:subprocess.run([tool,'-v'],capture_output=True,text=True,check=True).stderr.strip()for tool in ['pdftocairo','pdftoppm']}
 for angle in [0,90,180,270]:
  ofd=assets/f'blank-{angle}.ofd';pdf=w/f'blank-{angle}.pdf';png=w/f'blank-{angle}.png';svg=w/f'blank-{angle}.svg';cli(['convert-pdf',ofd,pdf]);pg=text(pdf,1,['中文A']);ops=ContentStream(pg['/Contents'],PdfReader(pdf)).operations;assert not any(op==b'Do'for _,op in ops)
  cli(['render',ofd,1,120,80,png]);cli(['export-svg',ofd,1,2,svg]);node=validate(svg.read_bytes());groups=[e for e in node.iter()if e.get('data-ofd-source-text')=='中文A'];assert len(groups)==1 and len(groups[0])==0;assert not list(node.iter(S+'use'));render(svg,w/f'blank-{angle}-svg.png')
  paths=[('Native',png),('RSVG',w/f'blank-{angle}-svg.png'),('Cairo',pdf_render(pdf,1,120,80,w/f'blank-{angle}-cairo')),('Splash',pdf_render(pdf,1,120,80,w/f'blank-{angle}-splash','pdftoppm'))]
  for backend,path in paths:
   delta=diff(img(path),Image.new('RGBA',(120,80),'white'),f'blank/{angle}/{backend}');r['blankPages'].append(delta)
 source=assets/'source.ofd';control=assets/'control.ofd'
 with zipfile.ZipFile(source)as z:
  nodes=[e for name in z.namelist()if name.endswith('.xml')for e in E.fromstring(z.read(name)).iter(O+'TextObject')if e.get('Fill')=='false'and e.get('Stroke','false')=='false'];assert len(nodes)==4,len(nodes)
 r['sourcePackageUnpaintedObjects']=len(nodes)
 document('source',source,control,[(160,120)]*2)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,ofd in [('actual',source),('control',control)]:cli(['edit-ofd',edit,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)])
 for kind,ofd in [('actual',source),('control',control)]:cli(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',ofd])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)])
 selected=w/'selected.pdf';cli(['convert-pdf',source,selected,'--pages','2,1,2']);assert len(PdfReader(selected).pages)==3
 for i in range(1,4):text(selected,i,['中文A','中文B','中文C'])
 # Each bad object remains nonpainting. Neither paint flag may bypass validation.
 for attribute,value in [('Font','999999'),('CharDirection','45'),('ReadDirection','45'),('HScale','0'),('Size','0'),('Fill','FALSE!'),('Unknown','1')]:
  bad=w/f'bad-{attribute}.ofd'
  with zipfile.ZipFile(assets/'blank-0.ofd')as z,zipfile.ZipFile(bad,'w',zipfile.ZIP_DEFLATED)as out:
   for name in z.namelist():
    data=z.read(name)
    if name.endswith('.xml'):
     xml=E.fromstring(data)
     for e in xml.iter(O+'TextObject'):e.set(attribute,value)
     data=E.tostring(xml,encoding='utf-8',xml_declaration=True)
    out.writestr(name,data)
  for command,extension in [('convert-pdf','pdf'),('export-svg','svg')]:
   target=w/f'bad-{attribute}.{extension}';target.write_bytes(b'preserved target');cli([command,bad,*([1,2]if command=='export-svg'else[]),target],1);assert target.read_bytes()==b'preserved target';r['atomicRejections'].append(dict(attribute=attribute,command=command,targetPreserved=True))
 assert not list((w/'clean').iterdir());r['passed']=all(x['differentChannels']==0 for x in r['blankPages']+r['pagePairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),blankPages=len(r['blankPages']),pagePairs=len(r['pagePairs']),pdfPages=len(r['pdfText']))))
raise SystemExit(0 if r['passed']else 1)
