#!/usr/bin/env python3
"""Independent drawing checks against FontTools, FreeType/Pillow and test-only system HarfBuzz.
Use an already published CLI from scripts/acceptance.py. No tool install, download or deployment.
"""
import base64,argparse,ctypes as C,hashlib,importlib.metadata,json,os,pathlib,platform,subprocess,xml.etree.ElementTree as ET,zipfile
from fontTools.ttLib import TTFont
from fontTools.pens.recordingPen import DecomposingRecordingPen
from fontTools.pens.boundsPen import BoundsPen
from PIL import Image,ImageDraw,ImageFont,ImageChops,ImageFilter,features
p=argparse.ArgumentParser();p.add_argument('--published',required=True);p.add_argument('--dotnet-root',required=True);p.add_argument('--work-dir',required=True);p.add_argument('--full-cjk');p.add_argument('--ttf');p.add_argument('--java-classpath');a=p.parse_args()
root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False)
assert importlib.metadata.version('fonttools')=='4.61.1';assert importlib.metadata.version('Pillow')=='12.3.0'
font_path=root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf';cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli'
empty=work/'empty-path';empty.mkdir();env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
report={'platform':platform.platform(),'runtime':subprocess.check_output([str(pathlib.Path(a.dotnet_root)/'dotnet'),'--list-runtimes'],text=True).strip(),'windowsTested':False,'checks':[],'scope':'filled Q/B paths, embedded glyf/CFF text, Latin/Han liga+kern, PNG; unhinted 4x raster preview, not full OFD visual acceptance'}
def run(args,expected=0):
 r=subprocess.run([str(cli),*[str(x) for x in args]],cwd=work,env=env,text=True,capture_output=True,timeout=60)
 report['checks'].append({'command':list(map(str,args)),'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected})
 assert r.returncode==expected,(args,r.returncode,r.stderr);return r
# Only test oracle: runtime binaries do not reference this native library.
hb=C.CDLL('/usr/lib/x86_64-linux-gnu/libharfbuzz.so.0')
def bind(name,restype,args):
 f=getattr(hb,name);f.restype=restype;f.argtypes=args;return f
ptr=C.c_void_p;u=C.c_uint;i=C.c_int
blob=bind('hb_blob_create',ptr,[C.c_char_p,u,i,ptr,ptr]);face=bind('hb_face_create',ptr,[ptr,u]);makefont=bind('hb_font_create',ptr,[ptr]);bind('hb_ot_font_set_funcs',None,[ptr]);bind('hb_font_set_scale',None,[ptr,i,i]);buffer=bind('hb_buffer_create',ptr,[])
bind('hb_buffer_add_utf8',None,[ptr,C.c_char_p,i,u,i]);bind('hb_buffer_guess_segment_properties',None,[ptr]);bind('hb_buffer_set_direction',None,[ptr,i]);bind('hb_buffer_set_script',None,[ptr,u]);script=bind('hb_script_from_string',u,[C.c_char_p,i]);version=bind('hb_version_string',C.c_char_p,[])
class Info(C.Structure):_fields_=[('codepoint',u),('mask',u),('cluster',u),('var1',u),('var2',u)]
class Position(C.Structure):_fields_=[('xa',i),('ya',i),('xo',i),('yo',i),('var',u)]
class Feature(C.Structure):_fields_=[('tag',u),('value',u),('start',u),('end',u)]
bind('hb_feature_from_string',i,[C.c_char_p,i,C.POINTER(Feature)]);bind('hb_shape',None,[ptr,ptr,C.POINTER(Feature),u]);infos=bind('hb_buffer_get_glyph_infos',C.POINTER(Info),[ptr,C.POINTER(u)]);positions=bind('hb_buffer_get_glyph_positions',C.POINTER(Position),[ptr,C.POINTER(u)])
for name in ['hb_buffer_destroy','hb_font_destroy','hb_face_destroy','hb_blob_destroy']:bind(name,None,[ptr])
def shape(font,text):
 data=font.read_bytes();b=blob(data,len(data),0,None,None);f=face(b,0);ft=makefont(f);buf=buffer();raw=text.encode();upm=TTFont(font)['head'].unitsPerEm
 hb.hb_ot_font_set_funcs(ft);hb.hb_font_set_scale(ft,upm,upm);hb.hb_buffer_add_utf8(buf,raw,len(raw),0,len(raw));hb.hb_buffer_guess_segment_properties(buf);hb.hb_buffer_set_direction(buf,4);hb.hb_buffer_set_script(buf,script(b'latn',4))
 values=['liga=1','kern=1','ccmp=0','locl=0','clig=0','calt=0','rlig=0','mark=0','mkmk=0'];fs=(Feature*len(values))()
 for j,v in enumerate(values):assert hb.hb_feature_from_string(v.encode(),-1,C.byref(fs[j]))
 hb.hb_shape(ft,buf,fs,len(fs));n=u();inf=infos(buf,C.byref(n));pos=positions(buf,C.byref(n));clusters={};byte=0;utf16=0
 for ch in text:clusters[byte]=utf16;byte+=len(ch.encode());utf16+=len(ch.encode('utf-16-le'))//2
 result=[{'gid':inf[j].codepoint,'cluster':clusters[inf[j].cluster],'advance':pos[j].xa,'x':pos[j].xo,'y':pos[j].yo}for j in range(n.value)]
 for name,obj in [('hb_buffer_destroy',buf),('hb_font_destroy',ft),('hb_face_destroy',f),('hb_blob_destroy',b)]:getattr(hb,name)(obj)
 return result
report['oracles']={'fonttools':'4.61.1','pillow':'12.3.0','freetype':features.version('freetype2'),'harfbuzz':version().decode(),'harfbuzzScope':'only liga+kern enabled; complex-script/ccmp/locl shaping deliberately excluded'}
def probe(font,text,shaped=False):return json.loads(run(['font-probe',font,text]+(['--shape']if shaped else [])).stdout)
def outlines(font,text,exact):
 f=TTFont(font);gs=f.getGlyphSet();result=probe(font,text);count=0
 for item in result['glyphs']:
  name=f.getBestCmap().get(item['codePoint'],'.notdef');assert f.getGlyphID(name)==item['glyphId'];expected=BoundsPen(gs);gs[name].draw(expected);actual=BoundsPen(gs)
  commands=item['outline']['Commands'];converted=[]
  for cmd in commands:
   op=cmd['Operator'];v=cmd['Values'];points=[tuple(v[j:j+2])for j in range(0,len(v),2)];method={'M':'moveTo','L':'lineTo','Q':'qCurveTo','B':'curveTo','C':'closePath'}[op];getattr(actual,method)(*points);converted.append((method,tuple(points)))
  assert expected.bounds==actual.bounds or expected.bounds is not None and actual.bounds is not None and max(abs(x-y)for x,y in zip(expected.bounds,actual.bounds))<1e-6,(name,expected.bounds,actual.bounds)
  if exact:
   pen=DecomposingRecordingPen(gs);gs[name].draw(pen)
   assert len(pen.value)==len(converted),(name,len(pen.value),len(converted))
   for (op,pts),(op2,pts2)in zip(pen.value,converted):
    assert op==op2 and len(pts)==len(pts2),(name,op,op2)
    assert all(abs(x-y)<1e-6 for p1,p2 in zip(pts,pts2)for x,y in zip(p1,p2)),name
  count+=1
 return {'fontSha256':hashlib.sha256(font.read_bytes()).hexdigest(),'glyphsCompared':count,'exactCffCommands':exact,'boundsTolerance':1e-6}
try:
 report['subsetOutlines']=outlines(font_path,'中文绘制测试你好世界排版轮廓，。AV officeé',True)
 shaped=probe(font_path,'中文AV office',True)['shaped']['Glyphs'];oracle=shape(font_path,'中文AV office')
 assert [{'gid':g['GlyphId'],'cluster':g['Utf16Start'],'advance':g['Advance'],'x':g['OffsetX'],'y':g['OffsetY']}for g in shaped]==oracle
 report['harfbuzzGlyphs']=oracle
 from fontTools.feaLib.builder import addOpenTypeFeaturesFromString
 pair_reports=[]
 for class_pair in [False,True]:
  custom=TTFont(font_path,recalcTimestamp=False);del custom['GPOS'];names=custom.getBestCmap();A=names[ord('A')];V=names[ord('V')]
  rules=(f'@Left=[{A} {V}]; @Right=[{A} {V}]; pos @Left <0 0 -50 0> @Right <0 0 -20 0>;' if class_pair else f'pos {A} <0 0 -50 0> {V} <0 0 -20 0>; pos {V} <0 0 -60 0> {A} <0 0 -30 0>;')
  addOpenTypeFeaturesFromString(custom,'languagesystem DFLT dflt; feature kern { '+rules+' } kern;');target=work/('pair-class.otf'if class_pair else 'pair-glyph.otf');custom.save(target)
  actual=probe(target,'AVAVA',True)['shaped']['Glyphs'];expected=shape(target,'AVAVA')
  assert [{'gid':g['GlyphId'],'cluster':g['Utf16Start'],'advance':g['Advance'],'x':g['OffsetX'],'y':g['OffsetY']}for g in actual]==expected
  pair_reports.append({'classPair':class_pair,'glyphs':expected})
 report['secondValueRecordPairs']=pair_reports
 if a.full_cjk:
  full=pathlib.Path(a.full_cjk);cmap=TTFont(full).getBestCmap();sample=''.join(chr(cp)for cp in range(0x4e00,0x9fff,67)if cp in cmap)+'中文绘制测试AV officeé'
  report['fullCjkOutlines']=outlines(full,sample,True)
  run(['create-drawing',full,work/'full-font-drawing.ofd']);run(['render',work/'full-font-drawing.ofd',1,960,640,work/'full-font-drawing.png'])
 if a.ttf:report['ttfOutlines']=outlines(pathlib.Path(a.ttf),'AV officeéÅäÇ',False)
 run(['create-drawing',font_path,work/'drawing.ofd']);run(['inspect',work/'drawing.ofd']);run(['render',work/'drawing.ofd',1,960,640,work/'drawing.png'])
 with zipfile.ZipFile(work/'drawing.ofd')as z:
  ns={'o':'http://www.ofdspec.org/2016'};doc=ET.fromstring(z.read('Doc_0/Document.xml'));assert len(doc.findall('.//o:Page',ns))==1
  page=ET.fromstring(z.read('Doc_0/Pages/Page_0/Content.xml'));texts=page.findall('.//o:TextObject',ns)
  plain=[''.join(c.text or ''for c in t.findall('o:TextCode',ns))for t in texts];assert plain==['中文绘制测试','AV office']
  assert len(page.findall('.//o:ImageObject',ns))==1 and len(page.findall('.//o:PathObject',ns))==1
  assert z.read('Doc_0/Res/font-1.otf')==font_path.read_bytes()
  report['ofdStructure']={'pages':1,'originalText':plain,'embeddedFontBytesUnchanged':True,'textObjectBoundaries':[t.attrib['Boundary']for t in texts]}
 image=Image.open(work/'drawing.png').convert('RGB');
 if a.full_cjk:
  full_image=Image.open(work/'full-font-drawing.png').convert('RGB');assert full_image.tobytes()==image.tobytes();report['fullFontRenderMatchesSubset']=True
 assert image.size==(960,640);assert image.getpixel((450,420))==(255,0,0);assert image.getpixel((650,420))==(0,255,0);assert image.getpixel((144,425))==(0,70,220)
 # Render separate glyphs at independent HarfBuzz positions with FreeType via Pillow, at 4x resolution.
 oracle_image=Image.new('L',(960*4,640*4),255);draw=ImageDraw.Draw(oracle_image)
 for text,size,x,y in [('中文绘制测试',80,64,136),('AV office',64,64,280)]:
  pf=ImageFont.truetype(str(font_path),size*4,layout_engine=ImageFont.Layout.RAQM)
  draw.text((x*4,y*4),text,font=pf,fill=0,anchor='ls',features=['-ccmp','-locl','-clig','-calt','-rlig','-mark','-mkmk','liga','kern'])
 oracle_image=oracle_image.resize((960,640),Image.Resampling.LANCZOS);oracle_image.save(work/'freetype-reference.png')
 metrics=[]
 for crop in [(0,0,960,180),(0,180,960,325)]:
  ours=image.crop(crop).convert('L').point(lambda v:255 if v<128 else 0);other=oracle_image.crop(crop).point(lambda v:255 if v<128 else 0)
  intersection=sum(v>0 for v in ImageChops.darker(ours,other).get_flattened_data());union=sum(v>0 for v in ImageChops.lighter(ours,other).get_flattened_data());iou=intersection/union
  outside=sum(v>0 for v in ImageChops.subtract(ours,other.filter(ImageFilter.MaxFilter(3))).get_flattened_data())+sum(v>0 for v in ImageChops.subtract(other,ours.filter(ImageFilter.MaxFilter(3))).get_flattened_data())
  boxes=[ours.getbbox(),other.getbbox()];assert iou>=0.95,(crop,iou);assert outside/union<0.005,(crop,outside/union);assert max(abs(x-y)for x,y in zip(*boxes))<=1
  metrics.append({'crop':crop,'thresholdMaskIoU':iou,'outsideOnePixelTolerance':outside/union,'boundingBoxes':boxes})
 report['independentPixelComparison']=metrics
 # Negative public CLI paths and protected output.
 (work/'protected.png').write_bytes(b'protected');run(['render',work/'drawing.ofd',1,960,640,work/'protected.png'],1);assert(work/'protected.png').read_bytes()==b'protected'
 run(['create',work/'name-only.ofd']);r=run(['render',work/'name-only.ofd',1,100,100,work/'unsupported.png'],1);assert'Unsupported:'in r.stderr and not(work/'unsupported.png').exists()
 bad=work/'bad-font.otf';b=bytearray(font_path.read_bytes());f=TTFont(font_path);at=f.reader.tables['CFF '].offset;b[at+2]=255;bad.write_bytes(b);run(['font-probe',bad,'中'],1)
 # A deliberately recursive global Type2 subroutine must fail without process abort/output.
 from fontTools.misc.psCharStrings import T2CharString
 malicious=TTFont(font_path,recalcTimestamp=False,recalcBBoxes=False);cff=malicious['CFF '].cff;top=cff.topDictIndex[0];globals=cff.GlobalSubrs;bias=107 if len(globals)<1240 else 1131 if len(globals)<33900 else 32768
 cs=top.CharStrings[malicious.getBestCmap()[ord('A')]];cs.decompile();cs.program=[-bias,'callgsubr','endchar'];cs.bytecode=None
 globals[0]=T2CharString(program=[-bias,'callgsubr','return'],private=cs.private,globalSubrs=globals)
 malicious.save(work/'cff-recursive.otf');r=run(['font-probe',work/'cff-recursive.otf','A'],1);assert 'cycle/depth' in r.stderr
 if a.java_classpath:
  cp=pathlib.Path(a.java_classpath).read_text().strip();r=subprocess.run(['java','-cp',cp,'ReferenceRead',str(work/'drawing.ofd')],cwd=work,text=True,capture_output=True,timeout=60)
  report['javaReference']={'exitCode':r.returncode,'stdout':r.stdout.strip(),'stderr':r.stderr.strip(),'scope':'pinned OFDReader metadata/resource/text/ImageIO check; not full rendering'} ;assert r.returncode==0,r.stderr
  ok=next(line for line in r.stdout.splitlines()if line.startswith('OK\t')).split('\t');assert ok[2]=='1';assert base64.b64decode(ok[3]).decode().replace('|','')=='中文绘制测试AV office';assert 'IMAGE\t2\t1\tffff0000\tff00ff00' in r.stdout
 report['passed']=True
except Exception as e:
 report['passed']=False;report['failure']=repr(e);raise
finally:
 (work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':True,'report':str(work/'acceptance.json'),'checks':len(report['checks'])}))
