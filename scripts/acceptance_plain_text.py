#!/usr/bin/env python3
"""Unicode text -> paginated OFD -> searchable PDF and literal source-code export."""
from pathlib import Path
import argparse,copy,hashlib,json,os,posixpath,re,subprocess,struct,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from PIL import Image,ImageDraw
from fontTools.pens.boundsPen import BoundsPen
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';font=r/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUITextSelectionTested=False)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1;assert not v.stdout
 return v

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def save(name,data):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b,compress_type=zipfile.ZIP_DEFLATED)
 return path

def pages(path,document=0):
 data=parts(path);body=E.fromstring(data['OFD.xml']).findall(q+'DocBody')[document];loc=body.find(q+'DocRoot').text.lstrip('/');doc=E.fromstring(data[loc]);result=[]
 for node in doc.find(q+'Pages'):
  page=E.fromstring(data[posixpath.normpath(posixpath.join(posixpath.dirname(loc),node.attrib['BaseLoc']))]);values=[]
  def visit(e):
   if e.tag==q+'TextObject':values.extend(c.text or''for c in e.findall(q+'TextCode'));return
   if e.tag in [q+'Page',q+'Content',q+'Layer',q+'PageBlock']:
    for child in e:visit(child)
  visit(page);result.append((page,values))
 return data,loc,result

def expected_text(path,indexes=None,document=0):
 pp=pages(path,document)[2];return ''.join(s+'\n'for i in (range(len(pp))if indexes is None else indexes)for s in pp[i][1]).encode()
