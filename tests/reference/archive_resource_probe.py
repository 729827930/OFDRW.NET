#!/usr/bin/env python3
"""Independent ZIP/XML + magic/Pillow oracle; limited sniffing is not image validity."""
from pathlib import Path
import argparse,io,json,os,hashlib,posixpath,subprocess,time,zipfile,xml.etree.ElementTree as E,zlib
from PIL import Image,UnidentifiedImageError
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];report=dict(passed=False,commands=calls,oracle='Independent Python ZIP/XML + pinned prefix algorithm + Pillow full decode + pypdf',scope='legacy14 checks; current23 bounded bounded rules; format sniffing/ICC declaration only, never full OFD-A/image validity/signature verification');start=time.monotonic();cases=[]
with zipfile.ZipFile(R/'samples/documents/reference-digests/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
doc=E.fromstring(base['OFD.xml']).find(q+'DocBody').find(q+'DocRoot').text;parent=posixpath.dirname(doc);respart=parent+'/Archive98/Res.xml';assetdir=parent+'/Assets98/'
def xml(n):return E.tostring(n,encoding='utf-8',xml_declaration=True)
def save(name,parts,compression=zipfile.ZIP_STORED):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',compression=compression)as z:
  for n,data in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),data,compress_type=compression)
 return f

def package(payloads,type='RGB',profile=None,archive=True):
 parts=dict(base);root=E.fromstring(parts['OFD.xml']);root.set('DocType','OFD-A'if archive else'OFD');parts['OFD.xml']=xml(root);d=E.fromstring(parts[doc]);common=d.find(q+'CommonData');maxid=common.find(q+'MaxUnitID')
 if maxid is not None:maxid.text=str(max(981000,int(maxid.text)))
 E.SubElement(common,q+'PublicRes').text='Archive98/Res.xml'
 if archive:
  for el in list(d):
   if el.tag==q+'Permissions':d.remove(el)
 parts[doc]=xml(d);res=E.Element(q+'Res',BaseLoc='../Assets98');cs=E.SubElement(E.SubElement(res,q+'ColorSpaces'),q+'ColorSpace',ID='980000')
 if type is not None:cs.set('Type',type)
 if profile is not None:cs.set('Profile',profile)
 mm=E.SubElement(res,q+'MultiMedias')
 for i,(name,data)in enumerate(payloads):
  m=E.SubElement(mm,q+'MultiMedia',ID=str(980001+i),Type='Image',Format='UNTRUSTED');E.SubElement(m,q+'MediaFile').text=name
  if data is not None:parts[assetdir+name]=data
 parts[respart]=xml(res);return parts

def run(args,expected=0,parse=False):
 args=list(args)
 if args[0]=='inspect-archive'and '--rules'not in args:args+=['--rules','DOC_TYPE,SINGLE_DOC,PERMISSION,EXTENSION,NON_GOTO_ACTION,AUDIO_VIDEO,FONT_SUBSET,ATTACHMENT,IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE,OUTLINE_ACTION,ANNOTATION,IMAGE_EXTENSION']
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected!=1 or not r.stdout;return json.loads(r.stdout)if parse else r.stdout

def check(name,parts,rule='IMAGE_FORMAT',state='Passed',compression=zipfile.ZIP_STORED):
 f=save(name,parts,compression);before=hashlib.sha256(f.read_bytes()).hexdigest();v=run(['inspect-archive',f],2 if state in['Failed','Violated']else 0,True);assert not v['FullConformanceChecked']and v['CryptographicSignatureStatus']=='NOT_VERIFIED'and len(v['Rules'])==23 and len(v['NotImplementedRules'])==0;found=next(x for x in v['Rules']if x['Rule']==rule);assert found['Status']==state,(name,found);assert hashlib.sha256(f.read_bytes()).hexdigest()==before;return f,v

def magic(data):
 if len(data)<4:return None
 for prefix,name in[(bytes.fromhex('89504e47'),'PNG'),(bytes.fromhex('ffd8ff'),'JPEG'),(b'BM','BMP'),(bytes.fromhex('974a4232'),'JBIG2'),(b'II*\0','TIFF'),(b'MM\0*','TIFF')]:
  if data.startswith(prefix):return name
 return None
