#!/usr/bin/env python3
"""Published bounded path appearances versus independently authored body paths."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],pairs=[],stages=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def resolve(base,loc):return posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc))
def notes(data):
 root=E.fromstring(data['OFD.xml']);docpath=resolve('',root.find(q+'DocBody/'+q+'DocRoot').text);doc=E.fromstring(data[docpath]);index=resolve(posixpath.dirname(docpath),doc.find(q+'Annotations').text);result=[]
 for page in E.fromstring(data[index]):
  loc=resolve(posixpath.dirname(index),page.find(q+'FileLoc').text);result.append((loc,E.fromstring(data[loc])))
 return result

def pair(actual,control,label):
 with Image.open(actual)as aa,Image.open(control)as bb:
  assert aa.size==bb.size;ds=[abs(x-y)for x,y in zip(aa.convert('RGBA').tobytes(),bb.convert('RGBA').tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(row)

def emit(label,actual,control,width,height,pages):
 for kind,ofd in [('actual',actual),('control',control)]:
  prefix=w/(label+'-'+kind);run(['convert-pdf',ofd,prefix.with_suffix('.pdf'),'--flatten-annotations']);pdf=PdfReader(prefix.with_suffix('.pdf'),strict=True);assert len(pdf.pages)==pages and all('中文表单'in''.join(pg.extract_text().split())for pg in pdf.pages);run(['render',ofd,1,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,1,2,prefix.with_suffix('.svg'),'--flatten-annotations']);svg=validate(prefix.with_suffix('.svg').read_bytes());metadata=json.loads(svg.find(s+'metadata').text);doc=E.fromstring(metadata['DocInfoXML']);root=E.fromstring(parts(ofd)['OFD.xml']);assert doc.find(q+'DocID').text==root.find(q+'DocBody/'+q+'DocInfo/'+q+'DocID').text;render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'));v=subprocess.run(['pdftocairo','-png','-singlefile','-f','1','-l','1','-scale-to-x',str(width),'-scale-to-y',str(height),str(prefix.with_suffix('.pdf')),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for suffix,backend in [('.png','Native'),('-cairo.png','Cairo'),('-svg.png','RSVG')]:pair(w/(label+'-actual'+suffix),w/(label+'-control'+suffix),label+' '+backend)
 report['stages'].append(dict(label=label,pdfPages=pages,pdfTextVerified=True,ownSvgDocIdsVerified=True))
try:
 source=a.assets/'path-appearances.ofd';control=a.assets/'path-appearance-control.ofd';original=source.read_bytes();inspection=json.loads(run(['inspect-annots',source]).stdout);assert len(inspection[0]['Pages'])==2
 for page in inspection[0]['Pages']:
  assert len(page['Annotations'])==3 and all(n['Type']=='Path'and n['PathCommands']>=4 and 'PathBoundary'in n and 'Rectangle'not in n for n in page['Annotations'])
 first=inspection[0]['Pages'][0]['Annotations'][0]['ID'];emit('original',source,control,200,160,2)
 rotate=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]);(w/'rotate.json').write_text(json.dumps(rotate)+'\n')
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',w/'rotate.json',w/('rotated-'+kind+'.ofd'),ofd])
 emit('rotated',w/'rotated-actual.ofd',w/'rotated-control.ofd',160,200,3)
 crop=dict(modificationDate='2026-11-04',operations=[dict(action='crop',page=1,box=[15,22,90,74])]);(w/'crop.json').write_text(json.dumps(crop)+'\n')
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',w/'crop.json',w/('cropped-'+kind+'.ofd'),ofd])
 emit('cropped',w/'cropped-actual.ofd',w/'cropped-control.ofd',180,148,2)
 run(['merge-ofd',w/'merged.ofd',w/'rotated-actual.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf','--flatten-annotations']);assert len(PdfReader(w/'merged.pdf',strict=True).pages)==5
 move=dict(ModificationDate='2026-11-04',Operations=[dict(Action='wrap-blocks',Page=1,Id=first,Depth=2),dict(Action='move',Page=1,Id=first,Destination=2)]);(w/'move.json').write_text(json.dumps(move)+'\n');run(['edit-annots',w/'move.json',w/'moved.ofd',source]);changed=json.loads(run(['inspect-annots',w/'moved.ofd']).stdout)[0]['Pages'];assert[len(v['Annotations'])for v in changed]==[2,4]and any(n['ID']==first and n['GroupBlocks']==2 for n in changed[1]['Annotations'])
 bad=parts(source)
 for loc,root in notes(bad):root[0].set('Visible','false');root[0].find(q+'Appearance/'+q+'PathObject').set('CTM','1 0 0 1 0 0');bad[loc]=E.tostring(root,encoding='utf-8')
 with zipfile.ZipFile(w/'hidden-bad.ofd','x',zipfile.ZIP_DEFLATED)as z:
  for n,raw in bad.items():z.writestr(n,raw)
 fractional=parts(source)
 for loc,root in notes(fractional):root[0].find(q+'Appearance/'+q+'PathObject/'+q+'AbbreviatedData').text='M 0.1 4 L 28 4 L 26 22 L 6 22 C';fractional[loc]=E.tostring(root,encoding='utf-8')
 with zipfile.ZipFile(w/'fractional.ofd','x',zipfile.ZIP_DEFLATED)as z:
  for n,raw in fractional.items():z.writestr(n,raw)
 flip=dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=180)]);(w/'flip.json').write_text(json.dumps(flip)+'\n');rectangle=dict(ModificationDate='2026-11-04',Operations=[dict(Action='update',Page=1,Id=first,Boundary=[20,24,34,28],Color=[0,0,0,255],Creator='owned',LastModDate='2026-11-04',ReadOnly=False)]);(w/'rectangle.json').write_text(json.dumps(rectangle)+'\n')
 for label in ['hidden','fractional','rectangle']:
  target=w/('refused-'+label+('.pdf'if label=='hidden'else'.ofd'))
  for exists in [False,True]:
   if exists:target.write_bytes(b'preserved-target')
   args=['convert-pdf',w/'hidden-bad.ofd',target,'--flatten-annotations']if label=='hidden'else['edit-ofd',w/'flip.json',target,w/'fractional.ofd']if label=='fractional'else['edit-annots',w/'rectangle.json',target,source];v=run(args,1);assert target.read_bytes()==b'preserved-target'if exists else not target.exists()
   if label=='fractional'and not exists:assert'not exactly representable'in v.stderr
 assert source.read_bytes()==original and not list((w/'clean').iterdir());report.update(functionalPassed=True,strictSameBackendPixelsPassed=all(v['differentChannels']==0 for v in report['pairs']),acceptancePassed=all(v['differentChannels']==0 for v in report['pairs']),scope='Ordinary bounded solid Path annotations only; body controls and same-backend zero pixel gates, not full XML/PDF bytes or all-backend parity. Nonrepresentable flips, source CTM and rectangle replacement refuse; old visual/JPEG/HTML and NOT_VERIFIED boundaries remain.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],strictSameBackendPixelsPassed=report.get('strictSameBackendPixelsPassed',False),cliCalls=len(report['calls']),zeroTolerancePairs=len(report['pairs']))))
raise SystemExit(0 if report.get('acceptancePassed',False)else 1)
