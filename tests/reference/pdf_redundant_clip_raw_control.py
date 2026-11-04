#!/usr/bin/env python3
"""Handwritten rectangle PDF control; exact Fraction geometry, no OFD/SDK/fonts."""
from pathlib import Path
from fractions import Fraction as F
import argparse,hashlib,json,subprocess
from PIL import Image
class PDF:
    def __init__(self):self.objects=[b'',b'']
    def add(self,b):self.objects.append(b.encode());return len(self.objects)
    def stream(self,d,s):return self.add('<< '+d+' /Length '+str(len(s.encode()))+' >>\nstream\n'+s+'endstream')
    def finish(self):
        data=bytearray(b'%PDF-1.7\n');offsets=[]
        for i,obj in enumerate(self.objects,1):offsets.append(len(data));data+=f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
        start=len(data);n=len(offsets)+1;data+=f'xref\n0 {n}\n0000000000 65535 f \n'.encode()+b''.join(f'{v:010} 00000 n \n'.encode()for v in offsets)+f'trailer\n<< /Size {n} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode();return bytes(data)

def run(out):
    out.mkdir(mode=0o700);metrics=[];negative=[]
    for name,rect,covered in [('equal',(15,10,60,80),True),('inside',(20,20,50,60),True),('partial',(10,5,70,90),False)]:
        for omit in [False,True]:
            p=PDF();mask=p.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 90 100] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << >>','1 g 15 10 60 80 re f\n');state=p.add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {mask} 0 R >> >>');pages=[]
            body='0.9411764705882353 0.9568627450980393 0.9803921568627451 rg '+' '.join(map(str,rect))+' re f\n'
            for page in[1,2]:
                clip='15 10 60 80'if page==1 else'0 0 90 100'
                data='q 2.834645669291339 0 0 -2.834645669291339 0 283.46456692913387 cm\nq '+clip+' re W n\n'+('/Mask gs\n'if page==2 and not omit else'')+body+'Q Q\n'
                content=p.stream('',data);pages.append(p.add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 255.1181102362205 283.46456692913387] /Resources << /ExtGState << /Mask {state} 0 R >> >> /Contents {content} 0 R >>'))
            p.objects[0]=b'<< /Type /Catalog /Pages 2 0 R >>';p.objects[1]=f'<< /Type /Pages /Count 2 /Kids [{" ".join(str(i)+" 0 R"for i in pages)}] >>'.encode();version=name+('-omitted'if omit else'-masked');pdf=out/(version+'.pdf');pdf.write_bytes(p.finish())
            for tool in['pdftocairo','pdftoppm']:
                images=[]
                for page in[1,2]:
                    dst=out/f'{version}-{tool}-{page}';r=subprocess.run([tool,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',pdf,dst],capture_output=True,timeout=120);(out/(dst.name+'.stderr')).write_bytes(r.stderr);assert r.returncode==0
                    with Image.open(str(dst)+'.png')as im:assert im.size==(400,360);images.append(im.convert('RGB'))
                ds=[abs(a-b)for a,b in zip(images[0].tobytes(),images[1].tobytes())];row=dict(case=name,omitMask=omit,provedContained=covered,backend=tool,channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds));metrics.append(row)
                if covered and omit:assert row['zeroTolerancePassed'],row
                if name=='partial'and omit:assert not row['zeroTolerancePassed'];negative.append(dict(backend=tool,unprovedOmissionChangesVisibleOutput=True,outsideClipOriginal=list(images[0].getpixel((50,100))),outsideClipOmitted=list(images[1].getpixel((50,100)))))
    q=lambda c:[int(F(x)*c+255*(1-c)+F(1,2))for x in[240,244,250]]
    report=dict(noManagedSDKOrOFDOrFonts=True,exactDeviceGeometry={'left':str(F(15*400,90)),'right':str(F(75*400,90))},singleCoverageRGB=q(F(1,3)),doubleCoverageRGB=q(F(1,9)),metrics=metrics,nonContainedNegativeControls=negative,geometryIdempotenceNotSoftMaskPixelEquivalence=True,originalZeroThresholdRetained=True,uniqueBackendInternalCauseProven=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(metrics))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--output',type=Path,required=True);run(p.parse_args().output.resolve())
