#!/usr/bin/env python3
"""Actual mixed PNG Watermark annotation editing/resources/rotation/merge; independent ZIP, PNG, text and renderer checks.
No original visual gate/reference is replaced. Java is isolated test-only. Owned/OFL inputs only.
"""
import argparse,hashlib,json,os,pathlib,posixpath,shutil,subprocess,zipfile,platform
import xml.etree.ElementTree as ET
from PIL import Image,ImageChops
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'checks':[],'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'pdfUaTested':False,'scope':'single PNG ImageObject Watermark appearances plus existing rectangle Path; no generic Stamp/signature/other appearance claim'}
sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(file):
 with zipfile.ZipFile(file)as z:return {n:z.read(n)for n in z.namelist()}
def package(file,pp):
 with zipfile.ZipFile(work/file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in pp.items():z.writestr(n,b)
def loc(base,p):return posixpath.normpath(p.lstrip('/')if p.startswith('/')else posixpath.join(base,p))
def read(file):
 pp=parts(file);ofd=ET.fromstring(pp['OFD.xml']);docpath=ofd.find(q+'DocBody/'+q+'DocRoot').text;doc=ET.fromstring(pp[docpath]);base=posixpath.dirname(docpath);common=doc.find(q+'CommonData');default=list(map(float,common.find(q+'PageArea/'+q+'PhysicalBox').text.split()));roles={'OFD.xml',docpath};resources={};notes={};annoparts={}
 for e in list(common.findall(q+'PublicRes'))+list(common.findall(q+'DocumentRes')):
  rp=loc(base,e.text);roles.add(rp);res=ET.fromstring(pp[rp]);directory=loc(posixpath.dirname(rp),res.get('BaseLoc','.'))
  for item in res.iter(q+'MultiMedia'):resources[int(item.get('ID'))]=loc(directory,item.find(q+'MediaFile').text)
 for e in common.findall(q+'TemplatePage'):roles.add(loc(base,e.get('BaseLoc')))
 pointer=doc.find(q+'Annotations')
 if pointer is not None:
  ip=loc(base,pointer.text);roles.add(ip)
  for e in ET.fromstring(pp[ip]):
   path=loc(posixpath.dirname(ip),e.find(q+'FileLoc').text);roles.add(path);notes[e.get('PageID')]=list(ET.fromstring(pp[path]));annoparts[e.get('PageID')]=path
 pages=[]
 for e in doc.find(q+'Pages'):
  path=loc(base,e.get('BaseLoc'));roles.add(path);page=ET.fromstring(pp[path]);area=page.find(q+'Area/'+q+'PhysicalBox');app=page.find(q+'Area/'+q+'ApplicationBox');pages.append({'id':e.get('ID'),'box':default if area is None else list(map(float,area.text.split())),'application':None if app is None else list(map(float,app.text.split())),'notes':notes.get(e.get('ID'),[]),'part':annoparts.get(e.get('ID'))})
 return pp,doc,pages,resources,roles
def leafop(page,boundary,remark,**kw):return dict(Action='add-image',Page=page,Image=1,Boundary=boundary,Alpha=160,Creator='OFDRW.NET contributors',LastModDate='2020-02-03',Remark=remark,ReadOnly=False,**kw)
def leaf(name,ops,source='base.ofd',images=('corners.png',),expected=0):
 (work/(name+'.json')).write_text(json.dumps({'ModificationDate':'2026-10-28','Operations':ops},ensure_ascii=False,indent=2)+'\n');return run(['edit-annots',name+'.json',name+'.ofd',source,*images],expected)
def edit(name,ops,sources=('source.ofd',),expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','operations':ops},indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',*sources],expected)
def image_expected(b,rotation=0,alpha=160,asset='corners.png',viewport=None):return {'box':b,'rotation':rotation,'alpha':alpha,'asset':asset,'viewport':viewport}
def bodycopy(name):
 pp,doc,pages,resources,roles=read(work/(name+'.ofd'))
 for page in pages:
  if page['part']:
   x=ET.fromstring(pp[page['part']]);[x.remove(e)for e in list(x)if e.get('Type').lower()=='watermark'];pp[page['part']]=ET.tostring(x)
 package(name+'-body.ofd',pp)
