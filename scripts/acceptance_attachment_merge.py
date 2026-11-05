#!/usr/bin/env python3
"""Independent ZIP/XML and PDF checks for explicit scoped attachment merge.
No SDK calls, browser, payload execution, external resource access or font downloads.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,hashlib,importlib.metadata,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as ET
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Source dev-env.sh with certificate generation disabled and an absolute CLI Home')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));assets=a.assets.resolve()/'attachment-merge';ns={'o':'http://www.ofdspec.org/2016'}
r=dict(passed=False,calls=[],catalogs=[],pdfPages=0,pairs=[],wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n) for n in ['Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def resolve(base,path):return posixpath.normpath(path.lstrip('/') if path.startswith('/') else posixpath.join(posixpath.dirname(base),path))
def catalog(path):
 with zipfile.ZipFile(path) as z:
  root=ET.fromstring(z.read('OFD.xml'));doc=resolve('OFD.xml',root.find('o:DocBody/o:DocRoot',ns).text);d=ET.fromstring(z.read(doc));index=resolve(doc,d.find('o:Attachments',ns).text);rows=[]
  for element in ET.fromstring(z.read(index)):
   loc=element.find('o:FileLoc',ns);payload=z.read(resolve(index,loc.text)) if loc is not None else None;rows.append((dict(element.attrib),payload))
  text=[''.join(ET.fromstring(z.read(resolve(doc,e.attrib['BaseLoc']))).itertext()) for e in d.find('o:Pages',ns)]
 r['catalogs'].append(dict(file=path.name,entries=[dict(metadata=m,sha256=hashlib.sha256(b).hexdigest() if b is not None else None) for m,b in rows]));return rows,text

def pdf(path,expected,rows):
 reader=PdfReader(path,strict=True);assert len(reader.pages)==len(expected)
 for page,text in zip(reader.pages,expected):assert (page.extract_text() or '').strip()==text;r['pdfPages']+=1
 names=reader.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'];assert len(names)==2*len(rows)
 for i,(meta,payload) in enumerate(rows):
  spec=names[2*i+1].get_object();actual=ET.fromstring(str(spec['/OfdAttachment']['/XML']));assert actual.attrib==meta;assert spec['/EF']['/F'].get_object().get_data()==payload
 return reader

def pixels(path):
 with Image.open(path) as im:return im.convert('RGBA').size,im.convert('RGBA').tobytes()
def compare(label,x,y):
 sx,bx=pixels(x);sy,by=pixels(y);assert sx==sy;d=[abs(a-b) for a,b in zip(bx,by)];r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0));assert not any(d)
def cairo(path,page,prefix):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','120','-scale-to-y','80',str(path),str(prefix)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
try:
 source=[assets/'a.ofd',assets/'b.ofd'];original=[catalog(f)[0][0] for f in source];hashes=[hashlib.sha256(f.read_bytes()).hexdigest() for f in source]
 output=w/'merged.ofd';trace=json.loads(run(['merge-pages',assets/'merge.json',output,*source]));assert trace['PageCount']==3
 assert trace['AttachmentIdentities']==[dict(Selection=1,Source=1,Document=1,OriginalId='1',OutputId='attachment-1-1'),dict(Selection=2,Source=2,Document=1,OriginalId='1',OutputId='attachment-2-1')]
 rows,text=catalog(output);assert len(rows)==2
 for i,((meta,data),(old,raw)) in enumerate(zip(rows,original)):
  assert {k:v for k,v in meta.items() if k!='ID'}=={k:v for k,v in old.items() if k!='ID'} and data==raw;assert meta['ID']==f'attachment-{i+1}-1'
  extracted=w/f'payload-{i}.bin';run(['extract-attachment',output,meta['ID'],extracted]);assert extracted.read_bytes()==raw
 assert [hashlib.sha256(f.read_bytes()).hexdigest() for f in source]==hashes
 # No filename extraction from display names such as ../中文附件.txt.
 assert not list((w/'clean').iterdir())
 duplicate=w/'duplicate.ofd';run(['merge-pages',assets/'merge.json',duplicate,*source]);assert duplicate.read_bytes()==output.read_bytes()
 badplan=w/'bad.json';sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel')
 for value in [False,'true',None]:
  plan=json.loads((assets/'merge.json').read_text());plan['namespaceAttachments']=value;badplan.write_text(json.dumps(plan));run(['merge-pages',badplan,sentinel,*source],1);assert sentinel.read_bytes()==b'caller sentinel'
 badplan.write_text('{"namespaceAttachments":true,"namespaceAttachments":true,"selections":[{"source":1}]}');run(['merge-pages',badplan,sentinel,*source],1);assert sentinel.read_bytes()==b'caller sentinel'
 run(['merge-ofd',sentinel,*source],1);assert sentinel.read_bytes()==b'caller sentinel'
 missing=w/'without-consent.pdf';run(['convert-pdf',output,missing],1);assert not missing.exists()
 mergedpdf=w/'merged.pdf';run(['convert-pdf',output,mergedpdf,'--embed-attachments']);pdf(mergedpdf,['中文表单1','中文表单2','中文表单1'],rows)
 editplan=w/'edit.json';editplan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='duplicate',page=2,before=4)])));edited=w/'edited.ofd';run(['edit-ofd',editplan,edited,output]);erows,_=catalog(edited);assert erows==rows
 epdf=w/'edited.pdf';run(['convert-pdf',edited,epdf,'--embed-attachments']);pdf(epdf,['中文表单1','中文表单2','中文表单1','中文表单2'],rows)
 for i,s in enumerate(source):
  run(['render',s,1,120,80,w/f'source-{i}.png']);run(['convert-pdf',s,w/f'source-{i}.pdf','--embed-attachments']);pdf(w/f'source-{i}.pdf',[f'中文表单{i+1}'],[original[i]]);cairo(w/f'source-{i}.pdf',1,w/f'source-{i}-cairo')
 for label,ofd,pdfpath,order in [('merged',output,mergedpdf,[0,1,0]),('edited',edited,epdf,[0,1,0,1])]:
  for page,index in enumerate(order,1):
   run(['render',ofd,page,120,80,w/f'{label}-{page}.png']);compare(f'{label}/{page}/Native',w/f'{label}-{page}.png',w/f'source-{index}.png');cairo(pdfpath,page,w/f'{label}-{page}-cairo');compare(f'{label}/{page}/Cairo',w/f'{label}-{page}-cairo.png',w/f'source-{index}-cairo.png')
 r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed'] else 1)
