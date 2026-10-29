#!/usr/bin/env python3
"""Actual bounded horizontal column-span CLI, independent source/font/PDF inspection and page lifecycle."""
import argparse,pathlib,json,copy,subprocess,os,zipfile,re,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}';r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[]}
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
def source_text(ps):return[''.join(t.text or'' for t in page.findall('.//'+q+'TextCode'))for page in ps]
def pdf_source_text(reader,page):
 maps={}
 for name,ref in page['/Resources']['/Font'].items():
  f=ref.get_object();cmap=f['/ToUnicode'].get_object().get_data().decode('ascii');mapping={}
  for section in re.findall(r'\d+\s+beginbfchar(.*?)endbfchar',cmap,re.S):
   for key,value in re.findall(r'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',section):mapping[bytes.fromhex(key)]=bytes.fromhex(value).decode('utf-16-be')
  assert mapping and all(len(k)==1 for k in mapping);maps[name]=mapping
 result=[];active=None
 for args,op in ContentStream(page.get_contents(),reader).operations:
  if op==b'Tf':active=maps[args[0]]
  if op in [b'Tj',b'TJ']:
   for token in(args[0]if op==b'TJ'else[args[0]]):
    if isinstance(token,(str,bytes)):
     raw=token.original_bytes if isinstance(token,str)else bytes(token);result.extend(active[bytes([b])]for b in raw)
 return ''.join(result)
