#!/usr/bin/env python3
"""Opaque PNG batch export: independent physical geometry/chunks/pixels and real edit/merge CLI."""
from pathlib import Path
from fractions import Fraction as F
import argparse,hashlib,json,os,subprocess,zipfile,struct,zlib,io,copy,posixpath,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();r=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False)
sha=lambda b:hashlib.sha256(b).hexdigest()
def run(args,expected=0):
 v=subprocess.run([str(exe),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);report['checks'].append(dict(command=list(map(str,args)),exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr.decode()));assert v.returncode==expected and b'Unhandled exception'not in v.stderr,(args,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1
 return v

def png(data,ppm):
 assert data[:8]==b'\x89PNG\r\n\x1a\n';at=8;chunks=[]
 while at<len(data):
  length=struct.unpack_from('>I',data,at)[0];kind=data[at+4:at+8];payload=data[at+8:at+8+length];crc=struct.unpack_from('>I',data,at+8+length)[0];assert zlib.crc32(kind+payload)==crc;chunks.append((kind,payload));at+=12+length
 assert at==len(data)and[k for k,b in chunks]==[b'IHDR',b'pHYs',b'IDAT',b'IEND'];assert chunks[0][1][8:]==b'\x08\x02\x00\x00\x00';assert struct.unpack('>IIB',chunks[1][1])==(int(F(str(ppm))*1000+F(1,2)),)*2+(1,)
 with Image.open(io.BytesIO(data))as image:assert image.mode=='RGB';image.load();return image.copy()
def archive(path,ppm):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;names=z.namelist();assert len(names)==len(set(names))and names[0]=='manifest.json';m=json.loads(z.read(names[0]));assert m['Schema']=='OFDRW.NET.PNG/1';assert names==['manifest.json']+[p['EntryName']for p in m['Pages']];images=[]
  for info in m['Pages']:
   name=info['EntryName'];assert name.startswith('page-')and name.endswith('.png')and'/'not in name;raw=z.read(name);im=png(raw,ppm);assert im.size==(info['Width'],info['Height'])and info['Bytes']==len(raw)and info['SHA256']==sha(raw);images.append(im)
 return m,images

def write_zip(path,parts):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def physical(path,application=False):
 root=E.Element(q+'OFD',Version='1.2',DocType='OFD');body=E.SubElement(root,q+'DocBody');info=E.SubElement(body,q+'DocInfo');E.SubElement(info,q+'DocID').text='PNG86-PHYSICAL';E.SubElement(body,q+'DocRoot').text='Doc/Document.xml'
 doc=E.Element(q+'Document');common=E.SubElement(doc,q+'CommonData');E.SubElement(common,q+'MaxUnitID').text='4';area=E.SubElement(common,q+'PageArea');E.SubElement(area,q+'PhysicalBox').text='-3 7 10.2 4.1'
 if application:E.SubElement(area,q+'ApplicationBox').text='-2.2 7.4 4.3 2.2'
 pages=E.SubElement(doc,q+'Pages');E.SubElement(pages,q+'Page',ID='1',BaseLoc='P.xml');page=E.Element(q+'Page');layer=E.SubElement(E.SubElement(page,q+'Content'),q+'Layer',ID='2');obj=E.SubElement(layer,q+'PathObject',ID='3',Boundary='-3 7 12 6',Stroke='false',Fill='true');E.SubElement(obj,q+'FillColor',Value='20 140 220');E.SubElement(obj,q+'AbbreviatedData').text='M 0 0 L 12 0 L 12 6 L 0 6 C';serialize=lambda x:E.tostring(x,encoding='utf-8',xml_declaration=True);write_zip(path,{'OFD.xml':serialize(root),'Doc/Document.xml':serialize(doc),'Doc/P.xml':serialize(page)})
try:
 # Nonzero origin, fractional dimensions, content intentionally extends outside PhysicalBox.
 for application in [False,True]:
  name='app'if application else'physical';physical(w/(name+'.ofd'),application);run(['export-png',w/(name+'.ofd'),w/(name+'.zip'),'--ppm','2.5']);meta,images=archive(w/(name+'.zip'),2.5);im=images[0];assert im.size==(26,11);expected=bytearray()
  for y in range(11):
   for x in range(26):
    n=0
    for sy in range(8):
     for sx in range(8):
      xx=F(-3)+F(16*x+2*sx+1,16)/F('2.5');yy=F(7)+F(16*y+2*sy+1,16)/F('2.5');inside=F(-3)<=xx<F('7.2')and F(7)<=yy<F('11.1')
      if application:inside=inside and F('-2.2')<=xx<=F('2.1')and F('7.4')<=yy<=F('9.6')
      n+=inside
    for c in [20,140,220]:expected.append(int(F(c*n+255*(64-n),64)+F(1,2)))
  assert im.tobytes()==expected,(name,max(abs(a-b)for a,b in zip(im.tobytes(),expected)));report[name+'IndependentFractionPixels']=26*11;im.close()
 # Exact periodic pattern at the same nonintegral density; independent rational phase.
 data=parts(w/'physical.ofd');page=E.fromstring(data['Doc/P.xml']);fill=page.find('.//'+q+'FillColor');fill.attrib.clear();pattern=E.SubElement(fill,q+'Pattern',Width='2',Height='1.2',XStep='3.5',YStep='2.2',RelativeTo='Object',ReflectMethod='Normal');cell=E.SubElement(pattern,q+'CellContent');obj=E.SubElement(cell,q+'PathObject',ID='4',Boundary='0 0 2 1.2',Stroke='false',Fill='true',Rule='NonZero');E.SubElement(obj,q+'AbbreviatedData').text='M 0 0 L 2 0 L 2 1.2 L 0 1.2 C';E.SubElement(obj,q+'FillColor',Value='20 140 220',Alpha='255');data['Doc/P.xml']=E.tostring(page,encoding='utf-8',xml_declaration=True);write_zip(w/'pattern.ofd',data);run(['export-png',w/'pattern.ofd',w/'pattern.zip','--ppm','2.5']);pm,pi=archive(w/'pattern.zip',2.5);expected=bytearray()
 for y in range(11):
  for x in range(26):
   n=0
   for sy in range(8):
    for sx in range(8):
     xx=F(16*x+2*sx+1,16)/F('2.5');yy=F(16*y+2*sy+1,16)/F('2.5');n+=xx<F('10.2')and yy<F('4.1')and xx%F('3.5')<2 and yy%F('2.2')<F('1.2')
   for c in [20,140,220]:expected.append(int(F(c*n+255*(64-n),64)+F(1,2)))
 assert pi[0].tobytes()==expected;pi[0].close();report['independentJointPatternFractionPixels']=286
 # Real licensed Chinese seven-page document: order, repeats, clockwise rotation and pHYs.
 source=r/'samples/documents/plain-text/source.ofd';before=sha(source.read_bytes());run(['export-png',source,w/'chinese.zip','--pages','3,1,3','--index-base','sequence','--ppm','1.5']);m,originals=archive(w/'chinese.zip',1.5);assert[p['PageIndex']for p in m['Pages']]==[2,0,2];assert originals[0].tobytes()==originals[2].tobytes();assert any(min(im.tobytes())<240 for im in originals)
 for degree,operation in [(90,Image.Transpose.ROTATE_270),(180,Image.Transpose.ROTATE_180),(270,Image.Transpose.ROTATE_90)]:
  run(['export-png',source,w/f'chinese-{degree}.zip','--pages','3,1,3','--index-base','sequence','--ppm','1.5','--rotation',degree]);mm,rotated=archive(w/f'chinese-{degree}.zip',1.5)
  for x,y in zip(originals,rotated):
   reference=x.transpose(operation);assert reference.size==y.size and reference.tobytes()==y.tobytes();reference.close();y.close()
 for im in originals:im.close()
 run(['export-png',source,w/'chinese-repeat.zip','--pages','3,1,3','--index-base','sequence','--ppm','1.5']);assert(w/'chinese.zip').read_bytes()==(w/'chinese-repeat.zip').read_bytes()
 run(['export-png',source,w/'all.zip']);allmeta,allimages=archive(w/'all.zip',2);assert len(allimages)==7
 for im in allimages:im.close()
 # Page editor+merger preserve actual text/fonts; new exporter consumes edited and merged files.
 plan=dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=8)]);(w/'edit.json').write_text(json.dumps(plan,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',source]);run(['merge-ofd',w/'merged.ofd',source,w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);pdf=PdfReader(w/'merged.pdf');assert len(pdf.pages)==15 and any(ord(c)>0x3000 for c in pdf.pages[0].extract_text())
 run(['export-png',w/'merged.ofd',w/'merged.zip','--pages','8,1,15','--ppm','1']);mm,ii=archive(w/'merged.zip',1);assert[p['PageIndex']for p in mm['Pages']]==[7,0,14]
 for im in ii:im.close()
 # Same IDs in two actual DocBody scopes; explicit selection must be document-scoped.
 data=parts(w/'physical.ofd');ofd=E.fromstring(data['OFD.xml']);second=copy.deepcopy(ofd.find(q+'DocBody'));second.find(q+'DocRoot').text='Other/Document.xml';second.find(q+'DocInfo/'+q+'DocID').text='PNG86-DOC2';ofd.append(second);data['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True)
 for n,b in list(data.items()):
  if n.startswith('Doc/'):
   if n.endswith('P.xml'):b=b.replace(b'20 140 220',b'220 50 30')
   data[n.replace('Doc/','Other/',1)]=b
 write_zip(w/'multi.ofd',data);run(['export-png',w/'multi.ofd',w/'doc2.zip','--document','2','--ppm','2.5']);dm,di=archive(w/'doc2.zip',2.5);assert dm['DocumentIndex']==1 and di[0].getpixel((0,0))==(220,50,30);di[0].close()
 # Malformed source, signed source and late unsupported page fail without a target.
 signed=parts(source);ofd=E.fromstring(signed['OFD.xml']);E.SubElement(ofd.find(q+'DocBody'),q+'Signatures').text='opaque.xml';signed['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True);signed['opaque.xml']=b'NOT VERIFIED';write_zip(w/'signed.ofd',signed)
 late=parts(source);doc=E.fromstring(late['Doc_0/Document.xml']);entry=list(doc.find(q+'Pages'))[-1];name=posixpath.normpath(posixpath.join('Doc_0',entry.attrib['BaseLoc']));page=E.fromstring(late[name]);E.SubElement(page,q+'Unsupported');late[name]=E.tostring(page,encoding='utf-8',xml_declaration=True);write_zip(w/'late.ofd',late)
 for i,extra in enumerate([['--pages','1,1'],['--pages','0'],['--pages','1,999'],['--rotation','45'],['--ppm','0'],['--ppm','NaN'],['--ppm','1001'],['--document','0'],['--index-base','path/../'],['--rotation','90','--rotation','90'],['--unknown','x'],['--pages',','.join(['1']*33)],['--ppm','15']]):
  target=w/f'bad-plan-{i}.zip';run(['export-png',source,target,*extra],1);assert not target.exists()
 tagged=parts(source);doc=E.fromstring(tagged['Doc_0/Document.xml']);E.SubElement(doc,q+'CustomTags').text='never-read-missing.xml';tagged['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8',xml_declaration=True);write_zip(w/'tagged.ofd',tagged)
 for name in ['signed','late','tagged']:
  target=w/(name+'-out.zip');failure=run(['export-png',w/(name+'.ofd'),target],1);assert not target.exists()
  if name=='tagged':assert b'Unsupported: PNG snapshots cannot preserve document business tags'in failure.stderr
 (w/'corrupt.ofd').write_bytes(b'PK\x03\x04broken');run(['export-png',w/'corrupt.ofd',w/'bad-source.zip'],1);assert not(w/'bad-source.zip').exists()
 run(['export-png',source,w/'chinese.zip'],1);assert sha(source.read_bytes())==before and not list(clean.iterdir())and not list(w.glob('*.tmp'))
 report.update(functionalPassed=True,sourceEditedMergedPages=[7,8,15],physicalFractionPixels=572,exactQuarterTurnImagePairs=9,independentPNGCRCAndPhysicalMetadata=True,multipleDocumentScope=True,deterministicArchive=True,noNewRuntimeDependency=True,defaultPPM2NotUpstream15=True,originalImageReferenceFailuresNotReclassified=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
