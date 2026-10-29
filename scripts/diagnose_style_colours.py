#!/usr/bin/env python3
"""Independent classic PDF controls, SPDX-License-Identifier: MIT. No reference pixel or threshold adjustment."""
from pathlib import Path
import json,subprocess,hashlib
from fractions import Fraction as F
import argparse
from PIL import Image
from pypdf import PdfReader
parser=argparse.ArgumentParser(description='Diagnose the retained exact-colour gate; exit1 preserves a failed zero-tolerance result.')
parser.add_argument('--source-pdf',type=Path,required=True);parser.add_argument('--work-dir',type=Path,required=True);args=parser.parse_args();out=args.work_dir.resolve();out.mkdir(parents=True,exist_ok=False);N=lambda n:format(float(n),'.17g')
# Classic independent one-page PDF, no OFD, font, palette, container or soft mask.
content=('1 1 1 rg 0 0 300 100 re f\nq /GS0 gs '+' '.join(N(F(v,255))for v in[20,160,80])+' rg 0 0 100 100 re f Q\nq '+' '.join(N(F(v,255))for v in[163,218,186])+' rg 100 0 100 100 re f Q\nq /GS1 gs 0 0 1 rg 200 0 100 100 re f Q\n').encode()
objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Kids [3 0 R] /Count 1 >>',b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 300 100] /Resources << /ExtGState << /GS0 5 0 R /GS1 6 0 R >> >> /Contents 4 0 R >>',b'<< /Length '+str(len(content)).encode()+b' >>\nstream\n'+content+b'endstream',('<< /Type /ExtGState /ca '+N(F(100,255))+' /CA 1 >>').encode(),('<< /Type /ExtGState /ca '+N(F(128,255))+' /CA 1 >>').encode()]
data=bytearray(b'%PDF-1.7\n');offsets=[0]
for i,obj in enumerate(objects,1):offsets.append(len(data));data.extend(f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n')
xref=len(data);data.extend(f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode())
for offset in offsets[1:]:data.extend(f'{offset:010d} 00000 n \n'.encode())
data.extend(f'trailer\n<< /Root 1 0 R /Size {len(objects)+1} >>\nstartxref\n{xref}\n%%EOF\n'.encode());pdf=out/'ordinary-alpha.pdf';pdf.write_bytes(data);reader=PdfReader(pdf,strict=True);assert len(reader.pages)==1
expected=[(163,218,186),(163,218,186),(127,127,255)];rows=[];calls=[]
for backend in['pdftocairo','pdftoppm']:
 command=list(map(str,[backend,'-png','-singlefile','-scale-to-x',300,'-scale-to-y',100,pdf,out/backend]));p=subprocess.run(command,capture_output=True,text=True);assert p.returncode==0,p.stderr;calls.append({'command':command,'exitCode':0});im=Image.open(out/(backend+'.png')).convert('RGB')
 for panel in range(3):
  actual=im.getpixel((50+100*panel,50));error=max(abs(a-b)for a,b in zip(actual,expected[panel]));rows.append({'backend':backend,'panel':panel,'expectedRGB':expected[panel],'actualRGB':actual,'maxChannelError':error,'tolerance':0,'passed':error==0})
gate=all(r['passed']for r in rows)
source=PdfReader(args.source_pdf,strict=True);states=source.pages[0]['/Resources']['/ExtGState'];actualAlpha=[float(v.get_object().get('/ca',-1))for v in states.values()if'/ca'in v.get_object()];assert any(abs(a-100/255)<1e-15 for a in actualAlpha)
result={'diagnosticCompleted':True,'originalExactGatePassed':gate,'originalTolerance':0,'rawPdfHasNoOfdFontPaletteGroupOrSMask':True,'sourcePdfCa100MatchesExistingQuantizedPolicy':True,'sourceUnroundedOpacityProduct':'25600/65025','unroundedProductNearestRGB':[162,218,186],'unroundedProductNotUsedToRetargetOriginalGate':True,'rgbaIntegerReference':[20,160,80,100],'expectedWhiteOverRGB':[163,218,186],'rawCairoReproducesSameOneChannelDifference':rows[0]['maxChannelError']==1,'opaquePrecompositedControlExact':rows[1]['passed']and rows[4]['passed'],'rawSplashAlsoReproducesOneChannelDifference':rows[3]['maxChannelError']==1,'interpretation':'The same strict-zero centre difference occurs without product/OFD/resource/style/soft-mask code. This isolates stored-ca100 backend output, not the correctness of early 8-bit opacity quantization or normative OFD alpha parity; the exact input product is25600/65025. Internal quantization algorithms are not proven. No source/color/alpha/coordinate/reference adjustment is accepted.','rows':rows,'calls':calls,'pdfSHA256':hashlib.sha256(data).hexdigest(),'fullLibraryVisualAcceptancePassed':False};(out/'diagnosis.json').write_text(json.dumps(result,indent=2)+'\n');print(json.dumps(result))

raise SystemExit(0 if gate else 1)
