#!/usr/bin/env python3
"""Independent FontTools GPOS decoding and authored single/pair placement, HarfBuzz placement and real CLI documents.
HarfBuzz advance/offset splitting is compared by glyph origins and total advance;
raw advances and offsets are retained, not rewritten to match our representation.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,ctypes as C,ctypes.util,importlib.metadata,json,os,subprocess,sys
from pathlib import Path
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'empty').mkdir();(w/'clean').mkdir();assets=a.assets.resolve()/'single-position';fixtures=root/'tests/Ofdrw.Tests/Fixtures/SinglePosition';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not os.environ.get('DOTNET_CLI_HOME') or not Path(os.environ['DOTNET_CLI_HOME']).is_absolute():raise RuntimeError('Source scripts/dev-env.sh; certificate generation must be false and CLI Home absolute')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(passed=False,functionalPassed=False,shapes=[],pairs=[],calls=[],pdfPages=0,wholeLibraryVisualPassed=False,fontToolsVersion=importlib.metadata.version('fonttools'))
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
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def image(path):
 with Image.open(path)as im:return im.convert('RGBA').copy()
def diff(x,y,label):
 assert x.size==y.size;d=[abs(a-b)for a,b in zip(x.tobytes(),y.tobytes())];return dict(label=label,differentChannels=sum(x!=0 for x in d),maxChannelError=max(d),tolerance=0)
def document(label,actual,control,dimensions):
 for kind,ofd in [('actual',actual),('control',control)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf]);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==len(dimensions)
  for page_no,(width,height)in enumerate(dimensions,1):
   page=reader.pages[page_no-1];text=''.join(page.extract_text().split());assert '中文表单' in text and 'AVA'in text,(label,kind,page_no,text);r['pdfPages']+=1
   prefix=w/f'{label}-{kind}-{page_no}';run(['render',ofd,page_no,width,height,prefix.with_suffix('.png')]);run(['export-svg',ofd,page_no,2,prefix.with_suffix('.svg')]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page_no),'-l',str(page_no),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for page_no in range(1,len(dimensions)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:r['pairs'].append(diff(image(w/f'{label}-actual-{page_no}{suffix}'),image(w/f'{label}-control-{page_no}{suffix}'),f'{label}/{page_no}/{backend}'))
try:
 for row in json.loads((assets/'shapes.json').read_text()):
  path=fixtures/(row['name']+'.ttf');ft=TTFont(path);pairs={};adjust={}
  # FontTools owns binary parsing; the independent reference below executes only
  # the authored single/pair, zero-flags subset, plus HarfBuzz as a second engine.
  lookups=ft['GPOS'].table.LookupList.Lookup
  for lookup in lookups:
   assert lookup.LookupFlag==0
   if lookup.LookupType==2:
    for sub in lookup.SubTable:
     assert sub.Format==1 and sub.ValueFormat2==0
     for name,ps in zip(sub.Coverage.glyphs,sub.PairSet):
      for pair in ps.PairValueRecord:pairs[name,pair.SecondGlyph]=pair.Value1.XAdvance
   else:
    seen=set()
    for sub in lookup.SubTable:
     if lookup.LookupType==9:assert sub.ExtensionLookupType==1;sub=sub.ExtSubTable
     else:assert lookup.LookupType==1
     assert sub.Format in (1,2)
     values=[sub.Value]*len(sub.Coverage.glyphs)if sub.Format==1 else sub.Value
     assert len(values)==len(sub.Coverage.glyphs)
     for name,value in zip(sub.Coverage.glyphs,values):
      if name in seen:continue
      seen.add(name);adjust[name]=tuple(getattr(value,k,0)or 0 for k in ['XPlacement','YPlacement','XAdvance'])
  # Independently map characters and apply the single explicitly authored ffi rule.
  text=row['text'];names=[];clusters=[];j=0
  while j<len(text):
   if text.startswith('ffi',j):names.append('ffi');clusters.append((j,3));j+=3
   else:names.append(ft.getBestCmap()[ord(text[j])]);clusters.append((j,1));j+=1
  expected=[];x=0
  for j,name in enumerate(names):
   ox,oy,da=adjust.get(name,(0,0,0));adv=ft['hmtx'][name][0]+da+(pairs.get((name,names[j+1]),0)if j+1<len(names)else 0);expected.append(dict(glyph=ft.getGlyphID(name),cluster=clusters[j][0],length=clusters[j][1],originX=x+ox,originY=oy,offsetX=ox,offsetY=oy,advance=adv));x+=adv
  assert x==row['advance'] and len(expected)==len(row['glyphs']);actual=[];ax=0
  for e,g in zip(expected,row['glyphs']):
   assert(e['glyph'],e['cluster'],e['length'],e['advance'],e['offsetX'],e['offsetY'])==(g['GlyphId'],g['Utf16Start'],g['Utf16Length'],g['Advance'],g['OffsetX'],g['OffsetY']);actual.append((g['GlyphId'],g['Utf16Start'],ax+g['OffsetX'],g['OffsetY']));ax+=g['Advance']
  hb,total=harfbuzz(path.read_bytes(),text);hb_exact=actual==[(g['glyph'],g['cluster'],g['originX'],g['originY'])for g in hb] and total==ax
  r['shapes'].append(dict(font=row['name'],text=text,fontToolsSpecExact=True,harfBuzzExact=hb_exact,product=row,harfBuzz=dict(glyphs=hb,advance=total),expected=expected));cli=json.loads(run(['font-probe',path,text,'--shape']));assert cli['shaped']['Glyphs']==row['glyphs'] and cli['shaped']['Advance']==row['advance'];ft.close()
 source=assets/'source.ofd';control=assets/'control.ofd';document('source',source,control,[(160,120)]*2)
 edit=w/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,ofd in [('actual',source),('control',control)]:run(['edit-ofd',edit,w/f'edited-{kind}.ofd',ofd])
 document('edited',w/'edited-actual.ofd',w/'edited-control.ofd',[(120,160),(160,120),(120,160)])
 for kind,ofd in [('actual',source),('control',control)]:run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',ofd])
 document('merged',w/'merged-actual.ofd',w/'merged-control.ofd',[(120,160),(160,120),(120,160),(160,120),(160,120)])
 assert not list((w/'clean').iterdir());r['functionalPassed']=True;r['passed']=all(x['harfBuzzExact']for x in r['shapes'])and all(x['differentChannels']==0 for x in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],functionalPassed=r['functionalPassed'],calls=len(r['calls']),pairs=len(r['pairs']),shapes=len(r['shapes']),harfBuzzExact=sum(x['harfBuzzExact']for x in r['shapes']))))
raise SystemExit(0 if r['passed']else 1)
