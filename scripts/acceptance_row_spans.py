#!/usr/bin/env python3
"""Bounded rectangular rowspan: actual clean apphost/independent XML, fonts, PDF and pixels."""
import argparse,pathlib,json,copy,subprocess,os,zipfile,re,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'};q='{http://www.ofdspec.org/2016}';r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'environment':env}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout,'Failure must not print partial success'
 return v
def save(name,data):
 f=w/(name+'.json');f.write_text(json.dumps(data,ensure_ascii=True,indent=2)+'\n');return f
def pdf(name):run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
def image(name,page,width,height,label):
 f=w/(label+'.png');run(['render',w/(name+'.ofd'),page,width,height,f]);return Image.open(f).convert('RGB')
def diff(a,b):
 assert a.size==b.size;v=[abs(x-y)for x,y in zip(a.tobytes(),b.tobytes())];return{'tolerance':0,'maxError':max(v),'differentChannels':sum(x!=0 for x in v),'passed':not any(v)}
def pages(name):
 with zipfile.ZipFile(w/(name+'.ofd'))as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in doc.findall(q+'Pages/'+q+'Page')]
def text(ps):return[''.join(t.text or''for t in page.findall('.//'+q+'TextCode'))for page in ps]
def pdf_text(reader,page):
 maps={}
 for name,ref in page['/Resources']['/Font'].items():
  f=ref.get_object();cm=f['/ToUnicode'].get_object().get_data().decode('ascii');mp={}
  for sec in re.findall(r'\d+\s+beginbfchar(.*?)endbfchar',cm,re.S):
   for k,v in re.findall(r'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',sec):mp[bytes.fromhex(k)]=bytes.fromhex(v).decode('utf-16-be')
  assert mp and all(len(k)==1 for k in mp);maps[name]=mp
 out=[];active=None
 for args,op in ContentStream(page.get_contents(),reader).operations:
  if op==b'Tf':active=maps[args[0]]
  if op in[b'Tj',b'TJ']:
   for token in(args[0]if op==b'TJ'else[args[0]]):
    if isinstance(token,(str,bytes)):
     raw=token.original_bytes if isinstance(token,str)else bytes(token);out.extend(active[bytes([b])]for b in raw)
 return''.join(out)