try:
 header=[{'text':'','spans':[{'text':'编'},{'text':'号','font':2}],'minimumHeight':12},{'text':'','spans':[{'text':'内','size':5,'color':[220,20,30]},{'text':'容','font':2,'size':3,'color':[10,150,30]}]},{'text':'','image':{'resource':1,'width':8,'height':6,'alignment':'center'}}]
 rows=[header]+[[{'text':str(i),'verticalAlignment':'bottom','minimumHeight':20},{'text':'','style':{'font':1,'size':4,'color':[10,80,180]},'spans':[{'text':'中文','font':2,'size':5,'color':[220,20,30]},{'text':'表格自动分页，','size':4},{'text':'内容不能丢失。','size':3,'color':[10,150,30],'letterSpacing':.1}]},{'text':'','image':{'resource':1 if i%2 else 2,'width':8,'height':6,'alignment':['left','center','right'][i%3]},'verticalAlignment':['top','center','bottom'][i%3]}]for i in range(1,9)]
 data={'rows':rows,'columnWeights':[1,3,2],'style':{'font':1,'size':4},'page':{'width':120,'height':120,'left':8,'top':8,'right':8,'bottom':8},'padding':1.5,'repeatHeader':True,'info':{'docId':'owned-rich-table-cli','title':'中文表格'}};
 for rowIndex,row in enumerate(rows):
  cell=row[1];rich=cell.pop('spans');cell['content']=[{'spans':rich,'after':.5 if rowIndex==0 else 1},{'image':{'resource':1 if rowIndex==0 or rowIndex%2 else 2,'width':8,'height':4,'alignment':['left','center','right'][rowIndex%3]},'after':.5 if rowIndex==0 else 1},{'text':'图文' if rowIndex==0 else '图片说明','style':{'font':1,'size':3,'color':[120,20,180]},'after':.75}]
 # Four logical columns, varying physical row shapes. A full-width repeated
 # group header precedes alternating 1+2+1 and 2+2 body rows.
 headerCell=rows[0][1];headerCell['columnSpan']=4;headerCell['content'][0]['spans'].insert(0,{'text':'编号','font':2,'size':3});rows[0]=[headerCell]
 for rowIndex in range(1,len(rows)):
  row=rows[rowIndex];row[1]['columnSpan']=2
  for cell in row:cell['minimumHeight']=27
  if rowIndex%2==0:row[2]['columnSpan']=2;rows[rowIndex]=[row[1],row[2]]
 data['columnWeights']=[1,1.5,1.5,2];data['info']['docId']='owned-column-span-cli'
 input=save('input',data);logo=a.test_assets.resolve()/'cell-logo.png';jpeg=a.test_assets.resolve()/'authored-jpeg.jpg';imageargs=['--image',logo,'--image',jpeg]
 out=json.loads(run(['layout-table',input,w/'source.ofd',font,font,*imageargs]).stdout);assert out['PageCount']>=3;run(['inspect',w/'source.ofd']);ps=pages('source');assert len(ps)==out['PageCount'];r['sourcePages']=len(ps)
 repeated=json.loads(run(['layout-table',input,w/'repeated.ofd',font,font,*imageargs]).stdout);assert repeated==out and(w/'source.ofd').read_bytes()==(w/'repeated.ofd').read_bytes()
 narrow=copy.deepcopy(data);narrow['page']['width']=60;np=save('narrow-input',narrow);run(['layout-table',np,w/'narrow.ofd',font,font,*imageargs]);nps=pages('narrow');assert len(nps)>len(ps);r['narrowPages']=len(nps);assert sum(len(p.findall('.//'+q+'TextObject'))for p in nps)>sum(len(p.findall('.//'+q+'TextObject'))for p in ps)
 for name,pgs in [('source',ps),('narrow',nps)]:
  text=source_text(pgs);joined=''.join(text);assert joined.count('编号')==len(pgs);assert sum(t.find(q+'TextCode').text=='内'and float(t.attrib['Size'])==5 for page in pgs for t in page.findall('.//'+q+'TextObject'))==len(pgs);assert joined.count('中文表格自动分页，内容不能丢失。')==8
  # FontTools reads independent OpenType metrics. Emitted glyph advances match, and baselines/line boxes stay inside the page body.
  tt=TTFont(font);upm=tt['head'].unitsPerEm;cmap=tt.getBestCmap();assert tt['hhea'].ascent>0 and tt['hhea'].descent<0
  for page in pgs:
   groups={}
   for t in page.findall('.//'+q+'TextObject'):
    box=list(map(float,t.attrib['Boundary'].split()));size=float(t.attrib['Size']);code=t.find(q+'TextCode');s=code.text or'';y=float(code.attrib['Y']);spacing=.1 if t.find(q+'FillColor')is not None and t.find(q+'FillColor').attrib.get('Value')=='10 150 30'else 0;expected=[tt['hmtx'][cmap[ord(c)]][0]*size/upm+spacing for c in s];delta=list(map(float,code.attrib.get('DeltaX','').split()));assert len(delta)==max(0,len(s)-1)and all(abs(x-y)<1e-9 for x,y in zip(delta,expected[:-1]));assert box[1]>=8 and box[1]+box[3]<=112+1e-8 and 0<=y<=box[3];groups.setdefault(tuple(box),[]).append((t,size,y))
   for box,runs in groups.items():
    up=max(size*tt['hhea'].ascent/upm for _,size,_ in runs);down=max(-size*tt['hhea'].descent/upm for _,size,_ in runs);gap=max(max(0,tt['hhea'].lineGap)*size/upm for _,size,_ in runs);h=max(max(size*1.2 for _,size,_ in runs),up+down+gap);baseline=up+(h-up-down)/2;assert abs(box[3]-h)<1e-9 and all(abs(y-baseline)<1e-9 for _,_,y in runs)
  gridChecks=[];nextBody=1
  for page in pgs:
   objects=list(page.iter());grid=[o for o in objects if o.tag==q+'PathObject' and o.find(q+'FillColor') is not None and o.find(q+'FillColor').attrib.get('Value')=='50 50 50']
   at=0;pageRow=0
   while at<len(grid):
    logicalRow=0 if pageRow==0 else nextBody;cells=data['rows'][logicalRow];count=len(cells)+3;parts=grid[at:at+count];assert len(parts)==count
    boxes=[list(map(float,o.attrib['Boundary'].split())) for o in parts];x,y,total,h=boxes[0][0],boxes[0][1],boxes[0][2],boxes[2][3];assert abs(x-8)<1e-9 and abs(total-((120 if name=='source' else 60)-16))<1e-9
    border=min(.2,min(h,total)/4);assert all(abs(v-t)<1e-8 for v,t in zip(boxes[0],[8,y,total,border]));assert all(abs(v-t)<1e-8 for v,t in zip(boxes[1],[8,y+h-border,total,border]))
    logical=0;expectedX=[8]
    for cell in cells:
     logical+=cell.get('columnSpan',1);expectedX.append(8+total*sum(data['columnWeights'][:logical])/sum(data['columnWeights']))
    expectedX[-1]-=border;assert logical==4
    assert all(all(abs(v-t)<1e-8 for v,t in zip(box,[xx,y,border,h])) for box,xx in zip(boxes[2:],expectedX))
    # Every text line occupies precisely its physical cell's combined width,
    # with the two outer padding edges applied once across its logical span.
    cellLeft=8;logical=0
    for cell in cells:
     span=cell.get('columnSpan',1);cellWidth=total*sum(data['columnWeights'][logical:logical+span])/sum(data['columnWeights']);logical+=span
     texts=[o for o in page.findall('.//'+q+'TextObject') if y+1e-8<float(o.attrib['Boundary'].split()[1])<y+h-1e-8 and abs(float(o.attrib['Boundary'].split()[0])-cellLeft-1.5)<1e-8]
     assert texts or 'image' in cell
     for obj in texts:assert abs(float(obj.attrib['Boundary'].split()[2])-(cellWidth-3))<1e-8
     if cell.get('text','').isdigit():
      assert len(texts)==1;numberBox=list(map(float,texts[0].attrib['Boundary'].split()));assert abs(numberBox[1]+numberBox[3]-(y+h-1.5))<1e-8
     if 'image' in cell:
      spec=cell['image'];imagesInCell=[o for o in page.findall('.//'+q+'ImageObject') if y+1e-8<float(o.attrib['Boundary'].split()[1])<y+h-1e-8 and cellLeft<float(o.attrib['Boundary'].split()[0])<cellLeft+cellWidth];assert len(imagesInCell)==1
      imageBox=list(map(float,imagesInCell[0].attrib['Boundary'].split()));freeX=cellWidth-3-spec['width'];freeY=h-3-spec['height'];dx={'left':0,'center':freeX/2,'right':freeX}[spec['alignment']];dy={'top':0,'center':freeY/2,'bottom':freeY}[cell.get('verticalAlignment','center')]
      assert all(abs(v-t)<1e-8 for v,t in zip(imageBox,[cellLeft+1.5+dx,y+1.5+dy,spec['width'],spec['height']]))
     cellLeft+=cellWidth
    gridChecks.append({'logicalRow':logicalRow,'physicalCells':len(cells),'darkGridRectangles':count,'verticalX':expectedX,'rowTop':y,'rowHeight':h})
    if pageRow:nextBody+=1
    pageRow+=1;at+=count
  assert nextBody==9;r.setdefault('independentSpanGridGeometry',{})[name]=gridChecks
  # Independent block-stack geometry: the image starts after the final rich line,
  # and the caption starts after the image, including repeated header stacks.
  stackChecks=[]
  for page in pgs:
   objects=[o for o in page.iter() if o.tag in [q+'TextObject',q+'ImageObject']]
   for index,obj in enumerate(objects):
    box=list(map(float,obj.attrib['Boundary'].split()))
    if obj.tag!=q+'ImageObject' or abs(box[3]-4)>1e-9:continue
    before=objects[index-1];after=objects[index+1];prior=list(map(float,before.attrib['Boundary'].split()));caption=list(map(float,after.attrib['Boundary'].split()));label=after.find(q+'TextCode').text;gap=.5 if label=='图文' else 1
    assert before.tag==after.tag==q+'TextObject' and label in ['图文','图片说明']
    assert abs(box[1]-prior[1]-prior[3]-gap)<1e-8 and abs(caption[1]-box[1]-box[3]-gap)<1e-8
    assert float(after.attrib['Size'])==3 and after.find(q+'FillColor').attrib['Value']=='120 20 180'
    stackChecks.append({'imageTop':box[1],'previousLineBottom':prior[1]+prior[3],'captionTop':caption[1],'after':gap})
  assert len(stackChecks)==len(pgs)+8;r.setdefault('independentBlockStackGeometry',{})[name]=stackChecks
  pdf(name);pp=PdfReader(w/(name+'.pdf'));assert len(pp.pages)==len(pgs);actual=[pdf_source_text(pp,p)for p in pp.pages];assert actual==text,(name,actual,text);ordinary=[p.extract_text()or''for p in pp.pages];assert[''.join(s.split())for s in ordinary]==[''.join(s.split())for s in text];r.setdefault('orderedPDFText',{})[name]=actual;r.setdefault('ordinaryPDFExtractionWithInferredSpacing',{})[name]=ordinary
  with zipfile.ZipFile(w/(name+'.ofd'))as z:
   payloads=[z.read(n)for n in z.namelist()if n.endswith(('.png','.jpg'))];assert len(payloads)==2 and logo.read_bytes()in payloads and jpeg.read_bytes()in payloads
  images={obj.indirect_reference.idnum:obj for page in pp.pages for ref in page['/Resources'].get('/XObject',{}).values()if(obj:=ref.get_object()).get('/Subtype')=='/Image'};assert len(images)==2
  png=[o for o in images.values()if o['/Width']==4];jpg=[o for o in images.values()if o['/Width']==8];assert len(png)==len(jpg)==1 and png[0]['/Height']==2 and jpg[0]['/Height']==8;assert png[0].get_data()==Image.open(logo).convert('RGB').tobytes();assert jpg[0].get_data()==jpeg.read_bytes()
  decoded=[img.image.convert('RGB')for img in pp.pages[0].images];assert any(im.size==(4,2)and im.tobytes()==Image.open(logo).convert('RGB').tobytes()for im in decoded);assert any(im.size==(8,8)and all(p==(128,128,128)for p in im.get_flattened_data())for im in decoded);r.setdefault('PDFEmbeddedImagePayloads',{})[name]={'resources':2,'PNGDecodedRGBExact':True,'JPEGCompressedBytesExact':True,'JPEGIndependentPillowDecodedGray128':True}
 original=image('source',1,240,240,'source');allhits=json.loads(run(['extract-region',w/'source.ofd',1,0,0,120,120]).stdout);save('regions',allhits);field=next(h for h in allhits['Hits']if h['Text']=='1');assert field['Characters'][0]['Baseline']['Y']>20
 edit=save('edit',{'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]});run(['edit-ofd',edit,w/'edited.ofd',w/'source.ofd']);pdf('edited');r['quarterTurnNative']=diff(original.transpose(Image.Transpose.ROTATE_270),image('edited',2,240,240,'rotated'));assert r['quarterTurnNative']['passed'];assert len(PdfReader(w/'edited.pdf').pages)==len(ps)+1
 replacement=save('replace',{'modificationDate':'2026-10-29','operations':[{'action':'replace-text-codes','page':1,'object':field['ObjectId']['Value'],'texts':['9']}]});run(['edit-ofd',replacement,w/'replaced.ofd',w/'source.ofd']);pdf('replaced');rp=pages('replaced');expected=source_text(ps);assert source_text(rp)[0]==expected[0].replace('1','9',1)and source_text(rp)[1:]==expected[1:]
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);pdf('merged');assert len(PdfReader(w/'merged.pdf').pages)==len(ps)+len(nps);assert source_text(pages('merged'))==source_text(ps)+source_text(nps);r['mergedNative']=diff(original,image('merged',1,240,240,'merged-first'));assert r['mergedNative']['passed']
 for tool in ['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','240',w/'source.pdf',w/tool],external=True);assert Image.open(w/(tool+'.png')).size==(240,240)
 # Actual independent backend pixels must contain the intended dominant color inside each cropped text run.
 # This is a content-presence check, not a replacement for retained strict visual parity gates.
 r['coloredLinePresence']={}
 for label in ['source','pdftocairo','pdftoppm']:
  bitmap=Image.open(w/(label+'.png')).convert('RGB');counts=[]
  for text in ps[0].findall('.//'+q+'TextObject'):
   color=text.find(q+'FillColor')
   if color is None:continue
   left,top,width,height=map(float,text.attrib['Boundary'].split());code=text.find(q+'TextCode');size=float(text.attrib['Size']);start=left+float(code.attrib['X']);spacing=.1 if color.attrib.get('Value')=='10 150 30'else 0;extent=sum(tt['hmtx'][cmap[ord(c)]][0]*size/upm+spacing for c in code.text or'');channels=list(map(int,color.attrib['Value'].split()));dominant=max(range(3),key=lambda n:channels[n]);crop=bitmap.crop((int(start*2),int(top*2),int((start+extent)*2+.999),int((top+height)*2+.999)));count=sum(rgb[dominant]-max(rgb[n]for n in range(3)if n!=dominant)>30 for rgb in crop.get_flattened_data());assert count>0,(label,code.text,channels);counts.append(count)
  assert counts;r['coloredLinePresence'][label]=counts
 # Independent sample positions lie inside constant source quadrants, away from grid/image edges.
 r['imageCenterColors']={}
 with zipfile.ZipFile(w/'source.ofd') as z:
  resources=E.fromstring(z.read('Doc_0/DocumentRes.xml'));resourceImages={}
  import io
  for resource in resources.findall('.//'+q+'MultiMedia'):
   location=resource.find(q+'MediaFile').text;resourceImages[resource.attrib['ID']]=Image.open(io.BytesIO(z.read('Doc_0/Res/'+location))).convert('RGB')
 firstImages=ps[0].findall('.//'+q+'ImageObject');assert len(firstImages)>=4
 for label in ['source','pdftocairo','pdftoppm']:
  bitmap=Image.open(w/(label+'.png')).convert('RGB');colors=[]
  for i,obj in enumerate(firstImages):
   left,top,width,height=map(float,obj.attrib['Boundary'].split());resource=obj.attrib['ResourceID'];expectedImage=resourceImages[resource]
   samples=[]
   for fx,fy in [(.25,.25),(.75,.25),(.25,.75),(.75,.75)]:
    color=bitmap.getpixel((int((left+width*fx)*2),int((top+height*fy)*2)));expected=expectedImage.getpixel((int(expectedImage.width*fx),int(expectedImage.height*fy)));assert color==expected,(label,i,color,expected);samples.append(color)
   colors.append(samples)
  r['imageCenterColors'][label]=colors
 # Product failure controls: no file/partial stdout and protected destination untouched.
 bad=copy.deepcopy(data);bad['rows'][1][0]['minimumHeight']=100;path=save('overflow',bad);run(['layout-table',path,w/'overflow.ofd',font,font,*imageargs],1);assert not(w/'overflow.ofd').exists()
 bad=copy.deepcopy(data);bad['rows'][1][0]['style']={'font':3};path=save('bad-font',bad);run(['layout-table',path,w/'bad-font.ofd',font,font,*imageargs],1);assert not(w/'bad-font.ofd').exists()
 path=w/'duplicate.json';path.write_text('{"rows":[],"rows":[]}');run(['layout-table',path,w/'duplicate.ofd',font,font,*imageargs],1);assert not(w/'duplicate.ofd').exists()
 path=w/'unknown.json';bad=copy.deepcopy(data);bad['rows'][1][0]['unknown']=[];path.write_text(json.dumps(bad));run(['layout-table',path,w/'unknown.ofd',font,font,*imageargs],1);assert not(w/'unknown.ofd').exists()
 sentinel=w/'protected.ofd';sentinel.write_bytes(b'owned-sentinel');run(['layout-table',input,sentinel,font,font,*imageargs],1);assert sentinel.read_bytes()==b'owned-sentinel';run(['layout-table'],1)
 for label,modify in [('wide-image',lambda d:d['rows'][1][2]['image'].update(width=200)),('invalid-image-index',lambda d:d['rows'][1][2]['image'].update(resource=3)),('mixed-text-image',lambda d:d['rows'][1][2].update(text='不能丢失')),('image-text-style',lambda d:d['rows'][1][2].update(style={'font':1})),('implicit-image-path',lambda d:d['rows'][1][2]['image'].update(path='not-opened.png'))]:
  bad=copy.deepcopy(data);modify(bad);path=save(label,bad);run(['layout-table',path,w/(label+'.ofd'),font,font,*imageargs],1);assert not(w/(label+'.ofd')).exists()
 run(['layout-table',input,w/'missing-image.ofd',font,font],1);assert not(w/'missing-image.ofd').exists()
 run(['layout-table',input,w/'unused-image.ofd',font,font,*imageargs,'--image',w/'never-opened.png'],1);assert not(w/'unused-image.ofd').exists()
 badjpeg=run(['layout-table',input,w/'corrupt-jpeg.ofd',font,font,'--image',logo,'--image',a.test_assets.resolve()/'corrupt-entropy.jpg'],1);assert'JPEG'in badjpeg.stderr and not(w/'corrupt-jpeg.ofd').exists()
 for label,modify in [('mixed-plain-rich',lambda d:d['rows'][1][1].update(text='不能丢失')),('mixed-image-rich',lambda d:d['rows'][1][2].update(spans=[{'text':'中文'}])),('empty-spans',lambda d:d['rows'][1][1]['content'][0].update(spans=[])),('bad-span-font',lambda d:d['rows'][1][1]['content'][0]['spans'][0].update(font=3)),('negative-span-spacing',lambda d:d['rows'][1][1]['content'][0]['spans'][0].update(letterSpacing=-1)),('unknown-span-weight',lambda d:d['rows'][1][1]['content'][0]['spans'][0].update(bold=True))]:
  bad=copy.deepcopy(data);modify(bad);path=save(label,bad);run(['layout-table',path,w/(label+'.ofd'),font,font,*imageargs],1);assert not(w/(label+'.ofd')).exists()
 for label,modify in [
  ('empty-content',lambda c:c.update(content=[])),('too-many-blocks',lambda c:c.update(content=[{'text':'中'}]*65)),('null-block',lambda c:c.update(content=[None])),
  ('empty-block',lambda c:c.update(content=[{}])),('multi-block-payload',lambda c:c['content'][0].update(text='中')),
  ('outer-spans-content',lambda c:c.update(spans=[{'text':'中'}])),('outer-image-content',lambda c:c.update(image={'resource':1,'width':8,'height':4,'alignment':'left'})),
  ('nested-content',lambda c:c['content'][0].update(content=[{'text':'中'}])),('spanning-block',lambda c:c['content'][0].update(columnSpan=2)),
  ('negative-after',lambda c:c['content'][0].update(after=-.1)),('large-after',lambda c:c['content'][0].update(after=101)),
  ('last-after-overflow',lambda c:c['content'][-1].update(after=100)),('block-resource',lambda c:c['content'][1]['image'].update(resource=3)),
  ('block-wide-image',lambda c:c['content'][1]['image'].update(width=200)),('block-image-style',lambda c:c['content'][1].update(style={'font':1})),
  ('block-image-unknown-path',lambda c:c['content'][1]['image'].update(path='never-opened.png')),('block-missing-glyph',lambda c:c['content'][-1].update(text='\U0001f9ec')),
  ('block-invalid-unicode',lambda c:c['content'][-1].update(text='\ud800'))]:
  bad=copy.deepcopy(data);modify(bad['rows'][1][1]);path=save(label,bad);run(['layout-table',path,w/(label+'.ofd'),font,font,*imageargs],1);assert not(w/(label+'.ofd')).exists()
 # A complete sixteen-column span is a positive boundary, with no placeholders.
 sixteen={'rows':[[{'text':'中文','columnSpan':16}]],'columnWeights':[1]*16,'style':{'font':1,'size':4},'repeatHeader':False,'info':{'docId':'owned-full-sixteen-span-control','creator':'OFDRW.NET automatic flow'}}
 path=save('full-sixteen',sixteen);result=json.loads(run(['layout-table',path,w/'full-sixteen.ofd',font]).stdout);assert result['PageCount']==1;assert source_text(pages('full-sixteen'))==['中文'];pdf('full-sixteen');sixteenPDF=PdfReader(w/'full-sixteen.pdf');assert pdf_source_text(sixteenPDF,sixteenPDF.pages[0])=='中文';sixteenGrid=[o for o in pages('full-sixteen')[0].findall('.//'+q+'PathObject') if o.find(q+'FillColor') is not None and o.find(q+'FillColor').attrib.get('Value')=='50 50 50'];assert len(sixteenGrid)==4;r['fullSixteenSpan']={'logicalColumns':16,'physicalCells':1,'gridRectangles':4,'orderedPDFText':'中文'}
 for label,modify in [('span-zero',lambda d:d['rows'][1][1].update(columnSpan=0)),('span-negative',lambda d:d['rows'][1][1].update(columnSpan=-1)),('span-seventeen',lambda d:d['rows'][1][1].update(columnSpan=17)),('span-noninteger',lambda d:d['rows'][1][1].update(columnSpan=1.5)),('span-bool',lambda d:d['rows'][1][1].update(columnSpan=True)),('span-hole',lambda d:d['rows'][1][1].update(columnSpan=1)),('span-overlap',lambda d:d['rows'][1][1].update(columnSpan=3)),('span-placeholder',lambda d:d['rows'][1].insert(2,{'text':''})),('rowspan-unknown',lambda d:d['rows'][1][1].update(rowSpan=2))]:
  bad=copy.deepcopy(data);modify(bad);path=save(label,bad);target=w/(label+'.ofd');run(['layout-table',path,target,font,font,*imageargs],1);assert not target.exists()
 oversized=w/'over-one-mib.json';oversized.write_bytes(b' '*((1024*1024)+1));run(['layout-table',oversized,w/'over-one-mib.ofd',font,font,*imageargs],1);assert not(w/'over-one-mib.ofd').exists()
 r['functionalPassed']=True;r['scope']='Horizontal spans1..16 over exact logical row coverage; row-local physical grid boundaries and combined-width wrapping; explicit 1..64 nonnested text/spans/image blocks in a cell; measured vertical stacking, trailing After including final block, whole-cell alignment and repeated headers; no inline images, vertical spanning, row splitting, shaping or full Java Cell parity.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
