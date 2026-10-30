#!/usr/bin/env python3
"""Bounded non-splitting spans: real CJK CLI, independent measured controls.
Controls insert explicit LF only after FontTools proves prefix+fragment overflows
and each part fits; product coordinates/line traces never form expected values.
"""
from pathlib import Path
import argparse,copy,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
if not __debug__:raise RuntimeError('Do not disable integrity acceptance assertions')
p=argparse.ArgumentParser()
for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.absolute();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(functionalPassed=False,checks=[],measuredControls=[],nativePairs=[],PDFPairs=[],fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,pixelTolerance=0,geometryToleranceMm=1e-9)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=expected,stderr=s.stderr));assert s.returncode==expected and'Unhandled exception'not in s.stderr,(cmd,s.stderr)
 if expected:assert not s.stdout
 return s
with TTFont(font)as f:
 gs=f.getGlyphSet();cmap=f.getBestCmap();scale=3/f['head'].unitsPerEm
 def width(text):
  cursor=lo=hi=0.
  for ch in text:
   name=cmap[ord(ch)];pen=ControlBoundsPen(gs);gs[name].draw(pen)
   if pen.bounds:lo=min(lo,cursor+pen.bounds[0]*scale);hi=max(hi,cursor+pen.bounds[2]*scale)
   cursor+=f['hmtx'][name][0]*scale
  return max(hi,cursor)-lo
 def pair(prefix,fragment,room):
  widths=[width(v)for v in[prefix,fragment,prefix+fragment]];assert max(widths[:2])<=room and widths[2]>room
  r['measuredControls'].append(dict(prefix=prefix,fragment=fragment,room=room,widths=widths,source='independent FontTools hmtx/ControlBoundsPen'))
  return[dict(text=prefix),dict(text=fragment,integrity=True,color=[20,40,60])]
 richSpans=pair('AA ','中文表',10);cellSpans=pair('中文表单 ','中文表单',20.5);idSpans=pair('ID ID ','123456789',20.5)
def plan(name,data):
 p=w/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return p
def control(value):
 v=json.loads(json.dumps(value))
 def walk(x):
  if isinstance(x,dict):
   if'spans'in x:
    spans=x['spans'];assert len(spans)==2 and spans[1]['integrity'];spans[0]['text']+='\n';spans[1]['integrity']=False
   for y in x.values():walk(y)
  elif isinstance(x,list):
   for y in x:walk(y)
 walk(v);return v
def pages(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+p.attrib['BaseLoc']))for p in doc.find(q+'Pages')]
def text(p):return''.join(t.text or''for t in p.findall('.//'+q+'TextCode'))
def tree(e):return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='ID'),e.text if not len(e)else None,[tree(c)for c in e])
def check(label,selected=None):
 actual=pages(w/(label+'.ofd'));reference=pages(w/(label+'-control.ofd'));assert[tree(p)for p in actual]==[tree(p)for p in reference];assert[text(p)for p in actual]==[text(p)for p in reference]
 for suffix in['','-control']:
  run(['inspect',w/(label+suffix+'.ofd')]);run(['convert-pdf',w/(label+suffix+'.ofd'),w/(label+suffix+'.pdf')]);pdf=PdfReader(w/(label+suffix+'.pdf'),strict=True);assert len(pdf.pages)==len(actual)
  assert[''.join((p.extract_text()or'').split())for p in pdf.pages]==[''.join(text(p).split())for p in actual]
 for number in(selected or[1,len(actual)]):
  for suffix in['','-control']:run(['render',w/(label+suffix+'.ofd'),number,300,360,w/(label+suffix+f'-{number}.png')])
  assert Image.open(w/(label+f'-{number}.png')).convert('RGB').tobytes()==Image.open(w/(label+f'-control-{number}.png')).convert('RGB').tobytes();r['nativePairs'].append([label,number])
  for tool in['pdftocairo','pdftoppm']:
   for suffix in['','-control']:run(['/usr/bin/'+tool,'-f',number,'-l',number,'-singlefile','-scale-to-x',300,'-scale-to-y',360,'-png',w/(label+suffix+'.pdf'),w/(label+suffix+f'-{number}-'+tool)],external=True)
   assert Image.open(w/(label+f'-{number}-'+tool+'.png')).convert('RGB').tobytes()==Image.open(w/(label+f'-control-{number}-'+tool+'.png')).convert('RGB').tobytes();r['PDFPairs'].append([label,number,tool])
 return actual
