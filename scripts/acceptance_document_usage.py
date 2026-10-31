#!/usr/bin/env python3
"""Real CJK DocUsage read/edit/merge/PDF checks; no Java product dependency."""
from pathlib import Path
import argparse,base64,copy,hashlib,json,os,subprocess,zipfile
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import IndirectObject,StreamObject,DictionaryObject,ArrayObject,ByteStringObject
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();R=Path(__file__).resolve().parent.parent;W=a.work_dir.resolve();W.mkdir(parents=True,exist_ok=False);clean=W/'clean';clean.mkdir();empty=W/'empty-path';empty.mkdir();Q='{http://www.ofdspec.org/2016}';base=R/'samples/documents/lzw-tiff/source.ofd';exe=a.published.resolve()/'Ofdrw.Cli';env=dict(PATH=str(empty),DOTNET_ROOT=str(a.dotnet_root.resolve()),DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',LANG='C.UTF-8');report=dict(functionalPassed=False,checks=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:report['expectedRefusals']+=1;assert not v.stdout
 return v
def save(name,value):
 out=W/(name+'.json');out.write_text(json.dumps(value,ensure_ascii=True,indent=2)+'\n');return out
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def xmlbytes(root):return E.tostring(root,encoding='utf-8',xml_declaration=True).replace(b'\r',b'&#13;')
def pack(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for name,raw in data.items():i=zipfile.ZipInfo(name,(1980,1,1,0,0,0));i.compress_type=zipfile.ZIP_DEFLATED;z.writestr(i,raw)
def usage(path,document=0):
 info=E.fromstring(parts(path)['OFD.xml']).findall(Q+'DocBody')[document].find(Q+'DocInfo');value=info.find(Q+'DocUsage');return None if value is None else(value.text or'')
def rgb(path):
 im=Image.open(path).convert('RGB');return im.size,im.tobytes()
def normalized_page_graph(page):
 seen={}
 def norm(x):
  if isinstance(x,IndirectObject):
   k=(x.idnum,x.generation)
   if k in seen:return['ref',seen[k]]
   seen[k]=len(seen);return['object',seen[k],norm(x.get_object())]
  if isinstance(x,StreamObject):return['stream',norm({k:v for k,v in x.items()if k not in['/Length','/Filter','/DecodeParms']}),hashlib.sha256(x.get_data()).hexdigest()]
  if isinstance(x,(dict,DictionaryObject)):return{k:norm(v)for k,v in sorted(x.items())}
  if isinstance(x,(list,ArrayObject)):return[norm(v)for v in x]
  if isinstance(x,(bytes,ByteStringObject)):return['bytes',bytes(x).hex()]
  if x is None or isinstance(x,(str,int,float,bool)):return x
  return str(x)
 return norm([page.get('/Contents'),page.get('/Resources'),list(page.mediabox)])
def inspect(path):return json.loads(run(['inspect-metadata',path]).stdout)
def view(path,count,raw,effective):
 v=inspect(path);assert v['Info'].get('DocUsage')==raw
 if raw is None:assert'DocUsageEffective'not in v
 else:assert v['DocUsageEffective']==effective
 pdf=PdfReader(path.with_suffix('.pdf'));assert len(pdf.pages)==count;assert E.fromstring(pdf.metadata['/OfdDocumentInfo0']).find(Q+'DocUsage').text==raw
 return v
try:
 classes=W/'java-classes';classes.mkdir();up=R/'tests/reference/upstream/DocUsage.java';assert hashlib.sha256(up.read_bytes()).hexdigest()=='22f5d280d40eb53ab7b53ec7f8bc92ae1224f955cd50132a77c31daf627ca2f2';run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,up,R/'tests/reference/DocUsageOracle.java'],external=True);run(['/usr/bin/java','-version'],external=True)
 control=save('control-plan',dict(modificationDate='2026-10-31',operations=[]));source_plan=save('set-usage',dict(modificationDate='2026-10-31',metadata=dict(docUsage='eBoOk'),operations=[]));run(['edit-ofd',control,W/'control.ofd',base]);run(['edit-ofd',source_plan,W/'source.ofd',base]);run(['edit-ofd',source_plan,W/'repeat.ofd',base]);assert(W/'source.ofd').read_bytes()==(W/'repeat.ofd').read_bytes();assert usage(W/'source.ofd')=='EBook';assert usage(W/'control.ofd')is None
 for label in['control','source']:run(['convert-pdf',W/(label+'.ofd'),W/(label+'.pdf')])
 v=view(W/'source.ofd',4,'EBook','EBook');save('source-info',v);left=PdfReader(W/'control.pdf');right=PdfReader(W/'source.pdf');assert[normalized_page_graph(p)for p in left.pages]==[normalized_page_graph(p)for p in right.pages];assert[p.extract_text()for p in left.pages]==[p.extract_text()for p in right.pages]
 for page in range(1,5):
  for label in['control','source']:run(['render',W/(label+'.ofd'),page,200,180,W/f'{label}-{page}.png'])
  assert rgb(W/f'control-{page}.png')==rgb(W/f'source-{page}.png')
 for tool in['pdftocairo','pdftoppm']:
  for label in['control','source']:run(['/usr/bin/'+tool,'-png','-singlefile','-f','1','-l','1','-scale-to-x','200','-scale-to-y','180',W/(label+'.pdf'),W/(tool+'-'+label)],external=True)
  assert rgb(W/(tool+'-control.png'))==rgb(W/(tool+'-source.png'))
 report.update(sourcePages=4,sourceMetadataOnlyIndependentPageGraphsAndUnicodeUnchanged=True,nativeAllFourPagesStrictZero=True,PDFCairoAndSplashSameRendererControlsStrictZero=True)
 operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)];edit=save('edit',dict(modificationDate='2026-10-31',metadata=dict(docUsage='EMagzine'),operations=operations));edit_control=save('edit-control',dict(modificationDate='2026-10-31',operations=operations));run(['edit-ofd',edit,W/'edited.ofd',W/'source.ofd']);run(['edit-ofd',edit_control,W/'edited-control.ofd',W/'control.ofd'])
 for label in['edited','edited-control']:run(['convert-pdf',W/(label+'.ofd'),W/(label+'.pdf')]);run(['render',W/(label+'.ofd'),2,180,200,W/(label+'.png')])
 assert rgb(W/'edited.png')==rgb(W/'edited-control.png');save('edited-info',view(W/'edited.ofd',5,'EMagzine','EMagzine'));assert[normalized_page_graph(p)for p in PdfReader(W/'edited.pdf').pages]==[normalized_page_graph(p)for p in PdfReader(W/'edited-control.pdf').pages]
 run(['merge-ofd',W/'implicit.ofd',W/'source.ofd',W/'edited.ofd'],1);assert not(W/'implicit.ofd').exists();run(['merge-ofd',W/'merged.ofd',W/'source.ofd',W/'edited.ofd','--metadata-source','2']);run(['convert-pdf',W/'merged.ofd',W/'merged.pdf']);save('merged-info',view(W/'merged.ofd',9,'EMagzine','EMagzine'));assert[p.extract_text()for p in PdfReader(W/'merged.pdf').pages]==[p.extract_text()for p in right.pages]+[p.extract_text()for p in PdfReader(W/'edited.pdf').pages]
 values=['',' \t eBoOk\r\n','Normal','EMagzine','ENewsPaper','EBooK','ENewſPaper','EMagzİne','EMagzıne','future-category','未来分类 𠀀','\u00a0EBook\u00a0','file:///nonexistent/ofdrw89-category-only','https://invalid.invalid/category','𠀀'*128];args=[base64.b64encode(s.encode()).decode()for s in values];answers=run(['/usr/bin/java','-cp',classes,'DocUsageOracle',*args],external=True).stdout.splitlines();assert len(answers)==len(values)
 for i,(raw,effective)in enumerate(zip(values,answers)):
  data=parts(base);root=E.fromstring(data['OFD.xml']);info=root.find(Q+'DocBody/'+Q+'DocInfo');e=E.SubElement(info,Q+'DocUsage');e.text=raw;data['OFD.xml']=xmlbytes(root);target=W/f'raw-{i}.ofd';pack(target,data);v=inspect(target);assert v['Info']['DocUsage']==raw and v['DocUsageEffective']==effective
  if raw=='future-category':
   assert not v['DocUsageIsKnown'];run(['edit-ofd',control,W/'unknown-kept.ofd',target]);assert usage(W/'unknown-kept.ofd')==raw;run(['convert-pdf',W/'unknown-kept.ofd',W/'unknown-kept.pdf']);assert E.fromstring(PdfReader(W/'unknown-kept.pdf').metadata['/OfdDocumentInfo0']).find(Q+'DocUsage').text==raw
 report['originalJavaFactoryRawXMLCases']=len(values)
 for label,patch,expected in[('clear',None,None),('explicit-normal','Normal','Normal')]:
  plan=save(label,dict(modificationDate='2026-10-31',metadata=dict(docUsage=patch),operations=[]));run(['edit-ofd',plan,W/(label+'.ofd'),W/'source.ofd']);assert usage(W/(label+'.ofd'))==expected
 for i,value in enumerate(['EMagazine','unknown',True,1,[],{},'u'*257,'\ud800','\0EBook','𠀀'*129]):
  plan=save('bad-plan-'+str(i),dict(modificationDate='2026-10-31',metadata=dict(docUsage=value),operations=[]));out=W/f'bad-plan-{i}.ofd';v=run(['edit-ofd',plan,out,W/'missing-source.ofd'],1);assert not out.exists()and'missing-source.ofd'not in v.stderr
 for i,mutate in enumerate([lambda e:E.SubElement(e,Q+'DocUsage'),lambda e:e.find(Q+'DocUsage').set('x','y'),lambda e:E.SubElement(e.find(Q+'DocUsage'),Q+'Nested'),lambda e:setattr(e.find(Q+'DocUsage'),'tag','{urn:foreign}DocUsage'),lambda e:setattr(e.find(Q+'DocUsage'),'text','u'*257)]):
  data=parts(W/'source.ofd');root=E.fromstring(data['OFD.xml']);mutate(root.find(Q+'DocBody/'+Q+'DocInfo'));data['OFD.xml']=xmlbytes(root);target=W/f'bad-xml-{i}.ofd';pack(target,data);run(['inspect-metadata',target],1)
 data=parts(W/'source.ofd');root=E.fromstring(data['OFD.xml']);E.SubElement(root.find(Q+'DocBody'),Q+'Signatures').text='must-not-read-signatures.xml';data['OFD.xml']=xmlbytes(root);pack(W/'signed.ofd',data);v=inspect(W/'signed.ofd');assert v['DeclaredSignatures']and not v['SignatureVerificationPerformed']
 for args,target in[(['convert-pdf',W/'signed.ofd',W/'signed.pdf'],W/'signed.pdf'),(['edit-ofd',control,W/'signed-edit.ofd',W/'signed.ofd'],W/'signed-edit.ofd'),(['merge-ofd',W/'signed-merged.ofd',W/'signed.ofd','--metadata-source','1'],W/'signed-merged.ofd')]:run(args,1);assert not target.exists()
 sentinel=W/'sentinel.ofd';sentinel.write_bytes(b'keep-existing');run(['edit-ofd',source_plan,sentinel,base],1);assert sentinel.read_bytes()==b'keep-existing';assert not list(clean.iterdir())
 report.update(functionalPassed=True,editedPages=5,mergedPages=9,unknownRawPreservedAndNormalFallbackExplicit=True,metadataSelectionRequired=True,plainDeclarationNotDRM=True,signatureState='NOT_VERIFIED',platform='Debian13Linuxx64',outputs={n:hashlib.sha256((W/n).read_bytes()).hexdigest()for n in['source.ofd','source.pdf','source-info.json','edited.ofd','edited.pdf','edited-info.json','merged.ofd','merged.pdf','merged-info.json']})
finally:(W/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=report['functionalPassed'],calls=len(report['checks']),expectedRefusals=report['expectedRefusals'],pages=[4,5,9])))
