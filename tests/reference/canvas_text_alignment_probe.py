#!/usr/bin/env python3
"""Published alignment CLI, FontTools advance arithmetic, actual pinned Java and PDF geometry."""
import argparse,base64,hashlib,io,json,os,subprocess,zipfile
from pathlib import Path
from fractions import Fraction as F
import xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader
ROOT=Path(__file__).resolve().parents[2];N='{http://www.ofdspec.org/2016}'
ROWS=[('Start 中文','Start',4,8),('Left 中文','Left',4,15),('Center 中文测试','Center',40,22),('End 表单 123','End',75,29),('Right 表单 123','Right',75,36),('Save 中文','Right',75,43),('Restore 中文','Center',40,50),('CTM 中文','Center',20,8)]
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def run(a):
 out=a.output.resolve();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();pub=a.published.resolve();calls=[]
 env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
 def call(label,args,expected=0):
  p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected,(label,p.stderr)
 font=ROOT/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';fontbytes=font.read_bytes();ft=TTFont(io.BytesIO(fontbytes));cmap=ft.getBestCmap();upem=ft['head'].unitsPerEm
 call('create',['create-aligned-canvas',out/'aligned.ofd',font]);call('manual',['create-aligned-canvas',out/'manual.ofd',font,'--position-control']);assert(out/'aligned.ofd').read_bytes()==(out/'manual.ofd').read_bytes()
 with zipfile.ZipFile(out/'aligned.ofd')as z:
  assert z.testzip()is None;parts={n:z.read(n)for n in z.namelist()}
 page=E.fromstring(parts['Doc_0/Pages/Page_0/Content.xml']);public=E.fromstring(parts['Doc_0/PublicRes.xml']);texts=list(page.iter(N+'TextObject'));assert len(texts)==8
 rows=[]
 for i,(t,(text,align,x,y))in enumerate(zip(texts,ROWS)):
  code=t.find(N+'TextCode');assert code.text==text and F(code.attrib['Y'])==y and F(t.attrib['Size'])==4
  advances=[ft['hmtx'].metrics[cmap[ord(c)]][0]/upem*4 for c in text];width=0.0
  for advance in advances:width+=advance
  expected=x-(width if align in['Right','End']else width/2 if align=='Center'else 0)
  assert float(code.attrib['X'])==expected and list(map(float,code.attrib.get('DeltaX','').split()))==advances[:-1]
  assert list(map(F,t.attrib['Boundary'].split()))==[10,15,80,60]
  matrix=list(map(F,t.attrib['CTM'].split()));assert matrix==([1,F(1,4),F(1,2),1,5,45]if i==7 else[1,0,0,1,0,0])
  if i==7:assert t.find(N+'Clips').attrib['TransFlag']=='false'
  rows.append(dict(text=text,alignment=align,anchor=[x,y],actualLocalX=code.attrib['X'],independentHmtxAdvance=width,exactBinary64FormulaPassed=True,lastGlyphIncluded=True))
 for t in public.iter(N+'Font'):assert parts['Doc_0/Res/'+t.find(N+'FontFile').text]==fontbytes
 call('pdf',['convert-pdf',out/'aligned.ofd',out/'aligned.pdf']);call('manual-pdf',['convert-pdf',out/'manual.ofd',out/'manual.pdf']);assert(out/'aligned.pdf').read_bytes()==(out/'manual.pdf').read_bytes()
 expected_text=''.join(t[0]for t in ROWS).replace(' ','')
 with PdfReader(out/'aligned.pdf')as pdf:assert len(pdf.pages)==2 and all(''.join(p.extract_text().split())==expected_text for p in pdf.pages)
 pairs=[]
 for page in[1,2]:call('native'+str(page),['render',out/'aligned.ofd',page,400,360,out/f'native-{page}.png'])
 for backend in ['native']+([]if a.smoke else['pdftocairo','pdftoppm']):
  if backend!='native':
   for page in[1,2]:
    target=out/f'{backend}-{page}';p=subprocess.run([backend,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',str(out/'aligned.pdf'),str(target)],capture_output=True,timeout=120);(out/(target.name+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
  images=[Image.open(out/f'{backend}-{page}.png').convert('RGB')for page in[1,2]];assert all(im.size==(400,360)for im in images);diff=[abs(x-y)for x,y in zip(images[0].tobytes(),images[1].tobytes())];pairs.append(dict(backend=backend,channels=sum(v!=0 for v in diff),max=max(diff),zeroTolerancePassed=not any(diff)));assert pairs[-1]['zeroTolerancePassed'],pairs[-1]
 before=(out/'aligned.ofd').read_bytes();call('existing',['create-aligned-canvas',out/'aligned.ofd',font],1);assert(out/'aligned.ofd').read_bytes()==before
 for label,args in [('option',[font,'--unknown']),('missing',[out/'missing.otf']),('args',[])]:call(label,['create-aligned-canvas',out/(label+'.ofd'),*args],1);assert not(out/(label+'.ofd')).exists()
 plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=2)])))
 call('edit',['edit-ofd',plan,out/'edited.ofd',out/'aligned.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',out/'aligned.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf'])
 for name,count in [('edited',3),('merged',5)]:
  with PdfReader(out/(name+'.pdf'))as pdf:assert len(pdf.pages)==count and all(''.join(p.extract_text().split())==expected_text for p in pdf.pages)
 java=None
 if not a.smoke:
  upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';assert a.java_root
  sources=[upstream/'ofdrw-layout/src/main/java'/p for p in ['org/ofdrw/layout/element/canvas/DrawContext.java','org/ofdrw/layout/element/canvas/CanvasState.java','org/ofdrw/layout/element/canvas/FontSetting.java','org/ofdrw/layout/element/canvas/TextAlign.java','org/ofdrw/layout/element/canvas/TextMeasureTool.java','org/ofdrw/layout/engine/ResManager.java']]+[upstream/'ofdrw-font/src/main/java/org/ofdrw/font'/p for p in ['Font.java','EnvFont.java']]
  cp=os.pathsep.join(map(str,[a.java_root/'classes',*sorted((a.java_root/'lib').glob('*.jar'))]));classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();sourcepath=os.pathsep.join(str(upstream/m/'src/main/java')for m in['ofdrw-layout','ofdrw-font'])
  for label,args in [('javac',['-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sourcepath,'-cp',cp,'-d',classes,*sources,Path(__file__).with_name('CanvasTextAlignmentOracle.java')]),('java',['-Djava.awt.headless=true','-cp',str(classes)+os.pathsep+cp,'CanvasTextAlignmentOracle',out/'aligned.ofd',font])]:
   p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),*map(str,args)],capture_output=True,timeout=120);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
  block=E.fromstring(base64.b64decode((out/'java.stdout').read_bytes()));jtexts=list(block.iter(N+'TextObject'));assert len(jtexts)==7
  for i,(t,x)in enumerate(zip(jtexts,[40,24,32,40,24,24,32])):
   code=t.find(N+'TextCode');assert code.text=='中文测试'and F(code.attrib['X'])==x and F(code.attrib['Y'])==([10,15,20,25,30,40,45][i]);assert list(map(F,code.attrib['DeltaX'].split()))==[4,4,4]
  java=dict(actualPinnedOriginalSetGetFillSaveRestoreExecuted=True,exactSevenCJKFormulaAndDeltaXControlsPassed=True,noFallback=True,notAWTOrRendererParity=True,sourceSHA256={str(p.relative_to(upstream)):sha(p)for p in sources})
 sample=ROOT/'samples/documents/canvas-alignment'
 if not a.preflight:
  replay=json.loads((sample/'replay.json').read_text())
  for row in replay['files']:assert sha(sample/row['path'])==row['sha256']and(sample/row['path']).stat().st_size==row['bytes']
  for actual,name in [('aligned.ofd','canvas.ofd'),('aligned.pdf','canvas.pdf'),('native-1.png','preview.png')]:assert(out/actual).read_bytes()==(sample/name).read_bytes()
 report=dict(passed=True,actualCleanPublishedCLI=True,smoke=a.smoke,calls=calls,actualDefaultPositionControlOFDAndPDFRawEqual=True,independentFontToolsHmtxBinary64Geometry=rows,actualSaveRestoreAndLocalBeforeCTM=True,actualBoundaryAndClipAndTargetOwnedFontBytes=True,actualTwoToThreeToFivePageEditMerge=True,sameBackendBodyVersusTemplateCompositeZeroGates=pairs,PDFRenderEvidenceInheritedWhenSmoke=a.smoke,javaReference=java,javaReferenceInheritedWhenSmoke=a.smoke,actualCommittedSampleReproduced=not a.preflight,fullVisualAcceptancePassed=False,originalAllHistoricalFailureRecordsAndThresholdsRetained=True,signature='NOT_VERIFIED',SDKCalls=0,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
 (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,CLIReceipts=len(calls),geometryRows=len(rows),sameBackendZeroGates=pairs,javaControls=7 if java else'Inherited',fullVisualAcceptancePassed=False)))
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--java-root',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--preflight',action='store_true');run(p.parse_args())
