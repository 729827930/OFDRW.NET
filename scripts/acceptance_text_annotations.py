#!/usr/bin/env python3
"""Actual plain text Watermark lifecycle, mixed appearance/page pipelines and independent font/Unicode/pixel checks.
Owned/OFL files only. No Java or Python dependency enters product runtime; original visual gates remain unchanged.
"""
import argparse,base64,hashlib,io,json,math,os,pathlib,platform,posixpath,shutil,subprocess,zipfile
import xml.etree.ElementTree as ET
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter,ImageStat
from fontTools.ttLib import TTFont
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
p.add_argument('--export-samples',action='store_true');a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';report={'checks':[],'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiTested':False,'pdfUaTested':False,'scope':'single plain Latin/Han TextObject/TextCode Watermark with existing embedded document font, strict RGB8 and canonical quarter turns; not generic text annotations/shaping/signatures'}
sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
loc=lambda base,p:posixpath.normpath(p.lstrip('/')if p.startswith('/')else posixpath.join(base,p))
def parts(file):
 with zipfile.ZipFile(file)as z:return {n:z.read(n)for n in z.namelist()}
def package(file,pp):
 with zipfile.ZipFile(work/file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in pp.items():z.writestr(n,b)
def read(file):
 pp=parts(file);docpath=ET.fromstring(pp['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;doc=ET.fromstring(pp[docpath]);base=posixpath.dirname(docpath);common=doc.find(q+'CommonData');default=list(map(float,common.find(q+'PageArea/'+q+'PhysicalBox').text.split()));roles={'OFD.xml',docpath};fonts={};notes={};anpaths={};index=None
 for e in list(common.findall(q+'PublicRes'))+list(common.findall(q+'DocumentRes')):
  path=loc(base,e.text);roles.add(path);r=ET.fromstring(pp[path]);directory=loc(posixpath.dirname(path),r.get('BaseLoc','.'))
  for f in r.iter(q+'Font'):fonts[int(f.get('ID'))]=loc(directory,f.find(q+'FontFile').text)
 for e in common.findall(q+'TemplatePage'):roles.add(loc(base,e.get('BaseLoc')))
 pointer=doc.find(q+'Annotations')
 if pointer is not None:
  index=loc(base,pointer.text);roles.add(index)
  for e in ET.fromstring(pp[index]):
   path=loc(posixpath.dirname(index),e.find(q+'FileLoc').text);roles.add(path);notes[e.get('PageID')]=list(ET.fromstring(pp[path]));anpaths[e.get('PageID')]=path
 pages=[]
 for e in doc.find(q+'Pages'):
  path=loc(base,e.get('BaseLoc'));roles.add(path);page=ET.fromstring(pp[path]);box=page.find(q+'Area/'+q+'PhysicalBox');pages.append({'id':e.get('ID'),'box':default if box is None else list(map(float,box.text.split())),'path':path,'notes':notes.get(e.get('ID'),[]),'annopath':anpaths.get(e.get('ID'))})
 return pp,doc,pages,fonts,roles,docpath,index
def leaf(name,ops,source='base.ofd',expected=0):
 (work/(name+'.json')).write_text(json.dumps({'ModificationDate':'2026-10-28','Operations':ops},ensure_ascii=False,indent=2)+'\n');return run(['edit-annots',name+'.json',name+'.ofd',source],expected)
def edit(name,ops,sources=('source.ofd',),expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','operations':ops},indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',*sources],expected)
def operation(page,text,b,**extra):return dict(Action='add-text',Page=page,Text=text,Font=1,Size=4,X=2,Y=9,Boundary=b,Color=[90,40,180,160],Creator='OFDRW.NET contributors',LastModDate='2020-02-03',ReadOnly=False,**extra)
def without_text(name):
 pp,_,pages,_,_,_,_=read(work/(name+'.ofd'))
 for page in pages:
  if page['annopath']:
   node=ET.fromstring(pp[page['annopath']]);[node.remove(n)for n in list(node)if n.find(q+'Appearance/'+q+'TextObject')is not None];pp[page['annopath']]=ET.tostring(node)
 package(name+'-body.ofd',pp)
def norm(s):return ''.join(s.split())
def metric(image,reference):
 aa=image.convert('L').point(lambda v:255 if v<128 else 0);bb=reference.convert('L').point(lambda v:255 if v<128 else 0);intersection=sum(v>0 for v in ImageChops.darker(aa,bb).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(aa,bb).get_flattened_data());assert union;outside=sum(v>0 for v in ImageChops.subtract(aa,bb.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(bb,aa.filter(ImageFilter.MaxFilter(3))).get_flattened_data());r={'threshold':128,'iou':intersection/union,'outsideOnePixelFraction':outside/union};r['passed']=r['iou']>=.95 and r['outsideOnePixelFraction']<.005;return r
try:
 assets=pathlib.Path(a.test_assets).resolve();shutil.copyfile(assets/'image-annotation-source.ofd',work/'base.ofd');originalhash=sha(work/'base.ofd')
 ops=[operation(1,'中文测试 OFD',[10,56,48,20],Remark='中文文字水印 first'),operation(2,'OFD 中文测试',[30,64,18,42],Remark='English and Han second',Rotation=90)];ops[1].update(Y=10,Color=[20,100,40,255]);r=leaf('source',ops);ids=json.loads(r.stdout)['AddedIds'];leaf('repeat-source',ops);assert(work/'source.ofd').read_bytes()==(work/'repeat-source.ofd').read_bytes()==(assets/'text-annotation-source.ofd').read_bytes()
 inspection=json.loads(run(['inspect-annots','source.ofd']).stdout);allnotes=[n for p in inspection[0]['Pages']for n in p['Annotations']];assert len(allnotes)==7 and {n['AppearanceKind']for n in allnotes}=={'PathObject','ImageObject','TextObject'}
 update=[dict(ops[0],Action='update-text',Id=ids[0],Text='测试中文 NET',Boundary=[10,54,48,22],Size=3.5,Y=10,Color=[30,100,170,128],LastModDate='2020-03-04'),dict(ops[1],Action='update-text',Id=ids[1],Text='中文 OFD测试',Rotation=270,LastModDate='2020-04-05')];leaf('updated',update,'source.ofd');leaf('moved',[dict(Action='move',Page=1,Id=ids[0],Destination=2)],'updated.ofd');leaf('removed',[dict(Action='remove',Page=2,Id=ids[0]),dict(Action='remove',Page=2,Id=ids[1])],'moved.ofd')
 pageops=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3),dict(action='move',page=3,to=1),dict(action='crop',page=2,box=[5,5,70,90])];edit('edited',pageops);edit('repeat-edited',pageops);assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes()==(assets/'text-annotation-edited.ofd').read_bytes();edit('overlay',[dict(action='overlay',page=1,source=2,sourcePage=2,dx=-20,dy=-30,annotationLayers=True)],('source.ofd','updated.ofd'));run(['merge-ofd','merged.ofd','edited.ofd','updated.ofd']);edit('reopened',[],('merged.ofd',))
 expected={'source':[[('中文测试 OFD',[10,56,48,20],0)],[('OFD 中文测试',[30,64,18,42],90)]],'updated':[[('测试中文 NET',[10,54,48,22],0)],[('中文 OFD测试',[30,64,18,42],270)]],'moved':[[],[('中文 OFD测试',[30,64,18,42],270),('测试中文 NET',[10,54,48,22],0)]],'removed':[[],[]],'edited':[[('中文测试 OFD',[4,10,20,48],90)],[('中文测试 OFD',[4,10,20,48],90)],[('OFD 中文测试',[30,64,18,42],90)]],'overlay':[[('中文测试 OFD',[10,56,48,20],0),('中文 OFD测试',[10,34,18,42],270)],[('OFD 中文测试',[30,64,18,42],90)]]};expected['merged']=expected['edited']+expected['updated'];expected['reopened']=expected['merged'];report['structure']={};report['textOrder']={};report['leafPreservation']={}
 baseparts,_,basepages,_,_,docpath,index=read(work/'base.ofd');mutable={'OFD.xml',docpath,index}|{p['annopath']for p in basepages};stable=[n for n in baseparts if n not in mutable]
 for name in ['source','updated','moved','removed']:
  pp=parts(work/(name+'.ofd'));assert all(pp[n]==baseparts[n]for n in stable);report['leafPreservation'][name]={'partsByteExact':stable,'count':len(stable)}
 for name,wanted in expected.items():
  pp,doc,pages,fonts,roles,_,_=read(work/(name+'.ofd'));assert len(pages)==len(wanted);definitions=[int(e.get('ID'))for path in roles for e in ET.fromstring(pp[path]).iter()if e.get('ID')is not None];assert len(definitions)==len(set(definitions))and max(definitions)==int(doc.find(q+'CommonData/'+q+'MaxUnitID').text);textrows=[]
  for page,items in zip(pages,wanted):
   actual=[n for n in page['notes']if n.find(q+'Appearance/'+q+'TextObject')is not None];assert len(actual)==len(items)
   for n,(text,b,angle)in zip(actual,items):
    app=n.find(q+'Appearance');obj=app.find(q+'TextObject');code=obj.find(q+'TextCode');assert n.get('Type')=='Watermark' and code.text==text and list(map(float,app.get('Boundary').split()))==b and list(map(float,obj.get('Boundary').split()))==[0,0,b[2],b[3]];matrix={0:[1,0,0,1,0,0],90:[0,1,-1,0,b[2],0],180:[-1,0,0,-1,b[2],b[3]],270:[0,-1,1,0,0,b[3]]}[angle];assert list(map(float,obj.get('CTM','1 0 0 1 0 0').split()))==matrix
    font=TTFont(io.BytesIO(pp[fonts[int(obj.get('Font'))]]));assert not(font['OS/2'].fsType&0x0302);size=float(obj.get('Size'));dx=list(map(float,code.get('DeltaX','').split()));cmap=font.getBestCmap();measured=[font['hmtx'][cmap[ord(ch)]][0]*size/font['head'].unitsPerEm for ch in text[:-1]];assert len(dx)==len(measured)and all(abs(x-y)<1e-12 for x,y in zip(dx,measured));textrows.append({'id':n.get('ID'),'text':text,'fontBytesSHA256':hashlib.sha256(pp[fonts[int(obj.get('Font'))]]).hexdigest(),'exactSourceBasedBoxAndCTM':True,'fontToolsMetricGapsMatch':True})
  report['structure'][name]=textrows;run(['convert-pdf',name+'.ofd',name+'-no-flatten.pdf'],1);assert not(work/(name+'-no-flatten.pdf')).exists();run(['convert-pdf',name+'.ofd',name+'.pdf','--flatten-annotations']);pdf=PdfReader(work/(name+'.pdf'),strict=True);assert len(pdf.pages)==len(pages)and all('/Annots'not in p for p in pdf.pages);without_text(name);run(['convert-pdf',name+'-body.ofd',name+'-body.pdf','--flatten-annotations']);body=PdfReader(work/(name+'-body.pdf'),strict=True)
  for i,(page,base)in enumerate(zip(pdf.pages,body.pages)):
   wantedtext=''.join(t[0]for t in wanted[i]);assert norm(page.extract_text())==norm(base.extract_text()+wantedtext),(name,i,page.extract_text(),base.extract_text(),wantedtext)
  report['textOrder'][name]={'bodyThenAnnotationSequenceNoDuplicate':True,'allPages':len(pages)}
  for i,page in enumerate(pages,1):
   w,h=round(page['box'][2]*4),round(page['box'][3]*4);run(['render',name+'.ofd',i,w,h,f'{name}-{i}-native.png'])
  if name in ['source','edited','merged']:run(['/usr/bin/pdftocairo','-png','-scale-to',400,name+'.pdf',name+'-cairo'],native=False)
 # A text-only actual package keeps original identities/fonts/baselines, removing body and nontext appearances only for isolated glyph/color controls.
 pp,_,pages,fonts,_,_,_=read(work/'source.ofd')
 for page in pages:
  x=ET.fromstring(pp[page['path']]);[x.remove(n)for n in list(x)if n.tag==q+'Template'];content=x.find(q+'Content');content.clear();pp[page['path']]=ET.tostring(x);notes=ET.fromstring(pp[page['annopath']]);[notes.remove(n)for n in list(notes)if n.find(q+'Appearance/'+q+'TextObject')is None];pp[page['annopath']]=ET.tostring(notes)
 package('text-only.ofd',pp);maskparts=dict(pp)
 for page in pages:
  notes=ET.fromstring(maskparts[page['annopath']]);obj=notes.find(q+'Annot/'+q+'Appearance/'+q+'TextObject');obj.set('Alpha','255');color=obj.find(q+'FillColor');color.set('Value','0 0 0');color.attrib.pop('Alpha',None);maskparts[page['annopath']]=ET.tostring(notes)
 package('text-mask.ofd',maskparts);run(['convert-pdf','text-only.ofd','text-only.pdf','--flatten-annotations']);run(['convert-pdf','text-mask.ofd','text-mask.pdf','--flatten-annotations']);report['glyphPixels']={};report['colorPixels']={};fontcache={};references=[]
 for number,page in enumerate(pages,1):
  x0,y0,pw,ph=page['box'];reference=Image.new('RGB',(round(pw*8),round(ph*8)),'white');note=next(n for n in page['notes']if n.find(q+'Appearance/'+q+'TextObject')is not None);app=note.find(q+'Appearance');obj=app.find(q+'TextObject');code=obj.find(q+'TextCode');b=list(map(float,app.get('Boundary').split()));angle=0 if number==1 else 90;lw,lh=(b[2],b[3])if angle%180==0 else(b[3],b[2]);tile=Image.new('RGB',(round(lw*64),round(lh*64)),'white');fid=int(obj.get('Font'));fontpath=work/f'owned-font-{fid}.otf'
  if not fontpath.exists():fontpath.write_bytes(pp[fonts[fid]])
  pf=ImageFont.truetype(str(fontpath),round(float(obj.get('Size'))*64),layout_engine=ImageFont.Layout.BASIC);draw=ImageDraw.Draw(tile);x=float(code.get('X'));y=float(code.get('Y'));dx=list(map(float,code.get('DeltaX','').split()))
  for j,ch in enumerate(code.text):
   draw.text((x*64,y*64),ch,font=pf,fill=(0,0,0),anchor='ls')
   if j<len(dx):x+=dx[j]
  tile=tile.resize((round(lw*8),round(lh*8)),Image.Resampling.LANCZOS)
  if angle:tile=tile.transpose(Image.Transpose.ROTATE_270)
  reference.paste(tile,(round((b[0]-x0)*8),round((b[1]-y0)*8)));reference.save(work/f'text-{number}-freetype8x.png');references.append(reference)
  for name in ['text-only','text-mask']:
   run(['render',name+'.ofd',number,round(pw*8),round(ph*8),f'{name}-{number}-native.png'])
   for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',number,'-l',number,'-singlefile','-png','-scale-to-x',round(pw*8),'-scale-to-y',round(ph*8),name+'.pdf',f'{name}-{number}-{tool}'],native=False)
  color=tuple(map(int,obj.find(q+'FillColor').get('Value').split()));alpha=round(int(obj.get('Alpha','255'))*int(obj.find(q+'FillColor').get('Alpha','255'))/255);solid=tuple((c*alpha+255*(255-alpha)+127)//255 for c in color)
  for tool in ['native','pdftocairo','pdftoppm']:
   mask=Image.open(work/f'text-mask-{number}-{tool}.png').convert('RGB');report['glyphPixels'][f'{number}-{tool}']=metric(mask,reference);out=Image.new('RGB',mask.size);out.putdata([tuple((solid[c]*(255-p[c])+255*p[c]+127)//255 for c in range(3))for p in mask.get_flattened_data()]);actual=Image.open(work/f'text-only-{number}-{tool}.png').convert('RGB');maximum=max(v[1]for v in ImageChops.difference(out,actual).getextrema());report['colorPixels'][f'{number}-{tool}']={'maxChannelError':maximum,'tolerance':1,'passed':maximum<=1}
 # Same source font/FreeType pixels rotated exactly, retaining threshold128/IoU.95/outside.005.
 for angle in [90,180,270]:
  edit('text-rotate-'+str(angle),[dict(action='rotate',page=1,degrees=angle)],('text-mask.ofd',));name='text-rotate-'+str(angle);run(['convert-pdf',name+'.ofd',name+'.pdf','--flatten-annotations']);reference=references[0].transpose({90:Image.Transpose.ROTATE_270,180:Image.Transpose.ROTATE_180,270:Image.Transpose.ROTATE_90}[angle]);w,h=reference.size;run(['render',name+'.ofd',1,w,h,name+'-native.png'])
  for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-png','-scale-to-x',w,'-scale-to-y',h,name+'.pdf',name+'-'+tool],native=False)
  for tool in ['native','pdftocairo','pdftoppm']:report['glyphPixels'][f'rotate{angle}-{tool}']=metric(Image.open(work/(name+'-'+tool+'.png')),reference)
 # Original reader parses actual UTF8 metadata, TextCode strings, font references and matrices without product models.
 cp=pathlib.Path(a.java_classpath).read_text().strip();classes=work/'java-classes';classes.mkdir();run(['java','-Duser.home='+str(work/'java-home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-source','8','-target','8','-cp',cp,'-d',classes,root/'scripts/reference/AnnotationRead.java'],native=False)
 for name in ['source','updated','edited','merged']:
  r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'AnnotationRead',work/(name+'.ofd')],native=False);notes=[ET.fromstring(base64.b64decode(line.split('\t')[9]))for line in r.stdout.splitlines()if line.startswith('ANNOT\t')];texts=[c.text for n in notes for c in n.iter(q+'TextCode')];assert texts==[t[0]for page in expected[name]for t in page];report[name+'OriginalJavaReader']={'textCodeUnicodeAndOrderExact':True,'textAppearances':len(texts),'stdout':r.stdout}
 # Missing/complex/overflow/unknown/ReadOnly/kind failures are explicit and never commit a target.
 for label,changes in [('font-missing',{'Font':99999}),('missing-glyph',{'Text':'龘'}),('complex',{'Text':'a\u0301'}),('overflow',{'Text':'A'*100,'Size':20}),('image-field',{'Image':1}),('fake-type',{'Action':'add-stamp'}),('no-text',{'Text':''})]:leaf(label,[dict(ops[0],**changes)],expected=1);assert not(work/(label+'.ofd')).exists()
 leaf('locked',[dict(ops[0],ReadOnly=True)]);locked=json.loads(run(['inspect-annots','locked.ofd']).stdout)[0]['Pages'][0]['Annotations'][-1]['ID'];leaf('locked-update',[dict(update[0],Id=locked)],'locked.ofd',1);leaf('wrong-kind',[dict(update[0],Id=int(allnotes[0]['ID']))],'source.ofd',1);edit('no-tier',[dict(action='overlay',page=1,source=1,sourcePage=2)],expected=1)
 protected=work/'protected.ofd';protected.write_bytes(b'protected');run(['edit-annots','source.json','protected.ofd','base.ofd'],1);assert protected.read_bytes()==b'protected';(work/'broken.ofd').write_bytes(b'broken');run(['edit-annots','source.json','bad.ofd','broken.ofd'],1);assert not(work/'bad.ofd').exists();assert sha(work/'base.ofd')==originalhash
 report['functionalChecksPassed']=True;report['textVisualChecksPassed']=all(v['passed']for key in ['glyphPixels','colorPixels']for v in report[key].values());report['passed']=report['textVisualChecksPassed'];report['fullLibraryVisualAcceptancePassed']=False;report['historicalFailuresRetained']='wide Splash.943089<.95, nativeTTF3pixels/max13, Cairo7pixels/max2>1, Java origin/PathCTM/image180, SplashPNGedges unchanged'
 if a.export_samples:
  target=root/'samples/documents/text-annotations';target.mkdir(parents=True,exist_ok=True)
  for src,dest in [('base.ofd','base.ofd'),('source.json','add-plan.json'),('source.ofd','source.ofd'),('edited.json','edit-plan.json'),('edited.ofd','edited.ofd'),('edited.pdf','edited.pdf'),('edited-cairo-1.png','preview.png')]:shutil.copyfile(work/src,target/dest)
  shutil.copyfile(root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OFL.txt',target/'FONT-LICENSE.txt');manifest={'scope':report['scope'],'selfGeneratedNoPersonalData':True,'textVisualPassed':report['textVisualChecksPassed'],'fullLibraryVisualPassed':False,'files':[{'path':f.name,'bytes':f.stat().st_size,'sha256':sha(f)}for f in sorted(target.iterdir())if f.is_file()and f.name not in ['README.md','manifest.json']]};(target/'manifest.json').write_text(json.dumps(manifest,ensure_ascii=False,indent=2)+'\n')
except Exception as e:report['functionalChecksPassed']=False;report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'functionalChecksPassed':report.get('functionalChecksPassed'),'checks':len(report['checks']),'failedGlyphs':{k:v for k,v in report.get('glyphPixels',{}).items()if not v['passed']},'failedColors':{k:v for k,v in report.get('colorPixels',{}).items()if not v['passed']}}))
raise SystemExit(0 if report['passed']else 1)
