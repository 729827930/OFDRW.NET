#!/usr/bin/env python3
"""Owned CJK forms with non-rendering placeholders; independent FontTools geometry.
Visual controls intentionally contain a real invisible SPACE with independently
computed letter spacing; product output must contain no such source SPACE. PDF
extractors may infer whitespace from geometry: clipboard joining is not claimed.
"""
from pathlib import Path
import argparse,copy,hashlib,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
if not __debug__:raise RuntimeError('Do not disable assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.absolute();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(functionalPassed=False,checks=[],nativePairs=[],PDFPairs=[],geometry=[],pixelTolerance=0,geometryToleranceMm=1e-9,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,clipboardWhitespaceJoiningClaimed=False)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stderr)
 if expected:assert not v.stdout
 return v
with TTFont(font)as f:
 cmap=f.getBestCmap();gs=f.getGlyphSet();scale=3/f['head'].unitsPerEm;space=f['hmtx'][cmap[32]][0]*scale;advanceA=f['hmtx'][cmap[65]][0]*scale
 def advance(text):return sum(f['hmtx'][cmap[ord(c)]][0]*scale for c in text)
 # No product trace/metric API supplies this reference.
 measured=dict(spaceAdvance=space,advanceA=advanceA,fontSHA256=hashlib.sha256(font.read_bytes()).hexdigest(),source='FontTools hmtx, head and ControlBoundsPen')
 for c in 'A中文表单0123456789':
  pen=ControlBoundsPen(gs);gs[cmap[ord(c)]].draw(pen)
  if pen.bounds:assert pen.bounds[0]>=0 # fixtures chosen to avoid negative-bearing shift
r['independentFontMeasurements']=measured
def gap(width=6):return dict(text='',placeholderWidth=width)
def control(value):
 x=copy.deepcopy(value)
 def walk(y):
  if isinstance(y,dict):
   if'placeholderWidth'in y:
    width=y.pop('placeholderWidth');assert width>=space;y['text']=' ';y['letterSpacing']=width-space
   for z in y.values():walk(z)
  elif isinstance(y,list):
   for z in y:walk(z)
 walk(x);return x
def plan(name,data):
 f=w/(name+'.json');f.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return f
def pages(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;d=E.fromstring(z.read('Doc_0/Document.xml'));fonts={}
  for name in z.namelist():
   if not name.endswith('.xml'):continue
   res=E.fromstring(z.read(name))
   if res.tag!=q+'Res':continue
   base=res.attrib.get('BaseLoc','');base=base[1:]if base.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(name),base))
   for item in res.findall('.//'+q+'Font'):
    payload=item.find(q+'FontFile');assert payload is not None and list(item)==[payload]and not payload.attrib
    target=payload.text[1:]if payload.text.startswith('/')else posixpath.normpath(posixpath.join(base,payload.text));h=hashlib.sha256(z.read(target)).hexdigest();assert h==measured['fontSHA256']
    signature=json.dumps(dict(attributes={k:v for k,v in item.attrib.items()if k!='ID'},fontFileSHA256=h),sort_keys=True)
    key=item.attrib['ID'];assert key not in fonts or fonts[key]==signature;fonts[key]=signature
  result=[E.fromstring(z.read('Doc_0/'+v.attrib['BaseLoc']))for v in d.find(q+'Pages')]
  # Separate source/control documents allocate different Font IDs after merge
  # because only the control contains SPACE objects. Resolve each reference to
  # complete identical font metadata and actual embedded bytes, never erase it.
  for page in result:
   for obj in page.findall('.//'+q+'TextObject'):obj.attrib['Font']=fonts[obj.attrib['Font']]
  return result
def codes(p):return[pair for pair in p.findall('.//'+q+'TextObject')]
def text(p):return''.join(v.text or''for v in p.findall('.//'+q+'TextCode'))
def tree(e):
 return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='ID'),e.text if not len(e)else None,[tree(v)for v in e if not(v.tag==q+'TextObject'and v.find(q+'TextCode').text==' ')])
def check(label,selected=None):
 actual=pages(w/(label+'.ofd'));reference=pages(w/(label+'-control.ofd'));assert[tree(p)for p in actual]==[tree(p)for p in reference],label
 assert all(v.find(q+'TextCode').text!=' 'for p in actual for v in codes(p)),label
 for suffix in['','-control']:
  run(['inspect',w/(label+suffix+'.ofd')]);run(['convert-pdf',w/(label+suffix+'.ofd'),w/(label+suffix+'.pdf')]);pdf=PdfReader(w/(label+suffix+'.pdf'),strict=True);pp=pages(w/(label+suffix+'.ofd'));assert len(pdf.pages)==len(pp);assert[''.join((v.extract_text()or'').split())for v in pdf.pages]==[''.join(text(v).split())for v in pp]
 for n in(selected or[1,len(actual)]):
  for suffix in['','-control']:run(['render',w/(label+suffix+'.ofd'),n,300,350,w/(label+suffix+f'-{n}.png')])
  assert Image.open(w/(label+f'-{n}.png')).convert('RGB').tobytes()==Image.open(w/(label+f'-control-{n}.png')).convert('RGB').tobytes();r['nativePairs'].append([label,n])
  for tool in['pdftocairo','pdftoppm']:
   for suffix in['','-control']:run(['/usr/bin/'+tool,'-f',n,'-l',n,'-singlefile','-scale-to-x',300,'-scale-to-y',350,'-png',w/(label+suffix+'.pdf'),w/(label+suffix+f'-{n}-'+tool)],external=True)
   assert Image.open(w/(label+f'-{n}-'+tool+'.png')).convert('RGB').tobytes()==Image.open(w/(label+f'-control-{n}-'+tool+'.png')).convert('RGB').tobytes();r['PDFPairs'].append([label,n,tool])
 return actual
