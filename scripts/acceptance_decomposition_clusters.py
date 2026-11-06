#!/usr/bin/env python3
"""Independent HarfBuzz/FontTools checks for bounded ccmp and actual OFD glyph maps.
Same-backend controls use independent HB glyph origins, not cross-backend equivalence."""
if not __debug__:raise RuntimeError('Assertions required')
import ctypes as C,ctypes.util,io,math
from fontTools.ttLib import TTFont
import argparse,hashlib,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'decomposition-clusters';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false' and Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute()
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));N='{http://www.ofdspec.org/2016}';r=dict(passed=False,calls=[],pairs=[],pdfPages=0,geometryChecks=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(v.stdout,v.stderr);return v.stdout
def parse(path):
 with zipfile.ZipFile(path)as z:
  resolve=lambda base,part:posixpath.normpath(posixpath.join(posixpath.dirname(base),part)).lstrip('/')
  dp=E.fromstring(z.read('OFD.xml')).find('.//'+N+'DocRoot').text;doc=E.fromstring(z.read(dp));default=doc.find(N+'CommonData/'+N+'PageArea/'+N+'PhysicalBox');refs=list(doc.find(N+'Pages'));notes={};pointer=doc.find(N+'Annotations')
  if pointer is not None:
   index=resolve(dp,pointer.text)
   for page in E.fromstring(z.read(index)):
    loc=resolve(index,page.find(N+'FileLoc').text);notes[page.attrib['PageID']]=list(E.fromstring(z.read(loc)))
  pages=[]
  for ref in refs:
   page=E.fromstring(z.read(resolve(dp,ref.attrib['BaseLoc'])));box=page.find(N+'Area/'+N+'PhysicalBox');box=box if box is not None else default;pages.append((list(map(float,box.text.split())),notes.get(ref.attrib['ID'],[])))
  binary=sorted(hashlib.sha256(z.read(n)).hexdigest()for n in z.namelist()if not n.endswith('.xml'))
  return pages,binary

def transformed(name,operations,source):
 plan=w/(name+'.json');plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=operations)));out=w/(name+'.ofd');run(['edit-ofd',plan,out,source]);return out

