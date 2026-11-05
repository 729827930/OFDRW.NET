#!/usr/bin/env python3
"""All merged pages vs pre-merge independent RGBA8 controls, plus frozen195 PDF.
Keeps the original six Pillow surface failures as failures, never replaces their references.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,io,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','samples','previous-report','raw-reference-dir','diagnosis','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.samples=a.samples.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,calls=[],decoderReferences=[],pairs=[],pages=[],wholeLibraryVisualPassed=False,browserCalls=0,push=False,deployment=False)
h=lambda b:hashlib.sha256(b).hexdigest()
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def pic(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def compare(x,y,label):
 aa=pic(x);bb=pic(y);assert aa.size==bb.size,(label,aa.size,bb.size);d=[abs(v-u)for v,u in zip(aa.tobytes(),bb.tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0);report['pairs'].append(row)
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def text(pdf,page):return''.join(pdf.pages[page-1].extract_text().split())
try:
 previous=json.loads(a.previous_report.read_text());diag=json.loads(a.diagnosis.read_text());assert diag['passed']and diag['originalSixFailuresUnchanged']and not diag['originalStrictSurfacePassed'];report['diagnosisSHA256']=h(a.diagnosis.read_bytes())
 for row in previous['rawReferences']:
  label=row['label'];src=a.samples/(label+'.png');raw=(a.raw_reference_dir/(label+'.rgba64be')).read_bytes();assert h(raw)==row['rawRGBA64Sha256'];run(['decode-png',src,w/(label+'-current.png')]);actual=pic(w/(label+'-current.png')).tobytes();assert actual==raw[::2];report['decoderReferences'].append(dict(label=label,exactCapturedRaw16Reduction=True,originalRawSHA256=row['rawRGBA64Sha256']))
 for kind,source in [('actual',a.samples/'source.ofd'),('control',a.samples/'rgba8-control.ofd')]:run(['edit-ofd',a.samples/'edit.json',w/f'edited-{kind}.ofd',source])
 run(['merge-ofd',w/'merged-current.ofd',w/'edited-actual.ofd',a.samples/'source.ofd']);run(['convert-pdf',w/'merged-current.ofd',w/'merged-current.pdf','--flatten-annotations']);run(['convert-pdf',w/'edited-control.ofd',w/'edited-control.pdf','--flatten-annotations']);run(['convert-pdf',a.samples/'rgba8-control.ofd',w/'unmerged-control.pdf','--flatten-annotations'])
 merged=PdfReader(w/'merged-current.pdf',strict=True);frozen=PdfReader(a.samples/'merged.pdf',strict=True);edited=PdfReader(w/'edited-control.pdf',strict=True);unmerged=PdfReader(w/'unmerged-control.pdf',strict=True);assert len(merged.pages)==len(frozen.pages)==5
 mapping=[('edited',1,60,80),('edited',2,80,60),('edited',3,60,80),('original',1,80,60),('original',2,80,60)]
 for sequence,(kind,page,mmw,mmh)in enumerate(mapping,1):
  source=w/'edited-control.ofd'if kind=='edited'else a.samples/'rgba8-control.ofd';pdf_path=w/'edited-control.pdf'if kind=='edited'else w/'unmerged-control.pdf';pdf=edited if kind=='edited'else unmerged;expected_text=text(pdf,page);assert'中文表单'in expected_text;assert text(merged,sequence)==text(frozen,sequence)==expected_text
  for source_pdf in [merged,frozen]:
   box=source_pdf.pages[sequence-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
  width,height=mmw*2,mmh*2;actual=w/f'page-{sequence}-actual';control=w/f'page-{sequence}-control';old=w/f'page-{sequence}-frozen'
  run(['render',w/'merged-current.ofd',sequence,width,height,actual.with_suffix('.png')]);run(['render',source,page,width,height,control.with_suffix('.png')]);compare(actual.with_suffix('.png'),control.with_suffix('.png'),f'merged{sequence} Native vs unmerged8-bit {kind}{page}')
  cairo(w/'merged-current.pdf',sequence,width,height,w/f'{actual.name}-cairo');cairo(pdf_path,page,width,height,w/f'{control.name}-cairo');cairo(a.samples/'merged.pdf',sequence,width,height,w/f'{old.name}-cairo');compare(w/f'{actual.name}-cairo.png',w/f'{control.name}-cairo.png',f'merged{sequence} Cairo vs unmerged8-bit {kind}{page}');compare(w/f'{old.name}-cairo.png',w/f'{control.name}-cairo.png',f'frozen195 merged{sequence} Cairo vs unmerged8-bit {kind}{page}')
  for ofd,number,prefix in [(w/'merged-current.ofd',sequence,actual),(source,page,control)]:run(['export-svg',ofd,number,2,prefix.with_suffix('.svg'),'--flatten-annotations']);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/f'{prefix.name}-svg.png')
  compare(w/f'{actual.name}-svg.png',w/f'{control.name}-svg.png',f'merged{sequence} RSVG vs unmerged8-bit {kind}{page}');report['pages'].append(dict(sequence=sequence,expectedSource=kind,expectedPage=page,physicalMM=[mmw,mmh],currentUnicode=expected_text,frozen195Unicode=expected_text,allTextMatched=True))
 # Follow declared resource roles rather than infer type from a filename suffix.
 with zipfile.ZipFile(w/'merged-current.ofd')as z:
  resolve=lambda base,loc:posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc));root=E.fromstring(z.read('OFD.xml'));docpath=resolve('',root.find(q+'DocBody/'+q+'DocRoot').text);doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');media=[]
  for role in ['PublicRes','DocumentRes']:
   for ref in common.findall(q+role):
    loc=resolve(posixpath.dirname(docpath),ref.text);resource=E.fromstring(z.read(loc));base=resolve(posixpath.dirname(loc),resource.get('BaseLoc','.'))
    for row in resource.iter(q+'MultiMedia'):
     assert row.get('Type')=='Image'and row.get('Format')=='PNG';raw=z.read(resolve(base,row.find(q+'MediaFile').text));assert raw==(a.samples/'png16-2-1-1.png').read_bytes();media.append(h(raw))
  assert media;report['mergedImagePayloads']=dict(count=len(media),original16BitPNGBytesPreserved=True,sha256=sorted(set(media)))
 assert not list((w/'clean').iterdir());all_zero=all(v['differentChannels']==0 for v in report['pairs']);report.update(functionalPassed=True,mergedAllPagesTextPassed=True,mergedPixelControlsPassed=all_zero,currentRaw16DecoderPassed=True,originalStrictPillowSurfacePassed=False,originalSixFailuresUnchanged=True,acceptancePassed=False,scope='All5 current/frozen merged PDF pages checked against literal pre-merge8-bit source mapping; Native/Cairo/RSVG20zero gates. Original6Pillow surface gates remain false and exit1, not a runtime pixel fix. No all-library visual/platform/signature/HTML guarantee.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:report.get(k)for k in ['functionalPassed','mergedAllPagesTextPassed','mergedPixelControlsPassed','currentRaw16DecoderPassed','originalStrictPillowSurfacePassed']}));raise SystemExit(0 if report.get('mergedPixelControlsPassed',False)and report.get('originalStrictPillowSurfacePassed',False)else 1)
