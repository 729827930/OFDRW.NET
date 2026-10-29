#!/usr/bin/env python3
"""Independent raw-PDF no-OFD controls. This reports strict failures, never compensates colours."""
import argparse,json,pathlib,subprocess
from fractions import Fraction as F
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False)
cases=[('product',(20,160,80),F(200*128,65025),1),('low65',(0,0,0),F(1,255),65),('twice',(20,160,80),F(128,255),2),('old-ca100',(20,160,80),F(100,255),1)]
def exact(rgb,alpha,count):
 values=list(map(F,[255,255,255]))
 for _ in range(count):values=[v*alpha+old*(1-alpha)for v,old in zip(rgb,values)]
 return tuple((2*v.numerator+v.denominator)//(2*v.denominator)for v in values)
def pdf(path,rgb,alpha,count):
 stream=((' '.join(format(v/255,'.17f')for v in rgb)+' rg\n/GS gs\n')+('0 0 20 20 re f\n'*count)).encode();objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 20 20] /Resources << /ExtGState << /GS 5 0 R >> >> /Contents 4 0 R >>',b'<< /Length '+str(len(stream)).encode()+b' >>\nstream\n'+stream+b'endstream',('<< /Type /ExtGState /ca '+format(float(alpha),'.17f')+' /CA 1 /BM /Normal >>').encode()];out=bytearray(b'%PDF-1.7\n');offsets=[]
 for i,obj in enumerate(objects,1):offsets.append(len(out));out+=f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
 offset=len(out);out+=f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode()
 for x in offsets:out+=f'{x:010d} 00000 n \n'.encode()
 out+=f'trailer\n<< /Size 6 /Root 1 0 R >>\nstartxref\n{offset}\n%%EOF\n'.encode();path.write_bytes(out)
rows=[]
for name,rgb,alpha,count in cases:
 for kind in ['raw','opaque-exact']:
  wanted=exact(rgb,alpha,count);source=w/(name+'-'+kind+'.pdf');pdf(source,rgb if kind=='raw'else wanted,alpha if kind=='raw'else F(1),count if kind=='raw'else 1)
  for backend,command in [('pdftocairo','pdftocairo'),('pdftoppm','pdftoppm'),('system-pdftoppm','/usr/bin/pdftoppm')]:
   target=w/(source.stem+'-'+backend);cmd=[command,'-png','-singlefile','-scale-to-x','80','-scale-to-y','80',str(source),str(target)];r=subprocess.run(cmd,capture_output=True,text=True);assert r.returncode==0,(cmd,r.stderr);actual=Image.open(target.with_suffix('.png')).convert('RGB').getpixel((40,40));err=max(abs(v-t)for v,t in zip(actual,wanted));rows.append({'case':name,'kind':kind,'backend':backend,'executable':command,'alphaFraction':str(alpha),'repeatCount':count,'expectedRGB':wanted,'actualRGB':actual,'tolerance':0,'maxChannelError':err,'passed':err==0})
versions={name:subprocess.run([exe,'-v'],capture_output=True,text=True).stderr.strip()for name,exe in [('pdftocairo','pdftocairo'),('pdftoppm','pdftoppm'),('system-pdftoppm','/usr/bin/pdftoppm')]}
report={'tools':versions,'diagnosticCompleted':True,'passed':all(x['passed']for x in rows),'noOFDNoFontNoClipNoImageNoGroup':True,'rawPDFAssemblyIndependentOfProduct':True,'exactFractionReference':True,'noOriginalReferenceChanged':True,'notProofOfInternalBackendAlgorithmOrGeneralOFDParity':True,'rows':rows};(w/'diagnosis.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report));raise SystemExit(0 if report['passed']else 1)
