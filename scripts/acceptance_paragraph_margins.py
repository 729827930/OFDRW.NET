#!/usr/bin/env python3
"""Real CLI margins, independently read OFD/FontTools/PDF, and same-backend controls."""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,io,json,math,os,re,subprocess,zipfile,xml.etree.ElementTree as E
from decimal import Decimal as D
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import IndirectObject,NameObject
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();q='{http://www.ofdspec.org/2016}';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pairs=[],browserCalls=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=env,capture_output=True,text=True,timeout=180);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v
def write(name,v):
 f=w/(name+'.json');f.write_text(json.dumps(v,ensure_ascii=True,indent=2)+'\n');return f
def pages(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;d=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in d.find(q+'Pages')]
def bounds(e):return list(map(D,e.attrib['Boundary'].split()))
def texts(pg):return''.join(e.text or''for e in pg.findall('.//'+q+'TextCode'))
def pair(x,y,label):
 with Image.open(x)as aa,Image.open(y)as bb:
  assert aa.size==bb.size;ds=[abs(v-z)for v,z in zip(aa.convert('RGB').tobytes(),bb.convert('RGB').tobytes())];row=dict(label=label,size=aa.size,differentChannels=sum(d!=0 for d in ds),maxChannelError=max(ds),tolerance=0);r['pairs'].append(row);assert row['differentChannels']==0,row
def pdf(path,ps):
 d=PdfReader(path,strict=True);assert len(d.pages)==len(ps)
 assert[''.join((p.extract_text()or'').split())for p in d.pages]==[''.join(texts(p).split())for p in ps]
 for pg in d.pages:assert not pg.images
 return len(d.pages)