def near(a,b):assert len(a)==len(b)and all(abs(x-y)<1e-8 for x,y in zip(a,b)),(a,b)
try:
 logo=a.test_assets.resolve()/'cell-logo.png';jpeg=a.test_assets.resolve()/'authored-jpeg.jpg';imageargs=['--image',logo,'--image',jpeg]
 header=[{'text':'','columnSpan':4,'minimumHeight':12,'content':[{'spans':[{'text':'中文表头','color':[10,80,180]},{'text':'编号','font':2}]},{'image':{'resource':1,'width':8,'height':3,'alignment':'right'}}]}]
 rows=[header]
 for i in range(1,9):
  rows.extend([[{'text':'号'+str(i),'rowSpan':2,'verticalAlignment':'bottom','minimumHeight':42},{'text':'','columnSpan':2,'content':[{'spans':[{'text':'中文','font':2,'size':5,'color':[220,20,30]},{'text':'表格自动分页，内容不能丢失。'}],'after':.5},{'image':{'resource':1,'width':8,'height':4,'alignment':'center'},'after':1},{'text':'图文','style':{'font':1,'size':3}}]},{'text':'','rowSpan':2,'image':{'resource':2,'width':8,'height':8,'alignment':'center'}}],[{'text':'后行内容','columnSpan':2,'minimumHeight':18,'verticalAlignment':'bottom'}]])
 data={'rows':rows,'columnWeights':[1,2,1,2],'style':{'font':1,'size':4},'page':{'width':120,'height':130,'left':8,'right':8,'top':8,'bottom':8},'padding':1.5,'repeatHeader':True,'info':{'docId':'owned-row-span-table','creator':'OFDRW.NET automatic flow'}}
 inp=save('input',data);out=json.loads(run(['layout-table',inp,w/'source.ofd',font,font,*imageargs]).stdout);run(['inspect',w/'source.ofd']);ps=pages('source');r['sourcePages']=len(ps);assert len(ps)>=3 and out['PageCount']==len(ps)
 run(['layout-table',inp,w/'repeated.ofd',font,font,*imageargs]);assert(w/'repeated.ofd').read_bytes()==(w/'source.ofd').read_bytes()
 narrow=copy.deepcopy(data);narrow['page']['width']=60;np=save('narrow-input',narrow);run(['layout-table',np,w/'narrow.ofd',font,font,*imageargs]);nps=pages('narrow');r['narrowPages']=len(nps);assert len(nps)>len(ps)
 tt=TTFont(font);upm=tt['head'].unitsPerEm;cmap=tt.getBestCmap()
 for name,pgs,total in [('source',ps,104),('narrow',nps,44)]:
  joined=''.join(text(pgs));assert joined.count('中文表头编号')==len(pgs)and joined.count('中文表格自动分页，内容不能丢失。')==8 and joined.count('后行内容')==8
  assert all(joined.count('号'+str(i))==1 for i in range(1,9))
  grids=[];bodyCount=0
  for page in pgs:
   grid=[o for o in page.findall('.//'+q+'PathObject')if o.find(q+'FillColor')is not None and o.find(q+'FillColor').attrib.get('Value')=='50 50 50'];assert(len(grid)-4)%16==0
   boxes=[list(map(float,o.attrib['Boundary'].split()))for o in grid];headerTop=boxes[0][1];headerBottom=boxes[1][1]+boxes[1][3];near(boxes[0],[8,8,total,.2]);assert headerTop==8
   nextTop=headerBottom
   for at in range(4,len(boxes),16):
    left,mid,right,second=[boxes[at+k:at+k+4]for k in[0,4,8,12]];top=left[0][1];end=left[1][1]+left[1][3];split=second[0][1];near([top],[nextTop]);assert end<=122+1e-8 and end-top>=42-1e-8 and end-split>=18-1e-8
    xs=[8,8+total/6,8+total*4/6,8+total/6];ws=[total/6,total/2,total/3,total/2];ys=[top,top,top,split];hs=[end-top,split-top,end-top,end-split]
    for box,x,ww,y,h in zip([left,mid,right,second],xs,ws,ys,hs):
     for actual,want in zip(box,[[x,y,ww,.2],[x,y+h-.2,ww,.2],[x,y,.2,h],[x+ww-.2,y,.2,h]]):near(actual,want)
    # The inner horizontal rule is represented ONLY over the unspanned middle columns.
    assert mid[1][0]==second[0][0]and abs(mid[1][2]-total/2)<1e-8;grids.append({'group':bodyCount,'top':top,'split':split,'end':end,'leftWidth':total/6,'middleWidth':total/2});bodyCount+=1;nextTop=end
   for obj in page.findall('.//'+q+'TextObject'):
    b=list(map(float,obj.attrib['Boundary'].split()));size=float(obj.attrib['Size']);code=obj.find(q+'TextCode');value=code.text or'';expected=[tt['hmtx'][cmap[ord(c)]][0]*size/upm for c in value];delta=list(map(float,code.attrib.get('DeltaX','').split()));near(delta,expected[:-1]);assert b[1]>=8 and b[1]+b[3]<=122+1e-8 and 0<=float(code.attrib['Y'])<=b[3]
  assert bodyCount==8;r.setdefault('independentRectangularGrid',{})[name]=grids
  pdf(name);pr=PdfReader(w/(name+'.pdf'));assert len(pr.pages)==len(pgs);assert[pdf_text(pr,page)for page in pr.pages]==text(pgs);assert[''.join((page.extract_text()or'').split())for page in pr.pages]==[''.join(v.split())for v in text(pgs)];r.setdefault('orderedPDFText',{})[name]=text(pgs)
  imgs={o.indirect_reference.idnum:o for page in pr.pages for ref in page['/Resources'].get('/XObject',{}).values()if(o:=ref.get_object()).get('/Subtype')=='/Image'};assert len(imgs)==2
  assert any(o.get_data()==jpeg.read_bytes()for o in imgs.values());assert any(o.get_data()==Image.open(logo).convert('RGB').tobytes()for o in imgs.values())
  with zipfile.ZipFile(w/(name+'.ofd'))as z:assert logo.read_bytes()in[z.read(n)for n in z.namelist()if n.endswith('.png')]and jpeg.read_bytes()in[z.read(n)for n in z.namelist()if n.endswith('.jpg')]
  r.setdefault('PDFPayloads',{})[name]={'PNGDecodedRGB':True,'JPEGCompressedBytes':True,'sharedImageResources':len(imgs)}
 source=image('source',1,240,260,'source');edit=save('edit',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]});run(['edit-ofd',edit,w/'edited.ofd',w/'source.ofd']);pdf('edited');r['editedPages']=len(pages('edited'));r['quarterTurnNative']=diff(source.transpose(Image.Transpose.ROTATE_270),image('edited',2,260,240,'rotated'));assert r['quarterTurnNative']['passed'];assert r['editedPages']==len(ps)+1
 hits=json.loads(run(['extract-region',w/'source.ofd',1,0,0,120,130]).stdout);target=next(h for h in hits['Hits']if h['Text']=='号1');replacement=save('replace',{'modificationDate':'2026-10-29','operations':[{'action':'replace-text-codes','page':1,'object':target['ObjectId']['Value'],'texts':['号9']}]});run(['edit-ofd',replacement,w/'replaced.ofd',w/'source.ofd']);pdf('replaced');assert text(pages('replaced'))[0]==text(ps)[0].replace('号1','号9',1)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);pdf('merged');mp=pages('merged');r['mergedPages']=len(mp);assert text(mp)==text(ps)+text(nps)and len(PdfReader(w/'merged.pdf').pages)==len(ps)+len(nps);r['mergeNative']=diff(source,image('merged',1,240,260,'merged'));assert r['mergeNative']['passed']
 for tool in['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','260',w/'source.pdf',w/tool],external=True);assert Image.open(w/(tool+'.png')).size==(240,260)
 # Bounded content-presence samples; these do not replace any full-buffer visual gate.
 r['independentImageInteriors']={}
 for label in['source','pdftocairo','pdftoppm']:
  im=Image.open(w/(label+'.png')).convert('RGB');samples=[]
  for obj in ps[0].findall('.//'+q+'ImageObject'):
   x,y,ww,hh=map(float,obj.attrib['Boundary'].split());xx=int((x+ww*.25)*2);yy=int((y+hh*.25)*2);samples.append(im.getpixel((xx,yy)))
  assert samples and(128,128,128)in samples;r['independentImageInteriors'][label]=samples
 assert r['independentImageInteriors']['source']==r['independentImageInteriors']['pdftocairo']==r['independentImageInteriors']['pdftoppm']
 # Fully occupied omitted-origin rows, maximum16 rowspan and 16colspan.
 full={'rows':[[{'text':'中文','rowSpan':16,'columnSpan':16,'minimumHeight':32}],*([[]]*15)],'columnWeights':[1]*16,'style':{'font':1,'size':4},'repeatHeader':False,'info':{'docId':'owned-full-sixteen-row-span','creator':'OFDRW.NET automatic flow'}}
 fp=save('full-sixteen',full);run(['layout-table',fp,w/'full-sixteen.ofd',font]);pdf('full-sixteen');assert text(pages('full-sixteen'))==['中文'];assert len(pages('full-sixteen')[0].findall('.//'+q+'PathObject'))==4;r['fullSixteenRectangle']={'rows':16,'columns':16,'physicalCells':1,'gridRectangles':4}
 def fail(label,bad):
  path=save(label,bad);dest=w/(label+'.ofd');run(['layout-table',path,dest,font,font,*imageargs],1);assert not dest.exists()
 for label,value in[('row-zero',0),('row-negative',-1),('row-seventeen',17),('row-fraction',1.5),('row-bool',True),('row-null',None),('row-overflow',16)]:
  bad=copy.deepcopy(data);bad['rows'][-2][0]['rowSpan']=value;fail(label,bad)
 bad=copy.deepcopy(data);bad['rows'][0][0]['rowSpan']=2;fail('header-crosses-body',bad)
 bad=copy.deepcopy(data);bad['rows'][2].append({'text':'隐含占位'});fail('occupied-placeholder',bad)
 bad=copy.deepcopy(data);bad['rows'][2][0]['columnSpan']=3;fail('rectangle-overlap',bad)
 bad=copy.deepcopy(data);bad['rows'][2][0]['columnSpan']=1;fail('uncovered-hole',bad)
 bad=copy.deepcopy(data);bad['rows'][2]=[];fail('uncovered-empty-row',bad)
 bad=copy.deepcopy(data);bad['rows'][2]=None;fail('null-row',bad)
 bad=copy.deepcopy(data);bad['rows'][1][0]['minimumHeight']=120;fail('oversized-group',bad)
 bad=copy.deepcopy(data);bad['rows'][1][1]['content'][0]['spans'][0]['text']='\ud800';fail('invalid-utf16',bad)
 bad=copy.deepcopy(data);bad['rows'][1][1]['content'][0]['spans'][0]['text']='\U0001f9ec';fail('missing-glyph',bad)
 bad=copy.deepcopy(data);bad['rows'][1][1]['content'][0]['spans'][0]['text']='ا';fail('complex-script',bad)
 bad=copy.deepcopy(data);bad['rows'][1][1]['content'][0]['rowSpan']=2;fail('nested-row-span',bad)
 protected=w/'protected.ofd';protected.write_bytes(b'owned-sentinel');run(['layout-table',inp,protected,font,font,*imageargs],1);assert protected.read_bytes()==b'owned-sentinel'
 r['functionalPassed']=True;r['scope']='RowSpan1..16 rectangular occupancy with ColumnSpan; origin row provenance and whole-cell alignment; connected row groups unsplit and repeated header independent; explicit .NET geometry adapter, no upstream Table/rowspan parity, arbitrary fixed-table merge editing, row splitting or shaping.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
