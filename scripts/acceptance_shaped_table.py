#!/usr/bin/env python3
"""Independent shaped-table hard-line planner + FontTools geometry, CLI, PDF text and same-backend edit/merge. No SDK/browser/network."""
if not __debug__:raise RuntimeError('Assertions required')
import re
import argparse,ctypes as C,ctypes.util,io,copy,hashlib,importlib.metadata,json,math,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();assets=a.assets.resolve()/'shaped-table'
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
report=dict(passed=False,calls=[],pairs=[],pdfPages=0,versions={n:importlib.metadata.version(n)for n in ['fonttools','Pillow','pypdf']},wholeLibraryVisualPassed=False)
q='{http://www.ofdspec.org/2016}'
r=report
h=C.CDLL(ctypes.util.find_library('harfbuzz'))
class Info(C.Structure):_fields_=[(x,C.c_uint32)for x in ['codepoint','mask','cluster','var1','var2']]
class Position(C.Structure):_fields_=[(x,C.c_int32)for x in ['x_advance','y_advance','x_offset','y_offset']]+[('var',C.c_uint32)]
def fn(name,args,ret):
 f=getattr(h,name);f.argtypes=args;f.restype=ret;return f
ptr=C.c_void_p;u=C.c_uint;i=C.c_int
blob=fn('hb_blob_create',[C.c_char_p,u,i,ptr,ptr],ptr);face=fn('hb_face_create',[ptr,u],ptr);font=fn('hb_font_create',[ptr],ptr);ot=fn('hb_ot_font_set_funcs',[ptr],None);scale=fn('hb_font_set_scale',[ptr,i,i],None);buf=fn('hb_buffer_create',[],ptr);add=fn('hb_buffer_add_utf8',[ptr,C.c_char_p,i,u,i],None);guess=fn('hb_buffer_guess_segment_properties',[ptr],None);shape=fn('hb_shape',[ptr,ptr,ptr,u],None);infos=fn('hb_buffer_get_glyph_infos',[ptr,C.POINTER(u)],C.POINTER(Info));positions=fn('hb_buffer_get_glyph_positions',[ptr,C.POINTER(u)],C.POINTER(Position))
for name in ['blob','face','font','buffer']:fn('hb_'+name+'_destroy',[ptr],None)
r['harfBuzzVersion']=fn('hb_version_string',[],C.c_char_p)().decode()
def harfbuzz(data,text):
 b=blob(data,len(data),0,None,None);f=face(b,0);ft=font(f);buffer=buf()
 try:
  ot(ft);scale(ft,1000,1000);encoded=text.encode();add(buffer,encoded,len(encoded),0,len(encoded));guess(buffer);shape(ft,buffer,None,0);n=u();gi=infos(buffer,C.byref(n));gp=positions(buffer,C.byref(n));out=[];x=0
  for j in range(n.value):
   out.append(dict(glyph=gi[j].codepoint,cluster=gi[j].cluster,originX=x+gp[j].x_offset,originY=gp[j].y_offset,advanceX=gp[j].x_advance,advanceY=gp[j].y_advance,offsetX=gp[j].x_offset,offsetY=gp[j].y_offset));x+=gp[j].x_advance
  return out,x
 finally:h.hb_buffer_destroy(buffer);h.hb_font_destroy(ft);h.hb_face_destroy(f);h.hb_blob_destroy(b)
