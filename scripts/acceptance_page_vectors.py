#!/usr/bin/env python3
"""Owned PageRes fixture scope audit and actual CLI equivalence; not a general OFD validator."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,hashlib,io,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','control','work-dir']:p.add_argument('--'+n,required=True,type=Path)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir()
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));q='{http://www.ofdspec.org/2016}'
r=dict(functionalPassed=False,scopeEquivalencePassed=False,calls=[],pairs=[],independentScope=[],fullLibraryVisualAcceptancePassed=False,oldVisualFailuresInherited=True,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
def part(base,relative):
 assert '\\'not in relative and ':'not in relative
 v=posixpath.normpath(posixpath.join(posixpath.dirname(base),relative)if not relative.startswith('/')else relative[1:]);assert v!='..'and not v.startswith('../')and not v.startswith('/');return v

def audit(path,scoped):
 with zipfile.ZipFile(path)as z:
  docpath=E.fromstring(z.read('OFD.xml')).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));common=doc.find(q+'CommonData');loaded={};definitions={};visits=0
  def xml(p):return E.fromstring(z.read(p))
  def ids(p,x):
   if p in definitions:return
   values=[v.attrib['ID']for v in x.iter()if'ID'in v.attrib];assert len(values)==len(set(values));definitions[p]=values
  ids(docpath,doc)
  def resources(paths):
   result={}
   for name in paths:
    if name not in loaded:
     root=xml(name);ids(name,root);base=part(name,root.attrib.get('BaseLoc','.')+'/placeholder');rows={}
     for group in root:
      for value in group:
       key=value.attrib['ID'];assert key not in rows;rows[key]=(value,name,base)
     loaded[name]=rows
    result.update(loaded[name])
   return result
  basis=resources([part(docpath,v.text)for v in common if v.tag in[q+'PublicRes',q+'DocumentRes']]);pages=[part(docpath,v.attrib['BaseLoc'])for v in doc.find(q+'Pages')];templates=[part(docpath,t.attrib['BaseLoc'])for t in common.findall(q+'TemplatePage')];scopes=[]
  for name in pages+templates:
   root=xml(name);ids(name,root);local=resources([part(name,n.text)for n in root.findall(q+'PageRes')]);assert not set(local).intersection(basis);scope=basis|local
   if scoped:assert len(local)==5 and sum(v[0].tag==q+'CompositeGraphicUnit'for v in local.values())==2
   def check(target,kind,active=()):
    nonlocal visits
    visits+=1;assert visits<5000 and len(active)<9
    value,origin,base=scope[target];assert value.tag==q+kind
    if kind=='CompositeGraphicUnit':
     assert target not in active
     # Both fixture vectors are local together; their declared dependency view
     # is page+document. The document control has only its document view.
     declaration=scope if target in local else basis
     for e in value.iter():
      for attr,dep in [('Font','Font'),('DrawParam','DrawParam'),('ColorSpace','ColorSpace')]:
       if attr in e.attrib:assert e.attrib[attr]in declaration;check(e.attrib[attr],dep,active+(target,))
      if'ResourceID'in e.attrib:
       kind='CompositeGraphicUnit'if e.tag==q+'CompositeObject'else'MultiMedia';assert e.attrib['ResourceID']in declaration;check(e.attrib['ResourceID'],kind,active+(target,))
    elif kind=='DrawParam'and'Relative'in value.attrib:check(value.attrib['Relative'],'DrawParam',active)
    elif kind=='Font':
     name=part(base,value.find(q+'FontFile').text)
     with TTFont(io.BytesIO(z.read(name)))as font:assert all(ord(c)in font.getBestCmap()for c in'中文测试')
    elif kind=='MultiMedia':
     name=part(base,value.find(q+'MediaFile').text)
     with Image.open(io.BytesIO(z.read(name)))as im:assert im.size==(2,1)and list(im.convert('RGB').getdata())==[(240,60,30),(30,130,210)]
   for ob in root.iter(q+'CompositeObject'):check(ob.attrib['ResourceID'],'CompositeGraphicUnit')
   scopes.append(dict(path=name,localResources=len(local),visibleResources=len(scope)))
  allids=[i for values in definitions.values()for i in values];assert len(allids)==len(set(allids))
  assert len(pages)==2 and len(templates)==1
  return dict(sha256=hashlib.sha256(path.read_bytes()).hexdigest(),physicalDefinitionParts=len(definitions),uniqueIds=len(allids),scopes=scopes,dependencyVisits=visits,embeddedFontAndImageChecked=True)
def pixels(a,b,label):
 with Image.open(a)as x,Image.open(b)as y:
  assert x.size==y.size;aa=x.convert('RGB').tobytes();bb=y.convert('RGB').tobytes();ds=[abs(v-u)for v,u in zip(aa,bb)];row=dict(label=label,dimensions=x.size,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=aa==bb);r['pairs'].append(row);assert row['passed'],row
try:
 r['independentScope']=[audit(a.source.resolve(),True),audit(a.control.resolve(),False)]
 for label,source in [('source',a.source.resolve()),('control',a.control.resolve())]:
  run(['convert-pdf',source,w/(label+'.pdf')]);pdf=PdfReader(w/(label+'.pdf'),strict=True);assert len(pdf.pages)==2
  for page in pdf.pages:assert''.join(page.extract_text().split())=='中文测试中文测试'
  run(['render',source,1,200,160,w/(label+'.png')])
  for page in[1,2]:run(['export-svg',source,page,2,w/f'{label}-{page}.svg'])
 pixels(w/'source.png',w/'control.png','native-source-control')
 with Image.open(w/'source.png')as im:assert im.convert('RGB').getpixel((20,18))==(30,150,90)and im.convert('RGB').getpixel((120,18))==(30,150,90)
 r['svgByteEqual']=[(w/f'source-{i}.svg').read_bytes()==(w/f'control-{i}.svg').read_bytes()for i in[1,2]];assert all(r['svgByteEqual'])
 r['pdfByteEqual']=(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes()
 for label in['source','control']:
  cmd=['pdftocairo','-png','-singlefile','-f','1','-l','1','-scale-to-x','200','-scale-to-y','160',str(w/(label+'.pdf')),str(w/(label+'-cairo'))];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
 pixels(w/'source-cairo.png',w/'control-cairo.png','Cairo-source-control')
 with Image.open(w/'source-cairo.png')as im:assert im.convert('RGB').getpixel((20,18))==(30,150,90)
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=3,degrees=90)])))
 run(['edit-ofd',plan,w/'edited.ofd',a.source.resolve()]);run(['merge-ofd',w/'merged.ofd',a.source.resolve(),w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf',strict=True);assert len(merged.pages)==5
 for page in merged.pages:assert''.join(page.extract_text().split())=='中文测试中文测试'
 run(['export-svg',w/'merged.ofd',5,2,w/'merged.svg'])
 with zipfile.ZipFile(a.source)as z,zipfile.ZipFile(w/'invalid.ofd','x',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   raw=z.read(name)
   if name=='Doc_0/Pages/Page_1/Content.xml':
    root=E.fromstring(raw)
    for v in root.findall(q+'PageRes'):root.remove(v)
    raw=E.tostring(root,encoding='utf-8')
   out.writestr(name,raw)
 run(['convert-pdf',w/'invalid.ofd',w/'refused.pdf'],1);assert not(w/'refused.pdf').exists()
 r['functionalPassed']=True;r['scopeEquivalencePassed']=True;r['pdfRendererCalls']=2;r['browserCalls']=0
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
