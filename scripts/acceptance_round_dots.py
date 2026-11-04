#!/usr/bin/env python3
"""Round [0,gap] dots: Fraction core/exterior samples and original Java stroke.
These deliberately selected interior/exterior pixels are not full AA edge gates.
"""
import argparse,bisect,hashlib,json,os,subprocess,zipfile
from pathlib import Path
from fractions import Fraction as F
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for key in['published','old-published','java-classes','output']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,calls=[],coreChecks=[],pixelTolerance=0,AAEdgesExcludedFromNewCoreGate=True,fullLibraryVisualAcceptancePassed=False,oldVisualGatesInherited=True)
def run(*args,old=False,external=False,exit=0):
 cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)];s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s.stdout
def pixels(name):return Image.open(out/name).convert('RGB')
def pdftext(name):return[''.join((p.extract_text()or'').split())for p in PdfReader(out/name,strict=True).pages]
try:
 source=out/'dots.ofd';run('create-round-dots',source,font);run('inspect',source);run('convert-pdf',source,out/'dots.pdf');run('export-svg',source,1,4,out/'dots.svg')
 for page in[1,2]:run('render',source,page,400,320,out/('native'+str(page)+'.png'))
 run('render',source,1,400,320,out/'old-native.png',old=True,exit=1);assert not(out/'old-native.png').exists()
 run('convert-pdf',source,out/'old.pdf',old=True);assert(out/'old.pdf').read_bytes()==(out/'dots.pdf').read_bytes();run('export-svg',source,1,4,out/'old.svg',old=True);assert(out/'old.svg').read_bytes()==(out/'dots.svg').read_bytes()
 for tool in['pdftocairo','pdftoppm']:run('/usr/bin/'+tool,'-f',1,'-singlefile','-scale-to-x',400,'-scale-to-y',320,'-png',out/'dots.pdf',out/tool,external=True)
 native=pixels('native1.png');assert native.size==(400,320);backends={'native':native,'Cairo':pixels('pdftocairo.png'),'Splash':pixels('pdftoppm.png')}
 # Each case: row, gap, normalized phase, radius, color, object alpha.
 for index,(y,gap,phase,radius,color,alpha)in enumerate([(20,8,0,1,(0,0,0),255),(35,8,2,1,(20,100,180),255),(50,8,6,1,(140,50,100),255),(65,3,0,2,(0,0,0),128)]):
  offset=0 if phase==0 else gap-phase;centers=list(range(10+offset,90,gap));rad=F(radius);xs={}
  for x in range(20,380):
   distances=[]
   for s in range(8):
    value=F(16*x+2*s+1,64);at=bisect.bisect_left(centers,value);near=centers[max(0,at-1):min(len(centers),at+1)];distances.append(min((value-c)**2 for c in near))
   xs[x]=(min(distances),max(distances))
  points=[];expected=[];locations=[]
  for py in range((y-radius-2)*4,(y+radius+2)*4):
   dy=[(F(16*py+2*s+1,64)-y)**2 for s in range(8)]
   for px,(low,high)in xs.items():
    core=high+max(dy)<F(16,25)*rad*rad;outside=low+min(dy)>rad*rad
    if not(core or outside):continue
    points.append(f'{float(F(2*px+1,8)):.17g}\t{float(F(2*py+1,8)):.17g}\n');expected.append('1'if core else'0');locations.append((px,py,core))
  queries=out/f'queries-{index}.tsv';queries.write_text(''.join(points));actual=run('/usr/bin/java','-Djava.awt.headless=true','-cp',a.java_classes.resolve(),'RoundDotOracle',y,2*radius,gap,phase,queries,external=True).strip();assert actual==''.join(expected)
  counts={name:0 for name in backends};gates={name:dict(passed=True,differingChannels=0,maxDifference=0,firstMismatch=None,tolerance=0)for name in backends};corecount=sum(c for _,_,c in locations);assert corecount>0
  for name,image in backends.items():
   for x,yy,core in locations:
    target=tuple((c*alpha+255*(255-alpha)+127)//255 for c in color)if core else(255,255,255);actual=image.getpixel((x,yy));delta=[abs(a-b)for a,b in zip(actual,target)];counts[name]+=1
    if actual!=target:
     gate=gates[name];gate['passed']=False;gate['differingChannels']+=sum(v!=0 for v in delta);gate['maxDifference']=max(gate['maxDifference'],max(delta))
     if gate['firstMismatch']is None:gate['firstMismatch']=dict(x=x,y=yy,actual=actual,expected=target,region='core'if core else'exterior')
  assert gates['native']['passed'],gates['native']
  r['coreChecks'].append(dict(row=y,centers=centers,normalizedPhase=phase,corePixels=corecount,exteriorPixels=len(locations)-corecount,checkedPerBackend=counts,gates=gates,javaContainsQueries=len(expected)))
 assert pdftext('dots.pdf')==['中文表单','中文测试A'];page=PdfReader(out/'dots.pdf',strict=True).pages[0];dashes=[([float(v)for v in args[0]],float(args[1]))for args,op in page.get_contents().operations if op==b'd'];assert dashes==[([0,8],0),([0,8],2),([0,8],6),([0,3],0)]
 svg=E.parse(out/'dots.svg');paths=[e for e in svg.getroot().iter()if e.attrib.get('stroke-dasharray')];assert[(e.attrib['stroke-dasharray'],e.attrib['stroke-dashoffset'],e.attrib['stroke-linecap'])for e in paths]==[('0 8','0','round'),('0 8','2','round'),('0 8','6','round'),('0 3','0','round')]
 # Whole existing positive-dash/solid sample output remains byte-identical.
 legacy=root/'samples/documents/canvas-pen/canvas.ofd'
 for old in[False,True]:run('render',legacy,1,400,320,out/('legacy-old.png'if old else'legacy-new.png'),old=old)
 assert(out/'legacy-old.png').read_bytes()==(out/'legacy-new.png').read_bytes()
 plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=3,degrees=90)])));run('edit-ofd',plan,out/'edited.ofd',source);run('convert-pdf',out/'edited.ofd',out/'edited.pdf');run('render',out/'edited.ofd',3,320,400,out/'edited.png');run('merge-ofd',out/'merged.ofd',source,out/'edited.ofd');run('convert-pdf',out/'merged.ofd',out/'merged.pdf');run('render',out/'merged.ofd',1,400,320,out/'merged.png');assert(out/'merged.png').read_bytes()==(out/'native1.png').read_bytes();assert pdftext('edited.pdf')==['中文表单','中文表单','中文测试A'];assert pdftext('merged.pdf')==['中文表单','中文测试A','中文表单','中文表单','中文测试A']
 with zipfile.ZipFile(source)as z:raw={n:z.read(n)for n in z.namelist()}
 for name,mode in [('square','cap'),('mixed','pattern'),('dense','budget')]:
  data=dict(raw);page=E.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);path=next(page.iter(q+'PathObject'));path.set('Cap','Square')if mode=='cap'else path.set('DashPattern','0 3 1 2')if mode=='pattern'else path.set('DashPattern','0 0.00001');data['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page,encoding='utf-8');bad=out/(name+'.ofd')
  with zipfile.ZipFile(bad,'x',zipfile.ZIP_DEFLATED)as z:
   for n,b in data.items():z.writestr(n,b)
  target=out/(name+'.png');run('render',bad,1,400,320,target,exit=1);assert not target.exists()
 sentinel=out/'exists.ofd';sentinel.write_bytes(b'keep');run('create-round-dots',sentinel,font,exit=1);assert sentinel.read_bytes()==b'keep'
 visual=all(g['passed']for row in r['coreChecks']for g in row['gates'].values());r.update(passed=visual,functionalPassed=True,visualSubsetPassed=visual,sourcePages=2,editedPages=3,mergedPages=5,PDFAndSVGRawBytesUnchanged=True,legacyPositiveDashNativeRawPNGUnchanged=True,sourceUnicodePreserved=True,negativePhaseUsesManagedModuloNotRawJavaParity=True,signatureStatus='NOT_VERIFIED',noFullRestoreOrBundle=True,WindowsTested=False,macOSTested=False,GUIValidated=False)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['calls','coreChecks']},ensure_ascii=False))

raise SystemExit(0 if r['passed']else 1)
