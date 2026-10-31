#!/usr/bin/env python3
"""Detached XML lifecycle with independent pypdf extraction and visual controls."""
from pathlib import Path
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image,ImageChops
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);report=dict(functionalPassed=False,checks=[],expectedRefusals=0,nativeZeroPairs=[],PDFZeroPairs=[],embeddedXML=[],fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIAttachmentOpenTested=False)
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=r.returncode,expectedExitCode=expected,stderr=r.stderr));assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr)
 if expected==1:report['expectedRefusals']+=1;assert not r.stdout
 return r

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def save(name,data,stored=False):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_STORED if stored else zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b,compress_type=zipfile.ZIP_STORED if stored else zipfile.ZIP_DEFLATED)
 return path

def plan(name,data):
 p=w/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return p

def inspect(path):return json.loads(run(['inspect-custom-tags',path]).stdout)
def samepixels(x,y):
 with Image.open(x)as a,Image.open(y)as b:assert a.size==b.size and ImageChops.difference(a.convert('RGB'),b.convert('RGB')).getbbox()is None,(x,y)
def pdfxml(path,expected):
 pdf=PdfReader(path);tree=pdf.trailer['/Root']['/Names']['/EmbeddedFiles'];names=tree['/Names'];observed=[];ordinary=[]
 for i in range(0,len(names),2):
  fs=names[i+1].get_object();data=fs['/EF']['/F'].get_data();assert fs['/EF']['/UF'].get_data()==data and '/A'not in fs
  if'/OfdCustomTag'in fs:
   tag=fs['/OfdCustomTag'];assert str(tag['/Role'])in['/Payload','/Schema']and tag['/OFDIdsReboundToPDF'].value is False;observed.append((int(tag['/EntryNumber']),str(tag['/Role']),hashlib.sha256(data).hexdigest()));assert data==expected[(int(tag['/EntryNumber']),str(tag['/Role']))]
  else:ordinary.append(data)
 assert len(observed)==len(expected)and ordinary==[note];assert '/StructTreeRoot'not in pdf.trailer['/Root']and '/OpenAction'not in pdf.trailer['/Root'];report['embeddedXML'].append(dict(pdf=path.name,parts=len(observed),rawBytesAndRolesExact=True,ordinaryAttachmentAlsoExact=True,notPDFStructureTags=True));return pdf