def compare(label,source,control):
 pages,_=parse(source);assert len(pages)==len(parse(control)[0]);docs={}
 for kind,file in [('actual',source),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',file,pdf,'--flatten-annotations']);doc=PdfReader(pdf,strict=True);docs[kind]=doc;assert len(doc.pages)==len(pages);r['pdfPages']+=len(pages)
  for n,(box,notes)in enumerate(pages,1):
   width=int(box[2]*2);height=int(box[3]*2);prefix=w/f'{label}-{kind}-{n}';run(['render',file,n,width,height,prefix.with_suffix('.png')]);svg=prefix.with_suffix('.svg');run(['export-svg',file,n,2,svg,'--flatten-annotations']);validate(svg.read_bytes());render(svg,w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(n),'-l',str(n),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-pdf'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
   page=doc.pages[n-1];assert page.extract_text()is not None;assert not page.get('/Annots');assert abs(float(page.mediabox.width)-box[2]*72/25.4)<1e-6;assert abs(float(page.mediabox.height)-box[3]*72/25.4)<1e-6
 for n in range(1,len(pages)+1):
  assert ''.join(docs['actual'].pages[n-1].extract_text().split())==''.join(docs['control'].pages[n-1].extract_text().split())
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-pdf.png','Cairo')]:
   with Image.open(w/f'{label}-actual-{n}{suffix}')as x,Image.open(w/f'{label}-control-{n}{suffix}')as y:
    x=x.convert('RGB');y=y.convert('RGB');assert x.size==y.size;delta=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{n}',backend=backend,differentChannels=sum(v!=0 for v in delta),maxChannelError=max(delta),tolerance=0))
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

try:
 fixtures=root/'tests/Ofdrw.Tests/Fixtures/Composition';r['shapes']=[]
 for name in ['multiple','self','overlap','recompose']:
  path=fixtures/(name+'.ttf');ft=TTFont(path);assert ft['head'].unitsPerEm==1000
  for text in ['A','AA','AV','fi','AA AV fi']:
   actual=json.loads(run(['font-probe',path,text,'--shape']))['shaped'];hb,total=harfbuzz(path.read_bytes(),text);expected=[];starts=sorted({g['cluster']for g in hb});ends={start:(starts[j+1]if j+1<len(starts)else len(text))for j,start in enumerate(starts)}
   for j,g in enumerate(hb):
    end=ends[g['cluster']];expected.append((g['glyph'],g['cluster'],end-g['cluster'],g['advanceX'],g['offsetX'],g['offsetY']))
   got=[(g['GlyphId'],g['Utf16Start'],g['Utf16Length'],g['Advance'],g['OffsetX'],g['OffsetY'])for g in actual['Glyphs']];assert got==expected and actual['Advance']==total
   assert all(ft['hmtx'][ft.getGlyphName(g['GlyphId'])][0]==g['Advance']for g in actual['Glyphs']);r['shapes'].append(dict(font=name,text=text,product=actual,harfBuzz=hb,fontToolsMetricsExact=True))
 expanded=json.loads(run(['font-probe',fixtures/'multiple.ttf','A','--shape']))['shaped'];assert len(expanded['Glyphs'])==2 and expanded['Clusters'][0]['GlyphCount']==2 and expanded['Clusters'][0]['Utf16Length']==1
 for text in ['\U00020000','\U00020000A','A\U00020000']:
  path=fixtures/'supplementary.ttf';actual=json.loads(run(['font-probe',path,text,'--shape']))['shaped'];hb,total=harfbuzz(path.read_bytes(),text);encoded=text.encode();starts=sorted({g['cluster']for g in hb});ends={v:starts[i+1]if i+1<len(starts)else len(encoded)for i,v in enumerate(starts)}
  expected=[]
  for g in hb:
   start=len(encoded[:g['cluster']].decode().encode('utf-16-le'))//2;length=len(encoded[g['cluster']:ends[g['cluster']]].decode().encode('utf-16-le'))//2;expected.append((g['glyph'],start,length,g['advanceX'],g['offsetX'],g['offsetY']))
  got=[(g['GlyphId'],g['Utf16Start'],g['Utf16Length'],g['Advance'],g['OffsetX'],g['OffsetY'])for g in actual['Glyphs']];assert got==expected and actual['Advance']==total;r['shapes'].append(dict(font='supplementary',text=text,product=actual,harfBuzz=hb))
 # Every reported cluster covers source exactly once and references contiguous complete glyph groups.
 for item in r['shapes']:
  runshape=item['product'];text=item['text'].encode('utf-16-le');previous=0;glyph=0
  for cluster in runshape['Clusters']:
   assert cluster['Utf16Start']==previous and cluster['GlyphStart']==glyph;selected=runshape['Glyphs'][glyph:glyph+cluster['GlyphCount']];assert len(selected)==cluster['GlyphCount']and all(g['Utf16Start']==cluster['Utf16Start']and g['Utf16Length']==cluster['Utf16Length']for g in selected);assert sum(g['Advance']for g in selected)==cluster['Advance'];previous+=cluster['Utf16Length'];glyph+=cluster['GlyphCount']
  assert previous==len(text)//2 and glyph==len(runshape['Glyphs'])
 textfile=w/'expanded.txt';textfile.write_text('AV');out=w/'refused.ofd';run(['layout-text',fixtures/'overlap.ttf',textfile,out,55,42,'--shape-simple','latn'],1);assert not out.exists();out.write_bytes(b'caller sentinel');run(['layout-text',fixtures/'overlap.ttf',textfile,out,55,42,'--shape-simple','latn'],1);assert out.read_bytes()==b'caller sentinel'
 source=assets/'source.ofd'
 with zipfile.ZipFile(source)as z:blobs={n:z.read(n)for n in z.namelist()}
 fontdata=blobs['Doc_0/Res/font-1.ttf'];ft=TTFont(io.BytesIO(fontdata));units=ft['head'].unitsPerEm;r['textObjects']=0
 for n,b in blobs.items():
  if not n.endswith('Content.xml'):continue
  x=E.fromstring(b)
  for obj in x.iter(N+'TextObject'):
   maps=obj.findall(N+'CGTransform')
   if not maps:continue
   codes=obj.findall(N+'TextCode');text=''.join(c.text or''for c in codes);hb,total=harfbuzz(fontdata,text);assert len(hb)==len(maps)==len(codes);size=float(obj.attrib['Size']);up=max(0,ft['hhea'].ascent)*size/units;down=max(0,-ft['hhea'].descent)*size/units;height=max(size*1.2,up+down+max(0,ft['hhea'].lineGap)*size/units);baseline=up+(height-up-down)/2
   for j,(g,code,mapping)in enumerate(zip(hb,codes,maps)):
    end=hb[j+1]['cluster']if j+1<len(hb)else len(text);assert int(mapping.attrib['CodePosition'])==g['cluster']and int(mapping.attrib['CodeCount'])==end-g['cluster']and int(mapping.find(N+'Glyphs').text)==g['glyph'];assert code.text==text[g['cluster']:end]
    wantx=g['originX']*size/units;wanty=baseline-g['originY']*size/units;assert abs(float(code.attrib['X'])-wantx)<1e-9 and abs(float(code.attrib['Y'])-wanty)<1e-9
    code.set('X',format(wantx,'.17g'));code.set('Y',format(wanty,'.17g'));mapping.find(N+'Glyphs').text=str(g['glyph'])
   r['textObjects']+=1
  blobs[n]=E.tostring(x,encoding='utf-8',xml_declaration=True)
 assert r['textObjects']==8
 control=w/'control.ofd'
 with zipfile.ZipFile(control,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in blobs.items():z.writestr(n,b)
 compare('source',source,control)
 ops=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]
 edited=transformed('edited',ops,source);editedcontrol=transformed('edited-control',ops,control);compare('edited',edited,editedcontrol)
 for name,file,donor in [('actual',edited,source),('control',editedcontrol,control)]:run(['merge-ofd',w/(name+'-merged.ofd'),file,donor])
 compare('merged',w/'actual-merged.ofd',w/'control-merged.ofd')
 r['passed']=all(p['differentChannels']==0 for p in r['pairs']);r['scope']='GSUB2 shared UTF16 source clusters, skipped inserted glyphs, partial/full recomposition;23HB/FontTools comparisons including nonBMP. Final-single-output clusters render; overlapping multi-scalar expansion still refuses atomically. Single-scalar nominal expansion added in252. Older failures inherited.'
finally:(w/'result.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(passed=r['passed'],shapes=len(r.get('shapes',[])),textObjects=r.get('textObjects'),calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']))));sys.exit(0 if r['passed']else 1)
