#!/usr/bin/env python3
"""Real cached-paint workflows plus raw XML and scoped allocation evidence checks."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','before-allocation','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;x=aa.convert('RGB').tobytes();y=bb.convert('RGB').tobytes();ds=[abs(a-b)for a,b in zip(x,y)];row=dict(label=label,size=aa.size,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=x==y);r['pairs'].append(row);assert row['passed'],row
def semantic(element):return(element.tag,sorted(element.attrib.items()),(element.text or'').strip(),[semantic(c)for c in element])
def pdf(path,pages):
 d=PdfReader(path,strict=True);assert len(d.pages)==pages;texts=[''.join((p.extract_text()or'').split())for p in d.pages];assert texts==['中文测试Cache','中文表单Paint']if pages==2 else texts==['中文测试Cache','中文表单Paint','中文测试Cache','中文表单Paint','中文测试Cache'];return texts
try:
 before=json.loads(a.before_allocation.read_text());after=json.loads((a.assets/'paint-metadata-allocation.json').read_text());assert len(before)==len(after)==6
 for x,y in zip(before,after):
  assert(x['radial'],x['stops'],x['warmReads'],x['warmLimitBytes'])==(y['radial'],y['stops'],y['warmReads'],y['warmLimitBytes']);assert x['warmAllocatedBytes']>x['warmLimitBytes']==65536 and y['warmAllocatedBytes']==0
 r['allocationEvidence']=dict(before=before,after=after,scope='Direct immutable metadata reads only:512 warm calls per case, after OfdColor construction; .NET10/installed SDK/Linux observation, not process RSS/whole conversion CPU or cross-platform guarantee')
 source=a.assets/'paint-metadata.ofd';control=a.assets/'paint-metadata-control.ofd'
 with zipfile.ZipFile(source)as aa,zipfile.ZipFile(control)as bb:
  assert aa.namelist()==bb.namelist();changed=[];values=0
  for n in aa.namelist():
   x=aa.read(n);y=bb.read(n)
   if x==y:continue
   changed.append(n);assert n.endswith('/PublicRes.xml');xx=E.fromstring(x);yy=E.fromstring(y);cx=xx.findall('.//'+q+'Segment/'+q+'Color');cy=yy.findall('.//'+q+'Segment/'+q+'Color');assert len(cx)==len(cy)==6
   for long,short in zip(cx,cy):
    v=short.attrib['Value'];assert long.attrib['Value']==' '*200+v+' '*200 and list(map(int,v.split()))in[[30,180,60],[37,175,63],[44,170,66]];long.set('Value',v);values+=1
   assert semantic(xx)==semantic(yy)
  assert changed==['Doc_0/PublicRes.xml']and values==6;r['rawOFDOnlyWhitespaceDifferences']=dict(parts=changed,colorValues=values)
 for label,path in [('source',source),('control',control)]:
  run(['convert-pdf',path,w/(label+'.pdf')]);r[label+'Unicode']=pdf(w/(label+'.pdf'),2)
  for page in[1,2]:
   run(['render',path,page,200,160,w/f'{label}-{page}.png']);run(['export-svg',path,page,2,w/f'{label}-{page}.svg']);cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/f'{label}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 for page in[1,2]:
  pair(w/f'source-{page}.png',w/f'control-{page}.png',f'Native whitespace/canonical page{page}');pair(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo whitespace/canonical page{page}');assert(w/f'source-{page}.svg').read_bytes()==(w/f'control-{page}.svg').read_bytes()
 assert(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes();r['PDFandSVGBytesEqual']=True
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);r['mergedUnicode']=pdf(w/'merged.pdf',5);run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg'])
 for mode in['repeat','missing-color-space']:
  target=w/(mode+'.ofd')
  with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as out:
   for n in z.namelist():
    raw=z.read(n)
    if n=='Doc_0/PublicRes.xml':
     x=E.fromstring(raw)
     for fill in x.findall('.//'+q+'DrawParam/'+q+'FillColor'):
      fill.set('Alpha','0')
      if mode=='repeat':fill.find(q+'AxialShd'if fill.find(q+'AxialShd')is not None else q+'RadialShd').set('MapType','Repeat')
      else:
       for c in fill.findall('.//'+q+'Color'):c.set('ColorSpace','99999')
     raw=E.tostring(x,encoding='utf-8')
    out.writestr(n,raw)
  destination=w/(mode+'.pdf');run(['convert-pdf',target,destination],1);assert not destination.exists()
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['scope']='Unchanged appearance and resource validation under per-snapshot metadata memoization. Same-backend controls only; no full visual/Java/API parity.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
