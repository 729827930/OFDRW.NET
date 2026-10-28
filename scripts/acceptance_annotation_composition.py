#!/usr/bin/env python3
"""Owned real-CJK rectangle annotation composition, independent structure/text/analytic pixels.
Java is a pinned test reference only. No network, new dependency, full appearance or redaction claim.
"""
import argparse,base64,hashlib,json,os,pathlib,platform,posixpath,shutil,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageChops
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'};q='{http://www.ofdspec.org/2016}';report={'checks':[],'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'pdfUaTested':False,'scope':'separate filled rectangle annotations: quarter turn, explicit body/annotation tier overlay, body object/text/color editing; no general appearances/signatures/redaction'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip()});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def package(name,pp):
 with zipfile.ZipFile(work/name,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in pp.items():z.writestr(n,b)
def loc(base,path):return posixpath.normpath(path.lstrip('/')if path.startswith('/')else posixpath.join(base,path))
def read(path):
 pp=parts(path);r=ET.fromstring(pp['OFD.xml']);dpath=r.find(q+'DocBody/'+q+'DocRoot').text;doc=ET.fromstring(pp[dpath]);common=doc.find(q+'CommonData');default=list(map(float,common.find(q+'PageArea/'+q+'PhysicalBox').text.split()));index=doc.find(q+'Annotations');notes={}
 if index is not None:
  ipath=loc(posixpath.dirname(dpath),index.text)
  for page in ET.fromstring(pp[ipath]):notes[page.get('PageID')]=list(ET.fromstring(pp[loc(posixpath.dirname(ipath),page.find(q+'FileLoc').text)]))
 pages=[]
 for p in doc.find(q+'Pages'):
  x=ET.fromstring(pp[loc(posixpath.dirname(dpath),p.get('BaseLoc'))]);box=x.find(q+'Area/'+q+'PhysicalBox');app=x.find(q+'Area/'+q+'ApplicationBox');pages.append({'box':default if box is None else list(map(float,box.text.split())),'application':None if app is None else list(map(float,app.text.split())),'notes':notes.get(p.get('ID'),[]),'xml':x})
 return pp,pages
box=lambda e:list(map(float,e.get('Boundary').split()))
def note(n):
 app=n.find(q+'Appearance');path=app.find(q+'PathObject');fill=path.find(q+'FillColor');c=list(map(int,fill.get('Value').split()));alpha=(int(fill.get('Alpha','255'))*int(path.get('Alpha','255'))+127)//255
 return {'box':box(app),'color':c,'alpha':alpha,'remark':n.find(q+'Remark').text,'creator':n.get('Creator'),'date':n.get('LastModDate'),'visible':n.get('Visible','true'),'readonly':n.get('ReadOnly','true')}
def move(n,m,viewport):
 n=dict(n);x,y,w,h=n['box'];A,B,C,D,E,F=m;points=[(A*u+C*v+E,B*u+D*v+F)for u,v in[(x,y),(x+w,y),(x,y+h),(x+w,y+h)]];loX=min(p[0]for p in points);loY=min(p[1]for p in points);n['box']=[loX,loY,max(p[0]for p in points)-loX,max(p[1]for p in points)-loY];n['viewport']=viewport;return n
def expected_source(pages):return[[dict(note(n),viewport=p['box'])for n in p['notes']]for p in pages]
def bodycopy(name):
 pp,_=read(work/(name+'.ofd'));doc=ET.fromstring(pp['Doc_0/Document.xml']);declared=doc.find(q+'Annotations')
 if declared is not None:doc.remove(declared)
 pp['Doc_0/Document.xml']=ET.tostring(doc,encoding='utf-8');package(name+'-body.ofd',pp)
def plan(name,ops,sources=('source-a.ofd','source-b.ofd'),expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','operations':ops},ensure_ascii=False,indent=2)+'\n');run(['edit-ofd',name+'.json',name+'.ofd',*sources],expected)
def text(p):return''.join(p.extract_text().split())
try:
 assets=pathlib.Path(a.test_assets)
 for letter in ['a','b']:shutil.copyfile(assets/f'annotation-merge-{letter}.ofd',work/f'source-{letter}.ofd')
 ppA,pagesA=read(work/'source-a.ofd');ppB,pagesB=read(work/'source-b.ofd');sourceHashes={n:sha(work/n)for n in ['source-a.ofd','source-b.ofd']};expected={};plans={}
 objects=json.loads(run(['inspect-objects','source-a.ofd',1]).stdout)['Objects'];textid=next(o['Id']for o in objects if o['Kind']=='TextObject');pathid=next(o['Id']for o in objects if o['Kind']=='PathObject')
 edits=[{'action':'replace-text','page':1,'object':textid,'text':'中文'},{'action':'transform-object','page':1,'object':pathid,'matrix':[1,0,0,1,2,1]},{'action':'set-appearance','page':1,'object':pathid,'fill':[10,20,30],'alpha':150}];plan('body-edited',edits);expected['body-edited']=expected_source(pagesA)
 for deg in [90,180,270]:
  name=f'rotate-{deg}';ops=[{'action':'rotate','page':j,'degrees':deg}for j in [1,2]];plans[name]=ops;plan(name,ops);expected[name]=[]
  for page in pagesA:
   x,y,w,h=page['box'];m={90:[0,1,-1,0,x+y+h,y-x],180:[-1,0,0,-1,2*x+w,2*y+h],270:[0,-1,1,0,x-y,y+x+w]}[deg];viewport=[x,y,h,w]if deg!=180 else[x,y,w,h];expected[name].append([move(note(n),m,viewport)for n in page['notes']])
 for behind in [False,True]:
  name='behind'if behind else'above';ops=[{'action':'overlay','page':1,'source':2,'sourcePage':2,'dx':-20,'dy':-30,'behind':behind,'annotationLayers':True}];plans[name]=ops;plan(name,ops);host=expected_source(pagesA)[0];added=[move(note(n),[1,0,0,1,-20,-30],[0,0,100,80])for n in pagesB[1]['notes']];expected[name]=[(added+host)if behind else(host+added),expected_source(pagesA)[1]]
 # A source rectangle mostly beyond its own PhysicalBox must stay clipped after translation onto a visible host canvas.
 clipped=parts(work/'source-b.ofd');firstId=pagesB[0]['notes'][0].get('ID');ap=next(n for n,b in clipped.items()if n.endswith('.xml')and ET.fromstring(b).tag==q+'PageAnnot'and any(e.get('ID')==firstId for e in ET.fromstring(b)));xml=ET.fromstring(clipped[ap]);xml[0].find(q+'Appearance').set('Boundary','96 35 28 12');clipped[ap]=ET.tostring(xml);package('clipped-source.ofd',clipped);_,clippedPages=read(work/'clipped-source.ofd');clipops=[{'action':'overlay','page':1,'source':2,'sourcePage':1,'dx':-20,'annotationLayers':True}];plans['clipped']=clipops;plan('clipped',clipops,sources=('source-a.ofd','clipped-source.ofd'));expected['clipped']=[expected_source(pagesA)[0]+[move(note(n),[1,0,0,1,-20,0],[-20,0,100,80])for n in clippedPages[0]['notes']],expected_source(pagesA)[1]]
 composed=edits+[{'action':'rotate','page':1,'degrees':90},{'action':'overlay','page':1,'source':2,'sourcePage':2,'dx':-20,'dy':-30,'annotationLayers':True},{'action':'rotate','page':2,'degrees':270}];plans['composed']=composed;plan('composed',composed);plan('repeat-composed',composed);assert(work/'composed.ofd').read_bytes()==(work/'repeat-composed.ofd').read_bytes()==(assets/'annotation-composed.ofd').read_bytes();expected['composed']=[expected['rotate-90'][0]+[move(note(n),[1,0,0,1,-20,-30],[0,0,100,80])for n in pagesB[1]['notes']],expected['rotate-270'][1]]
 # Independent ZIP/XML identity, page ownership, exact metadata and clip coordinates, source font/image bytes.
 binary=lambda pp:{hashlib.sha256(b).hexdigest()for n,b in pp.items()if not n.endswith('.xml')};report['structure']={};report['pixels']={};pdfs={}
 for name,exp in expected.items():
  pp,pages=read(work/(name+'.ofd'));ids=[e.get('ID')for n,b in pp.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if e.get('ID')is not None];assert len(ids)==len(set(ids));assert int(ET.fromstring(pp['Doc_0/Document.xml']).find(q+'CommonData/'+q+'MaxUnitID').text)==max(map(int,ids));assert binary(pp)==(binary(ppA)|binary(ppB)if name in ['above','behind','composed','clipped']else binary(ppA))
  for page,notes in zip(pages,exp):
   assert len(page['notes'])==len(notes)
   for actual,want in zip(page['notes'],notes):
    got=note(actual);assert all(got[k]==v for k,v in want.items()if k!='viewport'),(name,got,want);path=actual.find(q+'Appearance/'+q+'PathObject');data=path.find(q+'Clips/'+q+'Clip/'+q+'Area/'+q+'Path/'+q+'AbbreviatedData').text.split();values=[float(v)for v in data if v not in ['M','S','L','C']];x,y,w,h=want['viewport'];bx,by,_,_=want['box'];assert values==[x-bx,y-by,x+w-bx,y-by,x+w-bx,y+h-by,x-bx,y+h-by]
  report['structure'][name]={'globallyUniqueIds':True,'newPageAssociation':True,'sourceDerivedBoundsMetadataClips':True,'binaryHashesPreserved':True};bodycopy(name);run(['convert-pdf',name+'.ofd',name+'.pdf','--flatten-annotations']);run(['convert-pdf',name+'-body.ofd',name+'-body.pdf']);pdfs[name]=PdfReader(work/(name+'.pdf'),strict=True);assert all('/Annots'not in p for p in pdfs[name].pages)
  for pageNo,(page,notes)in enumerate(zip(pages,exp),1):
   x0,y0,w,h=page['box'];width,height=round(w*8),round(h*8)
   for body in [False,True]:
    n=name+('-body'if body else'');run(['render',n+'.ofd',pageNo,width,height,f'{n}-{pageNo}-native.png'])
    for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',pageNo,'-l',pageNo,'-singlefile','-png','-scale-to-x',width,'-scale-to-y',height,n+'.pdf',f'{n}-{pageNo}-{tool}'],native=False)
   for tool in ['native','pdftocairo','pdftoppm']:
    im=Image.open(work/f'{name}-body-{pageNo}-{tool}.png').convert('RGB');px=im.load()
    for n in notes:
     bx,by,bw,bh=n['box'];vx,vy,vw,vh=n['viewport'];left=max(bx,vx,x0);top=max(by,vy,y0);right=min(bx+bw,vx+vw,x0+w);bottom=min(by+bh,vy+vh,y0+h)
     if right<=left or bottom<=top or n['visible']=='false':continue
     for yy in range(round((top-y0)*8),round((bottom-y0)*8)):
      for xx in range(round((left-x0)*8),round((right-x0)*8)):px[xx,yy]=tuple((c*n['alpha']+b*(255-n['alpha'])+127)//255 for c,b in zip(n['color'],px[xx,yy]))
    actual=Image.open(work/f'{name}-{pageNo}-{tool}.png').convert('RGB');diff=ImageChops.difference(im,actual);maximum=max(v[1]for v in diff.getextrema());report['pixels'][f'{name}-{pageNo}-{tool}']={'independentOriginalSourceRectangleOracle':True,'maxChannelError':maximum,'tolerance':1,'passed':maximum<=1}
 # Searchable Unicode appears exactly once per body run, annotations carry no duplicate Remark text.
 for name in expected:
  logical=[text(p)for p in pdfs[name].pages];base=['OFDRW.NET中文测试','OFDRW.NET测试中文'];base[0]='OFDRW.NET中文'if name in ['body-edited','composed']else base[0]
  if name in ['above','composed']:base[0]+='OFDRW.NET测试中文'
  if name=='clipped':base[0]+='OFDRW.NET中文测试'
  if name=='behind':base[0]='OFDRW.NET测试中文'+base[0]
  assert logical==base,(name,logical,base);assert all('注释'not in t for t in logical)
 report['unicodeOnceInBodySourceOrder']=True
 # Published failure behavior, protected output and reopen/materialize body selection.
 plan('no-tier-consent',[{'action':'overlay','page':1,'source':2,'sourcePage':1}],expected=1);assert not(work/'no-tier-consent.ofd').exists();run(['convert-pdf','composed.ofd','no-flatten.pdf'],1);assert not(work/'no-flatten.pdf').exists()
 mixed=plans['above']+[{'action':'replace-text','page':1,'object':textid,'text':'中文'}];plan('unmaterialized',mixed,expected=1);assert not(work/'unmaterialized.ofd').exists()
 fresh=json.loads(run(['inspect-objects','above.ofd',1]).stdout)['Objects'];newid=next(o['Id']for o in fresh if o['Kind']=='TextObject'and o['Font'] is not None and o['Boundary']['Y']==12);plan('materialized',[{'action':'replace-text','page':1,'object':newid,'text':'中文'}],sources=('above.ofd',));plan('reopened',[],sources=('composed.ofd',));run(['convert-pdf','reopened.ofd','reopened.pdf','--flatten-annotations']);assert[text(p)for p in PdfReader(work/'reopened.pdf',strict=True).pages]==[text(p)for p in pdfs['composed'].pages]
 (work/'protected.ofd').write_bytes(b'owned sentinel');plan('protected',composed,expected=1);assert(work/'protected.ofd').read_bytes()==b'owned sentinel';bad=parts(work/'source-a.ofd');part=next(n for n,b in bad.items()if b'<ofd:Annot 'in b);xml=ET.fromstring(bad[part]);xml[0].set('Type','Link');bad[part]=ET.tostring(xml);package('unknown.ofd',bad);plan('unknown-rotation',[{'action':'rotate','page':2,'degrees':90}],sources=('unknown.ofd',),expected=1);assert not(work/'unknown-rotation.ofd').exists()
 signed=parts(work/'source-b.ofd');xml=ET.fromstring(signed['OFD.xml']);ET.SubElement(xml.find(q+'DocBody'),q+'Signatures').text='missing.xml';signed['OFD.xml']=ET.tostring(xml);package('signed.ofd',signed);plan('signed-overlay',plans['above'],sources=('source-a.ofd','signed.ofd'),expected=1);assert not(work/'signed-overlay.ofd').exists()
 cp=pathlib.Path(a.java_classpath).read_text().strip();classes=work/'java-classes';classes.mkdir();run(['java','-Duser.home='+str(work/'java-home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-source','8','-target','8','-cp',cp,'-d',classes,root/'scripts/reference/AnnotationRead.java'],native=False)
 for name in ['rotate-90','above','behind','composed']:
  r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'AnnotationRead',work/(name+'.ofd')],native=False);rows=[line.split('\t')for line in r.stdout.splitlines()if line.startswith('ANNOT\t')];assert len(rows)==sum(map(len,expected[name]));assert all(row[6]=='2020-02-03'for row in rows);report[name+'OriginalJavaAnnotationReader']={'records':len(rows),'stdout':r.stdout}
 assert all(sha(work/n)==h for n,h in sourceHashes.items());report['functionalPassed']=True;report['visualPassed']=all(v['passed']for v in report['pixels'].values());report['passed']=report['visualPassed']
 if a.export_samples:
  target=root/'samples/documents/annotation-composition';target.mkdir(parents=True,exist_ok=True)
  for src,dst in [('source-a.ofd','source-a.ofd'),('source-b.ofd','source-b.ofd'),('composed.json','edit-plan.json'),('composed.ofd','edited.ofd'),('composed.pdf','edited.pdf'),('composed-1-pdftocairo.png','preview.png')]:shutil.copyfile(work/src,target/dst)
  shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt',target/'FONT-LICENSE.txt');files=[f for f in sorted(target.iterdir())if f.name not in ['manifest.json','README.md']];manifest={'scope':report['scope'],'data':'Self-generated authored text/pixels, audited unchanged OFL LayoutCJK font. No personal data.','expectedLogicalText':[text(p)for p in pdfs['composed'].pages],'files':[{'path':f.name,'bytes':f.stat().st_size,'sha256':sha(f)}for f in files]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n');assert sum(f.stat().st_size for f in target.iterdir())<640*1024
except Exception as e:report['passed']=False;report['functionalPassed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))

raise SystemExit(0 if report.get('passed')else 1)
