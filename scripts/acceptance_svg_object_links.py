#!/usr/bin/env python3
"""Offline published static SVG workflow with independently parsed source links,
RSVG raster, raw PDF navigation and same-backend body-only controls. No browser.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'svg-object-links';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Configure existing SDK environment; certificate generation must be false')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,calls=[],pairs=[],svgPages=[],pdfPages=0,wholeLibraryVisualPassed=False);N='{http://www.ofdspec.org/2016}';S='{http://www.w3.org/2000/svg}'
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def parse(source):
 with zipfile.ZipFile(source)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find('.//'+N+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(N+'CommonData');default=common.find(N+'PageArea/'+N+'PhysicalBox');templates={x.attrib['ID']:posixpath.normpath(posixpath.join(posixpath.dirname(docpath),x.attrib['BaseLoc']))for x in common.findall(N+'TemplatePage')};pages=[]
  for ref in doc.find(N+'Pages'):
   path=posixpath.normpath(posixpath.join(posixpath.dirname(docpath),ref.attrib['BaseLoc']));page=E.fromstring(z.read(path));box=page.find(N+'Area/'+N+'PhysicalBox');box=box if box is not None else default;values=list(map(float,box.text.split()));host=list(page.iter(N+'Action'));template=[]
   for use in page.findall(N+'Template'):template.extend(E.fromstring(z.read(templates[use.attrib['TemplateID']])).iter(N+'Action'))
   links=host+template
   for link in links:assert link.attrib=={'Event':'CLICK'} and link.find(N+'Goto')is not None
   pages.append(dict(width=values[2],height=values[3],counts=dict(Count=len(links),HostCount=len(host),TemplateInstanceCount=len(template),ExplicitRegionCount=sum(link.find(N+'Region')is not None for link in links))))
  return pages

def pixels(file):
 with Image.open(file)as im:return im.convert('RGB').copy()
def diff(a,b,label):
 assert a.size==b.size;delta=[abs(x-y)for x,y in zip(a.tobytes(),b.tobytes())];r['pairs'].append(dict(label=label,differentChannels=sum(x!=0 for x in delta),maxChannelError=max(delta),tolerance=0))

def check(label,source,control):
 pages=parse(source);assert len(pages)==len(parse(control));pdfs={}
 for kind,file in [('actual',source),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',file,pdf]);pdfs[kind]=PdfReader(pdf,strict=True);assert len(pdfs[kind].pages)==len(pages);r['pdfPages']+=len(pages)
  for number,entry in enumerate(pages,1):
   prefix=w/f'{label}-{kind}-{number}';svg=prefix.with_suffix('.svg');flags=['--omit-navigation']+(['--omit-object-links']if kind=='actual'else[]);run(['export-svg',file,number,2,svg,*flags]);tree=validate(svg.read_bytes());metadata=json.loads(tree.find(S+'metadata').text);counts=metadata.get('OmittedObjectLinks');assert counts==(entry['counts']if kind=='actual'and entry['counts']['Count']else None)
   assert not list(tree.iter(S+'a'))and not list(tree.iter(S+'script'))
   width=int(entry['width']*2+.5);height=int(entry['height']*2+.5);render(svg,w/(prefix.name+'-svg.png'));run(['render',file,number,width,height,prefix.with_suffix('.png')])
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(number),'-l',str(number),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
   page=pdfs[kind].pages[number-1];assert '中文'in page.extract_text();annots=page.get('/Annots',[]);assert len(annots)==(entry['counts']['Count']if kind=='actual'else 0)
   for ref in annots:
    annot=ref.get_object();assert annot['/Subtype']=='/Link'and '/Dest'in annot and '/A'not in annot;assert any(p.indirect_reference==annot['/Dest'][0]for p in pdfs[kind].pages)
   if kind=='actual':r['svgPages'].append(dict(label=label,page=number,omittedLinks=counts,pdfLinksRetained=len(annots)))
 for number in range(1,len(pages)+1):
  left=E.parse(w/f'{label}-actual-{number}.svg').getroot();right=E.parse(w/f'{label}-control-{number}.svg').getroot()
  for tree in [left,right]:
   for node in list(tree.findall(S+'metadata')):tree.remove(node)
  assert E.tostring(left)==E.tostring(right),'Nonmetadata SVG paint changed'
  assert ''.join(pdfs['actual'].pages[number-1].extract_text().split())==''.join(pdfs['control'].pages[number-1].extract_text().split())
  for suffix,backend in [('-svg.png','RSVG'),('.png','Native'),('-cairo.png','Cairo')]:diff(pixels(w/f'{label}-actual-{number}{suffix}'),pixels(w/f'{label}-control-{number}{suffix}'),f'{label}/{number}/{backend}')
try:
 for label,flags,source in [('default',[],assets/'source.ofd'),('navigation-only',['--omit-navigation'],assets/'source.ofd'),('links-only-consent',['--omit-object-links'],assets/'source.ofd'),('duplicate',['--omit-navigation','--omit-object-links','--omit-object-links'],assets/'source.ofd')]:
  output=w/f'bad-{label}.svg';run(['export-svg',source,1,2,output,*flags],1);assert not output.exists()
 run(['export-svg',assets/'links-only.ofd',1,2,w/'links-only.svg','--omit-object-links']);validate((w/'links-only.svg').read_bytes())
 check('source',assets/'source.ofd',assets/'control.ofd')
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=2,degrees=90),dict(action='fit-page',page=2,box=[0,0,160,200]),dict(action='duplicate',page=2,before=3)])))
 for kind,src in [('actual',assets/'source.ofd'),('control',assets/'control.ofd')]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',src])
 check('edited',w/'edited-actual.ofd',w/'edited-control.ofd')
 for kind,donor in [('actual',assets/'links-only.ofd'),('control',assets/'links-only-control.ofd')]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',donor])
 check('merged',w/'merged-actual.ofd',w/'merged-control.ofd')
 # Malformed hidden or automatic actions remain rejected even with consent.
 for name,mutation in [('target',lambda action:action.find(N+'Goto/'+N+'Dest').set('PageID','999999')),('event',lambda action:action.set('Event','PO')),('external',lambda action:E.SubElement(action,N+'URI').__setattr__('text','https://invalid.example/never-accessed'))]:
  path=w/f'bad-{name}.ofd'
  with zipfile.ZipFile(assets/'source.ofd')as inp,zipfile.ZipFile(path,'w',zipfile.ZIP_DEFLATED)as out:
   changed=False
   for part in inp.namelist():
    data=inp.read(part)
    if part.endswith('.xml')and not changed:
     xml=E.fromstring(data);action=xml.find('.//'+N+'Action')
     if action is not None and action.find(N+'Goto/'+N+'Dest')is not None:mutation(action);data=E.tostring(xml);changed=True
    out.writestr(part,data)
   assert changed
  target=w/f'bad-{name}.svg';run(['export-svg',path,1,2,target,'--omit-navigation','--omit-object-links'],1);assert not target.exists()
 r['passed']=all(x['differentChannels']==0 for x in r['pairs'])
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),svgPages=len(r['svgPages']),pdfPages=r['pdfPages'],pairs=r['pairs']),ensure_ascii=False));sys.exit(0 if r['passed']else 1)
