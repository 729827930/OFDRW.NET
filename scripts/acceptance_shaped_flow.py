#!/usr/bin/env python3
"""HarfBuzz/FontTools line geometry and published CLI checks for simple-shaped flow.
No browser, SDK invocation, downloads or external font discovery.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,ctypes as C,ctypes.util,hashlib,importlib.metadata,io,json,os,subprocess,sys,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for name in ['clean','empty']:(w/name).mkdir()
assets=a.assets.resolve()/'shaped-flow';sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Safe environment required')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'))
r=dict(passed=False,lines=[],pairs=[],calls=[],pdfPages=0,wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n)for n in ['fonttools','Pillow','pypdf']})
q='{http://www.ofdspec.org/2016}'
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
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120)
 r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def parts(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None
  return{n:z.read(n)for n in z.namelist()}
def close(x,y):assert abs(x-y)<=1e-9,(x,y)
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
def compare(label,a,b):
 with Image.open(a)as im:sa=im.size;ba=im.convert('RGBA').tobytes()
 with Image.open(b)as im:sb=im.size;bb=im.convert('RGBA').tobytes()
 assert sa==sb;delta=[abs(x-y)for x,y in zip(ba,bb)];r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in delta),maxChannelError=max(delta),tolerance=0))
def pages(label,ofd,expected):
 pdf=w/f'{label}.pdf';run(['convert-pdf',ofd,pdf]);doc=PdfReader(pdf,strict=True);assert len(doc.pages)==len(expected)
 for page,(want,width,height)in enumerate(expected,1):
  text=''.join((doc.pages[page-1].extract_text()or'').split());assert text==''.join(want.split()),(label,page,text,want);r['pdfPages']+=1
  run(['render',ofd,page,width,height,w/f'{label}-{page}.png']);run(['export-svg',ofd,page,2,w/f'{label}-{page}.svg']);validate((w/f'{label}-{page}.svg').read_bytes());render(w/f'{label}-{page}.svg',w/f'{label}-{page}-svg.png')
  v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(w/f'{label}-{page}-cairo')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
try:
 source=parts(assets/'source.ofd');control=dict(source);trace=json.loads((assets/'flow.json').read_text());latin=source['Doc_0/Res/font-1.ttf'];cjk=source['Doc_0/Res/font-2.otf'];expect=[];blockcounts={}
 for page in range(1,trace['PageCount']+1):
  path=f'Doc_0/Pages/Page_{page-1}/Content.xml';xml=E.fromstring(source[path]);objects=[o for o in xml.iter(q+'TextObject')if o.find(q+'CGTransform')is not None];lines=[l for l in trace['Lines']if l['Page']==page and l['Text']];assert len(objects)==len(lines)
  expect.append(('中文表单'+''.join(l['Text']for l in lines),140,120))
  for obj,line in zip(objects,lines):
   text=''.join(c.text or''for c in obj.findall(q+'TextCode'));assert text==line['Text'];size=8 if line['Block']==0 else 5;data=latin if line['Block']==0 else cjk
   expected,metric=glyphs(data,text,size);codes=obj.findall(q+'TextCode');maps=obj.findall(q+'CGTransform');assert len(codes)==len(maps)==len(expected)
   count=blockcounts.get(line['Block'],0);blockcounts[line['Block']]=count+1;indent=4 if line['Block']==0 and count==0 else 0;room=60-indent;alignment=(room-metric['width'])/2 if line['Block']==0 else room-metric['width'];origin=alignment+metric['shift']
   for key in ['Width','Height']:close(line[key],metric[key.lower()])
   close(line['X'],5+indent+origin);close(line['Baseline'],line['Y']+metric['baseline']);assert line['X']+line['Width']<=65+1e-9
   boundary=list(map(float,obj.get('Boundary').split()));assert boundary[0]==5+indent;close(boundary[1],line['Y']);close(boundary[2],room);close(boundary[3],metric['height'])
   for code,mapping,g in zip(codes,maps,expected):
    assert code.text==g['text'] and int(mapping.get('CodePosition'))==g['start'] and int(mapping.get('CodeCount'))==g['length'] and int(mapping.find(q+'Glyphs').text)==g['glyph']
    close(float(code.get('X')),origin+g['x']);close(float(code.get('Y')),metric['baseline']-g['y'])
    # Independent HB origins, not copied product coordinates. Pixel tolerance stays zero.
    code.set('X',format(origin+g['x'],'.17g'));code.set('Y',format(metric['baseline']-g['y'],'.17g'))
   r['lines'].append(dict(page=page,block=line['Block'],text=text,glyphs=len(expected),width=metric['width'],independentGlyphsAndOrigins=True))
  control[path]=E.tostring(xml,encoding='utf-8',xml_declaration=True)
 for block,name in [(0,'LatinSource'),(1,'CjkSource')]:assert ''.join(l['Text']+('\n'if l['HardBreak']else'')for l in trace['Lines']if l['Block']==block)==trace[name]
 expected=w/'control.ofd'
 with zipfile.ZipFile(expected,'w',zipfile.ZIP_DEFLATED)as z:
  for path,data in control.items():z.writestr(path,data)
 pages('actual',assets/'source.ofd',expect);pages('control',expected,expect)
 edited=[(expect[0][0],120,140),*expect[1:]];pages('edited',assets/'edited.ofd',edited);pages('merged',assets/'merged.ofd',[edited[0],expect[0]])
 for page in range(1,trace['PageCount']+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:compare(f'actual/control/{page}/{backend}',w/f'actual-{page}{suffix}',w/f'control-{page}{suffix}')
 for page,other in [(1,'edited'),(2,'actual')]:
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:compare(f'merge/{page}/{backend}',w/f'merged-{page}{suffix}',w/f'{other}-1{suffix}')
 # Actual public CLI entry, with refused options/unsupported text preserving output sentinels.
 fontpath=root/'tests/Ofdrw.Tests/Fixtures/SinglePosition/mixed.ttf';plan=run(['layout-text',fontpath,assets/'latin.txt',w/'cli.ofd',70,60,'--shape-simple','latn','--orphans',2,'--widows',2])
 # CLI default is4.5mm, not the8mm four-page API fixture. Independently measured
 # seven hard lines fit its44mm body; retain the original mistaken>=2 failure record.
 cli_lines=trace['LatinSource'].split('\n');cli_metrics=[glyphs(latin,t,4.5)[1]for t in cli_lines]
 assert all(m['width']<=(45 if i==0 else 54)for i,m in enumerate(cli_metrics))and sum(m['height']for m in cli_metrics)<=44
 assert json.loads(plan)==dict(PageCount=1,Lines=len(cli_lines))
 run(['convert-pdf',w/'cli.ofd',w/'cli.pdf']);pd=PdfReader(w/'cli.pdf',strict=True);r['pdfPages']+=len(pd.pages);assert ''.join(''.join((p.extract_text()or'').split())for p in pd.pages)==''.join(trace['LatinSource'].split())
 (w/'bad.txt').write_text('A\u0301');sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel')
 for extra,inputfile in [(['--shape-simple','arab'],assets/'latin.txt'),(['--shape-simple','latn','--unicode-variations'],assets/'latin.txt'),(['--shape-simple','latn'],w/'bad.txt'),(['--shape-simple','latn','--keep-together'],assets/'latin.txt')]:
  run(['layout-text',fontpath,inputfile,sentinel,70,30,*extra],1);assert sentinel.read_bytes()==b'caller sentinel'
 r['functionalPassed']=True;r['passed']=all(p['differentChannels']==0 for p in r['pairs']);assert not list((w/'clean').iterdir())
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],lines=len(r['lines']),calls=len(r['calls']),pdfPages=r['pdfPages'],pairs=len(r['pairs']),failedPairs=sum(p['differentChannels']!=0 for p in r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
