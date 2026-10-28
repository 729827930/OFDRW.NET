#!/usr/bin/env python3
"""Actual annotated merge -> basic page edit -> OFD/PDF/PNG, with independent ZIP/XML/text/renderer oracles.
Only owned/OFL fixtures, .NET product apphost and previously audited test-only tools are used.
"""
import argparse,base64,hashlib,json,os,pathlib,platform,posixpath,shutil,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};q='{http://www.ofdspec.org/2016}';report={'checks':[],'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'pdfUaTested':False,'scope':'separate supported rectangle annotations carried by ordered merge and basic page editing; no annotation composition/rotation/general appearances/signing/redaction claim'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def parts(p):
 with zipfile.ZipFile(p)as z:return{n:z.read(n)for n in z.namelist()}
def package(name,values):
 with zipfile.ZipFile(work/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in values.items():z.writestr(n,b)
def loc(directory,value):return posixpath.normpath(value.lstrip('/')if value.startswith('/')else posixpath.join(directory,value))
def annots(path):
 pp=parts(path);ofd=ET.fromstring(pp['OFD.xml']);docpath=ofd.find(q+'DocBody/'+q+'DocRoot').text;doc=ET.fromstring(pp[docpath]);index=loc(posixpath.dirname(docpath),doc.find(q+'Annotations').text);result={}
 for page in ET.fromstring(pp[index]):
  part=loc(posixpath.dirname(index),page.find(q+'FileLoc').text);result[int(page.attrib['PageID'])]=list(ET.fromstring(pp[part]))
 return[result[int(e.attrib['ID'])]for e in doc.find(q+'Pages')]
def semantic(a):
 x=ET.fromstring(ET.tostring(a));x.attrib.pop('ID');x.find('.//'+q+'PathObject').attrib.pop('ID');x.find('.//'+q+'FillColor').attrib.pop('ColorSpace',None);return ET.tostring(x)
def text(page):return''.join(page.extract_text().split())
def plan(ops,name='edited',sources=('merged.ofd','source-b.ofd'),expected=0,metadata=True):
 v={'modificationDate':'2026-10-28','operations':ops}
 if metadata:v['metadata']={'title':'OFDRW.NET owned annotated page workflow'}
 (work/(name+'.json')).write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',*sources],expected)
try:
 assets=pathlib.Path(a.test_assets)
 for src,dst in[('annotation-merge-a.ofd','source-a.ofd'),('annotation-merge-b.ofd','source-b.ofd'),('annotation-multidoc.ofd','multidoc.ofd')]:shutil.copyfile(assets/src,work/dst)
 hashes={name:sha(work/name)for name in['source-a.ofd','source-b.ofd','multidoc.ofd']};run(['merge-ofd','merged.ofd','source-a.ofd','source-b.ofd']);run(['merge-ofd','from-multidoc.ofd','multidoc.ofd']);assert(work/'merged.ofd').read_bytes()==(work/'from-multidoc.ofd').read_bytes();run(['merge-ofd','repeat-merged.ofd','source-a.ofd','source-b.ofd']);assert(work/'merged.ofd').read_bytes()==(work/'repeat-merged.ofd').read_bytes()
 ops=[{'action':'duplicate','page':1,'before':5},{'action':'insert','source':2,'pages':[2],'before':2},{'action':'move','page':6,'to':1},{'action':'remove','pages':[2,6]},{'action':'reorder','pages':[4,1,3,2]},{'action':'crop','page':1,'box':[25,38,60,30]}];plan(ops);plan(ops,'repeat-edited');assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();run(['inspect-annots','edited.ofd']);expectedMerged=[('source-a',1),('source-a',2),('source-b',1),('source-b',2)];expectedEdited=[('source-b',1),('source-a',1),('source-a',2),('source-b',2)];sources={n:annots(work/(n+'.ofd'))for n in['source-a','source-b']}
 for name,expected in[('merged',expectedMerged),('edited',expectedEdited)]:
  actual=annots(work/(name+'.ofd'));assert len(actual)==4
  for page,(source,num)in zip(actual,expected):assert[semantic(x)for x in page]==[semantic(x)for x in sources[source][num-1]]
  pp=parts(work/(name+'.ofd'));ids=[int(e.attrib['ID'])for n,b in pp.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(ids)==len(set(ids));doc=ET.fromstring(pp['Doc_0/Document.xml']);assert int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)==max(ids)and doc.find(q+'CommonData/'+q+'DefaultCS')is None
  # Check every copied annotation color refers to an explicit output RGB8 document resource, never page-gray shadow.
  colors={int(e.attrib['ID']):e for n,b in pp.items()if n.startswith('Doc_0/Resources/')for e in ET.fromstring(b).iter(q+'ColorSpace')}
  for page in actual:
   for annotation in page:cs=int(annotation.find('.//'+q+'FillColor').attrib['ColorSpace']);assert colors[cs].attrib['Type']=='RGB'and colors[cs].attrib.get('BitsPerComponent','8')=='8'
  run(['convert-pdf',name+'.ofd',name+'-no-consent.pdf'],1);assert not(work/(name+'-no-consent.pdf')).exists()
 for name in['source-a','source-b','merged','edited']:run(['convert-pdf',name+'.ofd',name+'.pdf','--flatten-annotations'])
 pdf={n:PdfReader(work/(n+'.pdf'),strict=True)for n in['source-a','source-b','merged','edited']}
 for name,expected in[('merged',expectedMerged),('edited',expectedEdited)]:assert[text(p)for p in pdf[name].pages]==[text(pdf[s].pages[n-1])for s,n in expected]
 for page in pdf['edited'].pages:assert'/Annots'not in page
 ppA=parts(work/'source-a.ofd');ppB=parts(work/'source-b.ofd');ppM=parts(work/'edited.ofd');binary=lambda pp:{hashlib.sha256(v).hexdigest()for n,v in pp.items()if not n.endswith('.xml')};assert binary(ppA)|binary(ppB)==binary(ppM)
 pixels={}
 for name,count in[('source-a',2),('source-b',2),('merged',4),('edited',4)]:
  for page in range(1,count+1):
   w,h=(480,240)if(name,page)==('edited',1)else(800,640);run(['render',name+'.ofd',page,w,h,f'{name}-{page}-native.png'])
   for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',page,'-l',page,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,name+'.pdf',f'{name}-{page}-{tool}'],native=False)
 for name,expected in[('merged',expectedMerged),('edited',expectedEdited)]:
  for page,(src,num)in enumerate(expected,1):
   for renderer in['native','pdftocairo','pdftoppm']:
    source=Image.open(work/f'{src}-{num}-{renderer}.png').convert('RGB');actual=Image.open(work/f'{name}-{page}-{renderer}.png').convert('RGB');source=source.crop((200,304,680,544))if(name,page)==('edited',1)else source;same=source.size==actual.size and source.tobytes()==actual.tobytes();pixels[f'{name}-{page}-{renderer}']={'pixelBufferExactToOriginalSourceViewport':same,'cropPixels':[200,304,680,544]if(name,page)==('edited',1)else None};assert same,(name,page,renderer)
 report['pixelPreservation']=pixels;report['sourceOfdTextFontsImagesAnnotationsPreserved']=True;report['mergedTwoReadersEqualsOriginalMultiDocSelectionBytes']=True
 # Reopen edited package into a new annotation-aware editor. ReadOnly stays metadata; same document page selection copies it.
 plan([],name='reopened',sources=('edited.ofd',),metadata=False);run(['convert-pdf','reopened.ofd','reopened.pdf','--flatten-annotations']);assert[text(p)for p in PdfReader(work/'reopened.pdf',strict=True).pages]==[text(p)for p in pdf['edited'].pages]
 # All composition paths remain explicit Unsupported for declared annotation input, including index-only and mixed editor branches.
 objectId=json.loads(run(['inspect-objects','merged.ofd',1]).stdout)['Objects'][0]['Id']
 for i,op in enumerate([{'action':'rotate','page':1,'degrees':90},{'action':'overlay','page':1,'source':2,'sourcePage':1},{'action':'transform-object','page':1,'object':objectId,'matrix':[1,0,0,1,1,0]},{'action':'set-appearance','page':1,'object':objectId,'alpha':128},{'action':'replace-text','page':1,'object':objectId,'text':'中文'}]):plan([op],f'unsupported-{i}',expected=1);assert not(work/f'unsupported-{i}.ofd').exists()
 malformed=parts(work/'source-a.ofd');idx=next(n for n in malformed if'/Annots/'in n and b'<ofd:Annot 'in malformed[n]);x=ET.fromstring(malformed[idx]);x[0].set('Type','Link');malformed[idx]=ET.tostring(x,encoding='utf-8');package('unknown.ofd',malformed);plan([{'action':'remove','pages':[1]}],'unknown-unselected',sources=('unknown.ofd',),expected=1);assert not(work/'unknown-unselected.ofd').exists()
 signed=parts(work/'source-b.ofd');x=ET.fromstring(signed['OFD.xml']);ET.SubElement(x.find(q+'DocBody'),q+'Signatures').text='missing.xml';signed['OFD.xml']=ET.tostring(x,encoding='utf-8');package('signed.ofd',signed);run(['merge-ofd','signed-output.ofd','source-a.ofd','signed.ofd'],1);assert not(work/'signed-output.ofd').exists()
 (work/'protected.ofd').write_bytes(b'owned sentinel');plan(ops,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'owned sentinel';assert all(sha(work/n)==h for n,h in hashes.items())
 cp=pathlib.Path(a.java_classpath).read_text().strip();classes=work/'java-classes';classes.mkdir();run(['java','-Duser.home='+str(work/'java-home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-source','8','-target','8','-cp',cp,'-d',classes,root/'scripts/reference/AnnotationRead.java'],native=False)
 for name in['merged','edited']:
  r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'AnnotationRead',work/(name+'.ofd')],native=False);rows=[s.split('\t')for s in r.stdout.splitlines()if s.startswith('ANNOT\t')];assert len(rows)==6 and r.stdout.strip().endswith('OK\t4\t4\t6');assert all(row[6]=='2020-02-03'for row in rows);report[name+'OriginalJavaAnnotationReader']={'stdout':r.stdout,'count':len(rows)}
 report['passed']=True
 if a.export_samples:
  target=root/'samples/documents/annotated-pages';target.mkdir(parents=True,exist_ok=True)
  for src,dst in[('source-a.ofd','source-a.ofd'),('source-b.ofd','source-b.ofd'),('edited.json','edit-plan.json'),('merged.ofd','merged.ofd'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/src,target/dst)
  shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt',target/'FONT-LICENSE.txt');names=['source-a.ofd','source-b.ofd','edit-plan.json','merged.ofd','edited.ofd','edited.pdf','preview.png','FONT-LICENSE.txt'];manifest={'scope':report['scope'],'data':'Self-generated authored text/pixels plus unchanged audited OFL LayoutCJK font; no personal data','fontSHA256':hashlib.sha256(next(v for n,v in ppA.items()if n.endswith('.otf'))).hexdigest(),'expectedAnnotationRemarks':[[x.find(q+'Remark').text for x in p]for p in annots(work/'edited.ofd')],'expectedLogicalText':[text(p)for p in pdf['edited'].pages],'files':[{'path':n,'bytes':(target/n).stat().st_size,'sha256':sha(target/n)}for n in names]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');assert sum(p.stat().st_size for p in target.iterdir()if p.is_file())<640*1024
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
