#!/usr/bin/env python3
"""Actual local CLI and owned raw-OFD/FontTools SVG clip reference; no browser."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'))
from ofd_svg_text_clip_control import independent
from svg_rasterizer import render,validate
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));ns='{http://www.w3.org/2000/svg}';q='{http://www.ofdspec.org/2016}';xl='{http://www.w3.org/1999/xlink}'
r=dict(functionalPassed=False,independentSvgGeometryPassed=False,strictSelectedPixelsPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],rawReference=[],svgAudit=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
def pixels(actual,control,label):
 with Image.open(actual)as x,Image.open(control)as y:
  assert x.size==y.size;xx=x.convert('RGB').tobytes();yy=y.convert('RGB').tobytes();ds=[abs(a-b)for a,b in zip(xx,yy)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=xx==yy);r['pairs'].append(row);return row['passed']
def pdf(path,pages):
 d=PdfReader(path,strict=True);assert len(d.pages)==pages;texts=[''.join(pg.extract_text().split())for pg in d.pages];assert all('AB'in t for t in texts)and texts==['AB中文测试Clip','AB中文表单Mask','AB中文测试Clip','AB中文表单Mask','AB中文测试Clip'][:pages];return texts
def audit(path):
 raw=path.read_bytes();root=validate(raw);ids={v.attrib['id']:v for v in root.iter()if'id'in v.attrib};uses=root.findall('.//'+ns+'clipPath/'+ns+'use');assert len(uses)==8
 for use in uses:
  target=ids[use.attrib[xl+'href'][1:]];assert target.tag==ns+'path'and target.attrib['d']and use.attrib['clip-rule']=='nonzero'and use.attrib['stroke']=='none'
 assert root.find('.//'+ns+'mask')is None
 metadata=[v.attrib['data-ofd-source-text']for v in root.iter()if'data-ofd-source-text'in v.attrib];assert len(metadata)==2 and metadata[0]=='AB'and'Clip'in metadata[1]or len(metadata)==2 and metadata[0]=='AB'and'Mask'in metadata[1]
 return dict(sha256=hashlib.sha256(raw).hexdigest(),clipGlyphUses=len(uses),glyphTargetsAreDirectPaths=True,allClipSetsGeometric=True,visibleSourceMetadata=metadata,clipUnicodeAddedAsVisibleMetadata=False)
try:
 source=a.source.resolve();run(['convert-pdf',source,w/'source.pdf']);r['pdfSourceText']=pdf(w/'source.pdf',2)
 primary=[]
 for page in[1,2]:
  run(['export-svg',source,page,2,w/f'page-{page}.svg']);run(['render',source,page,200,160,w/f'native-{page}.png']);r['svgAudit'].append(audit(w/f'page-{page}.svg'))
  stats=independent(source,page,w/f'control-{page}.svg');assert stats['paintedObjects']==5 and stats['textClipAreas']==8 and stats['clipGlyphInstances']==12 and stats['nonemptyClipGlyphs']==8;r['rawReference'].append(stats)
  render(w/f'page-{page}.svg',w/f'svg-{page}.png');render(w/f'control-{page}.svg',w/f'control-{page}.png')
  primary.append(pixels(w/f'svg-{page}.png',w/f'control-{page}.png',f'SVG-vs-independent-FontTools-{page}'))
  pixels(w/f'native-{page}.png',w/f'control-{page}.png',f'native-vs-independent-SVG-{page}')
  cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/'source.pdf'),str(w/f'cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
  pixels(w/f'cairo-{page}.png',w/f'control-{page}.png',f'PDF-Cairo-vs-independent-SVG-{page}')
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);r['pdfMergedText']=pdf(w/'merged.pdf',5);run(['export-svg',w/'merged.ofd',5,2,w/'merged-5.svg']);merged=validate((w/'merged-5.svg').read_bytes());assert merged.attrib['width']=='160'and merged.attrib['height']=='200'
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'stroke-refused.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.xml'):
    node=E.fromstring(raw)
    for text in node.iter(q+'Text'):text.set('Stroke','true')
    raw=E.tostring(node,encoding='utf-8')
   out.writestr(name,raw)
 run(['export-svg',w/'stroke-refused.ofd',1,2,w/'refused.svg'],1);assert not(w/'refused.svg').exists();assert'filled unstroked text'in r['calls'][-1]['stderr']
 r['functionalPassed']=True;r['independentSvgGeometryPassed']=all(primary);r['strictSelectedPixelsPassed']=all(x['passed']for x in r['pairs']);r['pdfRendererCalls']=2;r['staticSvgRasterizerCalls']=4;r['scope']='Owned raw-OFD/FontTools fixture reference, no CGTransform in independent reference; explicit clusters covered by managed synthetic tests. Strict cross-backend failures remain failures. No browser/fullvisual/Java renderer parity.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2));sys.exit(0 if r['strictSelectedPixelsPassed']else 1)
