#!/usr/bin/env python3
"""Bounded measured paragraph boxes: independent font/box geometry and real CLI pipelines.
This is a subset of pinned Div/DivRender, not full Java layout or renderer parity.
"""
if not __debug__:raise RuntimeError('Assertions must be enabled')
from pathlib import Path
import argparse,copy,json,math,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import ControlBoundsPen
p=argparse.ArgumentParser()
for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,checks=[],originalVisualThresholdsUnchanged=True)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,encoding='utf-8',timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v

def write(name,value):
 f=w/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f

def pages(file):
 with zipfile.ZipFile(file)as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+v.attrib['BaseLoc']))for v in doc.find(q+'Pages')]

def text(pg):return''.join(t.text or''for t in pg.findall('.//'+q+'TextCode'))
def rect(e):return list(map(float,e.attrib['Boundary'].split()))
def near(a,b):assert len(a)==len(b)and all(abs(x-y)<1e-9 for x,y in zip(a,b)),(a,b)
try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 # Independent FontTools reads actual metrics/control bounds, never product traces.
 with TTFont(font)as f:
  upem=f['head'].unitsPerEm;scale=4/upem;gs=f.getGlyphSet();cm=f.getBestCmap();up=max(0,f['hhea'].ascent)*scale;down=max(0,-f['hhea'].descent)*scale
  advances=[]
  for ch in'中文测试':
   n=cm[ord(ch)];pen=ControlBoundsPen(gs);gs[n].draw(pen);assert pen.bounds;_,lo,_,hi=pen.bounds;up=max(up,hi*scale);down=max(down,-lo*scale);advances.append(f['hmtx'].metrics[n][0]*scale)
  assert max(advances)==min(advances)==4
  lh=max(4*1.2,up+down+max(0,f['hhea'].lineGap)*scale);base=up+(lh-up-down)/2
 r['FontToolsIndependentMetrics']=dict(upem=upem,lineHeight=lh,localBaseline=base,advances=advances)
 line='中文测试中文测试';value='\n'.join([line]*3);style=dict(font=1,size=4,before=1,after=2,keepTogether=True);box=dict(padding=dict(top=2,right=3,bottom=2,left=3),borderWidth=.5,background=[235,245,255],borderColor=[0,70,130]);settings=dict(page=dict(width=100,height=100,left=8,top=14,right=8,bottom=14),info=dict(docId='boxes92-cli',creationDate='2026-10-31'),paragraphs=[dict(style=style,spans=[dict(text=value)],box=box)for _ in range(6)])
 source=write('input',settings);run(['layout-rich',source,w/'source.ofd',font]);ps=pages(w/'source.ofd');expectedH=3*lh+5;stride=1+expectedH+2;perpage=math.floor((72+2)/stride);assert perpage==2 and len(ps)==3
 frames=[]
 for page,pg in enumerate(ps,1):
  objs=pg.findall(q+'Content/'+q+'Layer/*');assert len(objs)==10
  for bi in range(2):
   bg,border,*letters=objs[bi*5:bi*5+5];yy=14+bi*stride+1;outer=[8,yy,84,expectedH];pad=[8.5,yy+.5,83,3*lh+4];near(rect(bg),pad);near(rect(border),outer);assert bg.tag==border.tag==q+'PathObject';assert bg.find(q+'FillColor').attrib['Value']=='235 245 255';assert border.find(q+'StrokeColor').attrib['Value']=='0 70 130'and float(border.attrib['LineWidth'])==.5
   coords=border.find(q+'AbbreviatedData').text.split();near(list(map(float,[coords[1],coords[2],coords[4],coords[5],coords[7],coords[8],coords[10],coords[11]])),[.25,.25,83.75,.25,83.75,expectedH-.25,.25,expectedH-.25]);assert border.attrib['Join']=='Miter'
   for li,e in enumerate(letters):
    assert e.tag==q+'TextObject';near(rect(e),[11.5,yy+2.5+li*lh,77,lh]);code=e.find(q+'TextCode');assert code.text==line;near([float(code.attrib['X']),float(code.attrib['Y'])],[0,base])
   frames.append(dict(page=page,outer=outer,padding=pad))
 write('independent-frames',frames);r['independentFrameCount']=len(frames)
 # Width changes cause genuine automatic wrapping and pagination, not fixed coordinates.
 narrow=copy.deepcopy(settings);narrow['page']['width']=45;run(['layout-rich',write('narrow-input',narrow),w/'narrow.ofd',font]);ns=pages(w/'narrow.ofd');assert len(ns)==6 and all(text(pg).replace('\n','')==line*3 for pg in ns)
 run(['convert-pdf',w/'source.ofd',w/'source.pdf']);pdf=PdfReader(w/'source.pdf',strict=True);assert len(pdf.pages)==3
 assert[''.join((pg.extract_text()or'').split())for pg in pdf.pages]==[''.join(text(pg).split())for pg in ps];assert all(not pg.images for pg in pdf.pages)
 for name in['native','pdftocairo','pdftoppm']:
  if name=='native':run(['render',w/'source.ofd',1,200,200,w/(name+'.png')])
  else:run(['/usr/bin/'+name,'-png','-singlefile','-scale-to-x',200,'-scale-to-y',200,w/'source.pdf',w/name],external=True)
  im=Image.open(w/(name+'.png')).convert('RGB');assert im.getpixel((18,32))==(235,245,255),(name,im.getpixel((18,32)));assert im.getpixel((10,32))==(255,255,255)
 # Rotation/merge preserve full native paint, all searchable source characters, resources.
 edit=dict(modificationDate='2026-10-31',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]);write('edit',edit);run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['render',w/'edited.ofd',2,200,200,w/'rotated.png']);assert Image.open(w/'native.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes();run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);run(['render',w/'merged.ofd',1,200,200,w/'merged.png']);assert Image.open(w/'native.png').convert('RGB').tobytes()==Image.open(w/'merged.png').convert('RGB').tobytes()
 for name,count in[('edited',4),('merged',7),('narrow',6)]:
  run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);d=PdfReader(w/(name+'.pdf'),strict=True);assert len(d.pages)==count and[''.join((pg.extract_text()or'').split())for pg in d.pages]==[''.join(text(pg).split())for pg in pages(w/(name+'.ofd'))]
 # No partial output or replacing an existing target on malformed/unsupported inputs.
 bad=[]
 for patch in[dict(keepTogether=False),dict(size=.01)]:
  x=copy.deepcopy(settings);x['paragraphs'][0]['style'].update(patch);bad.append(x)
 for patch in[dict(width=100),dict(background=[0,0,0,128]),dict(borderWidth=.0001),dict(padding=dict(left=84)),dict(fixedHeight=20),dict(padding=dict(bottom=100))]:
  x=copy.deepcopy(settings);x['paragraphs'][0]['box'].update(patch);bad.append(x)
 for val in['😀','e\u0301','\ud800']:
  x=copy.deepcopy(settings);x['paragraphs'][0]['spans']=[dict(text=val)];bad.append(x)
 for i,x in enumerate(bad):
  target=w/f'refused-{i}.ofd';f=w/f'bad-{i}.json';f.write_text(json.dumps(x,ensure_ascii=True));run(['layout-rich',f,target,font],1);assert not target.exists()
  target.write_bytes(b'unchanged-target');run(['layout-rich',f,target,font],1);assert target.read_bytes()==b'unchanged-target'
 # Empty paragraphs still have measured height and useful framed whitespace.
 empty=copy.deepcopy(settings);empty['paragraphs']=[dict(style=style,spans=[dict(text='')],box=box)];run(['layout-rich',write('empty-input',empty),w/'empty.ofd',font]);ep=pages(w/'empty.ofd');assert len(ep)==1 and not text(ep[0]);near(rect(ep[0].find(q+'Content/'+q+'Layer/'+q+'PathObject')),[8.5,15.5,83,lh+4])
 r.update(functionalPassed=True,sourceNarrowEditedMergedPages=[3,6,4,7],independentBoxAndFontGeometry=True,independentPDFOrderedUnicodeAndVectors=True,nativeQuarterTurnAndMergeByteExact=True,threeRenderersInteriorColorsExact=True,expectedRefusals=sum(c['expectedExitCode']==1 for c in r['checks']),noGroupOpacityFullDivOrComplexShapingClaim=True,SDKEnvironment={k:os.environ[k]for k in['DOTNET_CLI_HOME','DOTNET_GENERATE_ASPNET_CERTIFICATE']})
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
