#!/usr/bin/env python3
"""Published SVG pattern export versus raw OFD/Fraction/FontTools vector controls.
Strict0 gates stay failures if representation/backends differ; no browser/network.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'svg-pattern';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate;from ofd_svg_pattern_control import independent
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,strictNominalPixelsPassed=False,passed=False,calls=[],pairs=[],controls=[],pdfPages=0,browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pair(actual,control,label):
 for svg in [actual,control]:validate(svg.read_bytes());render(svg,svg.with_suffix('.png'))
 with Image.open(actual.with_suffix('.png'))as x,Image.open(control.with_suffix('.png'))as y:
  assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.convert('RGBA').tobytes(),y.convert('RGBA').tobytes())];r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def page(ofd,index,label):
 actual=w/(label+'.svg');control=w/(label+'-control.svg');run(['export-svg',ofd,index,2,actual]);v=independent(ofd,index,control);r['controls'].append(dict(label=label,**v));pair(actual,control,label);return v

def emit(ofd,label,pages):
 pdf=w/(label+'.pdf');run(['convert-pdf',ofd,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==pages;r['pdfPages']+=pages
 for i in range(1,pages+1):
  v=page(ofd,i,label+'-'+str(i));assert'中文表单'in''.join(reader.pages[i-1].extract_text().split());assert ''.join(v['sourceUnicode'].split())==''.join(reader.pages[i-1].extract_text().split())
 run(['render',ofd,1,160,120,w/(label+'-native.png')])
try:
 for i in range(5):page(assets/f'case-{i}.ofd',1,f'case-{i}')
 source=assets/'source.ofd';emit(source,'source',2);run(['export-svg',source,1,2,w/'repeat.svg']);assert(w/'repeat.svg').read_bytes()==(w/'source-1.svg').read_bytes()
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])));run(['edit-ofd',edit,w/'edited.ofd',source]);emit(w/'edited.ofd','edited',3);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source]);emit(w/'merged.ofd','merged',5)
 # The unchanged historical affine pattern source used to refuse SVG entirely.
 for label in ['plain','source']:
  old=root/'samples/documents/pattern-affine'/(label+'.ofd');run(['export-svg',old,1,2,w/('original44-'+label+'.svg')]);validate((w/('original44-'+label+'.svg')).read_bytes());render(w/('original44-'+label+'.svg'),w/('original44-'+label+'.png'))
 # Frozen nonpattern output bytes, including old failed visual cases, stay literal.
 for i in [1,2]:
  old=root/'samples/documents/svg-radial-holes';out=w/f'legacy-{i}.svg';run(['export-svg',old/'source.ofd',i,2,out]);assert out.read_bytes()==(old/f'source-{i}.svg').read_bytes()
 q='{http://www.ofdspec.org/2016}'
 def rewrite(name,mutate):
  target=w/(name+'.ofd')
  with zipfile.ZipFile(assets/'case-0.ofd')as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
   for n in z.namelist():
    data=z.read(n)
    if n.endswith('Content.xml'):
     x=E.fromstring(data);mutate(x);data=E.tostring(x,encoding='utf-8')
    out.writestr(n,data)
  return target
 bads={
 'hidden-singular':lambda x:(x.find('.//'+q+'PathObject').set('Visible','false'),x.find('.//'+q+'PathObject').set('CTM','0 0 0 0 0 0')),
 'page-relative':lambda x:x.find('.//'+q+'Pattern').set('RelativeTo','Page'),
 'cell-alpha':lambda x:x.find('.//'+q+'CellContent/'+q+'PathObject').set('Alpha','128'),
 'cell-count':lambda x:x.find('.//'+q+'Pattern').set('CTM','.001 0 0 .001 0 0'),
 'command-count':lambda x:x.find('.//'+q+'Pattern').set('CTM','.01 0 0 .01 0 0')}
 for label,mutation in bads.items():
  ofd=rewrite(label,mutation);out=w/(label+'-refused.svg');run(['export-svg',ofd,1,2,out],1);assert not out.exists();out.write_bytes(b'preserved target');run(['export-svg',ofd,1,2,out],1);assert out.read_bytes()==b'preserved target'
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['strictNominalPixelsPassed']=all(v['differentChannels']==0 for v in r['pairs']);r['passed']=r['functionalPassed']and r['strictNominalPixelsPassed']
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(functionalPassed=r['functionalPassed'],strictNominalPixelsPassed=r['strictNominalPixelsPassed'],calls=len(r['calls']),pairs=len(r['pairs']),strictFailures=sum(v['differentChannels']!=0 for v in r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
