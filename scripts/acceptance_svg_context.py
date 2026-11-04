#!/usr/bin/env python3
"""Explicit lossy static SVG context export. No browser or HTML acceptance."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,json,os,struct,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','assets','work-dir','old-svg']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();a.assets=a.assets.resolve();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();root=Path(__file__).resolve().parents[1];sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
q='{http://www.ofdspec.org/2016}';s='{http://www.w3.org/2000/svg}';assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));report=dict(functionalPassed=False,wholeLibraryVisualPassed=False,calls=[],pairs=[],browserCalls=0,htmlDisplayAcceptance=False,push=False,deployment=False)
flags=['--flatten-annotations','--omit-navigation','--omit-attachments']
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);report['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def pack(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,v in data.items():z.writestr(n,v)
def strip(source,target):
 data=parts(source);x=E.fromstring(data['Doc_0/Document.xml'])
 for name in ['Attachments','Outlines','Bookmarks']:
  for v in list(x.findall(q+name)):x.remove(v)
 data['Doc_0/Document.xml']=E.tostring(x,encoding='utf-8');pack(target,data)
def compare(actual,control,label):
 aa=validate(actual.read_bytes());bb=validate(control.read_bytes());am=aa.find(s+'metadata');bm=bb.find(s+'metadata');a_meta=json.loads(am.text);b_meta=json.loads(bm.text);omitted=a_meta.pop('OmittedDocumentContext');assert omitted==dict(NavigationOmitted=True,BookmarkCount=2,OutlineNodeCount=2,AttachmentsOmitted=True,AttachmentEntries=1,PayloadReferences=1);assert a_meta==b_meta;aa.remove(am);bb.remove(bm);assert E.tostring(aa)==E.tostring(bb)
 for token in [b'PrivateBookmark189',b'PrivateOutline189',b'private-id189',b'private-payload189.dat',b'omitted payload189 secret']:assert token not in actual.read_bytes()
 x=w/(label+'-actual.png');y=w/(label+'-control.png');render(actual,x);render(control,y)
 with Image.open(x)as a_im,Image.open(y)as b_im:
  assert a_im.size==b_im.size;ds=[abs(v-u)for v,u in zip(a_im.convert('RGBA').tobytes(),b_im.convert('RGBA').tobytes())];row=dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0);report['pairs'].append(row);assert not any(ds),row
 return omitted
try:
 source=a.assets/'svg-context.ofd';control=a.assets/'svg-context-control.ofd';source_bytes=source.read_bytes()
 run(['export-svg',control,1,2,w/'default.svg','--flatten-annotations']);assert(w/'default.svg').read_bytes()==a.old_svg.resolve().read_bytes();run(['export-svg',control,1,2,w/'empty-options.svg',*flags]);assert(w/'default.svg').read_bytes()==(w/'empty-options.svg').read_bytes()
 for page in [1,2]:
  actual=w/f'source-{page}.svg';plain=w/f'control-{page}.svg';run(['export-svg',source,page,2,actual,*flags]);run(['export-svg',control,page,2,plain,'--flatten-annotations']);compare(actual,plain,f'source-{page}')
 edited=a.assets/'svg-context-edited.ofd';strip(edited,w/'edited-control.ofd')
 for page in [1,3]:
  actual=w/f'edited-{page}.svg';plain=w/f'edited-control-{page}.svg';run(['export-svg',edited,page,2,actual,*flags]);run(['export-svg',w/'edited-control.ofd',page,2,plain,'--flatten-annotations']);compare(actual,plain,f'edited-{page}')
 # Selected document1 and relative index/payload locations are independently resolved.
 data=parts(source);x=E.fromstring(data['OFD.xml']);second=copy.deepcopy(x.find(q+'DocBody'));second.find(q+'DocInfo/'+q+'DocID').text='svg189-second';x.append(second);data['OFD.xml']=E.tostring(x,encoding='utf-8');d=E.fromstring(data['Doc_0/Document.xml']);pointer=d.find(q+'Attachments');index=pointer.text.lstrip('/');pointer.text=index[len('Doc_0/'):];data['Doc_0/Document.xml']=E.tostring(d,encoding='utf-8');ai=E.fromstring(data[index]);loc=ai.find(q+'Attachment/'+q+'FileLoc');payload=loc.text.lstrip('/');loc.text=payload[len(str(Path(index).parent)) +1:];data[index]=E.tostring(ai,encoding='utf-8');pack(w/'multi.ofd',data);run(['export-svg',w/'multi.ofd',1,2,w/'multi.svg',*flags,'--document',2]);meta=json.loads(E.parse(w/'multi.svg').getroot().find(s+'metadata').text);assert meta['DocumentIndex']==1 and meta['OmittedDocumentContext']['AttachmentEntries']==1
 # An omitted standalone payload need not be decompressed. Its original CRC failure remains observable.
 original=parts(source);d=E.fromstring(original['Doc_0/Document.xml']);index=d.find(q+'Attachments').text.lstrip('/');payload=E.fromstring(original[index]).find(q+'Attachment/'+q+'FileLoc').text.lstrip('/');bad=w/'bad-crc.ofd';pack(bad,original)
 with zipfile.ZipFile(bad)as z:at=z.start_dir
 raw=bytearray(bad.read_bytes())
 while raw[at:at+4]==b'PK\x01\x02':
  n,e,c=struct.unpack_from('<HHH',raw,at+28)
  if raw[at+46:at+46+n].decode('utf-8')==payload:raw[at+16]^=1;break
  at+=46+n+e+c
 else:raise AssertionError('Payload not found')
 bad.write_bytes(raw);run(['export-svg',bad,1,2,w/'bad-crc-omitted.svg',*flags]);assert(w/'bad-crc-omitted.svg').read_bytes()==(w/'source-1.svg').read_bytes();v=run(['extract-attachment',bad,'private-id189',w/'refused-payload.bin'],1);assert'crc'in v.stderr.lower()and not(w/'refused-payload.bin').exists()
 failures=[['--flatten-annotations'],['--flatten-annotations','--omit-navigation'],['--flatten-annotations','--omit-attachments'],['--omit-navigation','--omit-attachments'],[*flags,'--omit-navigation']]
 for number,options in enumerate(failures):
  target=w/f'refused-{number}.svg'
  for existing in [False,True]:
   if existing:target.write_bytes(b'preserved-target')
   run(['export-svg',source,1,2,target,*options],1);assert target.read_bytes()==b'preserved-target'if existing else not target.exists()
 pdf=PdfReader(a.assets/'svg-context.pdf',strict=True);assert len(pdf.pages)==2 and len(pdf.named_destinations)==2 and[v for vv in pdf.attachments.values()for v in vv]==[b'omitted payload189 secret'];assert source.read_bytes()==source_bytes and not list((w/'clean').iterdir());report.update(functionalPassed=True,old188DefaultSvgBytesExact=True,explicitEmptyOmissionBytesExact=True,metadataCountsAndNoPrivateNames=True,independentSelectedDocumentAndRelativeIndex=True,standaloneOmittedPayloadNotDecompressed=True,scope='Static page appearance only with separate explicit loss consent; node/pixel controls are against context-stripped page, not full document or HTML/browser acceptance. Existing CRC/content failures are not hidden or authenticated.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],calls=len(report['calls']),zeroTolerancePairs=len(report['pairs']))))
