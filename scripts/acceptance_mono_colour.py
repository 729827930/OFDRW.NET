#!/usr/bin/env python3
"""Owned COLR0 ordinary-glyph admission probe; FontTools/raw OFD/pypdf and actual CLI, no browser."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import RecordingPen
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(functionalPassed=False,ordinaryGlyphEquivalencePassed=False,calls=[],pairs=[],fullLibraryVisualAcceptancePassed=False,browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
def part(base,name):
 assert '\\'not in name and ':'not in name
 v=posixpath.normpath(posixpath.join(posixpath.dirname(base),name)if not name.startswith('/')else name[1:]);assert v!='..'and not v.startswith('../')and not v.startswith('/');return v
def embedded(path):
 with zipfile.ZipFile(path)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');out=[]
  for tag in ['PublicRes','DocumentRes']:
   for ref in common.findall(q+tag):
    name=part(docpath,ref.text);res=E.fromstring(z.read(name));rb=part(name,res.attrib.get('BaseLoc','.')+'/placeholder')
    for node in res.findall(q+'Fonts/'+q+'Font'):out.append(z.read(part(rb,node.find(q+'FontFile').text)))
  assert len(out)==1;return out[0]
def pixels(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;v=aa.convert('RGB').tobytes();u=bb.convert('RGB').tobytes();ds=[abs(a-b)for a,b in zip(v,u)];row=dict(label=label,dimensions=aa.size,differentChannels=sum(d!=0 for d in ds),maxChannelError=max(ds),tolerance=0,passed=v==u);r['pairs'].append(row);assert row['passed'],row
def pdf_text(path,pages):
 pdf=PdfReader(path,strict=True);assert len(pdf.pages)==pages
 texts=[''.join(pg.extract_text().split())for pg in pdf.pages];assert all('测试文字Mono'in text and'文字AB'in text and'表单测试Font'in text for text in texts),texts
 return pdf,texts
try:
 source=a.assets.resolve()/'mono-colour-font.ofd';control=a.assets.resolve()/'mono-colour-font-control.ofd';raw=embedded(source);rawcontrol=embedded(control)
 with TTFont(io.BytesIO(raw),recalcTimestamp=False)as f,TTFont(io.BytesIO(rawcontrol),recalcTimestamp=False)as c:
  assert f['COLR'].version==f['CPAL'].version==0 and'COLR'not in c and'CPAL'not in c
  cmap=f.getBestCmap();base=cmap[ord('中')];assert list(f['COLR'].ColorLayers)==[base]
  assert[(v.name,v.colorID)for v in f['COLR'].ColorLayers[base]]==[(cmap[ord('文')],0),(cmap[ord('A')],1)]
  assert f.getGlyphOrder()==c.getGlyphOrder()and f.getBestCmap()==c.getBestCmap()and f['hmtx'].metrics==c['hmtx'].metrics
  fs=f.getGlyphSet();cs=c.getGlyphSet();ordinary=0
  for name in f.getGlyphOrder():
   if name==base:continue
   fp=RecordingPen();cp=RecordingPen();fs[name].draw(fp);cs[name].draw(cp);assert fp.value==cp.value;ordinary+=1
  assert ordinary==756
  r['independentFontTools']=dict(glyphCount=len(f.getGlyphOrder()),ordinaryGlyphOutlinesCompared=ordinary,colorBaseGid=f.getGlyphID(base),colorBaseCharacter='中',layerCharacters=['文','A'],pairedVersion=[0,0],palettes=len(f['CPAL'].palettes),sourceSha256=hashlib.sha256(raw).hexdigest(),controlSha256=hashlib.sha256(rawcontrol).hexdigest(),metricsAndCmapEqual=True)
 for label,src in [('source',source),('control',control)]:
  run(['convert-pdf',src,w/(label+'.pdf')]);pdf,texts=pdf_text(w/(label+'.pdf'),2);r[label+'PdfTexts']=texts
  for page in [1,2]:
   run(['render',src,page,200,160,w/f'{label}-{page}.png']);run(['export-svg',src,page,2,w/f'{label}-{page}.svg'])
   svg=E.parse(w/f'{label}-{page}.svg').getroot();assert any(el.tag.endswith('path')for el in svg.iter())
   cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 for page in [1,2]:
  pixels(w/f'source-{page}.png',w/f'control-{page}.png',f'native-source-control-{page}');pixels(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo-source-control-{page}')
 r['svgByteEqual']=[(w/f'source-{i}.svg').read_bytes()==(w/f'control-{i}.svg').read_bytes()for i in[1,2]];assert all(r['svgByteEqual'])
 r['pdfBytesEqual']=(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes()
 pdf=PdfReader(w/'source.pdf',strict=True);types=[];seen=set();charprocs=0
 def inspect(resources):
  global charprocs
  resources=resources.get_object()
  for v in resources.get('/Font',{}).get_object().values()if'/Font'in resources else[]:
   obj=v.get_object();assert obj['/Subtype']=='/Type3';types.append(str(obj['/Subtype']))
   for proc in obj['/CharProcs'].get_object().values():assert proc.get_object().get_data();charprocs+=1
  for v in resources.get('/XObject',{}).get_object().values()if'/XObject'in resources else[]:
   key=(v.idnum,v.generation)
   if key in seen:continue
   seen.add(key);ob=v.get_object();assert ob['/Subtype']=='/Form';inspect(ob['/Resources'])
 for pg in pdf.pages:inspect(pg['/Resources'])
 assert types and charprocs>0;r['independentPdf']=dict(fontSubtypes=sorted(set(types)),nonemptyCharProcVisits=charprocs,vectorFormCount=len(seen),noImageFallback=True)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf_text(w/'merged.pdf',5);run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg'])
 for name in['mono-colour-font-refused.ofd','mono-colour-font-mapping-refused.ofd']:
  for command,tail,extension in[('convert-pdf',[],'.pdf'),('export-svg',[1,2],'.svg')]:
   target=w/(name+extension);run([command,a.assets.resolve()/name,*tail,target],1);assert not target.exists();assert'COLR color presentation'in r['calls'][-1]['stderr']
 r['functionalPassed']=True;r['ordinaryGlyphEquivalencePassed']=True;r['pdfRendererCalls']=4;r['scope']='Two-page source/control within each selected backend; not native/PDF cross-backend equivalence, color rendering or general font/Java compatibility.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
