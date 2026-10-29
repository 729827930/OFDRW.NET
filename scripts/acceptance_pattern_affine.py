#!/usr/bin/env python3
"""Actual published CLI workflow for bounded affine lattice patterns. No Java/runtime dependencies.
Independent exact lexical geometry and raw PDF controls live in the retained review evidence.
"""
import argparse,copy,hashlib,json,os,pathlib,shutil,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v
def plan(name,ops):
 f=work/(name+'.json');f.write_text(json.dumps({'modificationDate':'2026-10-29','operations':ops},indent=2)+'\n');return f
def pdf(name):run(['convert-pdf',work/(name+'.ofd'),work/(name+'.pdf')])
def image(name,page,w,h,label=None):
 path=work/((label or name)+'.png');run(['render',work/(name+'.ofd'),page,w,h,path]);return Image.open(path).convert('RGB')
def diff(left,right,tolerance=0):
 assert left.size==right.size;values=[abs(a-b)for a,b in zip(left.tobytes(),right.tobytes())];return{'maxError':max(values),'differentChannels':sum(v>tolerance for v in values),'tolerance':tolerance,'passed':all(v<=tolerance for v in values)}
def package(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
try:
 for label,file in [('source','affine-pattern-source.ofd'),('plain','affine-pattern-plain.ofd')]:shutil.copyfile(a.test_assets/file,work/(label+'.ofd'))
 for label in ['source','plain']:run(['inspect',work/(label+'.ofd')]);run(['inspect-paints',work/(label+'.ofd')]);pdf(label)
 run(['convert-pdf',work/'source.ofd',work/'source.pdf'],1)
 source=image('source',1,160,120);plain=image('plain',1,80,64)
 for label in ['source','plain']:
  ep=plan(label+'-edit',[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]);run(['edit-ofd',ep,work/(label+'-edited.ofd'),work/(label+'.ofd')]);pdf(label+'-edited')
 pe=image('plain-edited',2,64,80,'plain-quarter');se=image('source-edited',2,120,160,'source-quarter')
 r['plainQuarterTurn']=diff(plain.transpose(Image.Transpose.ROTATE_270),pe);assert r['plainQuarterTurn']['passed'];r['mixedQuarterTurn']=diff(source.transpose(Image.Transpose.ROTATE_270),se)
 cp=plan('crop',[{'action':'crop','page':1,'box':[7,7,30,24]}]);run(['edit-ofd',cp,work/'cropped.ofd',work/'plain.ofd']);pdf('cropped');cropped=image('cropped',1,60,48);r['plainCrop']=diff(plain.crop((10,8,70,56)),cropped);assert r['plainCrop']['passed']
 run(['merge-ofd',work/'merged.ofd',work/'source.ofd',work/'source-edited.ofd']);run(['merge-ofd',work/'repeat-merged.ofd',work/'source.ofd',work/'source-edited.ofd']);assert(work/'merged.ofd').read_bytes()==(work/'repeat-merged.ofd').read_bytes();pdf('merged');merged=image('merged',2,160,120,'merged-page2');r['mergedPagePixels']=diff(source,merged);assert r['mergedPagePixels']['passed']
 data=package(work/'plain.ofd');page=E.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);owner=page.find(q+'Content/'+q+'Layer/'+q+'PathObject');oid=int(owner.attrib['ID']);originalCTM=owner.find(q+'FillColor/'+q+'Pattern').attrib['CTM'];op=plan('object',[{'action':'transform-object','page':1,'object':oid,'matrix':[1,.125,0,1,0,1]},{'action':'set-appearance','page':1,'object':oid,'alpha':128}]);run(['edit-ofd',op,work/'object-edited.ofd',work/'plain.ofd']);pdf('object-edited');image('object-edited',1,80,64);changed=E.fromstring(package(work/'object-edited.ofd')['Doc_0/Pages/Page_0/Content.xml']);targets=changed.findall(q+'Content/'+q+'Layer/'+q+'PathObject');assert len(targets)==4 and targets[0].attrib['Alpha']=='128';assert targets[0].find(q+'FillColor/'+q+'Pattern').attrib['CTM']==originalCTM;assert [n.find(q+'FillColor/'+q+'Pattern').attrib['CTM']for n in targets]==[n.find(q+'FillColor/'+q+'Pattern').attrib['CTM']for n in page.findall(q+'Content/'+q+'Layer/'+q+'PathObject')]
 r['texts']={name:[pg.extract_text()for pg in PdfReader(work/(name+'.pdf'),strict=True).pages]for name in ['source','source-edited','merged']};assert r['texts']['source']==['中文测试']and r['texts']['source-edited']==['中文测试','中文测试']and r['texts']['merged']==['中文测试']*3
 ids=[];metadata=[]
 for name in ['plain','source','plain-edited','source-edited','cropped','merged','object-edited']:
  data=package(work/(name+'.ofd'));values=[]
  for path,raw in data.items():
   if path.endswith('.xml'):values.extend(n.attrib['ID']for n in E.fromstring(raw).iter()if'ID'in n.attrib)
  assert len(values)==len(set(values)),name;ids.append({'file':name+'.ofd','uniqueIds':len(values)})
  reader=PdfReader(work/(name+'.pdf'),strict=True);patterns={}
  for pg in reader.pages:
   for key,ref in pg['/Resources'].get('/Pattern',{}).items():
    o=ref.get_object();assert o['/PatternType']==1 and o['/PaintType']==1 and'/Subtype /Image'not in o.get_data().decode('ascii');patterns[key]={'matrix':list(map(float,o['/Matrix'])),'bbox':list(map(float,o['/BBox'])),'steps':[float(o['/XStep']),float(o['/YStep'])]}
  assert patterns;metadata.append({'file':name+'.pdf','pages':len(reader.pages),'patterns':patterns})
 r['uniqueOFDIdentities']=ids;r['independentPDFStructures']=metadata
 # Both independent PDF backends must actually decode the CJK/image/affine vector file.
 for backend in ['pdftocairo','pdftoppm']:
  for name in ['source','plain']:
   prefix=work/(name+'-'+backend);run([backend,'-png','-singlefile','-r','50',work/(name+'.pdf'),prefix],external=True);im=Image.open(prefix.with_suffix('.png'));im.load();assert im.width>0 and im.height>0
 r['functionalPassed']=True;r['currentMixedNativeCovariancePassed']=r['mixedQuarterTurn']['passed'];r['scope']='Object/Normal single opaque RGB polygon cell, bounded affine lattice before owner frame. Functional workflow and current covariance; no full visual parity claim.'
except Exception as ex:r['error']=str(ex)
(work/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in r.items()if k not in ['checks','independentPDFStructures']},ensure_ascii=False));raise SystemExit(0 if r['functionalPassed']else 1)