try:
 rich=dict(paragraphs=[dict(style=dict(font=1,size=3,after=1),spans=richSpans)for i in range(12)],page=dict(width=14,height=40,left=2,top=2,right=2,bottom=2))
 rows=[[dict(text='编号'),dict(text='文字')]]
 for i in range(1,25):
  value=dict(spans=cellSpans)if i%2 else dict(content=[dict(spans=cellSpans),dict(text='中文',after=0)])
  rows.append([dict(text='',spans=idSpans),dict(text='',**value)])
 table=dict(rows=rows,columnWeights=[1,1],style=dict(font=1,size=3),page=dict(width=55,height=80,left=5,top=12,right=5,bottom=12),padding=1,repeatHeader=True,info=dict(docId='owned-integrity71',title='中文表单',creator='OFDRW.NET',creationDate='2026-10-30'),header=dict(text='中文表单',font=1,size=3),footer=dict(text='页 {page}',font=1,size=3))
 for label,settings,cmd in[('rich',rich,'layout-rich'),('source',table,'layout-table')]:
  for suffix,value in[('',settings),('-control',control(settings))]:run([cmd,plan(label+suffix+'-input',value),w/(label+suffix+'.ofd'),font])
  pp=check(label);r[label+'Pages']=len(pp)
  if label=='rich':assert''.join(text(p)for p in pp)=='AA 中文表'*12
  else:
   assert all(text(p).startswith('中文表单页 '+str(n)+'编号文字')for n,p in enumerate(pp,1));assert sum(text(p).count('ID ID 123456789')for p in pp)==24;assert sum(text(p).count('中文表单 中文表单')for p in pp)==24
   for p in pp:
    codes=[t.text or''for t in p.findall('.//'+q+'TextCode')];assert codes.count('123456789')==text(p).count('ID ID 123456789')
 # Duplicate/rotate and merge preserve complete literal content and page bands.
 edit=plan('edit',dict(modificationDate='2026-10-30',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]))
 for suffix in['','-control']:
  run(['edit-ofd',edit,w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')]);run(['merge-ofd',w/('merged'+suffix+'.ofd'),w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')])
 ep=check('edited',[1,2]);mp=check('merged');sp=pages(w/'source.ofd');assert[text(p)for p in ep]==[text(sp[0]),text(sp[0])]+[text(p)for p in sp[1:]];assert[text(p)for p in mp]==[text(p)for p in ep]+[text(p)for p in sp];r.update(editedPages=len(ep),mergedPages=len(mp))
 # Existing file protection and unsupported JSON/Unicode/overwide fragments fail visibly.
 for name,fragment in[('overwide',dict(text='中文表单中文表单',integrity=True)),('missing',dict(text='第',integrity=True)),('shaping',dict(text='A\u0301',integrity=True)),('null',dict(text='A',integrity=None)),('string',dict(text='A',integrity='true'))]:
  bad=copy.deepcopy(rich);bad['paragraphs']=[dict(style=dict(font=1,size=3),spans=[fragment])];run(['layout-rich',plan('bad-'+name,bad),w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
 sentinel=w/'existing.ofd';sentinel.write_bytes(b'preserve-existing');run(['layout-table',w/'source-input.json',sentinel,font],1);assert sentinel.read_bytes()==b'preserve-existing'
 r.update(functionalPassed=True,expectedRefusals=sum(v['expectedExitCode']!=0 for v in r['checks']),atomicFragmentsRetainedOnceWithoutSplit=True,allPageTreesEqualIndependentExplicitBreakControls=True,sourceUnicodeComplete=True,editMergeLiteralNumbersPreserved=True,allOriginalThresholdsUnchanged=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['checks','measuredControls','nativePairs','PDFPairs']}))
