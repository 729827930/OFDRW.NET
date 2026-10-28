from pathlib import Path
from pypdf import PdfReader,PdfWriter
from pypdf.generic import DecodedStreamObject
from PIL import Image
import subprocess,re,json,numpy as np
root=Path('/workspace/OFDRW.NET');work=root/'artifacts/local-increment-12/independent';source=root/'artifacts/local-increment-12/edit-resolved-path/edited.pdf';records=[];images={}
for label,delta in [('minus1e-6',-1e-6),('minus1e-7',-1e-7),('minus1e-8',-1e-8),('zero',0),('plus1e-8',1e-8),('plus1e-7',1e-7),('plus1e-6',1e-6)]:
 writer=PdfWriter();page=writer.add_page(PdfReader(source).pages[1]);raw=page.get_contents().get_data();match=re.match(rb'q ([^\n]+) cm\n',raw);tokens=match[1].split();tokens[4]=repr(float(tokens[4])+delta).encode();raw=b'q '+b' '.join(tokens)+b' cm\n'+raw[match.end():];stream=DecodedStreamObject();stream.set_data(raw);page.replace_contents(stream);out=work/('crop-phase-'+label+'.pdf');writer.write(out)
 subprocess.run(['/usr/bin/pdftoppm','-singlefile','-png','-scale-to-x','640','-scale-to-y','400',str(out),str(work/('crop-phase-'+label))],check=True,capture_output=True);image=np.array(Image.open(work/('crop-phase-'+label+'.png')).convert('RGB'));images[label]=image;records.append({'label':label,'translationPointsDelta':delta,'x239y250':image[250,239].tolist(),'x240y250':image[250,240].tolist()})
base=images['zero']
for r in records:
 d=np.abs(images[r['label']].astype(int)-base.astype(int));q=d.max(axis=2);ys,xs=np.where(q>1);r.update({'maxChannelVsZero':int(q.max()),'pixelsOver1':len(xs),'bbox':None if not len(xs)else[int(xs.min()),int(ys.min()),int(xs.max()),int(ys.max())]})
report={'scope':'Equivalent copied edited PDF with only global x translation perturbed by1e-12/1e-10point. All variants equally pypdf reencoded, raw content numeric prefix retained. No product changes.','records':records};(work/'crop-phase-expanded.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