def glyphs(data,text,size):
 ft=TTFont(io.BytesIO(data));units=ft['head'].unitsPerEm;assert units==1000
 shaped,advance=harfbuzz(data,text);bytestarts={};b=u16=0
 for c in text:bytestarts[b]=u16;b+=len(c.encode());u16+=len(c.encode('utf-16-le'))//2
 bytestarts[b]=u16;result=[];minx=maxx=0;up=max(0,ft['hhea'].ascent)*size/units;down=max(0,-ft['hhea'].descent)*size/units;gs=ft.getGlyphSet();order=ft.getGlyphOrder()
 for i,g in enumerate(shaped):
  start=g['cluster'];end=shaped[i+1]['cluster']if i+1<len(shaped)else len(text.encode());assert start<end
  pen=ControlBoundsPen(gs);gs[order[g['glyph']]].draw(pen);box=pen.bounds or(0,0,0,0)
  x=g['originX']*size/units;y=g['originY']*size/units
  minx=min(minx,x+min(0,box[0])*size/units);maxx=max(maxx,x+max(0,box[2])*size/units)
  up=max(up,max(0,box[3])*size/units+y);down=max(down,max(0,-box[1])*size/units-y)
  result.append(dict(glyph=g['glyph'],start=bytestarts[start],length=bytestarts[end]-bytestarts[start],text=text.encode()[start:end].decode(),x=x,y=y))
 width=max(maxx,advance*size/units)-minx;height=max(size*1.2,up+down+max(0,ft['hhea'].lineGap)*size/units)
 return result,dict(width=width,shift=-minx,height=height,baseline=up+(height-up-down)/2)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);report['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stderr);return v.stdout
def close(x,y):assert abs(x-y)<=1e-9,(x,y)
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
try:
 fontpath=root/'tests/Ofdrw.Tests/Fixtures/SinglePosition/mixed.ttf';cjkpath=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';fontdata={1:fontpath.read_bytes(),2:cjkpath.read_bytes()}
 def metrics(text,style):
  gs,m=glyphs(fontdata[style['font']],text,style['size']);return dict(m,glyphs=gs,style=style)
 plan=json.loads((assets/'plan.json').read_text());trace=json.loads((assets/'flow.json').read_text());rows=plan['rows'];prepared=[];widths=[]
 for row in rows:
  rowlines=[];cw=[];col=0
  for cell in row:
   span=cell.get('columnSpan',1);cw.append(sum([30,30][col:col+span]));col+=span;ls=[]
   for ci,part in enumerate(cell.get('content',[cell])):
    contentindex=ci if 'content'in cell else None
    if 'image'in part:
     image=part['image'];assert image['width']<=cw[-1]-2;ls.append(dict(image=image,height=image['height']+part.get('after',0),contentindex=contentindex));continue
    text=part.get('text',''.join(v['text']for v in part.get('spans',[])));texts=text.split('\n');at=0
    for i,t in enumerate(texts):
     m=metrics(t,part.get('style',cell.get('style',plan['style'])));assert m['width']<=cw[-1]-2;ls.append(dict(text=t,start=at,hard=i<len(texts)-1,lineheight=m['height'],contentindex=contentindex,**m));at+=len(t)+1
    ls[-1]['height']+=part.get('after',0)
   rowlines.append(ls)
  prepared.append(rowlines);widths.append(cw)
 heights=[max(sum(l['height']for l in c)for c in row)+2 for row in prepared];header=heights[0];body=44-header;page=1;y=8;expected=[];fragments=[];grid={};expectedimages=[]
 def paint(row,starts,ends,continued,more):
  global y
  h=max(sum(l['height']for l in prepared[row][c][start:end])for c,(start,end)in enumerate(zip(starts,ends)))+2;fragments.append(dict(Page=page,Row=row,Header=row==0,ContinuedFromPrevious=continued,ContinuesNext=more,Boundary=dict(X=5,Y=y,Width=60,Height=h)));rects=grid.setdefault(page,[])
  if row==0:rects.append((5,y,60,h))
  rects.extend([(5,y,60,.2),(5,y+h-.2,60,.2)]);x=5
  for width in widths[row]+[0]:rects.append((min(x,64.8),y,.2,h));x+=width
  x=6;col=0
  for c,(start,end)in enumerate(zip(starts,ends)):
   consumed=sum(l['height']for l in prepared[row][c][start:end]);spare=h-2-consumed;align=rows[row][c].get('verticalAlignment','center');yy=y+1+(spare if align=='bottom'else spare/2 if align=='center'else 0)
   for l in prepared[row][c][start:end]:
    if 'image'in l:
     image=l['image'];spare=widths[row][c]-2-image['width'];dx=spare/2 if image['alignment']=='center'else spare if image['alignment']=='right'else 0
     expectedimages.append(dict(Page=page,Boundary=[x+dx,yy,image['width'],image['height']]))
    else:
     e=dict(Page=page,Row=row,Column=col,Header=row==0,Text=l['text'],SourceStart=l['start'],SourceLength=len(l['text']),HardBreak=l['hard'],X=x+l['shift']+((widths[row][c]-2-l['width'])/2 if l['style'].get('alignment')=='center'else widths[row][c]-2-l['width'] if l['style'].get('alignment')=='right'else 0),Y=yy,Width=l['width'],Height=l['lineheight'],Baseline=yy+l['baseline'],room=widths[row][c]-2,baseX=x,metric=l)
     if l['contentindex']is not None:e['ContentIndex']=l['contentindex']
     expected.append(e)
    yy+=l['height']

   x+=widths[row][c];col+=rows[row][c].get('columnSpan',1)
  y+=h
 def newpage():
  global page,y
  page+=1;y=8;paint(0,[0]*len(prepared[0]),[len(c)for c in prepared[0]],False,False)
 paint(0,[0]*len(prepared[0]),[len(c)for c in prepared[0]],False,False)
 for row in range(1,len(rows)):
  if heights[row]<=body:
   if y+heights[row]>52+1e-9:newpage()
   paint(row,[0]*len(prepared[row]),[len(c)for c in prepared[row]],False,False);continue
  at=[0]*len(prepared[row]);continued=False
  while any(n<len(c)for n,c in zip(at,prepared[row])):
   minimum=max((c[n]['height']for n,c in zip(at,prepared[row])if n<len(c)),default=0)+2
   if y+minimum>52+1e-9:newpage()
   ends=[]
   for n,c in zip(at,prepared[row]):
    used=2
    while n<len(c)and used+c[n]['height']<=52-y+1e-9:used+=c[n]['height'];n+=1
    ends.append(n)
   more=any(n<len(c)for n,c in zip(ends,prepared[row]));paint(row,at,ends,continued,more);at=ends;continued=True
   if more:newpage()
 assert page==trace['PageCount'] and len(expected)==len(trace['Lines']) and len(fragments)==len(trace['TableFragments'])
 for e,t in zip(expected,trace['Lines']):
  for k,v in e.items():
   if k in ['room','baseX','metric']:continue
   if isinstance(v,float):close(v,t[k])
   else:assert v==t[k],(k,v,t[k])
 for e,t in zip(fragments,trace['TableFragments']):
  for k,v in e.items():
   if k=='Boundary':
    for a0,b0 in v.items():close(b0,t[k][a0])
   else:assert v==t[k]
 source=parts(assets/'source.ofd');control=dict(source)
 for pn in range(1,page+1):
  path=f'Doc_0/Pages/Page_{pn-1}/Content.xml';tree=E.fromstring(source[path]);objs=tree.findall('.//'+q+'Content/'+q+'Layer/'+q+'TextObject');es=[e for e in expected if e['Page']==pn and e['Text']];assert len(objs)==len(es)
  for obj,e in zip(objs,es):
   codes=obj.findall(q+'TextCode');maps=obj.findall(q+'CGTransform');gs=e['metric']['glyphs'];assert len(codes)==len(maps)==len(gs)
   boundary=list(map(float,obj.get('Boundary').split()));want=[e['baseX'],e['Y'],e['room'],e['Height']]
   for actual,value in zip(boundary,want):close(actual,value)
   origin=e['X']-e['baseX'];baseline=e['Baseline']-e['Y']
   for code,mapping,g in zip(codes,maps,gs):
    assert code.text==g['text'] and int(mapping.get('CodePosition'))==g['start'] and int(mapping.get('CodeCount'))==g['length'] and int(mapping.find(q+'Glyphs').text)==g['glyph']
    close(float(code.get('X')),origin+g['x']);close(float(code.get('Y')),baseline-g['y'])
    code.set('X',format(origin+g['x'],'.17g'));code.set('Y',format(baseline-g['y'],'.17g'))
   obj.set('Boundary',' '.join(format(v,'.12g')for v in want))
  images=tree.findall('.//'+q+'Content/'+q+'Layer/'+q+'ImageObject');wanted=[im for im in expectedimages if im['Page']==pn];assert len(images)==len(wanted)
  for obj,im in zip(images,wanted):
   for actual,value in zip(map(float,obj.get('Boundary').split()),im['Boundary']):close(actual,value)
   obj.set('Boundary',' '.join(format(v,'.12g')for v in im['Boundary']))
  paths=tree.findall('.//'+q+'Content/'+q+'Layer/'+q+'PathObject');assert len(paths)==len(grid[pn])
  for obj,rect in zip(paths,grid[pn]):
   for actual,value in zip(map(float,obj.get('Boundary').split()),rect):close(actual,value)
  control[path]=E.tostring(tree,encoding='utf-8',xml_declaration=True)
 with zipfile.ZipFile(w/'control.ofd','w',zipfile.ZIP_DEFLATED)as z:
  for n,b in control.items():z.writestr(n,b)
 report['independentGeometry']=dict(pages=page,bodyLines=len(expected),rowFragments=len(fragments),gridRectangles=sum(map(len,grid.values())),images=len(expectedimages),reference='HarfBuzz glyph clusters/GPOS origins, FontTools outline extents and independent linear hard-line table planner; not full Java layout parity')
 cli=json.loads(run(['layout-table',assets/'plan.json',w/'cli.ofd',fontpath,cjkpath]));assert cli==dict(PageCount=page,Lines=len(expected),PageTexts=page*2);assert parts(w/'cli.ofd')==source
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');run(['layout-table',assets/'plan.json',sentinel,fontpath,cjkpath],1);assert sentinel.read_bytes()==b'caller sentinel'
 for name,change in [('unknownScript',lambda p:p['style'].update(shapingScript='arab')),('richAmbiguity',lambda p:p['rows'][1][0].update(content=[dict(spans=[dict(text='AV')])])),('numericScript',lambda p:p['style'].update(shapingScript=1)),('defaultWhole',lambda p:p.pop('rowFlow'))]:
  invalid=copy.deepcopy(plan);change(invalid);file=w/(name+'.json');file.write_text(json.dumps(invalid));run(['layout-table',file,w/(name+'.ofd'),fontpath,cjkpath],1);assert not(w/(name+'.ofd')).exists()

 def pdf(name,path,count):
  target=w/(name+'.pdf');run(['convert-pdf',path,target]);doc=PdfReader(target,strict=True);assert len(doc.pages)==count
  for pn,p in enumerate(doc.pages,1):
   sourcepage=1 if name in ['edited','merged']and pn==1 else page if name=='merged'else pn
   expectedtext='中文表单'+f'{sourcepage}/{page}'+''.join(e['Text']for e in expected if e['Page']==sourcepage)
   actual=''.join((p.extract_text()or'').split());assert actual==''.join(expectedtext.split()),(name,pn,actual,expectedtext)
   # Check original spaces as well: bypass pypdf's geometric whitespace insertion,
   # decode actual text-show strings using each embedded font's ToUnicode bfchar.
   fontmaps={}
   for key,fontref in p['/Resources']['/Font'].items():
    cmap=fontref.get_object()['/ToUnicode'].get_object().get_data().decode('ascii');mapping={}
    for section in re.findall(r'beginbfchar(.*?)endbfchar',cmap,re.S):
     for code,value in re.findall(r'<([0-9A-F]+)>\s*<([0-9A-F]+)>',section):mapping[int(code,16)]=bytes.fromhex(value).decode('utf-16-be')
    fontmaps[key]=mapping
   decoded=[];selected=None
   for operands,op in p.get_contents().operations:
    if op==b'Tf':selected=operands[0]
    elif op in [b'TJ',b'Tj']:
     for item in operands[0] if op==b'TJ'else operands:
      if isinstance(item,(str,bytes)):
       raw=item.original_bytes if isinstance(item,str)else item
       decoded.extend(fontmaps[selected][value]for value in raw)
   assert ''.join(decoded)==expectedtext,(name,pn,decoded,expectedtext);report['pdfPages']+=1


  return target
 for name,path,count in [('actual',assets/'source.ofd',page),('control',w/'control.ofd',page),('edited',assets/'edited.ofd',page),('merged',assets/'merged.ofd',2)]:
  target=pdf(name,path,count)
  for pn in range(1,count+1):
   if name=='edited'and pn!=1:continue
   rotated=name in ['edited','merged']and pn==1;ww,hh=(120,140)if rotated else(140,120)
   run(['render',path,pn,ww,hh,w/f'{name}-{pn}.png']);run(['export-svg',path,pn,2,w/f'{name}-{pn}.svg']);validate((w/f'{name}-{pn}.svg').read_bytes());render(w/f'{name}-{pn}.svg',w/f'{name}-{pn}-svg.png')
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(pn),'-l',str(pn),'-scale-to-x',str(ww),'-scale-to-y',str(hh),str(target),str(w/f'{name}-{pn}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 def compare(label,x,y):
  with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
  with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
  assert sx==sy;ds=[abs(a-b)for a,b in zip(bx,by)];report['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0))
 for pn in range(1,page+1):
  for suf in ['.png','-svg.png','-cairo.png']:compare(f'control{pn}{suf}',w/f'actual-{pn}{suf}',w/f'control-{pn}{suf}')
 for pn,other,on in [(1,'edited',1),(2,'actual',page)]:
  for suf in ['.png','-svg.png','-cairo.png']:compare(f'merge{pn}{suf}',w/f'merged-{pn}{suf}',w/f'{other}-{on}{suf}')
 report['functionalPassed']=True;report['passed']=all(p['differentChannels']==0 for p in report['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:report[k]for k in ['passed','pdfPages']}))
raise SystemExit(0 if report['passed']else 1)
