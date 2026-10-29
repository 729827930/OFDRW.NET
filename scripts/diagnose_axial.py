#!/usr/bin/env python3
"""Independent raw classic PDF axial interpolation and affine-equivalence control."""
from pathlib import Path
from fractions import Fraction as F
import subprocess,hashlib,json,sys,shutil
from PIL import Image,ImageChops
from pypdf import PdfReader
import argparse
p=argparse.ArgumentParser();p.add_argument('--work-dir',type=Path,required=True);a=p.parse_args();out=a.work_dir.resolve();out.mkdir(parents=True,exist_ok=False)
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest();number=lambda x:format(float(x),'.17g')
C0=(20,160,80);C1=(220,40,200);scale=F(72,1)/F(254,10);widthmm=40;heightmm=20
pdfs={}
for mode in ['local','world']:
 content=f'q {number(scale)} 0 0 {number(-scale)} 0 {number(heightmm*scale)} cm\n'+('1 0 0 1 5 5 cm\n'if mode=='local'else'')+'/Ax1 sh\nQ\n';coords='5 0 15 0'if mode=='local'else'10 5 20 5';data=content.encode()
 objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Count 1 /Kids [3 0 R] >>',f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {number(widthmm*scale)} {number(heightmm*scale)}] /Resources << /Shading << /Ax1 5 0 R >> >> /Contents 4 0 R >>'.encode(),f'<< /Length {len(data)} >>\nstream\n'.encode()+data+b'endstream',f'<< /ShadingType 2 /ColorSpace /DeviceRGB /Coords [{coords}] /Domain [0 1] /Function 6 0 R /Extend [true true] >>'.encode(),f'<< /FunctionType 2 /Domain [0 1] /C0 [{" ".join(number(F(c,255))for c in C0)}] /C1 [{" ".join(number(F(c,255))for c in C1)}] /N 1 >>'.encode()]
 raw=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');offsets=[]
 for k,v in enumerate(objects,1):offsets.append(len(raw));raw.extend(f'{k} 0 obj\n'.encode()+v+b'\nendobj\n')
 start=len(raw);raw.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode());raw.extend(''.join(f'{v:010d} 00000 n \n'for v in offsets).encode());raw.extend(f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode());path=out/f'raw-{mode}.pdf';path.write_bytes(raw);pdfs[mode]=path
 reader=PdfReader(path,strict=True);sh=reader.pages[0]['/Resources']['/Shading']['/Ax1'];assert sh['/ShadingType']==2 and sh['/Function']['/FunctionType']==2 and sh['/Function']['/N']==1
mainSplash=Path(shutil.which('pdftoppm'));tools=[('cairo',Path('/usr/bin/pdftocairo')),('splash-system',Path('/usr/bin/pdftoppm'))]
if mainSplash.resolve()!=Path('/usr/bin/pdftoppm').resolve():tools.append(('splash-path',mainSplash))
versions=[];commands=[];gates=[];equivalence=[]
for label,exe in tools:
 version=subprocess.run([str(exe),'-v'],capture_output=True,text=True);versions.append({'name':label,'path':str(exe),'sha256':sha(exe),'exitCode':version.returncode,'stdout':version.stdout.strip(),'stderr':version.stderr.strip()})
 for w,h in [(160,80),(156,78)]:
  for mode,pdf in pdfs.items():
   stem=out/f'{label}-{mode}-{w}';cmd=[str(exe),'-png','-singlefile','-scale-to-x',str(w),'-scale-to-y',str(h),str(pdf),str(stem)];proc=subprocess.run(cmd,capture_output=True,text=True);commands.append({'command':cmd,'exitCode':proc.returncode,'stderr':proc.stderr});assert proc.returncode==0,(cmd,proc.stderr)
   im=Image.open(stem.with_suffix('.png')).convert('RGB');aw,ah=im.size;reference=[];diffs=[]
   for x in range(aw):
    t=max(F(0),min(F(1),(F(2*x+1,2)*40/aw-10)/10));rgb=[]
    for a,b in zip(C0,C1):
     value=F(a)+(b-a)*t;rgb.append((value.numerator*2+value.denominator)//(value.denominator*2))
    actual=im.getpixel((x,ah//2));error=max(abs(v-e)for v,e in zip(actual,rgb));reference.append({'x':x,'worldX':str(F(2*x+1,2)*40/aw),'expected':rgb,'actual':actual,'maxChannelError':error})
    if error:diffs.append(reference[-1])
   maximum=max(v['maxChannelError']for v in reference);gates.append({'tool':label,'representation':mode,'requestedDimensions':[w,h],'actualDimensions':[aw,ah],'requestedDimensionsMatched':im.size==(w,h),'row':ah//2,'maxChannelError':maximum,'tolerance':0,'passed':maximum==0,'failedPixelCount':len(diffs),'firstDifferences':diffs[:12],'allRowValues':reference,'pngSHA256':sha(stem.with_suffix('.png'))})
  a=Image.open(out/f'{label}-local-{w}.png').convert('RGB');b=Image.open(out/f'{label}-world-{w}.png').convert('RGB');delta=ImageChops.difference(a,b);equivalence.append({'tool':label,'width':w,'byteExactLocalVsWorld':delta.getbbox()is None,'maxChannelDifference':max(v[1]for v in delta.getextrema())})
report={'diagnosticCompleted':True,'passed':all(v['passed']for v in gates),'noOFDNoFontNoClipGroupNoSoftMaskNoTransparencyGroup':True,'requiredPDFShadingResourceOnly':True,'pdfVersion':'1.7','pdfStructure':'Independent classicxref6objects,Type2shading+Type2functionN1,DeviceRGB,Extendtrue/true,implicitpageclip only','sourceAxis':'ObjectBoundarytranslation(5,5),localaxis(5,0)..(15,0); equivalentworldaxis(10,5)..(20,5)','colourEndpoints':[C0,C1],'sourcePhysicalPageMM':[40,20],'reference':'Exact Fraction pixel-centre projection in physical40mm width,continuousRGB interpolation,finalhalf-up; no coordinate compensation or changedtolerance','twoResolutionsSameInput':'160x80 yields half-way channel ties;156x78 supplies different off-tie phases without modifyingPDF/sourcegeometry','tools':versions,'commands':commands,'gates':gates,'localWorldEquivalence':equivalence,'pdfs':[{'path':p.name,'sha256':sha(p)}for p in pdfs.values()],'notProofOfBackendInternalAlgorithmOrProductFix':True,'fullLibraryVisualAcceptancePassed':False};(out/'raw-axial.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps({'diagnosticCompleted':True,'passed':report['passed'],'gates':[{k:g[k]for k in ['tool','representation','actualDimensions','maxChannelError','failedPixelCount','passed']}for g in gates],'equivalence':equivalence}));raise SystemExit(0 if report['passed']else 1)
