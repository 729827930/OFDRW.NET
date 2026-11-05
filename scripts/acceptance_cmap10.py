#!/usr/bin/env python3
"""Raw OpenType/FreeType/FontTools controls and real packaged CLI workflows; no browser."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,ctypes as C,ctypes.util,hashlib,io,json,os,struct,subprocess,sys,zipfile
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','assets','work-dir']:p.add_argument('--'+name,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'tests/reference'));from svg_rasterizer import render,validate
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(semanticPassed=False,strictPairsPassed=False,calls=[],fonts=[],pairs=[],pages=[],browserCalls=0,wholeLibraryVisualPassed=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def u16(b,n):return struct.unpack_from('>H',b,n)[0]
def u32(b,n):return struct.unpack_from('>I',b,n)[0]
def tables(b):return{b[n:n+4].decode('ascii'):(u32(b,n+8),u32(b,n+12))for n in range(12,12+16*u16(b,4),16)}
def cmap(b):
 t=tables(b);at,n=t['cmap'];assert u16(b,at)==0 and u16(b,at+2)==1;assert(u16(b,at+4),u16(b,at+6))==(0,4);return at+u32(b,at+8)
def checksum(b):return sum(struct.unpack('>'+str((len(b)+3)//4)+'I',b+b'\0'*((-len(b))%4)))&0xffffffff
ft=C.CDLL(ctypes.util.find_library('freetype'));lib=C.c_void_p();ft.FT_Init_FreeType.argtypes=[C.POINTER(C.c_void_p)];assert ft.FT_Init_FreeType(C.byref(lib))==0
ft.FT_New_Memory_Face.argtypes=[C.c_void_p,C.POINTER(C.c_ubyte),C.c_long,C.c_long,C.POINTER(C.c_void_p)];ft.FT_Get_Char_Index.argtypes=[C.c_void_p,C.c_ulong];ft.FT_Get_Char_Index.restype=C.c_uint;ft.FT_Done_Face.argtypes=[C.c_void_p];ft.FT_Done_FreeType.argtypes=[C.c_void_p]
version=[C.c_int()for _ in range(3)];ft.FT_Library_Version.argtypes=[C.c_void_p,*([C.POINTER(C.c_int)]*3)];ft.FT_Library_Version(lib,*[C.byref(v)for v in version]);r['FreeType']='.'.join(str(v.value)for v in version)
def verify_fonts(source,control):
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(control)as c:
  names=[n for n in z.namelist()if n.endswith(('.ttf','.otf'))];assert len(names)==3
  for name in names:
   b=z.read(name);ref=c.read(name);t=tables(b);ct=tables(ref);assert t.keys()==ct.keys();assert checksum(b)==checksum(ref)==0xb1b0afba;nonmap=[]
   for tag in t:
    if tag=='cmap':continue
    at,n=t[tag];off,count=ct[tag];x=bytearray(b[at:at+n]);y=bytearray(ref[off:off+count])
    if tag=='head':x[8:12]=y[8:12]=b'\0'*4
    assert x==y,(name,tag);nonmap.append(tag)
   at=cmap(b);assert u16(b,at)==10 and u16(b,at+2)==0 and u32(b,at+8)==0;first=u32(b,at+12);count=u32(b,at+16);assert u32(b,at+4)==20+2*count;ids=struct.unpack_from('>'+str(count)+'H',b,at+20);assert u16(ref,cmap(ref))==12
   with TTFont(io.BytesIO(ref))as font:
    mapping=font.getBestCmap();expected=[font.getGlyphID(mapping[cp])if cp in mapping else 0 for cp in range(first,first+count)];assert list(ids)==expected
   buf=(C.c_ubyte*len(b)).from_buffer_copy(b);face=C.c_void_p();assert ft.FT_New_Memory_Face(lib,buf,len(b),0,C.byref(face))==0
   try:
    for cp,gid in zip(range(first,first+count),ids):assert ft.FT_Get_Char_Index(face,cp)==gid,(name,cp,gid)
    for cp in {0,first-1,first+count,0x10ffff}:
     if 0<=cp<=0x10ffff and not first<=cp<first+count:assert ft.FT_Get_Char_Index(face,cp)==0
   finally:assert ft.FT_Done_Face(face)==0
   r['fonts'].append(dict(part=name,first=first,count=count,format=10,rawArrayFontTools12AndFreeTypeAgree=True,unchangedTables=nonmap,actualSHA256=hashlib.sha256(b).hexdigest(),controlSHA256=hashlib.sha256(ref).hexdigest()))
   if 'CFF 'in t:(w/'cjk-cmap10.otf').write_bytes(b);(w/'cjk-cmap12.otf').write_bytes(ref)

def pair(x,y,label):
 with Image.open(x)as a,Image.open(y)as b:
  assert a.size==b.size;d=[abs(v-u)for v,u in zip(a.convert('RGBA').tobytes(),b.convert('RGBA').tobytes())]
 r['pairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
def cairo(pdf,page,width,height,out):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x',str(width),'-scale-to-y',str(height),str(pdf),str(out)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def compare(actual,control,pdf,pdfref,page,refpage,label,mmw,mmh):
 x=PdfReader(pdf,strict=True);y=PdfReader(pdfref,strict=True);text=lambda d,p:''.join(d.pages[p-1].extract_text().split());assert text(x,page)==text(y,refpage)and'中文表单'in text(x,page)
 for d,n in [(x,page),(y,refpage)]:
  box=d.pages[n-1].mediabox;assert abs(float(box.width)*25.4/72-mmw)<1e-8 and abs(float(box.height)*25.4/72-mmh)<1e-8
 width,height=mmw*2,mmh*2
 for path,n,kind in [(actual,page,'actual'),(control,refpage,'control')]:
  base=w/(label+'-'+kind);run(['render',path,n,width,height,base.with_suffix('.png')]);run(['export-svg',path,n,2,base.with_suffix('.svg')]);validate(base.with_suffix('.svg').read_bytes());render(base.with_suffix('.svg'),w/(label+'-'+kind+'-svg.png'))
 pair(w/(label+'-actual.png'),w/(label+'-control.png'),label+' Native');pair(w/(label+'-actual-svg.png'),w/(label+'-control-svg.png'),label+' RSVG');cairo(pdf,page,width,height,w/(label+'-actual-cairo'));cairo(pdfref,refpage,width,height,w/(label+'-control-cairo'));pair(w/(label+'-actual-cairo.png'),w/(label+'-control-cairo.png'),label+' Cairo');r['pages'].append(dict(label=label,unicode=text(x,page),physicalMM=[mmw,mmh]))
try:
 source=a.assets/'cmap10.ofd';control=a.assets/'cmap12-control.ofd';verify_fonts(source,control)
 probe=json.loads(run(['font-probe',a.assets/'owned-cmap10.ttf','\U00020000\U00020001\U00020002','--shape']).stdout);assert[v['glyphId']for v in probe['glyphs']]==[4,2,1];r['cliGlyphs']=[v['glyphId']for v in probe['glyphs']]
 plan=w/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)])))
 for kind,path in [('actual',source),('control',control)]:run(['edit-ofd',plan,w/f'edited-{kind}.ofd',path]);run(['merge-ofd',w/f'merged-{kind}.ofd',w/f'edited-{kind}.ofd',path])
 for kind,path in [('source',source),('control',control),('merged-actual',w/'merged-actual.ofd'),('merged-control',w/'merged-control.ofd')]:run(['convert-pdf',path,w/(kind+'.pdf')])
 for page in [1,2]:compare(source,control,w/'source.pdf',w/'control.pdf',page,page,'source-'+str(page),90,70)
 assert len(PdfReader(w/'merged-actual.pdf').pages)==5
 for page,(ww,hh)in enumerate([(70,90),(90,70),(70,90),(90,70),(90,70)],1):compare(w/'merged-actual.ofd',w/'merged-control.ofd',w/'merged-actual.pdf',w/'merged-control.pdf',page,page,'merged-'+str(page),ww,hh)
 text=w/'form.txt';text.write_text(('中文表单'*12+'\n\n')*3,encoding='utf-8')
 for kind in ['10','12']:run(['layout-text',w/f'cjk-cmap{kind}.otf',text,w/f'layout-{kind}.ofd',50,40]);run(['convert-pdf',w/f'layout-{kind}.ofd',w/f'layout-{kind}.pdf'])
 x=PdfReader(w/'layout-10.pdf');y=PdfReader(w/'layout-12.pdf');assert len(x.pages)==len(y.pages)>1;assert''.join(''.join(p.extract_text().split())for p in x.pages)=='中文表单'*36;r['flowPages']=len(x.pages);compare(w/'layout-10.ofd',w/'layout-12.ofd',w/'layout-10.pdf',w/'layout-12.pdf',1,1,'flow-1',50,40)
 bad=bytearray((a.assets/'owned-cmap10.ttf').read_bytes());struct.pack_into('>I',bad,cmap(bad)+4,19);(w/'bad.ttf').write_bytes(bad)
 with zipfile.ZipFile(source)as z,zipfile.ZipFile(w/'bad.ofd','x',zipfile.ZIP_DEFLATED)as out:
  changed=False
  for name in z.namelist():
   raw=z.read(name)
   if name.endswith('.ttf')and not changed:raw=bytes(bad);changed=True
   out.writestr(name,raw)
  assert changed
 for mode in ['pdf','svg','layout']:
  for existing in [False,True]:
   out=w/f'refused-{mode}-{existing}.bin'
   if existing:out.write_bytes(b'preserved')
   args=['convert-pdf',w/'bad.ofd',out]if mode=='pdf'else['export-svg',w/'bad.ofd',1,2,out]if mode=='svg'else['layout-text',w/'bad.ttf',text,out,50,40]
   run(args,1);assert out.read_bytes()==b'preserved'if existing else not out.exists()
 assert not list((w/'clean').iterdir());r.update(semanticPassed=True,strictPairsPassed=all(v['differentChannels']==0 for v in r['pairs']),scope='Unicode0/4 cmap10 fallback; original glyf blocks and OFL CJK CFF. No Java map-equivalence, Windows support, new shaping or full-corpus guarantee.24 exact same-backend controls; no claim cross-backend or whole-library visual acceptance.')
finally:
 assert ft.FT_Done_FreeType(lib)==0
 (w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(semanticPassed=r['semanticPassed'],strictPairsPassed=r['strictPairsPassed'],calls=len(r['calls']),pairs=len(r['pairs']))))
if not r['semanticPassed']or not r['strictPairsPassed']:raise SystemExit(1)