def logical(page):return ''.join(page.extract_text().split())
try:
 assets=pathlib.Path(a.test_assets).resolve();shutil.copyfile(assets/'annotation-edited.ofd',work/'base.ofd');shutil.copyfile(assets/'annotation-corners.png',work/'corners.png');rgba=Image.open(work/'corners.png').convert('RGBA');assert rgba.size==(2,3);variant=Image.frombytes('RGBA',(2,3),bytes([0,255,255,255,255,0,255,128, 255,255,0,64,0,0,255,255, 0,255,0,0,255,0,0,192]));variant.save(work/'other.png');inputhashes={n:sha(work/n)for n in ['base.ofd','corners.png','other.png']}
 operations=[leafop(1,[54,16,24,36],'图片水印 first'),leafop(2,[72,62,24,36],'图片水印 second',Rotation=90)];r=leaf('source',operations);ids=json.loads(r.stdout)['AddedIds'];assert len(ids)==2;leaf('repeat-source',operations);assert(work/'source.ofd').read_bytes()==(work/'repeat-source.ofd').read_bytes()==(assets/'image-annotation-source.ofd').read_bytes()
 inspection=json.loads(run(['inspect-annots','source.ofd']).stdout);entries=[n for page in inspection[0]['Pages']for n in page['Annotations']];assert len(entries)==5 and sum(n['Type']=='Watermark'for n in entries)==2;assert all(n.get('ImageInfo',{}).get('Width')==2 and n['ImageInfo']['Height']==3 for n in entries if n['Type']=='Watermark');assert all('Rgba'not in n and'Data'not in n for n in entries)
 update=[dict(Action='update-image',Page=1,Id=ids[0],Boundary=[54,18,24,36],Alpha=128,Rotation=270,Creator='OFDRW.NET contributors',LastModDate='2020-03-04',Remark='updated PNG',ReadOnly=False),dict(Action='update-image',Page=2,Id=ids[1],Image=2,Boundary=[72,62,24,36],Alpha=192,Rotation=180,Creator='OFDRW.NET contributors',LastModDate='2020-04-05',Remark='replacement PNG',ReadOnly=False)];leaf('updated',update,'source.ofd',('corners.png','other.png'));leaf('moved',[dict(Action='move',Page=1,Id=ids[0],Destination=2)],'updated.ofd',());leaf('removed',[dict(Action='remove',Page=2,Id=ids[0]),dict(Action='remove',Page=2,Id=ids[1])],'moved.ofd',())
 ops=[{'action':'rotate','page':1,'degrees':90},{'action':'duplicate','page':1,'before':3},{'action':'move','page':3,'to':1},{'action':'crop','page':2,'box':[5,5,70,90]}];edit('edited',ops);edit('repeat-edited',ops);assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes()==(assets/'image-annotation-edited.ofd').read_bytes();edit('overlay',[{'action':'overlay','page':1,'source':2,'sourcePage':2,'dx':-20,'dy':-30,'annotationLayers':True}],('source.ofd','updated.ofd'));run(['merge-ofd','merged.ofd','edited.ofd','updated.ofd']);edit('reopened',[],('merged.ofd',))
 # Leaf annotation operations must preserve every original non-index/body/font/image part byte for byte.
 baseparts,_,basepages,_,baseroles=read(work/'base.ofd');mutable={'OFD.xml','Doc_0/Document.xml'}|{page['part']for page in basepages if page['part']};mutable|={n for n in baseparts if n.endswith('/Annotations.xml')}
 preserved={}
 for name in ['source','updated','moved','removed']:
  current=parts(work/(name+'.ofd'));stable=[n for n in baseparts if n not in mutable];assert all(current[n]==baseparts[n]for n in stable),(name,stable);preserved[name]={'originalPartsByteExact':stable,'count':len(stable)}
 report['leafPreservation']=preserved
 expected={
 'source':[[image_expected([54,16,24,36])],[image_expected([72,62,24,36],90)]],
 'updated':[[image_expected([54,18,24,36],270,128)],[image_expected([72,62,24,36],180,192,'other.png')]],
 'moved':[[],[image_expected([72,62,24,36],180,192,'other.png'),image_expected([54,18,24,36],270,128)]],
 'removed':[[],[]],
 'edited':[[image_expected([28,54,36,24],90,viewport=[0,0,80,100])],[image_expected([28,54,36,24],90,viewport=[0,0,80,100])],[image_expected([72,62,24,36],90,viewport=[20,30,100,80])]],
 'overlay':[[image_expected([54,16,24,36],viewport=[0,0,100,80]),image_expected([52,32,24,36],180,192,'other.png',[0,0,100,80])],[image_expected([72,62,24,36],90,viewport=[20,30,100,80])]]}
 expected['merged']=expected['edited']+expected['updated'];expected['reopened']=expected['merged'];report['pixels']={};report['structure']={};allpdf={};assetpixels={n:list(Image.open(work/n).convert('RGBA').get_flattened_data())for n in ['corners.png','other.png']}
 for name,wanted in expected.items():
  pp,doc,pages,resources,roles=read(work/(name+'.ofd'));assert len(pages)==len(wanted);definitions=[int(e.get('ID'))for path in roles for e in ET.fromstring(pp[path]).iter()if e.get('ID')is not None];assert len(definitions)==len(set(definitions));assert max(definitions)==int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)
  for page,images in zip(pages,wanted):
   actual=[n for n in page['notes']if n.get('Type').lower()=='watermark'];assert len(actual)==len(images)
   for n,exp in zip(actual,images):
    app=n.find(q+'Appearance');obj=app.find(q+'ImageObject');b=exp['box'];assert list(map(float,app.get('Boundary').split()))==b;assert list(map(float,obj.get('Boundary').split()))==[0,0,b[2],b[3]];mat={0:[b[2],0,0,b[3],0,0],90:[0,b[3],-b[2],0,b[2],0],180:[-b[2],0,0,-b[3],b[2],b[3]],270:[0,-b[3],b[2],0,0,b[3]]}[exp['rotation']];assert list(map(float,obj.get('CTM').split()))==mat;assert int(obj.get('Alpha','255'))==exp['alpha'];assert pp[resources[int(obj.get('ResourceID'))]]==(work/exp['asset']).read_bytes()
    clip=obj.find(q+'Clips')
    if exp['viewport'] is None:assert clip is None
    else:
     assert clip is not None and clip.get('TransFlag','false')=='false';v=exp['viewport'];xy=[float(t)for t in clip.find(q+'Clip/'+q+'Area/'+q+'Path/'+q+'AbbreviatedData').text.split()if t not in ['M','S','L','C']];assert xy==[v[0]-b[0],v[1]-b[1],v[0]+v[2]-b[0],v[1]-b[1],v[0]+v[2]-b[0],v[1]+v[3]-b[1],v[0]-b[0],v[1]+v[3]-b[1]]
  report['structure'][name]={'globalIdsAndMax':True,'resourceBytesAndExactUVCTM':True,'sourceDerivedFullBoundsAndLocalClips':True};run(['convert-pdf',name+'.ofd',name+'-no-flatten.pdf'],1);assert not(work/(name+'-no-flatten.pdf')).exists();run(['convert-pdf',name+'.ofd',name+'.pdf','--flatten-annotations']);allpdf[name]=PdfReader(work/(name+'.pdf'),strict=True);assert len(allpdf[name].pages)==len(pages);assert all('/Annots'not in p for p in allpdf[name].pages)
  bodycopy(name);run(['convert-pdf',name+'-body.ofd',name+'-body.pdf','--flatten-annotations'])
  for pageNo,(page,images)in enumerate(zip(pages,wanted),1):
   x0,y0,width,height=page['box'];w,h=round(width*4),round(height*4)
   for body in [False,True]:
    n=name+('-body'if body else'');run(['render',n+'.ofd',pageNo,w,h,f'{n}-{pageNo}-native.png'])
    for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',pageNo,'-l',pageNo,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,n+'.pdf',f'{n}-{pageNo}-{tool}'],native=False)
   for tool in ['native','pdftocairo','pdftoppm']:
    im=Image.open(work/f'{name}-body-{pageNo}-{tool}.png').convert('RGB');px=im.load()
    for image in images:
     bx,by,bw,bh=image['box'];v=image['viewport'];left=max(bx,x0,v[0]if v else bx);top=max(by,y0,v[1]if v else by);right=min(bx+bw,x0+width,v[0]+v[2]if v else bx+bw);bottom=min(by+bh,y0+height,v[1]+v[3]if v else by+bh)
     for yy in range(max(0,round((top-y0)*4)),min(h,round((bottom-y0)*4))):
      for xx in range(max(0,round((left-x0)*4)),min(w,round((right-x0)*4))):
       u=(x0+(xx+.5)/4-bx)/bw;v0=(y0+(yy+.5)/4-by)/bh;u,v0={0:(u,v0),90:(v0,1-u),180:(1-u,1-v0),270:(1-v0,u)}[image['rotation']];src=assetpixels[image['asset']][min(2,int(v0*3))*2+min(1,int(u*2))];alpha=(src[3]*image['alpha']+127)//255;px[xx,yy]=tuple((c*alpha+b*(255-alpha)+127)//255 for c,b in zip(src[:3],px[xx,yy]))
    actual=Image.open(work/f'{name}-{pageNo}-{tool}.png').convert('RGB');diff=ImageChops.difference(im,actual);maximum=max(e[1]for e in diff.getextrema());report['pixels'][f'{name}-{pageNo}-{tool}']={'sourceDerivedPNGCompositeOracle':True,'maxChannelError':maximum,'tolerance':1,'passed':maximum<=1}
  # Images contain no Unicode text; all body text remains in original source order.
  assert [logical(p)for p in allpdf[name].pages]==[logical(p)for p in PdfReader(work/(name+'-body.pdf'),strict=True).pages]
 # Actual original reader sees original types/dates/full image transforms and new page ownership.
 cp=pathlib.Path(a.java_classpath).read_text().strip();classes=work/'java-classes';classes.mkdir();run(['java','-Duser.home='+str(work/'java-home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-source','8','-target','8','-cp',cp,'-d',classes,root/'scripts/reference/AnnotationRead.java'],native=False)
 for name in ['source','updated','edited','merged']:
  r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'AnnotationRead',work/(name+'.ofd')],native=False);lines=[s.split('\t')for s in r.stdout.splitlines()if s.startswith('ANNOT\t')];assert sum(s[3]=='Watermark'for s in lines)==sum(map(len,expected[name]));report[name+'OriginalJavaReader']={'stdout':r.stdout,'pngWatermarks':sum(s[3]=='Watermark'for s in lines)}
 # Strict failure behavior and source/PNG arguments never become implicit filesystem references from JSON.
 leaf('missing-image-index',[dict(operations[0],Image=99)],expected=1);leaf('illegal-fields',[dict(operations[0],Color=[0,0,0,255])],expected=1);leaf('duplicate-type-ids',[dict(Action='update',Page=1,Id=ids[0],Boundary=[1,1,2,2],Color=[1,2,3,255],Creator='author',LastModDate='2026-10-28')],'source.ofd',(),1);edit('no-tier',[{'action':'overlay','page':1,'source':1,'sourcePage':2}],expected=1)
 bad=parts(work/'source.ofd');target=next(n for n,b in bad.items()if b'<ofd:ImageObject'in b and b'<ofd:PageAnnot'in b);x=ET.fromstring(bad[target]);next(e for e in x if e.get('Type')=='Watermark').set('Type','Stamp');bad[target]=ET.tostring(x);package('unknown-stamp.ofd',bad);run(['convert-pdf','unknown-stamp.ofd','unknown.pdf','--flatten-annotations'],1);assert not(work/'unknown.pdf').exists();assert all(sha(work/n)==v for n,v in inputhashes.items());report['functionalChecksPassed']=True;report['visualChecksPassed']=all(v['passed']for v in report['pixels'].values());report['passed']=report['visualChecksPassed'];report['searchableBodyPreservedNoImageOCRClaim']=True
 if a.export_samples:
  target=root/'samples/documents/image-annotations';target.mkdir(exist_ok=True,parents=True)
  for src,dst in [('base.ofd','base.ofd'),('corners.png','corners.png'),('source.json','add-plan.json'),('source.ofd','source.ofd'),('edited.json','edit-plan.json'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/src,target/dst)
  shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt',target/'FONT-LICENSE.txt');manifest={'scope':report['scope'],'selfGeneratedNoPersonalData':True,'visualPassed':report['visualChecksPassed'],'files':[{'path':f.name,'bytes':f.stat().st_size,'sha256':sha(f)}for f in sorted(target.iterdir())if f.is_file()and f.name not in ['README.md','manifest.json']]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
except Exception as e:report['functionalChecksPassed']=False;report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'functionalChecksPassed':report.get('functionalChecksPassed'),'checks':len(report['checks']),'failedPixels':{k:v for k,v in report.get('pixels',{}).items()if not v['passed']}}))
raise SystemExit(0 if report['passed']else 1)