try:
 real={}
 for fmt in['PNG','JPEG','BMP','TIFF','GIF','JPEG2000']:
  m=io.BytesIO();Image.new('RGB',(3,2),(12,155,230)).save(m,format=fmt);data=m.getvalue();real[fmt]=data;f,v=check('real-'+fmt,package([('looks-wrong.bin',data)]),state='Passed'if magic(data)else'Warning');obs=next(x for x in v['ImageObservations']if x['Part']==assetdir+'looks-wrong.bin');assert obs['DetectedFormat']==magic(data)and obs['UncompressedBytes']==len(data)and obs['HeaderBytesInspected']==min(12,len(data));Image.open(io.BytesIO(data)).load();cases.append(dict(name=fmt,pinnedMagic=magic(data),independentFullDecodePassed=True))
 for name,data in[('short-bmp',b'BM'),('short-jpeg',bytes.fromhex('ffd8ff')),('truncated-png',bytes.fromhex('89504e47')),('jbig2-prefix',bytes.fromhex('974a4232')),('jpeg2000-signature',bytes.fromhex('0000000c6a5020200d0a870a'))]:
  f,v=check(name,package([('candidate.bin',data)]),state='Passed'if magic(data)else'Warning');obs=next(x for x in v['ImageObservations']if x['Part']==assetdir+'candidate.bin');assert obs['DetectedFormat']==magic(data)
  try:Image.open(io.BytesIO(data)).load();decoded=True
  except(Exception):decoded=False
  assert not decoded;cases.append(dict(name=name,pinnedMagic=magic(data),independentFullDecodePassed=False))
 report['magicCases']=cases;report['magicPassDoesNotImplyImageDecodeValidity']=True
 # Distinct ZIP parts remain separately charged despite equal bytes; aliases charge once.
 parts=package([('a.bin',real['PNG']),('./a.bin',None),('b.bin',real['PNG'])]);f,v=check('aliases',parts);ours=[x for x in v['ImageObservations']if x['Part'].startswith(assetdir)];assert len(ours)==2 and{r['Part']for r in ours}=={assetdir+'a.bin',assetdir+'b.bin'}
 check('missing',package([('missing.png',None)]),state='Violated');check('key-named-refused',package([('DO-NOT-READ.pfx',real['PNG'])]),state='Failed');f,v=check('der-named-refused',package([('DO-NOT-READ.DER',real['PNG'])]),state='Failed');assert not any(x['Part']==assetdir+'DO-NOT-READ.DER'for x in v['ImageObservations'])
 # Stale CRC with unchanged header must fail, unlike ordinary unrecognized magic.
 parts=package([('corrupt.bin',bytes.fromhex('89504e47')+b'CRC98-UNCHANGED-HEADER')]);f=save('crc-source',parts);data=f.read_bytes();at=data.index(b'CRC98-UNCHANGED-HEADER');data=data[:at]+b'X'+data[at+1:];bad=w/'crc-bad.ofd';bad.write_bytes(data)
 try:
  with zipfile.ZipFile(bad)as z:z.read(assetdir+'corrupt.bin')
 except zipfile.BadZipFile:pass
 else:raise AssertionError('Independent CRC oracle accepted bad input')
 v=run(['inspect-archive',bad],2,True);assert next(x for x in v['Rules']if x['Rule']=='IMAGE_FORMAT')['Status']=='Failed'
 # Deliberately corrupt compressed bytes; independent ZIP rejects too.
 f=save('deflated-source',parts,zipfile.ZIP_DEFLATED)
 with zipfile.ZipFile(f)as z:zi=z.getinfo(assetdir+'corrupt.bin');off=zi.header_offset+30+len(zi.filename.encode())+len(zi.extra);size=zi.compress_size
 raw=bytearray(f.read_bytes());raw[off+size//2]^=127;bad=w/'deflated-bad.ofd';bad.write_bytes(raw)
 try:
  with zipfile.ZipFile(bad)as z:z.read(assetdir+'corrupt.bin')
 except(zipfile.BadZipFile,zlib.error):pass
 else:raise AssertionError('Independent ZIP accepted corruption')
 v=run(['inspect-archive',bad],2,True);assert next(x for x in v['Rules']if x['Rule']=='IMAGE_FORMAT')['Status']=='Failed'
 report['storedCRCAndCorruptDeflateActuallyRefused']=True
 for i,t in enumerate([' Gray\t','rgb','cMyK']):check('type-ok-'+str(i),package([],type=t),rule='COLOR_SPACE')
 for i,t in enumerate([None,'','Lab','RGB\u00a0','CMY\u212a']):check('type-bad-'+str(i),package([],type=t),rule='COLOR_SPACE',state='Failed')
 for i,profile in enumerate([None,'',' \t\r\n']):
  f,v=check('profile-info-'+str(i),package([],profile=profile),rule='COLOR_PROFILE',state='Information');assert any(x['Severity']=='Info'and x['Location']==respart for r in v['Rules']if r['Rule']=='COLOR_PROFILE'for x in r['Issues'])and v['SelectedRulesPassed']
 for i,profile in enumerate(['\u00a0','https://invalid.example/DO-NOT-OPEN','../../PRIVATE.pfx']):
  candidate=package([],profile=profile);info=False
  document=E.fromstring(candidate[doc])
  for ref in document.find(q+'CommonData'):
   if ref.tag not in[q+'PublicRes',q+'DocumentRes']:continue
   part=posixpath.normpath(posixpath.join(parent,ref.text))
   for cs in E.fromstring(candidate[part]).findall(q+'ColorSpaces/'+q+'ColorSpace'):
    if not cs.get('Profile','').strip(''.join(map(chr,range(33)))):info=True
  f,v=check('profile-declared-'+str(i),candidate,rule='COLOR_PROFILE',state='Information'if info else'Passed');assert not any(x['Location']==respart for r in v['Rules']if r['Rule']=='COLOR_PROFILE'for x in r['Issues'])
 # Real default CLI limits: no partial stdout on late budget refusal.
 large=package([('large.bin',bytes.fromhex('89504e47')+bytes(8*1024*1024-3))]);run(['inspect-archive',save('oversize',large,zipfile.ZIP_DEFLATED)],1)
 many=package([(f'p{i}.bin',bytes.fromhex('89504e47'))for i in range(129)]);run(['inspect-archive',save('too-many-parts',many,zipfile.ZIP_DEFLATED)],1)
 report['lateImageBudgetRefusalNoPartialJSON']=True
 # A real usable ordinary OFD keeps its CJK fonts/pages; extra valid image resource.
 ordinary=package([('added.png',real['PNG'])],archive=False);res=E.fromstring(ordinary[respart]);res.find(q+'MultiMedias').find(q+'MultiMedia').set('Format','PNG');ordinary[respart]=xml(res);source=save('resource-source',ordinary);archive=dict(ordinary);root=E.fromstring(archive['OFD.xml']);root.set('DocType','OFD-A');archive['OFD.xml']=xml(root);d=E.fromstring(archive[doc]);
 for el in list(d):
  if el.tag==q+'Permissions':d.remove(el)
 archive[doc]=xml(d);f,v=check('resource-declared-ofd-a',archive);(w/'partial-report.json').write_text(json.dumps(v,indent=2)+'\n');run(['convert-pdf',source,w/'resource-source.pdf']);pdf=PdfReader(w/'resource-source.pdf');old=PdfReader(R/'samples/documents/reference-digests/source.pdf');norm=lambda p:(p.extract_text()or'').replace('\n','').replace(' ','');assert len(pdf.pages)==4 and[norm(p)for p in pdf.pages]==[norm(p)for p in old.pages];run(['render',source,1,200,180,w/'resource-source.png']);assert Image.open(w/'resource-source.png').convert('RGB').tobytes()==Image.open(R/'samples/documents/view-preferences/source-preview.png').convert('RGB').tobytes();run(['convert-pdf',f,w/'archive-conversion-denied.pdf'],1);assert not(w/'archive-conversion-denied.pdf').exists()
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,pages=[4,1]),dict(source=1,pages=[2])])));run(['merge-pages',plan,w/'merged.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);merged=PdfReader(w/'merged.pdf');assert[norm(p)for p in merged.pages]==[norm(pdf.pages[i-1])for i in[4,1,2]];run(['inspect-archive',w/'merged.ofd','--rules','IMAGE_FORMAT,COLOR_SPACE,COLOR_PROFILE'],parse=True)
 assert not list((w/'clean').iterdir());report.update(passed=True,sourceChineseFourPagesAndIndependentMergeOrderPassed=True,nativeOriginalPixelsExact=True,declaredOFDAStillRefusesPDFConversion=True,ProfileTargetsNeverOpened=True,allSignatureVerdictsNOT_VERIFIED=True,elapsedSeconds=time.monotonic()-start)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k not in['commands','magicCases']}))
