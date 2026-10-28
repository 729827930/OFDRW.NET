#!/usr/bin/env python3
"""Owned/OFL real annotation file acceptance. Test-only Python/Java/Poppler, no product Java dependency."""
import argparse,base64,hashlib,json,os,pathlib,platform,shutil,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageChops
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};q='{http://www.ofdspec.org/2016}';report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'pdfUaTested':False,'checks':[],'scope':'one filled rectangle Path per annotation, ordered separate index/PageAnnot, explicit static PDF flatten, original annotation Reader and independent pixel/text/file oracles; not interactive PDF/general annotations/redaction'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def sha(path):return hashlib.sha256(path.read_bytes()).hexdigest()
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def package(name,values):
 with zipfile.ZipFile(work/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in values.items():z.writestr(n,b)
def plan(ops,name='edited',source='source.ofd',expected=0):
 (work/(name+'.json')).write_text(json.dumps({'ModificationDate':'2026-10-28','Operations':ops},ensure_ascii=False,indent=2)+'\n');return run(['edit-annots',name+'.json',name+'.ofd',source],expected)
def rectangle(page,boundary,color,remark):return{'Action':'add','Page':page,'Boundary':boundary,'Color':color,'Creator':'OFDRW.NET contributors','LastModDate':'2026-10-28','Remark':remark,'ReadOnly':False}
def text(page):return''.join(page.extract_text().split())
try:
 shutil.copyfile(pathlib.Path(a.test_assets)/'annotation-source.ofd',work/'source.ofd');sourcehash=sha(work/'source.ofd');source=parts(work/'source.ofd');ops=[rectangle(1,[12,35,28,12],[240,100,20,160],'第一条 中文注释'),rectangle(1,[24,39,25,12],[60,210,80,160],'第二条 rectangle order'),rectangle(2,[32,65,30,13],[70,60,240,160],'非零页面原点')];added=json.loads(plan(ops).stdout)['AddedIds'];run(['inspect','edited.ofd']);inspection=json.loads(run(['inspect-annots','edited.ofd']).stdout);assert len(inspection)==1 and len(inspection[0]['Pages'])==2
 output=parts(work/'edited.ofd');docpath='Doc_0/Document.xml';doc=ET.fromstring(output[docpath]);before=ET.fromstring(source[docpath]);pageids=[int(e.attrib['ID'])for e in before.find(q+'Pages')];assert[int(p['PageID'])for p in inspection[0]['Pages']]==pageids
 for name,data in source.items():
  if name not in['OFD.xml',docpath]:assert output[name]==data,name
 assert[int(e.attrib['ID'])for e in doc.find(q+'Pages')]==pageids
 knownids=[int(e.attrib['ID'])for n,b in output.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(knownids)==len(set(knownids))and max(knownids)==int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)
 run(['convert-pdf','edited.ofd','without-consent.pdf'],1);assert not(work/'without-consent.pdf').exists();run(['convert-pdf','source.ofd','source.pdf']);run(['convert-pdf','edited.ofd','edited.pdf','--flatten-annotations']);original=PdfReader(work/'source.pdf',strict=True);pdf=PdfReader(work/'edited.pdf',strict=True);assert len(original.pages)==len(pdf.pages)==2
 for p0,p1 in zip(original.pages,pdf.pages):assert text(p0)==text(p1)and'/Annots'not in p1 and len(text(p0))==13
 report['pdfText']={'source':[text(p0)for p0 in original.pages],'flattened':[text(p1)for p1 in pdf.pages],'searchableBodyUnchanged':True,'remarkExportedAsInteractiveComment':False}
 pixels={}
 for page in[1,2]:
  origin=(0,0)if page==1 else(20,30)
  for name in['source','edited']:
   run(['render',name+'.ofd',page,800,640,f'{name}-{page}-native.png'])
   for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',page,'-l',page,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,name+'.pdf',f'{name}-{page}-{tool}'],native=False)
  for renderer in['native','pdftocairo','pdftoppm']:
   image=Image.open(work/f'source-{page}-{renderer}.png').convert('RGBA');expected=image.copy()
   for op in[op for op in ops if op['Page']==page]:
    x,y,w,h=op['Boundary'];box=tuple(round(v*8)for v in[x-origin[0],y-origin[1],w,h]);layer=Image.new('RGBA',image.size,(0,0,0,0));ImageDraw.Draw(layer).rectangle([box[0],box[1],box[0]+box[2]-1,box[1]+box[3]-1],fill=tuple(op['Color']));expected=Image.alpha_composite(expected,layer)
   actual=Image.open(work/f'edited-{page}-{renderer}.png').convert('RGB');expected=expected.convert('RGB');expected.save(work/f'oracle-{page}-{renderer}.png');maximum=0
   for op in[op for op in ops if op['Page']==page]:
    x,y,w,h=op['Boundary'];roi=(round((x-origin[0])*8)+1,round((y-origin[1])*8)+1,round((x-origin[0]+w)*8)-1,round((y-origin[1]+h)*8)-1);difference=ImageChops.difference(actual.crop(roi),expected.crop(roi));maximum=max(maximum,max(v[1]for v in difference.getextrema()))
   assert maximum<=1,(page,renderer,maximum);pixels[f'{page}-{renderer}']={'interiorChannelMaxError':maximum,'maximumAllowed':1,'oracle':'independent Pillow RGBA source-over on original renderer base control, half-open rectangles at known page-world origins; pixel interiors exclude one raster boundary pixel'}
 report['annotationAlphaOrderAndOriginPixels']=pixels
 # Validate deterministic builds, update position, cross-page append, repeat rejection and removal of empty index.
 plan(ops,'repeat');assert(work/'repeat.ofd').read_bytes()==(work/'edited.ofd').read_bytes();update=rectangle(1,[15,34,26,10],[20,80,240,200],'更新 Unicode 注释');update.update(Action='update',Id=added[0]);result=plan([update,{'Action':'move','Page':1,'Id':added[0],'Destination':2}],'moved','edited.ofd');moved=json.loads(run(['inspect-annots','moved.ofd']).stdout)[0]['Pages'];assert[[v['ID']for v in p['Annotations']]for p in moved]==[[added[1]],[added[2],added[0]]];run(['convert-pdf','moved.ofd','moved.pdf','--flatten-annotations']);assert[text(p)for p in PdfReader(work/'moved.pdf',strict=True).pages]==[text(p)for p in pdf.pages]
 plan([{'Action':'move','Page':1,'Id':added[0],'Destination':2}],'bad-move','moved.ofd',1);assert not(work/'bad-move.ofd').exists();plan([{'Action':'remove','Page':1,'Id':added[1]},{'Action':'remove','Page':2,'Id':added[2]},{'Action':'remove','Page':2,'Id':added[0]}],'removed','moved.ofd');assert json.loads(run(['inspect-annots','removed.ofd']).stdout)[0]['Pages']==[];run(['convert-pdf','removed.ofd','removed.pdf']);plan([{'Action':'remove','Page':1,'Id':added[1]}],'bad-remove','removed.ofd',1);assert not(work/'bad-remove.ofd').exists()
 # Strict output refusal: whole plans do not create partial files, source bytes unchanged.
 badops=[dict(ops[0],Boundary=[1,2,0,10]),dict(ops[0],Color=[1,2,3,256]),dict(ops[0],Creator=''),dict(ops[0],LastModDate='2026-1-2'),dict(ops[0],Page=99),dict(ops[0],Type='Highlight'),{'Action':'unknown','Page':1},{'Action':'remove','Page':1,'Id':added[0],'Visible':False}]
 for i,op in enumerate(badops):plan([ops[0],op],f'bad-{i}',expected=1);assert not(work/f'bad-{i}.ofd').exists()
 (work/'duplicate.json').write_text('{"ModificationDate":"2026-10-28","Operations":[],"Operations":[]}');run(['edit-annots','duplicate.json','duplicate.ofd','source.ofd'],1);assert not(work/'duplicate.ofd').exists()
 (work/'protected.ofd').write_bytes(b'protected');plan(ops,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'protected';run(['edit-annots','edited.json','source.ofd','source.ofd'],1);assert sha(work/'source.ofd')==sourcehash
 locked=dict(ops[0]);del locked['ReadOnly'];lockedid=json.loads(plan([locked],'locked').stdout)['AddedIds'][0];assert json.loads(run(['inspect-annots','locked.ofd']).stdout)[0]['Pages'][0]['Annotations'][0]['Rectangle']['ReadOnly']is True;unlock=dict(update,Id=lockedid);plan([unlock],'cannot-unlock','locked.ofd',1);assert not(work/'cannot-unlock.ofd').exists()
 signed=dict(source);sx=ET.fromstring(signed['OFD.xml']);ET.SubElement(sx.find(q+'DocBody'),q+'Signatures').text='Signs/Signatures.xml';signed['OFD.xml']=ET.tostring(sx,encoding='utf-8');package('signed.ofd',signed);plan(ops,'signed-output','signed.ofd',1);run(['render','signed.ofd',1,800,640,'signed.png'],1);assert not(work/'signed-output.ofd').exists()and not(work/'signed.png').exists()
 malformed=dict(output);badpart=inspection[0]['Pages'][0]['PartPath'];mx=ET.fromstring(malformed[badpart]);mx[0].set('Visible','false');mx[0].set('Print','false');malformed[badpart]=ET.tostring(mx,encoding='utf-8');package('malformed-invisible.ofd',malformed);run(['render','malformed-invisible.ofd',1,800,640,'malformed.png'],1);run(['convert-pdf','malformed-invisible.ofd','malformed.pdf','--flatten-annotations'],1);assert not(work/'malformed.png').exists()and not(work/'malformed.pdf').exists()
 emptyindex=dict(source);ex=ET.fromstring(emptyindex[docpath]);ET.SubElement(ex,q+'Annotations').text='/EmptyAnnotations.xml';emptyindex[docpath]=ET.tostring(ex,encoding='utf-8');emptyindex['EmptyAnnotations.xml']=ET.tostring(ET.Element(q+'Annotations'),encoding='utf-8');package('empty-index.ofd',emptyindex);run(['convert-pdf','empty-index.ofd','empty-index-no-consent.pdf'],1);run(['convert-pdf','empty-index.ofd','empty-index.pdf','--flatten-annotations']);assert not(work/'empty-index-no-consent.pdf').exists()and(work/'empty-index.pdf').read_bytes()==(work/'source.pdf').read_bytes()
 # Pinned Java annotation model and resource locator, not a reimplementation of index reading.
 cp=pathlib.Path(a.java_classpath).read_text().strip();classes=work/'java-classes';classes.mkdir();run(['java','-Duser.home='+str(work/'java-home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-source','8','-target','8','-cp',cp,'-d',classes,root/'scripts/reference/AnnotationRead.java'],native=False)
 jr=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'AnnotationRead',work/'edited.ofd'],native=False);rows=[line.split('\t')for line in jr.stdout.splitlines()if line.startswith('ANNOT\t')];assert len(rows)==3 and jr.stdout.strip().endswith('OK\t2\t2\t3')
 for row,op,id in zip(rows,ops,added):
  assert int(row[1])==pageids[op['Page']-1]and int(row[2])==id and row[3]=='Path'and row[4:7]==['true','false','2026-10-28']and base64.b64decode(row[7]).decode()==op['Creator']and base64.b64decode(row[8]).decode()==op['Remark'];appearance=ET.fromstring(base64.b64decode(row[9]));assert list(map(float,appearance.attrib['Boundary'].split()))==op['Boundary']
 report['originalJavaAnnotationRead']={'stdout':jr.stdout,'pinnedCommit':'cfff87a210109080fbdf2bdf4025da5c3a70d3a3','actualAnnotationCount':len(rows),'independentOfManagedReader':True}
 run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'edited.ofd'],native=False);report['passed']=True
 if a.export_samples:
  target=root/'samples/documents/annotations';target.mkdir(parents=True,exist_ok=True)
  for src,dst in[('source.ofd','source.ofd'),('edited.json','edit-plan.json'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/src,target/dst)
  shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt',target/'FONT-LICENSE.txt');font=next(v for n,v in source.items()if n.endswith('.otf'));manifest={'scope':report['scope'],'data':'Self generated; no personal data','font':'Unmodified audited renamed OFL LayoutCJK test subset, embedded inside OFD only','fontSHA256':hashlib.sha256(font).hexdigest(),'annotationIds':added,'expectedLogicalText':[text(p)for p in pdf.pages],'generator':'EighteenthTests.Source + scripts/acceptance_annotations.py','files':[{'path':name,'bytes':(target/name).stat().st_size,'sha256':sha(target/name)}for name in['source.ofd','edit-plan.json','edited.ofd','edited.pdf','preview.png','FONT-LICENSE.txt']]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');assert sum(f.stat().st_size for f in target.iterdir()if f.is_file())<512*1024
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
