#!/usr/bin/env python3
"""Published, offline region text extraction and actual CJK form lifecycle acceptance."""
import argparse,json,pathlib,subprocess,os,shutil,zipfile,copy,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
def run(args,expect=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expect,'stderr':v.stderr});assert v.returncode==expect and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expect:assert v.stdout=='','Failed region CLI must not emit partial JSON'
 return v
def query(label,file='source',page=1,box=(0,0,100,80),expanded=False,doc=None):
 args=['extract-region',w/(file+'.ofd'),page,*box]
 if doc is not None:args.append(doc)
 if expanded:args.append('--include-templates')
 raw=run(args).stdout;assert len(raw.encode())<=2*1024*1024;x=json.loads(raw);(w/(label+'.json')).write_text(json.dumps(x,ensure_ascii=False,indent=2)+'\n');return x
def texts(x):return[h['Text']for h in x['Hits']]
def plan(name,ops):
 f=w/(name+'.json');f.write_text(json.dumps({'modificationDate':'2026-10-29','operations':ops},indent=2)+'\n');return f
def pdf(name):run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
def image(name,page,width,height,label=None):
 f=w/((label or name)+'.png');run(['render',w/(name+'.ofd'),page,width,height,f]);return Image.open(f).convert('RGB')
def difference(x,y):
 assert x.size==y.size;v=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return{'tolerance':0,'maxError':max(v),'differentChannels':sum(a!=0 for a in v),'passed':not any(v)}
try:
 shutil.copyfile(a.test_assets/'region-form.ofd',w/'source.ofd');run(['inspect',w/'source.ofd']);direct=query('direct');assert texts(direct)==['中文测试','ABC123'];expanded=query('expanded',expanded=True);assert texts(expanded)==['中文','中文测试','ABC123','ABC123'];assert sum(h['IsTemplate']for h in expanded['Hits'])==1 and sum(h['CompositeOwnerId']is not None for h in expanded['Hits'])==1
 field=query('field',box=(5,20,70,10));assert texts(field)==['ABC123'];start=field['Hits'][0]['Characters'][0]['Baseline'];assert start=={'X':7,'Y':27};assert texts(query('top-left',box=(7,27,.001,.001)))==['A'];assert texts(query('bottom-exclusive',box=(5,20,70,7)))==[]
 pdf('source');source=image('source',1,200,160)
 ep=plan('edit',[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]);run(['edit-ofd',ep,w/'edited.ofd',w/'source.ofd']);pdf('edited');rot=query('rotated-field',file='edited',page=2,box=(50,5,10,70),expanded=True);assert texts(rot)==['ABC123'];a0=field['Hits'][0]['Characters'];a1=rot['Hits'][0]['Characters'];assert len(a0)==len(a1);assert all(abs(c['Baseline']['X']-(80-b['Baseline']['Y']))<1e-10 and abs(c['Baseline']['Y']-b['Baseline']['X'])<1e-10 for b,c in zip(a0,a1));r['quarterTurnNative']=difference(source.transpose(Image.Transpose.ROTATE_270),image('edited',2,160,200,'rotated'))
 cp=plan('crop',[{'action':'crop','page':1,'box':[0,15,90,25]}]);run(['edit-ofd',cp,w/'cropped.ofd',w/'source.ofd']);pdf('cropped');assert texts(query('cropped-field',file='cropped',box=(5,20,70,10)))==['ABC123']
 replacement=plan('replace',[{'action':'replace-text','page':1,'object':field['Hits'][0]['ObjectId']['Value'],'text':'XYZ789'}]);run(['edit-ofd',replacement,w/'replaced.ofd',w/'source.ofd']);pdf('replaced');assert texts(query('replaced-field',file='replaced',box=(5,20,70,10)))==['XYZ789'];assert texts(query('original-field-again',box=(5,20,70,10)))==['ABC123']
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);pdf('merged');assert texts(query('merged-field',file='merged',page=3,box=(5,20,70,10),expanded=True))==['ABC123'];r['mergedNative']=difference(source,image('merged',3,200,160,'merged-page3'));assert r['mergedNative']['passed']
 # A genuine two-document package proves scope/part paths, not a guessed document selector.
 with zipfile.ZipFile(w/'source.ofd')as z:assert z.testzip()is None;parts={n:z.read(n)for n in z.namelist()}
 root=E.fromstring(parts['OFD.xml']);body=copy.deepcopy(root.find(q+'DocBody'));body.find(q+'DocRoot').text='Doc_1/Document.xml';root.append(body);multi=dict(parts);multi['OFD.xml']=E.tostring(root)
 for n,data in parts.items():
  if n.startswith('Doc_0/'):multi['Doc_1/'+n[len('Doc_0/'):]]=data
 with zipfile.ZipFile(w/'multi.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,data in multi.items():z.writestr(n,data)
 doc=query('document-one',file='multi',box=(5,20,70,10),doc=1);assert texts(doc)==['ABC123']and doc['Hits'][0]['SourcePath'].startswith('Doc_1/')
 for args in [[],['extract-region',w/'source.ofd',1,0,0,-1,2],['extract-region',w/'source.ofd',0,0,0,10,10],['extract-region',w/'source.ofd',1,0,0,10,10,2],['extract-region',w/'source.ofd',1,0,0,10,10,'--include-templates','--include-templates'],['extract-region',w/'source.ofd',1,'NaN',0,10,10]]:
  if not args:args=['extract-region']
  run(args,1)
 parsed={n:PdfReader(w/(n+'.pdf'),strict=True)for n in ['source','edited','cropped','replaced','merged']};assert [len(parsed[n].pages)for n in parsed]==[2,3,2,2,5];r['orderedPdfText']={n:[''.join(p.extract_text().split())for p in v.pages]for n,v in parsed.items()};assert r['orderedPdfText']['source']==['中文中文测试ABC123ABC123']*2;assert r['orderedPdfText']['replaced'][0]=='中文中文测试XYZ789ABC123';assert r['orderedPdfText']['merged']==['中文中文测试ABC123ABC123']*5
 for backend in ['pdftocairo','pdftoppm']:
  prefix=w/('source-'+backend);run([backend,'-png','-singlefile','-r','50',w/'source.pdf',prefix],external=True);im=Image.open(prefix.with_suffix('.png'));im.load();assert im.width>0 and im.height>0
 r['functionalPassed']=True;r['regionContract']='Half-open world source baseline points, explicit anchors and whole Unicode scalars; not ink/visibility/OCR; direct host default, optional supported template/vector instances; annotations excluded.'
except Exception as ex:r['error']=str(ex)
(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in r.items()if k!='checks'},ensure_ascii=False));raise SystemExit(0 if r['functionalPassed']else 1)
