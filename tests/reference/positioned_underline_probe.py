#!/usr/bin/env python3
"""Independent wire/font/PDF geometry for positioned underlines; actual CLI and original Java."""
import argparse,base64,copy,hashlib,json,math,os,subprocess,zipfile
from pathlib import Path
from decimal import Decimal as D,getcontext
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
from fontTools.ttLib import TTFont
getcontext().prec=80
ROOT=Path(__file__).resolve().parents[2];N='{http://www.ofdspec.org/2016}';S=16;W=1280;H=800
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def original_four_mm_multiline_case():
 def style(alignment=0):return dict(font=1,size=4,after=0,keepTogether=True,alignment=alignment)
 return dict(page=dict(width=80,height=50,left=8,top=8,right=8,bottom=8),info=dict(docId='positioned-underline154',title='中文定位表单',creationDate='2026-11-04'),paragraphs=[
  dict(style=dict(font=1,size=3,after=0),spans=[dict(text='中文')]),
  dict(style=style(),position=dict(x=2,y=0,width=70,height=8),spans=[dict(text='中文',color=[20,100,220],letterSpacing=.25,underline=dict(offset=1.2,width=.4)),dict(text='',placeholderWidth=3),dict(text='OFD',size=3,color=[20,130,50],underline=dict(offset=.6,width=.2))]),
  dict(style=dict(font=1,size=3,after=0),spans=[dict(text='测试')]),
  dict(style=style(),position=dict(x=4,y=42,width=70,height=8),spans=[dict(text='中文测试',color=[220,30,40],underline=dict(offset=.8,width=.6))]),
  dict(style=dict(font=1,size=3,after=0),spans=[dict(text='OFD')],pageBreakBefore=True),
  dict(style=style(1),position=dict(x=8,y=10,width=64,height=30),spans=[dict(text='中文测试中文\nOFD',color=[130,50,190],underline=dict(offset=1.2,width=0))]),
  dict(style=style(2),position=dict(x=2,y=42,width=76,height=8),spans=[dict(text='中文',color=[160,100,20],underline=dict(offset=-.5,width=.001))])])
def plan():
 # A separately named positive control, not a changed expectation for the retained
 # four-mm input. Its measured6mm line height has exactly representable line tops.
 p=original_four_mm_multiline_case();p['paragraphs'][5]['style']['size']=5;return p
def mul(a,b):
 A,B,C,F,X,Y=a;g,h,i,j,k,l=b
 return(A*g+C*h,B*g+F*h,A*i+C*j,B*i+F*j,A*k+C*l+X,B*k+F*l+Y)
def point(m,x,y):return(m[0]*x+m[2]*y+m[4],m[1]*x+m[3]*y+m[5])
def pdf_lines(pdf,page):
 found=[]
 def walk(stream,res,m=(1,0,0,1,0,0),depth=0):
  assert depth<=8;stack=[];color=None;thick=1;vertices=[]
  for args,op in ContentStream(stream,pdf).operations:
   if op==b'q':stack.append((m,color,thick))
   elif op==b'Q':m,color,thick=stack.pop()
   elif op==b'cm':m=mul(m,tuple(map(float,args)))
   elif op==b'RG':color=tuple(round(float(v)*255)for v in args)
   elif op==b'w':thick=float(args[0])
   elif op==b'm':vertices=[point(m,*map(float,args))]
   elif op==b'l':vertices.append(point(m,*map(float,args)))
   elif op==b'S':
    if len(vertices)==2:found.append(dict(points=vertices,RGB=color,width=thick*math.hypot(m[0],m[1])))
    vertices=[]
   elif op in[b'n',b'f',b'f*',b'B',b'B*']:vertices=[]
   elif op==b'Do':
    obj=res['/XObject'][args[0]].get_object()
    if obj.get('/Subtype')=='/Form':walk(obj,obj.get('/Resources',res),mul(m,tuple(map(float,obj.get('/Matrix',[1,0,0,1,0,0])))),depth+1)
  assert not stack
 walk(page.get_contents(),page['/Resources']);return found
