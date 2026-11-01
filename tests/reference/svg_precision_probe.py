#!/usr/bin/env python3
"""Independent test-only Cairo/RSVG SVG precision isolation, never product code.

Retains original zero gates; direct glyph geometry comes from source OFD and
FontTools, not exporter coordinates. External tool results are version scoped.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,base64,copy,ctypes as C,ctypes.util,hashlib,io,json,struct,sys,zipfile,xml.etree.ElementTree as E
from PIL import Image
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen
from svg_rasterizer import render
p=argparse.ArgumentParser();p.add_argument('--project',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();out=a.output.absolute();out.mkdir();root=a.project.resolve(strict=True)
c=C.CDLL(ctypes.util.find_library('cairo'))
for name,args,res in [('cairo_image_surface_create',[C.c_int,C.c_int,C.c_int],C.c_void_p),('cairo_surface_status',[C.c_void_p],C.c_int),('cairo_create',[C.c_void_p],C.c_void_p),('cairo_status',[C.c_void_p],C.c_int),('cairo_image_surface_get_data',[C.c_void_p],C.c_void_p),('cairo_image_surface_get_stride',[C.c_void_p],C.c_int),('cairo_version_string',[],C.c_char_p)]:
 f=getattr(c,name);f.argtypes=args;f.restype=res
for name,n in [('cairo_set_source_rgba',4),('cairo_translate',2),('cairo_scale',2),('cairo_move_to',2),('cairo_line_to',2),('cairo_curve_to',6),('cairo_rectangle',4)]:getattr(c,name).argtypes=[C.c_void_p]+[C.c_double]*n
for name in ['cairo_paint','cairo_fill','cairo_clip','cairo_save','cairo_restore','cairo_close_path','cairo_surface_flush','cairo_destroy','cairo_surface_destroy']:getattr(c,name).argtypes=[C.c_void_p]
c.cairo_set_antialias.argtypes=[C.c_void_p,C.c_int]
c.cairo_surface_write_to_png.argtypes=[C.c_void_p,C.c_char_p];c.cairo_surface_write_to_png.restype=C.c_int
c.cairo_image_surface_create_from_png.argtypes=[C.c_char_p];c.cairo_image_surface_create_from_png.restype=C.c_void_p
c.cairo_set_source_surface.argtypes=[C.c_void_p,C.c_void_p,C.c_double,C.c_double]
c.cairo_get_source.argtypes=[C.c_void_p];c.cairo_get_source.restype=C.c_void_p
c.cairo_pattern_set_extend.argtypes=[C.c_void_p,C.c_int]
c.cairo_pattern_set_filter.argtypes=[C.c_void_p,C.c_int]
class Matrix(C.Structure):_fields_=[(n,C.c_double)for n in['xx','yx','xy','yy','x0','y0']]
c.cairo_transform.argtypes=[C.c_void_p,C.POINTER(Matrix)]

def surface(width,height,fmt=0):
 s=c.cairo_image_surface_create(fmt,width,height);status=c.cairo_surface_status(s)
 if status:c.cairo_surface_destroy(s);raise RuntimeError(('Cairo surface status',status))
 ctx=c.cairo_create(s);assert c.cairo_status(ctx)==0;return s,ctx

def native_bytes(s):
 c.cairo_surface_flush(s);return C.string_at(c.cairo_image_surface_get_data(s),c.cairo_image_surface_get_stride(s))

def color(fmt,bg,fg,alpha):
 s,ctx=surface(1,1,fmt)
 try:
  if bg is not None:c.cairo_set_source_rgba(ctx,*(x/255 for x in bg),1);c.cairo_paint(ctx)
  c.cairo_set_source_rgba(ctx,*(x/255 for x in fg),alpha/255);c.cairo_paint(ctx);raw=native_bytes(s);assert c.cairo_status(ctx)==0
  if fmt==0:
   v=int.from_bytes(raw[:4],sys.byteorder);return dict(rawARGB32Hex=hex(v),premultipliedRGBA=[(v>>16)&255,(v>>8)&255,v&255,(v>>24)&255])
  floats=list(struct.unpack('=fff',raw[:12]));return dict(floatRGB=floats,roundedRGB=[round(x*255)for x in floats])
 finally:c.cairo_destroy(ctx);c.cairo_surface_destroy(s)

def difference(left,right):
 assert left.size==right.size;aa=left.convert('RGBA').tobytes();bb=right.convert('RGBA').tobytes();dd=[abs(x-y)for x,y in zip(aa,bb)];return dict(passed=aa==bb,tolerance=0,pixels=left.width*left.height,differentPixels=sum(aa[i:i+4]!=bb[i:i+4]for i in range(0,len(aa),4)),differentChannels=sum(x!=0 for x in dd),maxChannelError=max(dd))

q='{http://www.ofdspec.org/2016}';ns='{http://www.w3.org/2000/svg}';xl='{http://www.w3.org/1999/xlink}';source=root/'samples/documents/svg-pages/source.ofd';source_svg=root/'samples/documents/svg-pages/source.svg';rotation_svg=root/'samples/documents/svg-pages/rotated.svg';original=E.fromstring(source_svg.read_bytes())
def subset(kind,rotated):
 svg=copy.deepcopy(original);definitions={n.attrib['id']:n for n in svg.iter()if'id'in n.attrib}
 for parent in list(svg.iter()):
  for child in list(parent):
   if child.tag==ns+'use':
    is_image=definitions[child.attrib[xl+'href'][1:]].tag==ns+'image'
    if (kind=='text'and is_image)or(kind=='image'and not is_image):parent.remove(child)
   elif child.tag==ns+'path'and'id'not in child.attrib:parent.remove(child)
 if rotated:
  old=list(svg);svg.clear();svg.attrib.update(width='120',height='200',viewBox='0 0 120 200');g=E.SubElement(svg,ns+'g',transform='matrix(0 1 -1 0 120 0)');g.extend(old)
 target=out/(kind+('-rotated'if rotated else'-source')+'.svg');target.write_bytes(E.tostring(svg));png=target.with_suffix('.png');render(target,png);return png

class GlyphPen(BasePen):
 def __init__(self,gs,ctx):super().__init__(gs);self.ctx=ctx
 def _moveTo(self,p):c.cairo_move_to(self.ctx,*p)
 def _lineTo(self,p):c.cairo_line_to(self.ctx,*p)
 def _curveToOne(self,a,b,d):c.cairo_curve_to(self.ctx,*a,*b,*d)
 def _closePath(self):c.cairo_close_path(self.ctx)
 def _endPath(self):pass

def direct_text(rotated,antialias):
 width,height=(120,200)if rotated else(200,120);s,ctx=surface(width,height)
 try:
  c.cairo_set_source_rgba(ctx,1,1,1,1);c.cairo_paint(ctx);c.cairo_set_antialias(ctx,antialias)
  if rotated:c.cairo_transform(ctx,C.byref(Matrix(0,1,-1,0,120,0)))
  c.cairo_scale(ctx,2,2)
  with zipfile.ZipFile(source)as z:
   pg=E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml'));obj=pg.find('.//'+q+'TextObject');b=list(map(float,obj.attrib['Boundary'].split()));code=obj.find(q+'TextCode')
   fonts=[font for name in z.namelist()if name.endswith('.xml')for font in E.fromstring(z.read(name)).iter(q+'Font')if font.attrib['ID']==obj.attrib['Font']];assert len(fonts)==1
   f=TTFont(io.BytesIO(z.read('Doc_0/Res/'+fonts[0].find(q+'FontFile').text)))
   try:
    gs=f.getGlyphSet();cm=f.getBestCmap();scale=float(obj.attrib['Size'])/f['head'].unitsPerEm;color_value=list(map(int,obj.find(q+'FillColor').attrib['Value'].split()));c.cairo_set_source_rgba(ctx,*(x/255 for x in color_value),1);c.cairo_rectangle(ctx,*b);c.cairo_clip(ctx);x=float(code.attrib['X']);y=float(code.attrib['Y']);dx=list(map(float,code.attrib.get('DeltaX','').split()))
    for i,ch in enumerate(code.text):
     if i:x+=dx[min(i-1,len(dx)-1)]if dx else 0
     c.cairo_save(ctx);c.cairo_translate(ctx,b[0]+x,b[1]+y);c.cairo_scale(ctx,scale,-scale);gs[cm[ord(ch)]].draw(GlyphPen(gs,ctx));c.cairo_fill(ctx);c.cairo_restore(ctx)
   finally:f.close()
  assert c.cairo_status(ctx)==0;target=out/f'direct-text-aa{antialias}-{"rotated"if rotated else"source"}.png';assert c.cairo_surface_write_to_png(s,str(target).encode())==0;return target
 finally:c.cairo_destroy(ctx);c.cairo_surface_destroy(s)

def pngdiff(p1,p2,rotate_first=False):
 with Image.open(p1)as i,Image.open(p2)as j:return difference(i.transpose(Image.Transpose.ROTATE_270)if rotate_first else i,j)

def direct_image(rotated,filter_value):
 width,height=(120,200)if rotated else(200,120);s,ctx=surface(width,height);image=None
 try:
  c.cairo_set_source_rgba(ctx,1,1,1,1);c.cairo_paint(ctx)
  if rotated:c.cairo_transform(ctx,C.byref(Matrix(0,1,-1,0,120,0)))
  c.cairo_scale(ctx,2,2)
  with zipfile.ZipFile(source)as z:
   obj=E.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml')).find('.//'+q+'ImageObject');b=list(map(float,obj.attrib['Boundary'].split()));m=list(map(float,obj.attrib['CTM'].split()));media=E.fromstring(z.read('Doc_0/DocumentRes.xml')).find('.//'+q+'MultiMedia');data=z.read('Doc_0/Res/'+media.find(q+'MediaFile').text)
  file=out/'source-image.png'
  if not file.exists():file.write_bytes(data)
  else:assert file.read_bytes()==data
  with Image.open(io.BytesIO(data))as im:iw,ih=im.size
  image=c.cairo_image_surface_create_from_png(str(file).encode());assert c.cairo_surface_status(image)==0
  c.cairo_rectangle(ctx,*b);c.cairo_clip(ctx);c.cairo_translate(ctx,b[0],b[1]);c.cairo_transform(ctx,C.byref(Matrix(*m)));c.cairo_scale(ctx,1/iw,1/ih);c.cairo_set_source_surface(ctx,image,0,0);pattern=c.cairo_get_source(ctx);c.cairo_pattern_set_extend(pattern,3);c.cairo_pattern_set_filter(pattern,filter_value);c.cairo_rectangle(ctx,0,0,iw,ih);c.cairo_fill(ctx)
  assert c.cairo_status(ctx)==0;target=out/f'direct-image-filter{filter_value}-{"rotated"if rotated else"source"}.png';assert c.cairo_surface_write_to_png(s,str(target).encode())==0;return target
 finally:
  c.cairo_destroy(ctx);c.cairo_surface_destroy(s)
  if image:c.cairo_surface_destroy(image)

rsvg=C.CDLL(ctypes.util.find_library('rsvg-2'))
report=dict(cairoVersion=c.cairo_version_string().decode(),librsvgVersion='.'.join(str(C.c_uint.in_dll(rsvg,'rsvg_'+n+'_version').value)for n in['major','minor','micro']),sourceOFD_SHA256=hashlib.sha256(source.read_bytes()).hexdigest(),originalSourceSVG_SHA256=hashlib.sha256(source_svg.read_bytes()).hexdigest(),originalRotatedSVG_SHA256=hashlib.sha256(rotation_svg.read_bytes()).hexdigest(),toolSourceSHA256=hashlib.sha256(Path(__file__).read_bytes()).hexdigest(),noProductCoordinatesChanged=True,originalZeroThresholdsUnchanged=True,WindowsTested=False,macOSTested=False)
for path,name in[(source_svg,'original-source.png'),(rotation_svg,'original-rotated.png')]:render(path,out/name)
report['originalRotationGate']=pngdiff(out/'original-source.png',out/'original-rotated.png',True)
report['componentRotationGates']={};component={}
for kind in['text','image']:
 aa=subset(kind,False);bb=subset(kind,True);component[kind]=(aa,bb);report['componentRotationGates'][kind]=pngdiff(aa,bb,True)
report['directFontToolsCairoControls']=[]
for aa in[0,1,6]:
 first=direct_text(False,aa);second=direct_text(True,aa);report['directFontToolsCairoControls'].append(dict(antialias=aa,quarterTurn=pngdiff(first,second,True),sourceVsRSVG=pngdiff(first,component['text'][0]),rotatedVsRSVG=pngdiff(second,component['text'][1])))
report['directCairoImageControls']=[]
for filter_value in[1,3,4]:
 first=direct_image(False,filter_value);second=direct_image(True,filter_value);report['directCairoImageControls'].append(dict(filter=filter_value,quarterTurn=pngdiff(first,second,True),sourceVsRSVG=pngdiff(first,component['image'][0]),rotatedVsRSVG=pngdiff(second,component['image'][1])))
bg=[30,100,200];fg=[240,100,20];alpha=160
color_svg=out/'color-independent.svg';color_svg.write_text('<svg xmlns="http://www.w3.org/2000/svg" width="4" height="4"><rect width="4" height="4" fill="rgb(30,100,200)"/><rect width="4" height="4" fill="rgb(240,100,20)" fill-opacity="'+format(alpha/255,'.17g')+'"/></svg>');render(color_svg,out/'color-independent.png')
with Image.open(out/'color-independent.png')as im:independent_svg_rgb=list(im.convert('RGB').getpixel((2,2)))
report['color']=dict(backgroundRGB=bg,foregroundRGB=fg,alpha=alpha,exactRationalNumerators=[f*alpha+b*(255-alpha)for f,b in zip(fg,bg)],denominator=255,expectedRoundedRGB=[round((f*alpha+b*(255-alpha))/255)for f,b in zip(fg,bg)],directARGB32Over=color(0,bg,fg,alpha),directARGB32Transparent=color(0,None,fg,alpha),directRGB96FOver=color(6,bg,fg,alpha),independentHandAuthoredSvgRGB=independent_svg_rgb,originalExpectedRGB=[162,100,87],originalRecordedActualRGB=[162,99,87],originalRecordedGatePassed=False,originalAnnotationFilesReplayedByThisProgram=False)
report['color']['overUsingActuallyObserved8bitPremultipliedSource']=[round(v+b*(255-alpha)/255)for v,b in zip(report['color']['directARGB32Transparent']['premultipliedRGBA'][:3],bg)]
report.update(allNativeHandlesAndFilesClosed=True,productRuntimeUsesCairo=False,fullVisualAcceptancePassed=False)
report['diagnosticAssertionsPassed']=(all(r[k]['passed']for r in[report['directFontToolsCairoControls'][0],report['directCairoImageControls'][0]]for k in['sourceVsRSVG','rotatedVsRSVG'])and report['originalRotationGate']['differentChannels']==382 and sum(r['differentChannels']for r in report['componentRotationGates'].values())==382 and report['color']['directARGB32Over']['premultipliedRGBA'][:3]==independent_svg_rgb==[162,99,87]and report['color']['directRGB96FOver']['roundedRGB']==[162,100,87])
(out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
raise SystemExit(0 if report['diagnosticAssertionsPassed']else 1)
