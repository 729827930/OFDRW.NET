from pathlib import Path
import json,subprocess,os,hashlib,re,zipfile,posixpath,xml.etree.ElementTree as ET
import numpy as np
from PIL import Image,ImageChops,ImageFilter,ImageStat
from pypdf import PdfReader,PdfWriter
from pypdf.generic import ContentStream,NumberObject
root=Path('/workspace/OFDRW.NET');work=root/'artifacts/local-increment-12/independent';cli=root/'artifacts/local-increment-12/packaged/published/Ofdrw.Cli';assets=root/'artifacts/local-increment-12/packaged/assets';old=root/'artifacts/samples';env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');ns={'o':'http://www.ofdspec.org/2016'};checks=[]
def run(cmd,expected=0):
 r=subprocess.run(list(map(str,cmd)),env=env,cwd=work,capture_output=True,text=True,timeout=90);checks.append({'command':list(map(str,cmd)),'exit':r.returncode,'expected':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and 'Unhandled exception' not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r

def metric(a,b,t=128):
 a=Image.open(a).convert('RGB');b=Image.open(b).convert('RGB');assert a.size==b.size;aa=np.asarray(a.convert('L'))<t;bb=np.asarray(b.convert('L'))<t;u=np.count_nonzero(aa|bb);i=np.count_nonzero(aa&bb);dilatea=np.asarray(a.convert('L').point(lambda v:255 if v<t else 0).filter(ImageFilter.MaxFilter(3)))>0;dilateb=np.asarray(b.convert('L').point(lambda v:255 if v<t else 0).filter(ImageFilter.MaxFilter(3)))>0;out=np.count_nonzero(aa&~dilateb)+np.count_nonzero(bb&~dilatea);return {'iou':i/u,'outsideOnePixelFraction':out/u,'mae':float(np.abs(np.asarray(a,dtype=float)-np.asarray(b,dtype=float)).mean()),'threshold':t,'passed':bool(i/u>=.95 and out/u<.005)}
def decode(path):
 pdf=PdfReader(path,strict=True);texts=[];allruns=[];forms=0
 for page in pdf.pages:
  maps={}
  for name,f in page['/Resources'].get('/Font',{}).items():
   m={}
   for block in re.findall(rb'beginbfchar(.*?)endbfchar',f.get_object()['/ToUnicode'].get_object().get_data(),re.S):
    for a,b in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):m[int(a,16)]=bytes.fromhex(b.decode()).decode('utf-16-be')
   maps[str(name)]=m
  font=None;mode=0;text=[];runs=[];shown=False
  for v,op in page.get_contents().operations:
   if op==b'Tf':font=str(v[0])
   elif op==b'Tr':mode=int(v[0])
   elif op in [b'Tj',b'TJ']:
    assert mode==3;shown=True;parts=v[0] if op==b'TJ' else [v[0]];s=''.join(maps[font][c] for p in parts if not isinstance(p,(int,float)) for c in (bytes(p) if isinstance(p,bytes) else p.original_bytes));text.append(s);runs.append({'font':font,'text':s})
   elif op==b'Do':assert not shown,'Visible Do follows logical text in queued PDF'
  for n,x in page['/Resources'].get('/XObject',{}).items():
   f=x.get_object()
   if f.get('/Subtype')=='/Form':
    forms+=1;assert not any(op in [b'BT',b'ET',b'Tj',b'TJ',b"'",b'"']for _,op in ContentStream(f,pdf).operations);assert b'/ActualText' not in f.get_data()
  texts.append(''.join(text));allruns.append(runs)
 return {'pages':len(pdf.pages),'logical':texts,'runs':allruns,'formsChecked':forms,'tagged':bool(pdf.trailer['/Root'].get('/StructTreeRoot')),'pypdf':[p.extract_text()for p in pdf.pages]}
def legacy(source,target):
 wr=PdfWriter(clone_from=str(source))
 for page in wr.pages:
  ops=ContentStream(page.get_contents(),wr).operations;out=[];i=0
  while i<len(ops):
   if i+3<len(ops) and ops[i][1]==b'q' and ops[i+1][1]==b'cm' and ops[i+2][1]==b'Do' and str(ops[i+2][0][0]).startswith('/Glyph') and ops[i+3][1]==b'Q':i+=4;continue
   v,op=ops[i];out.append(([NumberObject(0)]if op==b'Tr' and int(v[0])==3 else v,op));i+=1
  stream=ContentStream(None,wr);stream.operations=out;page.replace_contents(stream)
 wr.write(target)
def source_text(path):
 with zipfile.ZipFile(path)as z:
  root=ET.fromstring(z.read('OFD.xml'));out=[]
  for body in root.findall('o:DocBody',ns):
   loc=body.find('o:DocRoot',ns).text;doc=ET.fromstring(z.read(loc));base=posixpath.dirname(loc)
   for p in doc.findall('o:Pages/o:Page',ns):out.append(''.join(t.text or ''for t in ET.fromstring(z.read(posixpath.normpath(posixpath.join(base,p.attrib['BaseLoc'])))).findall('.//o:TextCode',ns)))
  return out
report={'sourceFrozenPublished':str(cli),'reports':{},'remainingLimitations':['No GUI drag/copy selection run; untagged PDF is not PDF/UA or screenreader acceptance.','Crop/clip/alpha0 content can remain extractable; viewport editing is not redaction.','Historical rich-wide Splash1x original threshold remains unchanged and must be reported separately.']}
try:
 report['oldEight']=[]
 for label,count in [('narrow',5),('wide',3)]:
  run([cli,'convert-pdf',old/'increment-09'/f'{label}.ofd',work/f'old-{label}.pdf']);size=Image.open(old/'increment-09'/f'{label}-1-freetype8x.png').size
  run(['/usr/bin/pdftocairo','-png','-scale-to-x',size[0],'-scale-to-y',size[1],work/f'old-{label}.pdf',work/f'old-{label}-cairo'])
  for i in range(1,count+1):
   ref=old/'increment-09'/f'{label}-{i}-freetype8x.png';m=metric(work/f'old-{label}-cairo-{i}.png',ref);assert m['passed'];report['oldEight'].append({'case':label,'page':i,'referenceSHA256':hashlib.sha256(ref.read_bytes()).hexdigest(),**m})
   out=work/f'old-{label}-{i}-native.png';run([cli,'render',old/'increment-09'/f'{label}.ofd',i,*size,out]);assert np.array_equal(np.asarray(Image.open(out)),np.asarray(Image.open(old/'increment-09'/f'{label}-{i}-native.png')))
 report['oldEightNativePixelsByteExact']=True
 run([cli,'render',old/'increment-10/native-text-clips.ofd',1,800,600,work/'optimized-mask.png']);assert np.array_equal(np.asarray(Image.open(work/'optimized-mask.png')),np.asarray(Image.open(old/'increment-11/optimized-mask.png')));report['optimized800MaskPixelsExact']=True
 expected=json.loads((work/'expected-text.json').read_text());report['selection']=[]
 for label,source,expect in [('selection',work/'selection.ofd',expected),('multi',work/'multi.ofd',expected*2),('rich-wide',old/'increment-11/rich-wide.ofd',None),('shards',None,[''.join(chr(0x3400+i)for i in range(260))])]:
  path=work/f'{label}.pdf'
  if source and not path.exists():run([cli,'convert-pdf',source,path])
  if not source:path=assets/'font-shards.pdf'
  result=decode(path)
  if expect is None:expect=source_text(source)
  assert result['logical']==expect,(label,'Logical mismatch');result['case']=label
  if label=='rich-wide':
   previous=old/'increment-11/rich-wide.pdf';equiv=work/'rich-wide-legacy-d0.pdf';legacy(previous,equiv);result['pypdfMatchesHistoricalLegacyExactly']=result['pypdf']==[p.extract_text()for p in PdfReader(equiv).pages];assert result['pypdfMatchesHistoricalLegacyExactly']
   result['pixelControls']={}
   for tool in ['pdftocairo','pdftoppm']:
    for v,p in [('current',path),('old',previous)]:run(['/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-png','-scale-to-x',960,'-scale-to-y',800,p,work/f'rich-wide-{tool}-{v}'])
    assert np.array_equal(np.asarray(Image.open(work/f'rich-wide-{tool}-current.png')),np.asarray(Image.open(work/f'rich-wide-{tool}-old.png')));result['pixelControls'][tool]='Current queue vs old interleaved PDF exact RGB'
   result['PopplerRawExactHistorical']=True
   for mode,flags in [('raw',['-raw']),('layout',['-layout']),('bbox',['-bbox-layout'])]:
    for v,p in [('current',path),('old',previous)]:run(['/usr/bin/pdftotext',*flags,p,work/f'rich-wide-{v}-{mode}.txt'])
    equal=(work/f'rich-wide-current-{mode}.txt').read_bytes()==(work/f'rich-wide-old-{mode}.txt').read_bytes();result['Poppler'+mode+'ExactHistorical']=equal;assert equal
   # Preserve exact original failed rendering and reference dimensions, not the960x800 control.
   original=Image.open(old/'increment-11/rich-wide-freetype8x.png');run(['/usr/bin/pdftoppm','-f',1,'-l',1,'-singlefile','-png','-scale-to-x',original.width,'-scale-to-y',original.height,path,work/'rich-wide-original-splash'])
   result['originalSplashDiagnostic']=metric(work/'rich-wide-original-splash.png',old/'increment-11/rich-wide-freetype8x.png');assert not result['originalSplashDiagnostic']['passed']
  report['selection'].append(result)
 report['editorCLI']=[]
 plan={'modificationDate':'2026-10-27','operations':[{'action':'remove','pages':[2]},{'action':'move','page':3,'to':1},{'action':'duplicate','page':2,'before':4},{'action':'insert','source':2,'pages':[2,1],'before':3},{'action':'crop','page':2,'box':[30,40,40,30]}],'metadata':{'title':'Owned edited','author':'Reviewer'}}
 (work/'plan.json').write_text(json.dumps(plan));run([cli,'edit-ofd',work/'plan.json',work/'cli-edited.ofd',work/'source-a.ofd',work/'source-b.ofd']);assert source_text(work/'cli-edited.ofd')==['A4','A1','B2','B1','A3','A1'];report['editorCLI'].append('Real six-page mixed-source edit exact order')
 bad=[{'operations':[{'action':'remove','pages':[1,1]}]},{'operations':[{'action':'remove','pages':[1,2,3,4]}]},{'operations':[{'action':'move','page':0,'to':1}]},{'operations':[{'action':'move','page':1,'to':5}]},{'operations':[{'action':'reorder','pages':[1,2,3,3]}]},{'operations':[{'action':'insert','source':0,'before':1}]},{'operations':[{'action':'crop','page':1,'box':[0,0,10,10]}]},{'operations':[{'action':'crop','page':1,'box':[20,30,0,10]}]},{'operations':[{'action':'rotate','page':1,'angle':90}]},{'operations':[{'action':'move','page':1,'to':2,'unknown':1}]},{'operations':[[]]},{'operations':[{'action':1}]},{'operations':[],'metadata':{'unknown':'x'}},{'operations':[],'modificationDate':'2026-2-1'},{'operations':[],'document':0}]
 for i,data in enumerate(bad):
  (work/'bad.json').write_text(json.dumps(data));out=work/f'bad-{i}.ofd';run([cli,'edit-ofd',work/'bad.json',out,work/'source-a.ofd'],1);assert not out.exists();report['editorCLI'].append('Rejected malformed/unsupported'+str(i))
 (work/'bad.json').write_text('{"operations":[],"operations":[]}');run([cli,'edit-ofd',work/'bad.json',work/'duplicate-property.ofd',work/'source-a.ofd'],1);assert not(work/'duplicate-property.ofd').exists()
 (work/'protected.ofd').write_bytes(b'protected');run([cli,'edit-ofd',work/'plan.json',work/'protected.ofd',work/'source-a.ofd',work/'source-b.ofd'],1);assert(work/'protected.ofd').read_bytes()==b'protected';report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:report['commands']=checks;(work/'checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'oldEight':len(report['oldEight']),'selectionCases':len(report['selection']),'commands':len(checks)}))