def compact(s):return ''.join(s.split())
try:
 logical=[f'中文测试 ABC123 {i:03}'for i in range(24)]+['','中文测试'*18]
 text='\r\n'.join(logical)+'\r\n';le='中文\r测试\nABC\r\n';be='测试\n中文'
 for n,b in [('input.txt',b'\xef\xbb\xbf'+text.encode()),('le.txt',b'\xff\xfe'+le.encode('utf-16-le')),('be.txt',b'\xfe\xff'+be.encode('utf-16-be'))]:(w/n).write_bytes(b)
 summary=json.loads(run(['convert-text',font,w/'source.ofd',w/'input.txt',w/'le.txt',w/'be.txt','--page',90,65,'--size',3]).stdout);assert summary['Encodings']==['UTF8-BOM','UTF16LE-BOM','UTF16BE-BOM']and summary['LinesPerInput']==[26,3,2]
 data,docpath,pp=pages(w/'source.ofd');count=len(pp);assert count==summary['PageCount']and count>2;source_hash=hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest();literal=''.join(s for _,ss in pp for s in ss);assert literal==''.join(logical)+ '中文测试ABC测试中文'
 run(['convert-text',font,w/'repeat.ofd',w/'input.txt',w/'le.txt',w/'be.txt','--page',90,65,'--size',3]);assert(w/'repeat.ofd').read_bytes()==(w/'source.ofd').read_bytes()
 narrow=json.loads(run(['convert-text',font,w/'narrow.ofd',w/'input.txt',w/'le.txt',w/'be.txt','--page',80,60,'--size',3]).stdout);assert narrow['PageCount']>count and compact(''.join(s for _,ss in pages(w/'narrow.ofd')[2]for s in ss))==compact(literal)
 run(['export-text',w/'source.ofd',w/'all.txt']);assert(w/'all.txt').read_bytes()==expected_text(w/'source.ofd')
 run(['export-text',w/'source.ofd',w/'selected.txt','2,1,2']);assert(w/'selected.txt').read_bytes()==expected_text(w/'source.ofd',[1,0,1])
 run(['export-text',w/'source.ofd',w/'document1.txt','--document',1]);assert(w/'document1.txt').read_bytes()==(w/'all.txt').read_bytes()
 run(['convert-pdf',w/'source.ofd',w/'source.pdf']);pdf=PdfReader(w/'source.pdf');assert len(pdf.pages)==count and compact(''.join(page.extract_text()for page in pdf.pages))==compact(literal)
 tt=TTFont(font);cmap=tt.getBestCmap();metrics=tt['hmtx'].metrics;upem=tt['head'].unitsPerEm;checks=0
 for page,_ in pp:
  for obj in page.iter(q+'TextObject'):
   size=float(obj.attrib['Size'])
   for code in obj.findall(q+'TextCode'):
    value=code.text or'';tokens=code.attrib.get('DeltaX','').split();values=[];i=0
    while i<len(tokens):
     n=1
     if tokens[i]=='g':n=int(tokens[i+1]);i+=2
     values.extend([float(tokens[i])]*n);i+=1
    assert len(values)==max(0,len(value)-1)
    for char,delta in zip(value,values):assert abs(delta-metrics[cmap[ord(char)]][0]*size/upem)<1e-8;checks+=1
 baseline_pairs=0;first_boxes=[];glyphset=tt.getGlyphSet()
 for page_index,((xml,_),pdfpage)in enumerate(zip(pp,pdf.pages)):
  expected=[]
  for obj in xml.iter(q+'TextObject'):
   bx,by,bw,bh=map(float,obj.attrib['Boundary'].split());size=float(obj.attrib['Size'])
   for code in obj.findall(q+'TextCode'):
    text=code.text or''
    if not text:continue
    x=bx+float(code.attrib['X']);y=by+float(code.attrib['Y']);expected.append((text,x,y));cursor=x
    for char in text:
     name=cmap[ord(char)];pen=BoundsPen(glyphset);glyphset[name].draw(pen)
     if page_index==0 and pen.bounds:
      x0,y0,x1,y1=pen.bounds;first_boxes.append((cursor+x0*size/upem,y-y1*size/upem,cursor+x1*size/upem,y-y0*size/upem))
     cursor+=metrics[name][0]*size/upem
  observed=[]
  def visitor(text,cm,tm,fd,fs):
   if text.strip():observed.append((text.rstrip('\n'),(tm[4]*cm[0]+tm[5]*cm[2]+cm[4])*25.4/72,65-(tm[4]*cm[1]+tm[5]*cm[3]+cm[5])*25.4/72))
  pdfpage.extract_text(visitor_text=visitor);assert len(observed)==len(expected)
  for actual,wanted in zip(observed,expected):assert actual[0]==wanted[0]and abs(actual[1]-wanted[1])<1e-8 and abs(actual[2]-wanted[2])<1e-8;baseline_pairs+=1
 tt.close();assert checks>250 and baseline_pairs>30

 run(['render',w/'source.ofd',1,400,300,w/'source-native.png']);run(['pdftoppm','-f','1','-singlefile','-scale-to-x','400','-scale-to-y','300','-png',w/'source.pdf',w/'source-splash'],external=True);run(['pdftocairo','-f','1','-singlefile','-scale-to-x','400','-scale-to-y','300','-png',w/'source.pdf',w/'source-cairo'],external=True)
 for name in ['source-native.png','source-splash.png','source-cairo.png']:
  with Image.open(w/name)as image:assert image.size==(400,300)and image.convert('RGB').getextrema()!=((255,255),)*3
 # Independent FontTools ink bounds at the actual400x300 page size. One pixel
 # conservative AA cover; no old renderer/reference tolerance is modified.
 mask=Image.new('1',(400,300));draw=ImageDraw.Draw(mask)
 for box in first_boxes:draw.rectangle((int(box[0]*400/90)-1,int(box[1]*300/65)-1,int(box[2]*400/90)+1,int(box[3]*300/65)+1),fill=1)
 outside=[]
 for name in ['source-native.png','source-splash.png','source-cairo.png']:
  with Image.open(w/name)as image:
   im=image.convert('RGB');bad=sum(1 for y in range(300)for x in range(400)if min(im.getpixel((x,y)))<250 and not mask.getpixel((x,y)));assert bad==0,(name,bad);outside.append(bad)
 edit=dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=count+1)]);(w/'edit.json').write_text(json.dumps(edit,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['export-text',w/'edited.ofd',w/'edited.txt']);assert(w/'edited.txt').read_bytes()==expected_text(w/'edited.ofd')
 run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',w/'source.ofd']);run(['export-text',w/'merged.ofd',w/'merged.txt']);assert(w/'merged.txt').read_bytes()==expected_text(w/'merged.ofd');run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert len(PdfReader(w/'merged.pdf').pages)==2*count+1
 # Two independent document scopes, equal IDs, different first code, explicit document2 selection.
 multi=dict(data)
 for n,b in data.items():
  if n.startswith('Doc_0/'):
   new=n.replace('Doc_0/','Doc_1/',1);multi[new]=b.replace(b'Doc_0',b'Doc_1')if n.endswith('.xml')else b
 root=E.fromstring(multi['OFD.xml']);body=copy.deepcopy(root.find(q+'DocBody'));body.find(q+'DocInfo').find(q+'DocID').text='1234567890ABCDEF1234567890ABCDEF';body.find(q+'DocRoot').text='Doc_1/Document.xml';root.append(body);multi['OFD.xml']=E.tostring(root,encoding='utf-8');pagepath=next(n for n in multi if n.startswith('Doc_1/Pages/')and n.endswith('.xml'));node=E.fromstring(multi[pagepath]);first=next(node.iter(q+'TextCode'));first.text=first.text.replace('中文','测试',1);multi[pagepath]=E.tostring(node,encoding='utf-8');multi=save('multi',multi);run(['export-text',multi,w/'document2.txt','--document',2]);assert(w/'document2.txt').read_bytes()==expected_text(multi,document=1)and(w/'document2.txt').read_bytes()!=(w/'all.txt').read_bytes()
 for name in ['text-anchors','text-annotations']:
  path=r/'samples/documents'/name/'source.ofd';run(['export-text',path,w/(name+'.txt')]);assert(w/(name+'.txt')).read_bytes()==expected_text(path)
 passive=r/'samples/documents/custom-tags/tagged.ofd';run(['export-text',passive,w/'tags-body.txt']);assert(w/'tags-body.txt').read_bytes()==expected_text(passive)
 signed=dict(data);root=E.fromstring(signed['OFD.xml']);E.SubElement(root.find(q+'DocBody'),q+'Signatures').text='unopened-signatures.xml';signed['OFD.xml']=E.tostring(root,encoding='utf-8');signed['unopened-signatures.xml']=b'opaque not parsed or authenticated';signed=save('signed',signed);run(['export-text',signed,w/'signed.txt']);assert(w/'signed.txt').read_bytes()==(w/'all.txt').read_bytes();run(['convert-pdf',signed,w/'denied.pdf'],1);assert not(w/'denied.pdf').exists()
 (w/'permissions.json').write_text(json.dumps(dict(permissions=dict(export=False)))+'\n');run(['edit-permissions',w/'permissions.json',w/'restricted.ofd',w/'source.ofd']);run(['export-text',w/'restricted.ofd',w/'denied.txt'],1);assert not(w/'denied.txt').exists()
 (w/'broken.ofd').write_bytes(b'not an OFD ZIP');run(['export-text',w/'broken.ofd',w/'bad-ofd.txt'],1);assert not(w/'bad-ofd.txt').exists()
 crc=w/'crc.ofd'
 with zipfile.ZipFile(crc,'x',zipfile.ZIP_STORED)as z:
  for n,b in data.items():z.writestr(n,b)
 with zipfile.ZipFile(crc)as z:entry=z.getinfo(next(n for n in data if n.startswith('Doc_0/Pages/')and n.endswith('.xml')));off=entry.header_offset
 raw=bytearray(crc.read_bytes());namesize,extra=struct.unpack_from('<HH',raw,off+26);raw[off+30+namesize+extra]^=1;crc.write_bytes(raw);run(['export-text',crc,w/'bad-crc.txt'],1);assert not(w/'bad-crc.txt').exists()
 invalid=[b'',b'\xff',b'\xc0\xaf',b'\xff\xfe\x01',b'\xfe\xff\xd8\x00',b'\xff\xfe\0\0',b'A\tB',b'A\0B',b'A\fB','😀'.encode(),b'A'*(1024*1024+1)]
 for i,b in enumerate(invalid):
  path=w/f'invalid-{i}.txt';path.write_bytes(b);target=w/f'bad-{i}.ofd';run(['convert-text',font,target,path],1);assert not target.exists()
 for suffix in [['--size','0'],['--size','NaN'],['--page','40','40'],['--size','3','--size','3'],['--unknown'],['--page','90']]:run(['convert-text',font,w/'bad-plan.ofd',w/'input.txt',*suffix],1);assert not(w/'bad-plan.ofd').exists()
 run(['convert-text',font,w/'bad-many.ofd',*[w/'input.txt']*17],1);assert not(w/'bad-many.ofd').exists()
 for suffix in [['0'],[str(count+1)],['-1'],['1,,2'],['--document','0'],['--document','1','--document','1'],['--unknown']]:run(['export-text',w/'source.ofd',w/'bad-export.txt',*suffix],1);assert not(w/'bad-export.txt').exists()
 (w/'sentinel.txt').write_bytes(b'keep');run(['export-text',w/'source.ofd',w/'sentinel.txt'],1);assert(w/'sentinel.txt').read_bytes()==b'keep';run(['convert-text',font,w/'source.ofd',w/'input.txt'],1);assert hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest()==source_hash
 assert not list(clean.iterdir())and not list(w.glob('*.tmp'))
 report.update(functionalPassed=True,inputLogicalLines=[26,3,2],sourcePages=count,narrowPages=narrow['PageCount'],editedPages=count+1,mergedPages=2*count+1,independentFontToolsAdvanceChecks=checks,independentPDFBaselinePairs=baseline_pairs,threeRendererInkOutsideIndependentOnePixelBounds=outside,XMLCodeOrderAndRawExportBytesExact=True,independentPDFUnicodeAndPageCount=True,threeRenderersNonblank=True,threeRendererPixelEqualityClaimed=False,sourceOrderNotOCRVisibleInkOrOriginalTXTByteRoundtrip=True,passiveSignedAndCustomXMLPayloadsNeverOpened=True,signatureAuthentication='NOT_VERIFIED',allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