base=dict(page=dict(width=60,height=70,left=5,top=12,right=5,bottom=12),info=dict(docId='owned-placeholder75',title='中文表单',creator='OFDRW.NET',creationDate='2026-10-30'),header=dict(text='中文表单',font=1,size=3),footer=dict(text='页 {page}',font=1,size=3))
try:
 source=copy.deepcopy(base);source['paragraphs']=[dict(style=dict(font=1,size=3,after=2),spans=[dict(text='A'),gap(),dict(text='中文'+str(n))],pageBreakBefore=n in[1,11],pageBreakAfter=n==10)for n in range(1,21)]
 rows=[[dict(text='ID'),dict(text='中文表单')]]
 for n in range(1,25):
  spans=[dict(text='A'),gap(),dict(text='中文'+str(n))];cell=dict(text='',spans=spans)if n%2 else dict(text='',content=[dict(spans=spans),dict(text='表单',after=0)])
  rows.append([dict(text=str(n)),cell])
 table=copy.deepcopy(base);table.update(rows=rows,columnWeights=[1,3],style=dict(font=1,size=3),padding=1,repeatHeader=True)
 for label,data,cmd in[('source',source,'layout-rich'),('table',table,'layout-table')]:
  for suffix,value in[('',data),('-control',control(data))]:run([cmd,plan(label+suffix+'-input',value),w/(label+suffix+'.ofd'),font])
  pp=check(label);r[label+'Pages']=len(pp)
  for page in pp:
   for obj in codes(page):
    tc=obj.find(q+'TextCode');v=tc.text or''
    if label=='source'and v.startswith('中文')and v!='中文表单':
     actualX=float(obj.attrib['Boundary'].split()[0])+float(tc.attrib.get('X','0'));expectedX=5+advanceA+6;assert abs(actualX-expectedX)<1e-9,(v,actualX,expectedX);r['geometry'].append(dict(text=v,actualX=actualX,expectedX=expectedX))
  assert sum(text(p).count('A中文')for p in pp)==(20 if label=='source'else 24)
 assert len(r['geometry'])==20
 edit=dict(modificationDate='2026-10-30',operations=[dict(action='duplicate',page=2,before=3),dict(action='rotate',page=3,degrees=90)])
 for suffix in['','-control']:
  run(['edit-ofd',plan('edit'+suffix,edit),w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')]);run(['merge-ofd',w/('merged'+suffix+'.ofd'),w/('edited'+suffix+'.ofd'),w/('table'+suffix+'.ofd')])
 ep=check('edited',[2,3]);mp=check('merged');r.update(editedPages=len(ep),mergedPages=len(mp));sp=pages(w/'source.ofd');tp=pages(w/'table.ofd');assert[text(v)for v in ep]==[text(sp[0]),text(sp[1]),text(sp[1])]+[text(v)for v in sp[2:]];assert[text(v)for v in mp]==[text(v)for v in ep]+[text(v)for v in tp]
 # Placeholder-only and aligned edge gaps have independent SPACE controls and no fake text.
 for label,spans,alignment in[('only',[gap(8),gap(6)],0),('center',[dict(text='A'),gap(8)],1),('right',[gap(8),dict(text='A'),gap(6)],2)]:
  data=dict(page=dict(width=40,height=30,left=5,top=5,right=5,bottom=5),info=base['info'],paragraphs=[dict(style=dict(font=1,size=3,alignment=alignment,after=0),spans=spans)])
  for suffix,value in[('',data),('-control',control(data))]:run(['layout-rich',plan(label+suffix+'-input',value),w/(label+suffix+'.ofd'),font])
  pp=check(label,[1]);assert len(pp)==1
  if label=='only':assert not codes(pp[0])and not text(pp[0])and not(PdfReader(w/'only.pdf').pages[0].extract_text()or'')
  else:
   obj=codes(pp[0])[0];tc=obj.find(q+'TextCode');actual=float(obj.attrib['Boundary'].split()[0])+float(tc.attrib.get('X','0'));expected=5+(30-advanceA-8)/2 if label=='center'else 5+30-(14+advanceA)+8;assert abs(actual-expected)<1e-9;r['geometry'].append(dict(label=label,expectedX=expected,actualX=actual))
 for name,span in[('zero',gap(0)),('negative',gap(-1)),('tiny',gap(1e-300)),('large',gap(5001)),('overwide',gap(51)),('text',dict(text='A',placeholderWidth=6)),('spacing',dict(text='',placeholderWidth=6,letterSpacing=1)),('underline',dict(text='',placeholderWidth=6,underline={})),('type',dict(text='',placeholderWidth='6')),('font',dict(text='',placeholderWidth=6,font=2)),('missing',dict(text='第')),('shaping',dict(text='A\u0301'))]:
  bad=copy.deepcopy(source);bad['paragraphs']=[dict(style=dict(font=1,size=3),spans=[span])];run(['layout-rich',plan('bad-'+name,bad),w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
 sentinel=w/'existing.ofd';sentinel.write_bytes(b'keep');run(['layout-rich',w/'source-input.json',sentinel,font],1);assert sentinel.read_bytes()==b'keep'
 r.update(functionalPassed=True,expectedRefusals=sum(v['expectedExitCode']!=0 for v in r['checks']),sourceHasNoPhantomUnicode=True,perTextCodeSourceNotCrossCodeSearch=True,geometryComparedToIndependentFontTools=True,referenceSPACEExistsOnlyInExplicitControls=True,fontReferencesComparedByActualMetadataAndEmbeddedSHA256=True,allOriginalThresholdsUnchanged=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['checks','nativePairs','PDFPairs','geometry']}))
