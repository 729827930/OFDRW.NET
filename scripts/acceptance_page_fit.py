#!/usr/bin/env python3
"""Published page-fit CLI, independent PDF geometry/navigation and backend-specific pixel controls.
No browser, network, SDK, or user document access. Rendering comparisons use original
source raster padded with white, without accepting nonzero channel differences.
"""
if not __debug__: raise RuntimeError('Assertions required')
import argparse, hashlib, json, os, subprocess, sys, xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'page-fit'
sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Use configured SDK environment with certificate generation disabled')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(passed=False,functionalPassed=False,calls=[],pairs=[],pdfPages=0,wholeLibraryVisualPassed=False,reference='Pillow white padding of unchanged source; pypdf raw PDF boxes and destinations')
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def plan(name,operations,source=assets/'source.ofd',expected=0):
 file=w/(name+'.json');file.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=operations)),encoding='utf8');out=w/(name+'.ofd');run(['edit-ofd',file,out,source],expected);return out

def images(name,source,page,width,height,ppm,svg_source=None):
 pdf=w/(name+'.pdf');run(['convert-pdf',source,pdf]);doc=PdfReader(pdf,strict=True);r['pdfPages']+=len(doc.pages)
 png=w/(name+'.png');svg=w/(name+'.svg');run(['render',source,page,width,height,png]);run(['export-svg',svg_source or source,page,ppm,svg]);validate(svg.read_bytes());render(svg,w/(name+'-svg.png'))
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 return [(backend,Image.open(w/(name+suffix)).convert('RGB'))for backend,suffix in [('Native','.png'),('RSVG','-svg.png'),('Cairo','-cairo.png')]]

def compare(label,source,target,size,offset):
 for (backend,im),(other,actual)in zip(source,target):
  assert backend==other;expected=Image.new('RGB',size,'white');expected.paste(im,offset);assert actual.size==expected.size
  delta=[abs(x-y)for x,y in zip(expected.tobytes(),actual.tobytes())];r['pairs'].append(dict(label=label,backend=backend,differentChannels=sum(x!=0 for x in delta),maxChannelError=max(delta),tolerance=0))

def isolate_rsvg():
 # Independently authored SVG images, no OFD package, page editor or exporter.
 uri=next(e for e in ET.parse(w/'cropped-source.svg').iter()if e.tag.endswith('}image')).attrib['{http://www.w3.org/1999/xlink}href']
 source=Image.open(w/'cropped-source-svg.png').convert('RGB');padded=Image.new('RGB',(240,240),'white');padded.paste(source,(0,60));actual=Image.open(w/'crop-fitted-svg.png').convert('RGB')
 original=[x-y for x,y in zip(actual.tobytes(),padded.tobytes())];rows=[]
 for kind in ['direct','nested']:
  for variant,height,y in [('source',120,0),('target',240,60)]:
   if kind=='direct':body=f'<image x="140" y="{y}" width="96" height="96" preserveAspectRatio="none" xlink:href="{uri}"/>'
   elif variant=='source':body=f'<g transform="matrix(4 0 0 4 -60 -160)"><g transform="matrix(24 0 0 24 50 40)"><image width="1" height="1" preserveAspectRatio="none" xlink:href="{uri}"/></g></g>'
   else:body=f'<g transform="matrix(2 0 0 2 0 0)"><g transform="matrix(48 0 0 48 70 30)"><image width="1" height="1" preserveAspectRatio="none" xlink:href="{uri}"/></g></g>'
   file=w/f'isolated-{kind}-{variant}.svg';file.write_text(f'<svg xmlns="http://www.w3.org/2000/svg" xmlns:xlink="http://www.w3.org/1999/xlink" width="240" height="{height}"><rect width="240" height="{height}" fill="white"/>{body}</svg>');render(file,file.with_suffix('.png'))
  im=Image.open(w/f'isolated-{kind}-source.png').convert('RGB');expected=Image.new('RGB',(240,240),'white');expected.paste(im,(0,60));actual=Image.open(w/f'isolated-{kind}-target.png').convert('RGB');signed=[x-y for x,y in zip(actual.tobytes(),expected.tobytes())]
  rows.append(dict(kind=kind,differentChannels=sum(x!=0 for x in signed),maxChannelError=max(map(abs,signed)),sameSignedDifferencesAsOriginalCrop=signed==original))
 return rows

