#!/usr/bin/env python3
"""FontTools-derived UVS flow widths, real published CLI and same-backend controls.
No SDK invocation, downloads or system font discovery. Assertions are mandatory.
"""
if not __debug__: raise RuntimeError('Assertions required')
import argparse, importlib.metadata, json, os, subprocess, sys
from pathlib import Path
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']: p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for name in ['clean','empty']: (w/name).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute(): raise RuntimeError('Source scripts/dev-env.sh; certificate generation must be false and CLI Home absolute')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
assets=a.assets.resolve()/'variation-flow';font=root/'tests/Ofdrw.Tests/Fixtures/VariationCmap/variation.ttf'
sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
r=dict(passed=False,functionalPassed=False,calls=[],pairs=[],pdfPages=0,wholeLibraryVisualPassed=False,
       versions={x:importlib.metadata.version(x) for x in ['fonttools','Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180)
 r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def compact(s): return ''.join(s.split())
def image(path):
 with Image.open(path) as im: return im.convert('RGBA').copy()
def document(label,actual,control,dimensions,texts):
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(dimensions)
  for page_no,((width,height),text) in enumerate(zip(dimensions,texts),1):
   assert compact(reader.pages[page_no-1].extract_text())==compact(text),(label,kind,page_no,reader.pages[page_no-1].extract_text(),text);r['pdfPages']+=1
   prefix=w/f'{label}-{kind}-{page_no}';run(['render',ofd,page_no,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,page_no,2,prefix.with_suffix('.svg')]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page_no),'-l',str(page_no),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page_no in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:
   x=image(w/f'{label}-actual-{page_no}{suffix}');y=image(w/f'{label}-control-{page_no}{suffix}');assert x.size==y.size
   d=[abs(a-b) for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{page_no}/{backend}',differentChannels=sum(z!=0 for z in d),maxChannelError=max(d),tolerance=0))
try:
 flow=json.loads((assets/'flow.json').read_text());source=flow['source'];ft=TTFont(font);uvs=next(t for t in ft['cmap'].tables if t.format==14).uvsDict;cmap=ft.getBestCmap()
 def clusters(text):
  out=[];at=unit=0
  while at<len(text):
   cp=ord(text[at]);name=cmap[cp];s=text[at];at+=1
   if at<len(text) and ord(text[at]) in uvs:
    choices=dict(uvs[ord(text[at])]);assert cp in choices;name=choices[cp] or name;s+=text[at];at+=1
   n=len(s.encode('utf-16-le'))//2;out.append((s,unit,n,ft['hmtx'][name][0]*flow['size']/ft['head'].unitsPerEm));unit+=n
  return out
 # Independent greedy cluster wrapping for this fixture: every boundary is legal
 # and preferred (Han or a Latin/Han boundary); all ink lies inside advance.
 expected=[];offset=0;first=True
 for part_no,part in enumerate(source.split('\n')):
  gs=clusters(part);at=0
  while at<len(gs) or not gs:
   begin=at;width=0;room=36 if first else 40
   while at<len(gs) and width+gs[at][3]<=room+1e-9: width+=gs[at][3];at+=1
   assert at>begin or not gs
   text=''.join(g[0] for g in gs[begin:at]);start=offset+(gs[begin][1] if gs else 0);length=len(text.encode('utf-16-le'))//2
   expected.append(dict(text=text,start=start,length=length,width=width,hard=at==len(gs) and part_no<len(source.split('\n'))-1,x=(9 if first else 5)+(room-width)/2));first=False
   if at==len(gs): break
  offset+=len(part.encode('utf-16-le'))//2+1
 assert len(expected)==len(flow['Lines'])==8 and flow['PageCount']==2
 for i,(e,l) in enumerate(zip(expected,flow['Lines'])):
  assert (e['text'],e['start'],e['length'],e['hard'])==(l['Text'],l['SourceStart'],l['SourceLength'],l['HardBreak'])
  assert abs(e['width']-l['Width'])<1e-9 and abs(e['x']-l['X'])<1e-9
  assert l['Page']==i//4+1 and abs(l['Y']-(8+(i%4)*9.6))<1e-9 and abs(l['Height']-9.6)<1e-9
 r['fontToolsFlow']=dict(passed=True,lines=8,sourceUtf16=len(source.encode('utf-16-le'))//2,expected=expected);ft.close()
 # Opt-in CLI, unchanged default rejection, absent sequence/duplicate flag/UTF8
 # failures leave a caller's preexisting output untouched.
 cli_ofd=w/'cli.ofd';run(['layout-text',font,assets/'source.txt',cli_ofd,50,55,'--unicode-variations','--orphans',2,'--widows',2]);run(['inspect',cli_ofd]);run(['convert-pdf',cli_ofd,w/'cli.pdf'])
 assert compact(''.join(page.extract_text() for page in PdfReader(w/'cli.pdf').pages))==compact(source)
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'unchanged')
 run(['layout-text',font,assets/'source.txt',sentinel,50,55],1);assert sentinel.read_bytes()==b'unchanged'
 run(['layout-text',font,assets/'source.txt',sentinel,'--unicode-variations','--unicode-variations'],1);assert sentinel.read_bytes()==b'unchanged'
 for name,data in [('absent','一\U000E0102'.encode()),('bad-utf8',b'\xff')]:
  path=w/(name+'.txt');path.write_bytes(data);run(['layout-text',font,path,sentinel,'--unicode-variations'],1);assert sentinel.read_bytes()==b'unchanged'
 texts=['中文表单'+''.join(l['Text'] for l in flow['Lines'] if l['Page']==page) for page in [1,2]]
 actual=assets/'source.ofd';control=assets/'control.ofd';document('source',actual,control,[(100,110)]*2,texts)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90)])))
 for kind,ofd in [('actual',actual),('control',control)]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(110,100),(100,110)],texts)
 for kind,ofd in [('actual',actual),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',ofd,w/f'edited-{kind}.ofd'])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(100,110),(100,110),(110,100),(100,110)],texts+texts)
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(x['differentChannels']==0 for x in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],calls=len(r['calls']),pairs=len(r['pairs']),pdfPages=r['pdfPages'])))
raise SystemExit(0 if r['passed'] else 1)