try:
 line='中文测试中文测试';value='\n'.join([line]*3)
 with TTFont(font)as f:
  gs=f.getGlyphSet();cm=f.getBestCmap();scale=4/f['head'].unitsPerEm;up=max(0,f['hhea'].ascent)*scale;down=max(0,-f['hhea'].descent)*scale;advance=lo=hi=0
  for ch in line:
   n=cm[ord(ch)];pen=ControlBoundsPen(gs);gs[n].draw(pen);x0,y0,x1,y1=pen.bounds;lo=min(lo,advance+x0*scale);hi=max(hi,advance+x1*scale);up=max(up,y1*scale);down=max(down,-y0*scale);advance+=f['hmtx'].metrics[n][0]*scale
  lh=max(4*1.2,up+down+max(0,f['hhea'].lineGap)*scale);base=up+(lh-up-down)/2;line_width=max(hi,advance)-lo
 r['FontTools']=dict(lineHeight=lh,baseline=base,lineWidth=line_width)
 style=dict(font=1,size=4,before=1,after=2,keepTogether=True);box=dict(padding=dict(top=2,right=3,bottom=2,left=3),borderWidth=.5,background=[235,245,255],borderColor=[0,70,130],marginLeft=12,marginRight=10)
 source=dict(page=dict(width=100,height=100,left=8,top=14,right=8,bottom=14),info=dict(docId='margins182-cli',creationDate='2026-11-04'),paragraphs=[dict(style=dict(style,alignment=i%3),spans=[dict(text=value)],box=copy.deepcopy(box))for i in range(6)])
 control=copy.deepcopy(source);control['page'].update(left=20,right=18)
 for b in control['paragraphs']:b['box'].pop('marginLeft');b['box'].pop('marginRight')
 for name,data in [('source',source),('control',control)]:run(['layout-rich',write(name+'-input',data),w/(name+'.ofd'),font])
 ps=pages(w/'source.ofd');cs=pages(w/'control.ofd');assert len(ps)==len(cs)
 # The body declaration intentionally differs; every other XML part and paint payload is exact.
 changed=[]
 with zipfile.ZipFile(w/'source.ofd')as aa,zipfile.ZipFile(w/'control.ofd')as bb:
  assert aa.namelist()==bb.namelist()
  for n in aa.namelist():
   x=aa.read(n);y=bb.read(n)
   if x==y:continue
   xx=E.fromstring(x);yy=E.fromstring(y);cx=xx.find(q+'Area/'+q+'ContentBox');cy=yy.find(q+'Area/'+q+'ContentBox');assert cx is not None and cy is not None,(n,x,y);assert list(map(D,cx.text.split()))==list(map(D,['8','14','84','72']));assert list(map(D,cy.text.split()))==list(map(D,['20','14','62','72']));pattern=rb'(<(?:[A-Za-z0-9_]+:)?ContentBox>)([^<]*)(</(?:[A-Za-z0-9_]+:)?ContentBox>)';matches=re.findall(pattern,x);assert len(matches)==len(re.findall(pattern,y))==1;assert re.sub(pattern,lambda m:m[1]+matches[0][1]+m[3],y)==x;changed.append(n)
 assert len(changed)==len(ps);r['onlyRawDifferences']=dict(parts=changed,field='Page/Area/ContentBox')
 height=D(str(lh))*3+5;stride=height+3;per_page=int((D(72)+2)//stride);assert per_page>0 and len(ps)==math.ceil(6/per_page)
 frames=[]
 for pgnum,pg in enumerate(ps,1):
  obj=pg.findall(q+'Content/'+q+'Layer/*');count=min(per_page,6-(pgnum-1)*per_page);assert len(obj)==count*5
  for index in range(count):
   bg,border,*letters=obj[index*5:index*5+5];y=D(15)+stride*index;assert bounds(border)==[D(20),y,D(62),height];assert bounds(bg)==[D('20.5'),y+D('.5'),D(61),height-1];assert bg.find(q+'FillColor').attrib['Value']=='235 245 255'
   for li,e in enumerate(letters):
    assert bounds(e)==[D('23.5'),y+D('2.5')+D(str(lh))*li,D(55),D(str(lh))];code=e.find(q+'TextCode');assert code.text==line;align=((pgnum-1)*per_page+index)%3;expected=(55-line_width)*(align/2)-lo;assert abs(float(code.attrib['X'])-expected)<1e-10;assert abs(float(code.attrib['Y'])-base)<1e-10
   frames.append(dict(page=pgnum,outer=list(map(str,bounds(border))),padding=list(map(str,bounds(bg)))))
 r['independentFrames']=frames
 # Both APIs and the actual published CLI see true narrower wrapping, not fake characters.
 narrow=copy.deepcopy(source)
 for b in narrow['paragraphs']:b['box'].update(marginLeft=40,marginRight=10)
 run(['layout-rich',write('narrow-input',narrow),w/'narrow.ofd',font]);ns=pages(w/'narrow.ofd');assert len(ns)>len(ps)and''.join(texts(pg)for pg in ns)==line*18
 for name,pp in [('source',ps),('control',cs),('narrow',ns)]:run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);pdf(w/(name+'.pdf'),pp)
 r['sourceControlPDFBytesEqual']=(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes()
 assert not r['sourceControlPDFBytesEqual'] # ArtBox and preserved OFD area metadata intentionally differ.
 aa=PdfReader(w/'source.pdf',strict=True);bb=PdfReader(w/'control.pdf',strict=True)
 for x,y in zip(aa.pages,bb.pages):
  assert x.get_contents().get_data()==y.get_contents().get_data()
  assert x['/OfdPageArea']=='PhysicalBox=0 0 100 100;ApplicationBox=0 0 100 100;ContentBox=8 14 84 72;BleedBox='
  assert y['/OfdPageArea']=='PhysicalBox=0 0 100 100;ApplicationBox=0 0 100 100;ContentBox=20 14 62 72;BleedBox='
  assert x['/ArtBox']!=y['/ArtBox']
 assert aa.xref.keys()==bb.xref.keys()
 count=0;page_ids={p.indirect_reference.idnum for p in aa.pages};assert page_ids=={p.indirect_reference.idnum for p in bb.pages}
 for generation,objects in aa.xref.items():
  assert objects.keys()==bb.xref[generation].keys()
  for number in objects:
   if number==0:continue
   xx=aa.get_object(IndirectObject(number,generation,aa));yy=bb.get_object(IndirectObject(number,generation,bb))
   if number in page_ids:
    for k in ['/ArtBox','/OfdPageArea']:xx[NameObject(k)]=yy[k]
   sx=io.BytesIO();sy=io.BytesIO();xx.write_to_stream(sx);yy.write_to_stream(sy);assert sx.getvalue()==sy.getvalue(),number;count+=1
 r['PDFObjectComparison']=dict(objects=count,exactAfterOnlyExpectedPageArtBoxAndOfdPageAreaNormalization=True,paintStreamsExactlyEqual=True,originalWholePDFByteFailureRetained=True)
 for page in range(1,len(ps)+1):
  for name in ['source','control']:
   run(['render',w/(name+'.ofd'),page,200,200,w/f'{name}-{page}.png']);cmd=['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','200','-scale-to-y','200',str(w/(name+'.pdf')),str(w/f'{name}-cairo-{page}')];v=subprocess.run(cmd,capture_output=True,text=True,timeout=120);assert v.returncode==0,(cmd,v.stderr)
  pair(w/f'source-{page}.png',w/f'control-{page}.png',f'Native page{page}');pair(w/f'source-cairo-{page}.png',w/f'control-cairo-{page}.png',f'Cairo page{page}')
  for name in ['source','source-cairo']:
   with Image.open(w/f'{name}-{page}.png')as im:assert im.convert('RGB').getpixel((30,34))==(255,255,255)and im.convert('RGB').getpixel((43,34))==(235,245,255)
 write('edit',dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]));run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);run(['render',w/'edited.ofd',2,200,200,w/'rotated.png']);run(['render',w/'merged.ofd',1,200,200,w/'merged.png'])
 with Image.open(w/'source-1.png')as im:im.convert('RGB').transpose(Image.Transpose.ROTATE_270).save(w/'rotation-control.png')
 pair(w/'rotated.png',w/'rotation-control.png','Native quarter turn');pair(w/'source-1.png',w/'merged.png','Native merge')
 for name in ['edited','merged']:run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);pdf(w/(name+'.pdf'),pages(w/(name+'.ofd')))
 run(['export-svg',w/'merged.ofd',1,2,w/'merged.svg'])
 bad=[]
 for patch in [dict(marginLeft=-1),dict(marginRight=.0001),dict(marginLeft=80),dict(width=56),dict(marginRight=5001)]:
  v=copy.deepcopy(source);v['paragraphs'][0]['box'].update(patch);bad.append(v)
 for i,v in enumerate(bad):
  f=write('bad-'+str(i),v);target=w/f'refused-{i}.ofd';run(['layout-rich',f,target,font],1);assert not target.exists();target.write_bytes(b'preserved-target');run(['layout-rich',f,target,font],1);assert target.read_bytes()==b'preserved-target'
 assert not list((w/'clean').iterdir());r.update(functionalPassed=True,pageCounts=dict(source=len(ps),narrow=len(ns),edited=len(pages(w/'edited.ofd')),merged=len(pages(w/'merged.ofd'))),scope='Unsplit paragraph-only horizontal outer margins. Source/control full pixels compare within each backend; interior whitespace/color probes across Native/Cairo only. No full cross-backend visual/Div/shaping parity.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(dict(functionalPassed=r['functionalPassed'],calls=len(r['calls']),pixelPairs=len(r['pairs']),pages=r['pageCounts'])))