def near(x,y):assert abs(float(x)-y)<1e-8,(x,y)
try:
 operations=[dict(action='fit-page',page=n,box=[0,0,160,160])for n in [1,2]]
 fitted=plan('fitted',operations);assert fitted.read_bytes()==(assets/'fitted.ofd').read_bytes()
 plain=assets/'plain.ofd';bodyfit=plan('body-fit',operations,plain)
 run(['export-svg',assets/'source.ofd',1,4,w/'unsupported-nav.svg'],1);assert not(w/'unsupported-nav.svg').exists()
 r['svgNavigation']='Existing navigation export refusal retained; SVG comparisons use explicitly body-only source and fitted documents'
 for page in [1,2]:compare('letterbox-'+str(page),images('source-'+str(page),assets/'source.ofd',page,320,240,4,plain),images('fitted-'+str(page),fitted,page,320,320,2,bodyfit),(320,320),(0,40))
 doc=PdfReader(w/'fitted-1.pdf',strict=True);mm=72/25.4
 for page in doc.pages:
  near(page.mediabox.width,160*mm);near(page.mediabox.height,160*mm);assert '中文' in page.extract_text()
 point=doc.named_destinations['点'];near(point.left,40*mm);near(point.top,100*mm);near(point.zoom,1.25)
 near(doc.named_destinations['横'].top,100*mm);near(doc.named_destinations['纵'].left,40*mm)
 rect=doc.named_destinations['框'];near(rect.left,20*mm);near(rect.bottom,60*mm);near(rect.right,80*mm);near(rect.top,120*mm)
 link=doc.pages[1]['/Annots'][0].get_object();assert link['/Subtype']=='/Link';near(link['/Rect'][0],10*mm);near(link['/Rect'][1],76*mm);near(link['/Rect'][2],140*mm);near(link['/Rect'][3],100*mm);near(link['/Dest'][2],40*mm);near(link['/Dest'][3],100*mm)
 # Raw image stream survives fitting; do not use a convenience re-encoder as reference.
 def raw_images(page):
  return [x.get_object().get_data()for x in page['/Resources'].get('/XObject',{}).values()if x.get_object().get('/Subtype')=='/Image']
 assert raw_images(doc.pages[0])==raw_images(PdfReader(w/'source-1.pdf').pages[0]) and raw_images(doc.pages[0])
 # Remove navigation explicitly before cropping away destinations. This is a
 # separate functional constraint, not silently dropping references on fit.
 crop=plan('crop',[dict(action='clear-navigation'),dict(action='crop',page=1,box=[35,40,40,30])],assets/'source.ofd',expected=1)
 assert not crop.exists() # remaining page2 link would target a cropped-away point
 # The body-only test source is independently constructed without navigation.
 # Use the repository-owned body-only source, generated by the same test factory.
 plain=assets/'plain.ofd'
 crop=plan('crop-plain',[dict(action='crop',page=1,box=[15,40,60,30])],plain)
 cropfit=plan('crop-fit',[dict(action='fit-page',page=1,box=[0,0,120,120])],crop)
 compare('crop',images('cropped-source',crop,1,240,120,4),images('crop-fitted',cropfit,1,240,240,2),(240,240),(0,60))
 same=plan('same-aspect',[dict(action='fit-page',page=1,box=[-10,7,40,30])],plain)
 compare('same-aspect',images('same-source',plain,1,320,240,4),images('same-fitted',same,1,320,240,8),(320,240),(0,0))
 merged=w/'merged.ofd';run(['merge-ofd',merged,fitted,plain]);mergedpdf=w/'merged.pdf';run(['convert-pdf',merged,mergedpdf]);mergedreader=PdfReader(mergedpdf,strict=True);assert len(mergedreader.pages)==4;r['pdfPages']+=4;assert all('中文'in page.extract_text()for page in mergedreader.pages)
 for label,operation in [('huge',dict(action='fit-page',page=1,box=[0,0,5001,40])),('tiny',dict(action='fit-page',page=1,box=[0,0,.01,.01])),('extra',dict(action='fit-page',page=1,box=[0,0,160,160],stretch=True))]:
  out=plan(label,[operation],plain,1);assert not out.exists()
 r['rsvgImageTranslationIsolation']=isolate_rsvg()
 r['functionalPassed']=True;r['passed']=all(v['differentChannels']==0 for v in r['pairs'])
finally:
 (w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:r[k]for k in ['passed','functionalPassed','pdfPages','pairs']},ensure_ascii=False))
sys.exit(0 if r['passed']else 1)
