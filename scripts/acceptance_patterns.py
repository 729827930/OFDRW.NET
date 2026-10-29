#!/usr/bin/env python3
"""Bounded vector pattern real CLI acceptance; explicit independent finite-cell expansion.
Reference geometry is authored with Fraction and original XML, never inferred from product pixels.
"""
import argparse,copy,hashlib,json,math,os,pathlib,subprocess,zipfile,xml.etree.ElementTree as E
from fractions import Fraction as F
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
r={'passed':False,'finiteFunctionalAcceptancePassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiClickTested':False,'checks':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr);return v

def parts(file):
 with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,file):
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():
   i=zipfile.ZipInfo(n,(1980,1,1,0,0,0));i.compress_type=zipfile.ZIP_DEFLATED;z.writestr(i,b)
def plan(name,operations):
 f=work/(name+'.json');f.write_text(json.dumps({'modificationDate':'2026-10-29','operations':operations},ensure_ascii=False,indent=2)+'\n');return f
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def num(x):return format(float(x),'.15g')
def explicit(source,target):
 data=parts(source);nextid=1000000;cells=0;owners=0
 def transform(x,y,m):a,b,c,d,e,f=m;return(x*a+y*c+e,x*b+y*d+f)
 def inverse(x,y,m):a,b,c,d,e,f=m;det=a*d-b*c;return((d*(x-e)-c*(y-f))/det,(-b*(x-e)+a*(y-f))/det)
 for name,b in list(data.items()):
  if not name.endswith('.xml'):continue
  doc=E.fromstring(b)
  for parent in list(doc.iter()):
   for owner in list(parent):
    fill=owner.find(q+'FillColor');pat=fill.find(q+'Pattern')if fill is not None else None
    if pat is None:continue
    assert owner.tag==q+'PathObject';owners+=1
    width,height=F(pat.attrib['Width']),F(pat.attrib['Height']);xs=max(F(pat.attrib.get('XStep',width)),width);ys=max(F(pat.attrib.get('YStep',height)),height);cell=pat.find(q+'CellContent/'+q+'PathObject');ink=copy.deepcopy(cell.find(q+'FillColor'));ink.set('Alpha',fill.attrib.get('Alpha','255'));shape=cell.find(q+'AbbreviatedData').text.split();verts=[]
    i=0
    while i<len(shape):
     op=shape[i];i+=1
     if op=='C':continue
     assert op in ['M','S','L'];verts.append((F(shape[i]),F(shape[i+1])));i+=2
    bx,by,bw,bh=map(F,owner.attrib['Boundary'].split());m=tuple(map(F,owner.attrib.get('CTM','1 0 0 1 0 0').split()));local=[inverse(x,y,m)for x,y in [(0,0),(bw,0),(0,bh),(bw,bh)]];kx0=math.floor(min(x for x,y in local)/xs)-1;kx1=math.ceil(max(x for x,y in local)/xs)+1;ky0=math.floor(min(y for x,y in local)/ys)-1;ky1=math.ceil(max(y for x,y in local)/ys)+1
    block=E.Element(q+'PageBlock',{'ID':str(nextid)});nextid+=1
    for ky in range(ky0,ky1+1):
     for kx in range(kx0,kx1+1):
      points=[(x+kx*xs,y+ky*ys)for x,y in verts];mapped=[transform(x,y,m)for x,y in points];lx=max(F(0),F(math.floor(min(x for x,y in mapped))));ly=max(F(0),F(math.floor(min(y for x,y in mapped))));rx=min(bw,F(math.ceil(max(x for x,y in mapped))));ry=min(bh,F(math.ceil(max(y for x,y in mapped))))
      if rx<=lx or ry<=ly:continue
      leaf=copy.deepcopy(owner);leaf.set('ID',str(nextid));nextid+=1;leaf.set('Boundary',' '.join(map(num,[bx+lx,by+ly,rx-lx,ry-ly])));leaf.set('CTM',' '.join(map(num,[*m[:4],m[4]-lx,m[5]-ly])));leaf.set('Stroke','false');leaf.set('Fill','true');leaf.set('Rule',cell.attrib.get('Rule','NonZero'));leaf.remove(leaf.find(q+'FillColor'));leaf.append(copy.deepcopy(ink));leaf.find(q+'AbbreviatedData').text=' '.join(('M'if i==0 else'L')+' '+num(x)+' '+num(y)for i,(x,y)in enumerate(points))+' C'
      clips=leaf.find(q+'Clips')
      if clips is None:clips=E.SubElement(leaf,q+'Clips',{'TransFlag':'true'})
      assert clips.attrib.get('TransFlag','false')=='true';clip=E.SubElement(clips,q+'Clip');area=E.SubElement(clip,q+'Area');path=E.SubElement(area,q+'Path',{'Stroke':'false','Fill':'true','Rule':owner.attrib.get('Rule','NonZero')});E.SubElement(path,q+'AbbreviatedData').text=owner.find(q+'AbbreviatedData').text
      block.append(leaf);cells+=1
    if owner.attrib.get('Stroke','true')=='true':
     stroke=copy.deepcopy(owner);stroke.set('ID',str(nextid));nextid+=1;stroke.set('Fill','false');stroke.remove(stroke.find(q+'FillColor'));block.append(stroke)
    at=list(parent).index(owner);parent.remove(owner);parent.insert(at,block)
  if doc.tag==q+'Document':doc.find(q+'CommonData/'+q+'MaxUnitID').text=str(nextid+100000)
  data[name]=E.tostring(doc)
 # Final ID is set after all parts, including resource definitions.
 for name,b in list(data.items()):
  if name.endswith('.xml'):
   doc=E.fromstring(b)
   if doc.tag==q+'Document':doc.find(q+'CommonData/'+q+'MaxUnitID').text=str(nextid);data[name]=E.tostring(doc)
 save(data,target);return{'ownersExpanded':owners,'explicitCells':cells}
