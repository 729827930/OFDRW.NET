#!/usr/bin/env python3
"""Independent raw-OFD/FontTools SVG ring controls and unchanged legacy SVG bytes."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','source','legacy-dir','work-dir']:p.add_argument('--'+name,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
from ofd_svg_radial_hole_control import independent
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';r=dict(passed=False,calls=[],pairs=[],pages=[],legacy=[],browserCalls=0,push=False,deployment=False,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pair(x,y,label):
 with Image.open(x)as xx,Image.open(y)as yy:
  assert xx.size==yy.size;diff=[abs(a-b)for a,b in zip(xx.convert('RGBA').tobytes(),yy.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0))
def cairo(pdf,page,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
try:
 source=a.source.resolve();r['sourceSHA256']=hashlib.sha256(source.read_bytes()).hexdigest();plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])));run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source])
 for label,ofd,count in [('source',source,2),('merged',w/'merged.ofd',5)]:
  pdf=w/(label+'.pdf');run(['convert-pdf',ofd,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==count
  for page in range(1,count+1):
   prefix=f'{label}-{page}';actual=w/(prefix+'.svg');control=w/(prefix+'-control.svg');run(['export-svg',ofd,page,2,actual]);text=independent(ofd,page,control);tree=validate(actual.read_bytes());assert''.join(x.attrib.get('data-ofd-source-text','')for x in tree.iter())==text;extracted=''.join(reader.pages[page-1].extract_text().split());assert extracted==''.join(text.split())and'中文表单'in extracted
   width,height=int(tree.attrib['width']),int(tree.attrib['height']);render(actual,w/(prefix+'-actual.png'));render(control,w/(prefix+'-control.png'));pair(w/(prefix+'-actual.png'),w/(prefix+'-control.png'),prefix+' RSVG independent raw OFD');run(['render',ofd,page,width,height,w/(prefix+'-native.png')]);r['pages'].append(dict(label=prefix,dimensions=[width,height],unicode=text,innerHoleClipPaths=sum(x.get('clip-rule')=='evenodd'for x in tree.iter(s+'path'))))
 # Independent isolated safe-interior predicates, not a full cross-backend image pass.
 for page in [1,2]:
  cairo(w/'source.pdf',page,w/f'source-{page}-cairo')
  for backend in ['actual','native','cairo']:
   with Image.open(w/f'source-{page}-{backend}.png')as image:
    im=image.convert('RGB');assert im.getpixel((34,64))==(255,255,255),(page,backend,'inner hole');outside=im.getpixel((62,64));assert (outside==(255,255,255))==(page==1),(page,backend,'outer extension',outside);assert im.getpixel((34,76))!=(255,255,255),(page,backend,'annulus')
 r['isolatedCenterAnnulusOuterPredicatesPassed']=True
 legacy=a.legacy_dir.resolve()
 for file,page,frozen in [('source.ofd',1,'page-1.svg'),('source.ofd',2,'page-2.svg'),('merged.ofd',5,'merged.svg')]:
  out=w/('legacy-'+frozen);run(['export-svg',legacy/file,page,2,out]);assert out.read_bytes()==(legacy/frozen).read_bytes();r['legacy'].append(dict(file=file,page=page,expected=frozen,exactBytes=True,sha256=hashlib.sha256(out.read_bytes()).hexdigest()))
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'unsupported.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):
    x=E.fromstring(raw)
    for g in x.iter(q+'RadialShd'):g.set('Eccentricity','.5')
    raw=E.tostring(x,encoding='utf-8')
   out.writestr(name,raw)
 for existing in [False,True]:
  out=w/f'unsupported-{existing}.svg'
  if existing:out.write_bytes(b'preserved')
  run(['export-svg',w/'unsupported.ofd',1,2,out],1);assert out.read_bytes()==b'preserved'if existing else not out.exists()
 assert not list((w/'clean').iterdir());r.update(semanticWorkflowsPassed=True,allPagesUnicodePassed=True,legacySVGBytesPassed=True,passed=all(v['differentChannels']==0 for v in r['pairs']),scope='Extend0/2 concentric positive-inner SVG producer;7 independent raw-OFD/FontTools same-RSVG pairs, isolated native/Cairo/RSVG interior predicates and3 frozen legacy SVG exact-byte gates. No full cross-backend equality, new native/PDF algorithm or inherited visual failure closure.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pairs=len(r['pairs']),legacyBytes=len(r['legacy']))))
if not r['passed']:raise SystemExit(1)
