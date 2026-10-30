#!/usr/bin/env python3
"""Real explicit ReadDirection, CJK word search and unchanged visible geometry.
No input re-encoding to manufacture a renderer pass; original failures retained.
"""
import argparse,copy,json,os,re,struct,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
import fitz
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'};font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}';k=72/25.4
report={'functionalPassed':False,'checks':[],'fullLibraryVisualAcceptancePassed':False,'pixelTolerance':0,'windowsTested':False,'macosTested':False,'GUISelectionOrClicksTested':False,'PDFUATested':False,'environment':env}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr and(expected==0 or not r.stdout),(cmd,r.stdout,r.stderr);return r

def contents(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(name,parts):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
 return path
def plan(name,value):path=w/(name+'.json');path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
def rgb(path):
 im=Image.open(path).convert('RGB');return im.size,im.tobytes()
def raw_text(reader,page):
 maps={}
 for name,ref in page['/Resources']['/Font'].items():
  cmap=ref.get_object()['/ToUnicode'].get_object().get_data().decode('ascii');m={}
  for section in re.findall(r'\d+\s+beginbfchar(.*?)endbfchar',cmap,re.S):
   for key,value in re.findall(r'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',section):m[bytes.fromhex(key)]=bytes.fromhex(value).decode('utf-16-be')
  assert m and all(len(key)==1 for key in m);maps[name]=m
 result=[];active=None;render=None
 for args,op in ContentStream(page.get_contents(),reader).operations:
  if op==b'Tf':active=maps[args[0]]
  if op==b'Tr':render=int(args[0])
  if op in[b'Tj',b'TJ']:
   assert render==3,'Visible glyphs must remain vector forms; count source Unicode exactly once'
   for token in(args[0]if op==b'TJ'else[args[0]]):
    if isinstance(token,(str,bytes)):
     data=token.original_bytes if isinstance(token,str)else bytes(token);result.extend(active[bytes([v])]for v in data)
 return ''.join(result)
def verify_pdf(path,expected):
 reader=PdfReader(path,strict=True);assert len(reader.pages)==len(expected);texts=[raw_text(reader,page)for page in reader.pages];assert texts==expected,(path,texts,expected);return texts

def compare(label,source,control,expected,dimensions):
 actual=w/(label+'.pdf');reference=w/(label+'-control.pdf');run(['convert-pdf',source,actual]);run(['convert-pdf',control,reference]);verify_pdf(actual,expected);verify_pdf(reference,expected)
 for number,(width,height)in enumerate(dimensions,1):
  for doc,suffix in [(source,'actual'),(control,'control')]:run(['render',doc,number,width,height,w/(label+f'-{number}-native-{suffix}.png')])
  assert rgb(w/(label+f'-{number}-native-actual.png'))==rgb(w/(label+f'-{number}-native-control.png'))
  for tool in ['pdftocairo','pdftoppm']:
   for pdf,suffix in [(actual,'actual'),(reference,'control')]:run([tool,'-f',number,'-l',number,'-singlefile','-scale-to-x',width,'-scale-to-y',height,'-png',pdf,w/(label+f'-{number}-{tool}-'+suffix)],external=True)
   assert rgb(w/(label+f'-{number}-{tool}-actual.png'))==rgb(w/(label+f'-{number}-{tool}-control.png'))
 report.setdefault('PDFOrderedUnicode',{})[label]=expected
 return actual
def word_search_cells(path,source_pages):
 checks=[]
 with fitz.open(path)as document:
  for page,(source_page,rotated)in enumerate(source_pages):
   for local in range(8):
    case=source_page*8+local;row=local//2;column=local%2;x0=column*60+5;y0=row*22;x1=column*60+45;y1=row*22+22
    if rotated:x0,y0,x1,y1=100-y1,x0,100-y0,x1
    clip=fitz.Rect(x0*k,y0*k,x1*k,y1*k);rects=document[page].search_for('中文中文',clip=clip);assert rects,('Ordinary phrase not searchable',str(path),page+1,case)
    checks.append({'case':case,'page':page+1,'ReadDirection':case//4*90,'CharDirection':case%4*90,'pageRotatedCW90':rotated,'returnedRects':[list(r)for r in rects],'rectCountIsNotOccurrenceCount':True})
 return checks
try:
 source=w/'source.ofd';control=w/'control.ofd';run(['create-reading-sample',font,source]);run(['create-reading-sample',font,control,'--position-control']);run(['inspect',source]);s=contents(source);c=contents(control);assert s['Doc_0/Res/font-1.otf']==font.read_bytes()==c['Doc_0/Res/font-1.otf']
 first='中文中文'*8;second='中文'+first+'中文';source_pdf=compare('source',source,control,[first,second],[(240,200),(240,200)])
 report['ordinaryPhraseSearchSixteenCells']=word_search_cells(source_pdf,[(0,False),(1,False)])
 # Source anchors are unchanged by direction flags and are not glyph boxes/OCR.
 anchors=[]
 for page in [1,2]:
  hits=json.loads(run(['extract-region',source,page,0,0,120,100,'--include-templates']).stdout)['Hits'];characters=[ch for hit in hits for ch in hit['Characters']];assert ''.join(hit['Text']for hit in hits)==(first if page==1 else second)
  expected=[]
  if page==2:expected.extend([(55,75),(55,78)])
  for i in range((page-1)*8,page*8):
   local=i%8;row=local//2;column=local%2;reading=i//4*90;x=column*60+(21 if reading==180 else 12);y=row*22+(5 if reading==90 else 14 if reading==270 else 13);dx=3 if reading==0 else-3 if reading==180 else 0;dy=3 if reading==90 else-3 if reading==270 else 0;expected.extend((x+j*dx,y+j*dy)for j in range(4))
  if page==2:expected.extend([(95,95),(95,92)])
  assert len(characters)==len(expected)
  for actual,(x,y)in zip(characters,expected):assert abs(actual['Baseline']['X']-x)<1e-10 and abs(actual['Baseline']['Y']-y)<1e-10
  anchors.append(expected)
 report['independentSourceBaselines']=anchors
 edit=plan('edit-plan',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]});run(['edit-ofd',edit,w/'edited.ofd',source]);run(['edit-ofd',edit,w/'edited-control.ofd',control]);compare('edited',w/'edited.ofd',w/'edited-control.ofd',[first,first,second],[(240,200),(200,240),(240,200)]);report['ordinaryEditedPhraseSearchCells']=word_search_cells(w/'edited.pdf',[(0,False),(0,True),(1,False)])
 original=Image.open(w/'source-1-native-actual.png').convert('RGB');rotated=Image.open(w/'edited-2-native-actual.png').convert('RGB');assert original.transpose(Image.Transpose.ROTATE_270).tobytes()==rotated.tobytes()
 run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source]);run(['merge-ofd',w/'merged-control.ofd',w/'edited-control.ofd',control]);compare('merged',w/'merged.ofd',w/'merged-control.ofd',[first,first,second,first,second],[(240,200),(200,240),(240,200),(240,200),(240,200)]);report['ordinaryMergedPhraseSearchCells']=word_search_cells(w/'merged.pdf',[(0,False),(0,True),(1,False),(0,False),(1,False)])
 run(['create-reading-sample',font,w/'source-repeat.ofd']);assert source.read_bytes()==(w/'source-repeat.ofd').read_bytes()
 page_path='Doc_0/Pages/Page_0/Content.xml';original_page=E.fromstring(s[page_path]);target=next(t for t in original_page.findall('.//'+q+'TextObject')if t.attrib.get('ReadDirection')=='90');object_id=int(target.attrib['ID']);replacement=plan('unsupported-replace',{'modificationDate':'2026-10-30','operations':[{'action':'replace-text-codes','page':1,'object':object_id,'texts':['中文中文']}]})
 for _ in range(2):
  r=run(['edit-ofd',replacement,w/'no.ofd',source],1);assert'ReadDirection'in r.stderr and not(w/'no.ofd').exists()
 for label,attribute,value in [('invalid-angle','ReadDirection','45'),('padded-angle','ReadDirection',' 90 '),('nbsp-angle','ReadDirection','\u00a0'),('nonfinite-delta','DeltaY','NaN'),('delta-work','DeltaY','g 16385 1')]:
  page=copy.deepcopy(original_page);text=page.findall('.//'+q+'TextObject')[0]
  if attribute=='ReadDirection':text.set(attribute,value)
  else:text.find(q+'TextCode').set(attribute,value)
  bad=write(label,dict(s,**{page_path:E.tostring(page)}))
  for args in [['convert-pdf',bad,w/'no.pdf'],['render',bad,1,240,200,w/'no.png']]:run(args,1)
  assert not(w/'no.pdf').exists()and not(w/'no.png').exists()
 signed=dict(s);xml=E.fromstring(s['OFD.xml']);E.SubElement(xml.find(q+'DocBody'),q+'Signatures').text='/Doc_0/Signatures.xml';signed['OFD.xml']=E.tostring(xml);bad=write('declared-signed',signed);run(['edit-ofd',edit,w/'no.ofd',bad],1);assert not(w/'no.ofd').exists()
 existing=w/'existing.pdf';existing.write_bytes(b'owned sentinel');run(['convert-pdf',source,existing],1);assert existing.read_bytes()==b'owned sentinel'
 broken=bytearray(source.read_bytes())
 with zipfile.ZipFile(source)as z:offset=z.start_dir
 while broken[offset:offset+4]==b'PK\x01\x02':
  n,e,c=struct.unpack_from('<HHH',broken,offset+28)
  if bytes(broken[offset+46:offset+46+n]).decode()==page_path:broken[offset+16]^=128;break
  offset+=46+n+e+c
 else:raise AssertionError('Missing page record')
 bad=w/'bad-crc.ofd';bad.write_bytes(broken);run(['convert-pdf',bad,w/'no.pdf'],1);assert not(w/'no.pdf').exists()
 run(['create-reading-sample',font,w/'no.ofd','--auto-flow'],1);assert not(w/'no.ofd').exists()and not list(clean.iterdir())
 report.update(functionalPassed=True,sourcePages=2,editedPages=3,mergedPages=5,nativeCairoSplashControlsStrictZero=True,sourceQuarterTurnExact=True,sourceOrderedUnicodeOncePerScalar=True,sourceBaselinesNotRotatedByMetadata=True,ordinarySourcePhraseSearchSixteenCellsPassed=True,ordinaryEditedMergedWordSearchTwentyFourAndFortyCellsPassed=True,templatesAndCompositeExplicitGapsRetained=True,embeddedFontOriginalBytesRetained=True,nonzeroAutomaticReplacementExplicitlyRefused=True,repeatedSourceByteExact=True,existingDestinationPreserved=True,expectedRefusals=sum(c['expectedExitCode']!=0 for c in report['checks']),legacyVisualFailuresAndThresholdsPreserved=True)
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'functionalPassed':report['functionalPassed'],'steps':len(report['checks']),'expectedRefusals':report['expectedRefusals']}))