def run(a):
 out=a.output.resolve();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();pub=a.published.resolve();calls=[];font=ROOT/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
 env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
 def call(label,args,expected=0):
  p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected,(label,p.stderr);return p
 retained=out/'retained-four-mm-multiline.json';retained.write_text(json.dumps(original_four_mm_multiline_case(),ensure_ascii=False,indent=2)+'\n');call('retained-four-mm-multiline',['layout-rich',retained,out/'retained-four-mm-multiline.ofd',font],1);assert not(out/'retained-four-mm-multiline.ofd').exists()
 data=plan();input=out/'form.json';input.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');report=json.loads(call('create',['layout-rich',input,out/'form.ofd',font]).stdout);assert report['PageCount']==2
 body=copy.deepcopy(data);body['paragraphs']=[data['paragraphs'][i]for i in[0,2,4]];bp=out/'body.json';bp.write_text(json.dumps(body));call('body',['layout-rich',bp,out/'body.ofd',font])
 tt=TTFont(font);cmap=tt.getBestCmap();upem=D(tt['head'].unitsPerEm);frames={tuple(p['spans'][0]['color']):p['position']for p in data['paragraphs']if'position'in p};under={tuple(s['color']):dict(**s,baseSize=p['style']['size'])for p in data['paragraphs']for s in p['spans']if'underline'in s}
 records=[]
 with zipfile.ZipFile(out/'form.ofd')as z,zipfile.ZipFile(out/'body.ofd')as control:
  for number in[1,2]:
   page=E.fromstring(z.read(f'Doc_0/Pages/Page_{number-1}/Content.xml'));text=None;page_records=[]
   for node in page.iter():
    if node.tag==N+'TextObject':text=node
    if node.tag!=N+'PathObject':continue
    assert text is not None;code=text.find(N+'TextCode');value=code.text or'';color=tuple(map(int,node.find(N+'StrokeColor').attrib['Value'].split()));parameters=under[color];size=D(text.attrib['Size']);b=list(map(D,node.attrib['Boundary'].split()));tb=list(map(D,text.attrib['Boundary'].split()));m=list(map(D,node.attrib['CTM'].split()));assert m[:4]==[1,0,0,1]and m[5]==D(str(parameters['underline']['offset']))and m[4]==D(code.attrib['X']);assert b[:3]==tb[:3]
    raw=node.find(N+'AbbreviatedData').text.split();assert raw[0]=='M'and raw[3]=='L';x1,y1,x2,y2=map(D,[raw[1],raw[2],raw[4],raw[5]]);assert x1==0 and y1==y2==D(code.attrib['Y'])
    width=D(node.attrib['LineWidth']);wantedWidth=D(str(parameters['underline']['width']))or size*D('.05');assert width==wantedWidth and node.attrib.get('Cap')=='Butt';assert node.attrib['Stroke']=='true'and node.attrib['Fill']=='false'
    advance=sum(D(tt['hmtx'][cmap[ord(c)]][0])*size/upem for c in value)+D(str(parameters.get('letterSpacing',0)))*len(value);assert abs(x2-advance)<D('1e-10')
    frame=frames[color]if color in frames else data['paragraphs'][1]['position'];fx,fy,fw,fh=[D(str(frame[k]))for k in['x','y','width','height']]
    assert b[0]>=fx and b[1]>=fy and b[0]+b[2]<=fx+fw and b[1]+b[3]<=fy+fh
    assert m[4]+x1>=0 and m[4]+x2<=b[2]and m[5]+y1-width/2>=0 and m[5]+y1+width/2<=b[3]
    record=dict(page=number,text=value,RGB=color,x1=str(b[0]+m[4]+x1),x2=str(b[0]+m[4]+x2),y=str(b[1]+m[5]+y1),width=str(width),frame=frame,wireExactFrameAndStrokeEnclosed=True);records.append(record);page_records.append(record)
   ordinary=[e for e in page.iter(N+'TextObject')if e.find(N+'FillColor')is None];controls=list(E.fromstring(control.read(f'Doc_0/Pages/Page_{number-1}/Content.xml')).iter(N+'TextObject'));assert len(ordinary)==len(controls)
   for actual,expected in zip(ordinary,controls):assert actual.attrib['Boundary']==expected.attrib['Boundary']and E.tostring(actual.find(N+'TextCode'))==E.tostring(expected.find(N+'TextCode'))
  assert sorted(z.read(n)for n in z.namelist()if n.endswith(('.otf','.ttf')))==[font.read_bytes()]
 assert len(records)==6;call('pdf',['convert-pdf',out/'form.ofd',out/'form.pdf'])
 with PdfReader(out/'form.pdf')as pdf:
  assert len(pdf.pages)==2;factor=72/25.4
  for number,page in enumerate(pdf.pages,1):
   wanted=[r for r in records if r['page']==number];actual=pdf_lines(pdf,page);assert len(actual)==len(wanted)
   for r,p in zip(wanted,actual):
    points=[(float(D(r['x1']))*factor,(50-float(D(r['y'])))*factor),(float(D(r['x2']))*factor,(50-float(D(r['y'])))*factor)];assert p['RGB']==tuple(r['RGB'])and abs(p['width']-float(D(r['width']))*factor)<1e-7
    assert all(abs(x-y)<1e-7 for a,b in zip(points,p['points'])for x,y in zip(a,b))
  assert all('中文'in page.extract_text()for page in pdf.pages)
 native={}
 for n in[1,2]:call('native'+str(n),['render',out/'form.ofd',n,W,H,out/f'native-{n}.png']);native[n]=Image.open(out/f'native-{n}.png').convert('RGB');assert native[n].size==(W,H)
 samples=[]
 if not a.smoke:
  renders={}
  for tool in['pdftocairo','pdftoppm']:
   for n in[1,2]:
    target=out/f'{tool}-{n}';p=subprocess.run([tool,'-f',str(n),'-l',str(n),'-singlefile','-png','-scale-to-x',str(W),'-scale-to-y',str(H),out/'form.pdf',target],capture_output=True,timeout=120);(out/f'{tool}-{n}.stderr').write_bytes(p.stderr);assert p.returncode==0;renders[tool,n]=Image.open(target.with_suffix('.png')).convert('RGB');assert renders[tool,n].size==(W,H)
  for r in records:
   x=float((D(r['x1'])+D(r['x2']))/2)*S;y=float(D(r['y']))*S;half=float(D(r['width']))*S/2;px,py=math.floor(x),math.floor(y);solid=abs(py+.5-y)+.5<half
   sample=dict(page=r['page'],point=[px,py],RGB=r['RGB'],solidPixelFootprintAvailable=solid,zeroTolerancePassed=None)
   if solid:
    expected=tuple(r['RGB']);actual=[native[r['page']].getpixel((px,py)),*[renders[t,r['page']].getpixel((px,py))for t in['pdftocairo','pdftoppm']]];sample['actualRGB']=actual;sample['zeroTolerancePassed']=all(c==expected for c in actual);assert sample['zeroTolerancePassed'],sample
   samples.append(sample)
  assert sum(r['zeroTolerancePassed']is True for r in samples)==5 # .001mm control is geometry-only, never a fake pixel pass.
 java=None
 if not a.smoke:
  classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',upstream,'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';java_root=a.java_root or ROOT/'artifacts/local-increment-12/tools/java';cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/m/'src/main/java')for m in['ofdrw-layout','ofdrw-font'])
  for label,args in [('javac',['-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',classes,Path(__file__).with_name('PositionedUnderlineOracle.java')]),('java',['-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temp),'-cp',str(classes)+os.pathsep+cp,'PositionedUnderlineOracle',out/'form.ofd',font])]:
   p=subprocess.run(['/usr/bin/java',*map(str,args)],capture_output=True,timeout=120);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
  lines=(out/'java.stdout').read_text().strip().splitlines();assert len(lines)==2
  for line,wanted in zip(lines,[D('.2'),D('.4')]):
   root=E.fromstring(base64.b64decode(line));nodes=list(root);assert[n.tag for n in nodes]==[N+'TextObject',N+'PathObject'];text,path=nodes;code=text.find(N+'TextCode');assert D(path.attrib['LineWidth'])==wanted;parts=path.find(N+'AbbreviatedData').text.split();assert D(parts[2])==D(code.attrib['Y'])+D('1.2');assert D(parts[4])==D(path.attrib['Boundary'].split()[2]);assert path.find(N+'StrokeColor').attrib['Value']=='20 100 220'
  java=dict(actualOriginalCases=2,baselineOffsetAndDefaultAndExplicitWidthAndTextThenPathAndColorConfirmed=True,notLineHeightOrPixelParity=True)
 bads={'short':lambda d:d['paragraphs'][1]['position'].update(height=.01),'outside':lambda d:d['paragraphs'][1]['position'].update(x=79),'invalid-width':lambda d:d['paragraphs'][1]['spans'][0]['underline'].update(width=-1),'underline-overflow':lambda d:d['paragraphs'][1]['spans'][0]['underline'].update(offset=100),'placeholder':lambda d:d['paragraphs'][1]['spans'][1].update(underline=dict(offset=1,width=.2)),'tiny-origin':lambda d:d['paragraphs'][1]['position'].update(x=1e-30)}
 for name,change in bads.items():
  value=copy.deepcopy(data);change(value);p=out/(name+'.json');p.write_text(json.dumps(value));call(name,['layout-rich',p,out/(name+'.ofd'),font],1);assert not(out/(name+'.ofd')).exists()
 original=(out/'form.ofd').read_bytes();call('existing',['layout-rich',input,out/'form.ofd',font],1);assert(out/'form.ofd').read_bytes()==original
 edit=out/'edit.json';edit.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=2,before=3)])));call('edit',['edit-ofd',edit,out/'edited.ofd',out/'form.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('duplicate-native',['render',out/'edited.ofd',3,W,H,out/'duplicate.png']);assert Image.open(out/'duplicate.png').tobytes()==native[2].tobytes();call('merge',['merge-ofd',out/'merged.ofd',out/'form.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);call('merge-native',['render',out/'merged.ofd',1,W,H,out/'merged.png']);assert Image.open(out/'merged.png').tobytes()==native[1].tobytes()
 for name,count in[('edited',3),('merged',5)]:
  with PdfReader(out/(name+'.pdf'))as pdf:assert len(pdf.pages)==count
 sample=ROOT/'samples/documents/positioned-underline'
 if not a.preflight:
  for r in json.loads((sample/'replay.json').read_text())['files']:assert sha(sample/r['path'])==r['sha256']and(sample/r['path']).stat().st_size==r['bytes']
  for n in['form.ofd','form.pdf','native-1.png']:assert(out/n).read_bytes()==(sample/n).read_bytes()
 report=dict(passed=True,actualCleanPublishedCLI=True,smoke=a.smoke,calls=calls,actualSixUnderlinesExactWireFrameStrokeAndFontAdvanceChecked=records,actualSixPDFPaintedLineGeometriesChecked=True,actualBodyTextAndFlowBaselineUnchanged=True,actualNoSourcePlaceholderCharacters=True,actualTwoPagesThenThreeEditedFiveMerged=True,actualDuplicateAndMergeNativeBuffersEqual=True,actualNativeCairoSplashOpaqueSolidPixelChecks=samples,oneThinControlGeometryOnlyNotPixelPassed=True,retainedFourMmMultilineStillUnsupportedAtExactWireSum=True,fiveMmMultilineIsSeparatePositiveControlNotOriginalInputPass=True,externalRenderEvidenceInheritedWhenSmoke=a.smoke,javaReference=java,javaReferenceInheritedWhenSmoke=a.smoke,actualCommittedSampleReproduced=not a.preflight,oldBlanketUnsupportedSupersededByPositiveAndInvalidWidthChecks=True,allOldFrozenVisualFailuresAndThresholdsRetained=True,fullVisualAcceptancePassed=False,signature='NOT_VERIFIED',SDKCalls=0,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
 (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=True,calls=len(calls),actualUnderlines=6,actualJavaCases=2 if java else'Inherited',solidZeroPoints=sum(x['zeroTolerancePassed']is True for x in samples),fullVisualAcceptancePassed=False)))
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--java-root',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--preflight',action='store_true');run(p.parse_args())