try:
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
 run(['create-pattern-sample'],1);run(['create-pattern-sample',work/'missing.ofd',work/'absent.otf'],1);assert not(work/'missing.ofd').exists()
 source=work/'source.ofd';run(['create-pattern-sample',source,font]);run(['create-pattern-sample',source,font],1);run(['create-pattern-sample',work/'repeat.ofd',font]);assert source.read_bytes()==(work/'repeat.ofd').read_bytes()
 view=json.loads(run(['inspect-paints',source]).stdout);r['paintInspection']=view
 r['independentCellExpansion']=explicit(source,work/'explicit.ofd');pdf(source,work/'source.pdf');pdf(work/'explicit.ofd',work/'explicit.pdf')
 original=PdfReader(work/'source.pdf',strict=True);flat=PdfReader(work/'explicit.pdf',strict=True);assert len(original.pages)==len(flat.pages)==2;texts=[p.extract_text()for p in original.pages];assert texts==[p.extract_text()for p in flat.pages]and texts[0].count('中文测试')==1;r['orderedText']=texts
 patternrows=[]
 for page in original.pages:
  for name,ref in page['/Resources']['/Pattern'].items():
   v=ref.get_object();assert v['/PatternType']==1 and v['/PaintType']==1 and v['/TilingType']==1 and '/Subtype /Image'not in v.get_data().decode('ascii');patternrows.append({'name':name,'matrix':list(map(float,v['/Matrix'])),'bbox':list(map(float,v['/BBox'])),'steps':[float(v['/XStep']),float(v['/YStep'])]})
 assert len(patternrows)>=6 and len({tuple(v['matrix'])for v in patternrows})>=6;r['independentPdfPatterns']=patternrows
 r['independentImageObjects']=[[len(list(p.images))for p in reader.pages]for reader in [original,flat]];assert r['independentImageObjects']==[[1,1],[1,1]]
 rows=[]
 for name in ['source','explicit']:
  for page in [1,2]:
   run(['render',work/(name+'.ofd'),page,200,160,work/f'{name}-{page}-native.png'])
   for backend in ['pdftocairo','pdftoppm']:run([backend,'-png','-singlefile','-f',page,'-l',page,'-scale-to-x',200,'-scale-to-y',160,work/(name+'.pdf'),work/f'{name}-{page}-{backend}'],external=True)
 for page in [1,2]:
  for backend in ['native','pdftocairo','pdftoppm']:
   left=Image.open(work/f'source-{page}-{backend}.png').convert('RGB');right=Image.open(work/f'explicit-{page}-{backend}.png').convert('RGB');diff=[abs(v-w)for v,w in zip(left.tobytes(),right.tobytes())];tolerance=0 if backend=='native'else 1;rows.append({'page':page,'backend':backend,'tolerance':tolerance,'maxChannelError':max(diff),'differentChannels':sum(v!=0 for v in diff),'passed':max(diff)<=tolerance})
 r['independentExplicitCellsPixels']=rows;r['allNativeExplicitBufferGatesPassed']=all(v['passed']for v in rows if v['backend']=='native')
 # Pure identity dot panels: sample full covered cells and transparent gaps using original mm frame.
 centers=[]
 for backend in ['native','pdftocairo','pdftoppm']:
  image=Image.open(work/f'source-1-{backend}.png').convert('RGB')
  for x,y,expected in [(11,11,(20,160,80)),(14,11,(255,255,255)),(66,16,(20,160,80)),(70,16,(255,255,255))]:
   actual=image.getpixel((x,y));centers.append({'backend':backend,'xy':[x,y],'actual':actual,'expected':expected,'passed':actual==expected})
 r['independentIntegerCenterAndGapPixels']=centers;assert all(v['passed']for v in centers)
 ep=plan('edit',[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[15,25,90,70]}])
 for name in ['edited','repeat-edited']:run(['edit-ofd',ep,work/(name+'.ofd'),source])
 assert(work/'edited.ofd').read_bytes()==(work/'repeat-edited.ofd').read_bytes();pdf(work/'edited.ofd',work/'edited.pdf');assert len(PdfReader(work/'edited.pdf').pages)==3
 for page,w,h in [(1,200,160),(2,160,200),(3,180,140)]:run(['render',work/'edited.ofd',page,w,h,work/f'edited-{page}-native.png'])
 im=Image.open(work/'source-1-native.png');editrows=[]
 for label,left,right in [('duplicate',im,Image.open(work/'edited-1-native.png')),('quarter-turn',im.transpose(Image.Transpose.ROTATE_270),Image.open(work/'edited-2-native.png')),('crop',Image.open(work/'source-2-native.png').crop((10,10,190,150)),Image.open(work/'edited-3-native.png'))]:
  diff=[abs(x-y)for x,y in zip(left.convert('RGB').tobytes(),right.convert('RGB').tobytes())];editrows.append({'operation':label,'tolerance':0,'maxChannelError':max(diff),'differentChannels':sum(v!=0 for v in diff),'passed':max(diff)==0})
 r['nativePageEditGates']=editrows;r['exactNativePageEdits']=all(v['passed']for v in editrows)
 run(['merge-ofd',work/'merged.ofd',source,source]);pdf(work/'merged.ofd',work/'merged.pdf');assert len(PdfReader(work/'merged.pdf').pages)==4
 for page,originalpage in [(1,1),(4,2)]:run(['render',work/'merged.ofd',page,200,160,work/f'merged-{page}-native.png']);assert Image.open(work/f'merged-{page}-native.png').tobytes()==Image.open(work/f'source-{originalpage}-native.png').tobytes()
 data=parts(source);pagefile='Doc_0/Pages/Page_0/Content.xml'
 for label,change in [('page-anchor',lambda p:p.set('RelativeTo','Page')),('reflected',lambda p:p.set('ReflectMethod','Row')),('singular-pattern-ctm',lambda p:p.set('CTM','1 1 1 1 0 0')),('cell-root-id',lambda p:p.find(q+'CellContent').set('ID','99999')),('missing-ink-resource',lambda p:p.find('.//'+q+'FillColor').set('ColorSpace','999999')),('cell-alpha',lambda p:p.find('.//'+q+'PathObject').set('Alpha','128'))]:
  files=copy.deepcopy(data);x=E.fromstring(files[pagefile]);change(x.find('.//'+q+'Pattern'));files[pagefile]=E.tostring(x);bad=work/(label+'.ofd');save(files,bad);run(['convert-pdf',bad,work/'refused.pdf'],1);run(['render',bad,1,200,160,work/'refused.png'],1);run(['merge-ofd',work/'refused.ofd',bad,source],1);assert not any((work/('refused.'+ext)).exists()for ext in ['pdf','png','ofd'])
 run(['merge-ofd',work/'mixed.ofd',source,a.test_assets.resolve()/'precision-source.ofd']);pdf(work/'mixed.ofd',work/'mixed.pdf');mixed=PdfReader(work/'mixed.pdf',strict=True);assert len(mixed.pages)==6;assert sorted(v for key in mixed.attachments for v in mixed.attachments[key])==[b'',b'Precision owned payload'];assert mixed.get_destination_page_number(mixed.named_destinations['Precision End'])==5;r['mixedAnnotationsAttachmentsNavigation']=True
 r['finiteFunctionalAcceptancePassed']=True;r['passed']=all(v['passed']for v in rows+editrows);r['fullLibraryVisualAcceptancePassed']=False
finally:
 (work/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
 manifest=[{'path':str(f.relative_to(work)),'bytes':f.stat().st_size,'sha256':hashlib.sha256(f.read_bytes()).hexdigest()}for f in sorted(work.rglob('*'))if f.is_file()and f.name!='manifest.json'];(work/'manifest.json').write_text(json.dumps(manifest,indent=2)+'\n')
print(json.dumps({'passed':r['passed'],'functional':r['finiteFunctionalAcceptancePassed'],'checks':len(r['checks']),'work':str(work)}));raise SystemExit(0 if r['passed']else 1)