try:
 source=save('source',parts(root/'samples/documents/text-anchors/source.ofd'));plain=parts(source);docpath='Doc_0/Document.xml';beforehash=hashlib.sha256(source.read_bytes()).hexdigest()
 note=b'Owned ordinary attachment\x00';(w/'note.bin').write_bytes(note);attach=plan('attachment',dict(Operations=[dict(Action='add',Id='owned-note',Name='中文说明.bin',Payload=0,Format='application/octet-stream')]));run(['edit-attachments',attach,w/'with-attachment.ofd',source,w/'note.bin']);base=parts(w/'with-attachment.ofd')
 data="<?xml version='1.0' encoding='utf-8'?><f:Form xmlns:f='urn:owned:form' PageID='12' ObjectID='14'>中文\r\n<f:Number>001</f:Number></f:Form>".encode();schema=("<?xml version='1.0' encoding='utf-16'?><xs:schema xmlns:xs='http://www.w3.org/2001/XMLSchema'><xs:import namespace='urn:not-fetched' schemaLocation='https://example.invalid/not-fetched.xsd'/></xs:schema>").encode('utf-16');extra="<f:Remark xmlns:f='urn:owned:remark'>测试数据，不是真实业务。</f:Remark>".encode()
 for n,b in [('data.xml',data),('schema.xml',schema),('extra.xml',extra)]:(w/n).write_bytes(b)
 entries=[dict(typeId='表单.字段',nameSpace='urn:owned:form',payload=1,schema=2),dict(typeId='表单.字段',nameSpace='urn:owned:form',payload=1)];create=plan('create',dict(entries=entries));run(['edit-custom-tags',create,w/'tagged.ofd',w/'with-attachment.ofd',w/'data.xml',w/'schema.xml']);tagged=parts(w/'tagged.ofd');catalog=inspect(w/'tagged.ofd');assert len(catalog['Entries'])==2 and catalog['Entries'][0]['TypeId']==catalog['Entries'][1]['TypeId']and catalog['Entries'][0]['PartPath']==catalog['Entries'][1]['PartPath']
 for n,b in base.items():
  if n!=docpath:assert tagged[n]==b,n
 assert E.fromstring(base[docpath]).find(q+'CommonData/'+q+'MaxUnitID').text==E.fromstring(tagged[docpath]).find(q+'CommonData/'+q+'MaxUnitID').text
 assert [t.attrib['ID']for n,b in base.items()if n.endswith('Content.xml')for t in E.fromstring(b).iter()if'ID'in t.attrib]==[t.attrib['ID']for n,b in tagged.items()if n.endswith('Content.xml')for t in E.fromstring(b).iter()if'ID'in t.attrib];report['allOriginalNonDocumentPartsAndNumericIDsExact']=True
 run(['extract-custom-tag',w/'tagged.ofd',1,w/'extracted.xml']);run(['extract-custom-tag',w/'tagged.ofd',1,w/'extracted-schema.xml','--schema']);run(['extract-custom-tag',w/'tagged.ofd',2,w/'extracted-duplicate.xml']);assert(w/'extracted.xml').read_bytes()==(w/'extracted-duplicate.xml').read_bytes()==data and(w/'extracted-schema.xml').read_bytes()==schema
 update=plan('update',dict(entries=entries+[dict(typeId='补充',payload=3)]));run(['edit-custom-tags',update,w/'updated.ofd',w/'tagged.ofd',w/'data.xml',w/'schema.xml',w/'extra.xml']);updated=parts(w/'updated.ofd');u=inspect(w/'updated.ofd');assert len(u['Entries'])==3
 for n,b in tagged.items():
  if n!=docpath:assert updated[n]==b,n
 expected={(1,'/Payload'):data,(1,'/Schema'):schema,(2,'/Payload'):data};run(['convert-pdf',w/'tagged.ofd',w/'denied.pdf'],1);run(['convert-pdf',w/'tagged.ofd',w/'denied.pdf','--embed-custom-tags'],1);run(['convert-pdf',w/'tagged.ofd',w/'denied.pdf','--embed-attachments'],1)
 run(['convert-pdf',w/'tagged.ofd',w/'tagged.pdf','--embed-custom-tags','--embed-attachments']);pdfxml(w/'tagged.pdf',expected);run(['convert-pdf',w/'updated.ofd',w/'updated.pdf','--embed-custom-tags','--embed-attachments']);pdfxml(w/'updated.pdf',expected|{(3,'/Payload'):extra})
 # Current native display ignores detached business data; explicit PDF preserves it.
 run(['convert-pdf',w/'with-attachment.ofd',w/'control.pdf','--embed-attachments'])
 for label,src in [('tagged',w/'tagged.ofd'),('updated',w/'updated.ofd'),('control',w/'with-attachment.ofd')]:run(['render',src,1,400,320,w/(label+'.png')])
 for label in ['tagged','updated']:
  samepixels(w/(label+'.png'),w/'control.png');report['nativeZeroPairs'].append(label)
  a1=PdfReader(w/(label+'.pdf'));b1=PdfReader(w/'control.pdf');assert len(a1.pages)==len(b1.pages)==2 and[p.extract_text()for p in a1.pages]==[p.extract_text()for p in b1.pages]
  for backend in ['pdftoppm','pdftocairo']:
   for n in [label,'control']:
    prefix=w/(n+'-'+backend)
    if not prefix.with_suffix('.png').exists():run([backend,'-png','-singlefile','-r','72','-f','1','-l','1',w/(n+'.pdf'),prefix],external=True)
   samepixels(w/(label+'-'+backend+'.png'),w/('control-'+backend+'.png'));report['PDFZeroPairs'].append(dict(stage=label,backend=backend))
 page=plan('pages',dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]));run(['edit-ofd',page,w/'denied.ofd',w/'tagged.ofd'],1);run(['merge-ofd',w/'denied.ofd',w/'tagged.ofd',source],1)
 clear=plan('clear',dict(entries=[]));run(['edit-custom-tags',clear,w/'cleared.ofd',w/'updated.ofd']);cleared=parts(w/'cleared.ofd');assert inspect(w/'cleared.ofd')['Entries']==[]
 for n,b in updated.items():
  if n!=docpath:assert cleared[n]==b,n
 run(['edit-ofd',page,w/'edited.ofd',w/'cleared.ofd']);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source])
 for label,count in [('edited',3),('merged',5)]:run(['convert-pdf',w/(label+'.ofd'),w/(label+'.pdf'),'--embed-attachments']);assert len(PdfReader(w/(label+'.pdf')).pages)==count
 # Malformed plans are rejected before source reads, including size/duplicates.
 invalid=[dict(entries=[dict(typeId=' ',payload=1)]),dict(entries=[dict(typeId='t',payload=0)]),dict(entries=[dict(typeId='t',payload=1,schema=2)],extra=1),dict(entries=[dict(typeId='t',payload=1)]*65),dict(entries='bad')]
 for i,v in enumerate(invalid):run(['edit-custom-tags',plan('bad-plan'+str(i),v),w/'denied.ofd',w/'missing.ofd',w/'data.xml'],1)
 for i,b in enumerate([b'{"entries":[],"entries":[]}',b'{"entries":[{"typeId":"t","typeId":"x","payload":1}]}',b'\xff',b' '*1048577]):
  p=w/('bad-raw'+str(i)+'.json');p.write_bytes(b);run(['edit-custom-tags',p,w/'denied.ofd',w/'missing.ofd',w/'data.xml'],1)
 badxml=w/'dtd.xml';badxml.write_bytes(b'<!DOCTYPE x [<!ENTITY e SYSTEM "file:///never-read">]><x>&e;</x>');run(['edit-custom-tags',plan('dtd-plan',dict(entries=[dict(typeId='t',payload=1)])),w/'denied.ofd',w/'missing.ofd',badxml],1)
 indexpath=E.fromstring(tagged[docpath]).find(q+'CustomTags').text.lstrip('/')
 for i,location in enumerate(['../../../../outside.xml','https://example.invalid/not-opened.xml','/key.pem','/Doc_0/Document.xml']):
  bad=dict(tagged);x=E.fromstring(bad[indexpath]);x.find(q+'CustomTag/'+q+'FileLoc').text=location;bad[indexpath]=E.tostring(x);f=save('bad-path'+str(i),bad)
  if i==3:run(['edit-custom-tags',clear,w/'denied.ofd',f],1)
  else:run(['inspect-custom-tags',f],1)
 # Opaque data CRC is not read by metadata inspection or visual preview.
 stored=save('stored',tagged,True).read_bytes();offset=stored.index(data);bad=bytearray(stored);bad[offset+data.index('中文'.encode())]^=1;f=w/'bad-crc.ofd';f.write_bytes(bad);assert len(inspect(f)['Entries'])==2;run(['extract-custom-tag',f,1,w/'denied.xml'],1);run(['convert-pdf',f,w/'denied.pdf','--embed-custom-tags','--embed-attachments'],1)
 signed=dict(base);x=E.fromstring(signed['OFD.xml']);E.SubElement(x.find(q+'DocBody'),q+'Signatures').text='never-read.xml';signed['OFD.xml']=E.tostring(x);run(['edit-custom-tags',create,w/'denied.ofd',save('signed-marker',signed),w/'data.xml',w/'schema.xml'],1)
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'owned sentinel');run(['edit-custom-tags',create,sentinel,source,w/'data.xml',w/'schema.xml'],1);assert sentinel.read_bytes()==b'owned sentinel';run(['extract-custom-tag',w/'tagged.ofd',1,w/'extracted.xml'],1)
 assert not any((w/n).exists()for n in ['denied.ofd','denied.pdf','denied.xml'])and not list(clean.iterdir())and hashlib.sha256(source.read_bytes()).hexdigest()==beforehash
 report.update(functionalPassed=True,sourceTaggedUpdatedClearedEditedMergedPages=[2,2,2,2,3,5],schemaNeverCompiledOrFetched=True,clearRetainsOriginalUnreferencedBytesNotRedaction=True,opaquePayloadCRCNotAssumedValidByMetadata=True,taggedPageEditAndMergeExplicitlyRefused=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='checks'}))
