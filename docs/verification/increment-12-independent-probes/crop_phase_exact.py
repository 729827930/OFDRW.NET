from pathlib import Path
from pypdf import PdfReader
import re,subprocess,json,numpy as np
from PIL import Image
root=Path('/workspace/OFDRW.NET');work=root/'artifacts/local-increment-12/independent';source=root/'artifacts/local-increment-12/edit-resolved-path/edited.pdf';original=source.read_bytes();reader=PdfReader(source);content=reader.pages[1].raw_get('/Contents').idnum;raw=reader.pages[1].get_contents().get_data();objects={};offsets=sorted((off,n)for n,off in reader.xref[0].items()if n);xref=original.index(b'xref\n');rootid=reader.trailer.raw_get('/Root').idnum;infoid=reader.trailer.raw_get('/Info').idnum
for i,(off,n)in enumerate(offsets):
 end=offsets[i+1][0]if i+1<len(offsets)else xref;part=original[off:end];body=part.split(b'obj\n',1)[1].rsplit(b'endobj',1)[0].rstrip();objects[n]=body
records=[];images={}
for label,delta in [('minus1e-10',-1e-10),('minus1e-12',-1e-12),('zero',0),('plus1e-12',1e-12),('plus1e-10',1e-10)]:
 match=re.match(rb'q ([^\n]+) cm\n',raw);tokens=match[1].split();tokens[4]=repr(float(tokens[4])+delta).encode();stream=b'q '+b' '.join(tokens)+b' cm\n'+raw[match.end():];changed=b'<< /Length '+str(len(stream)).encode()+b' >>\nstream\n'+stream+b'\nendstream';out=bytearray(b'%PDF-1.7\n');new_offsets={}
 for n,body in sorted(objects.items()):new_offsets[n]=len(out);out.extend(str(n).encode()+b' 0 obj\n'+(changed if n==content else body)+b'\nendobj\n')
 start=len(out);count=max(objects)+1;out.extend(f'xref\n0 {count}\n0000000000 65535 f \n'.encode())
 for n in range(1,count):out.extend(f'{new_offsets[n]:010d} 00000 n \n'.encode())
 out.extend(f'trailer\n<< /Size {count} /Root {rootid} 0 R /Info {infoid} 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode());path=work/('crop-exact-phase-'+label+'.pdf');path.write_bytes(out);PdfReader(path,strict=True)
 subprocess.run(['/usr/bin/pdftoppm','-f','2','-l','2','-singlefile','-png','-scale-to-x','640','-scale-to-y','400',str(path),str(work/('crop-exact-phase-'+label))],check=True,capture_output=True);image=np.array(Image.open(work/('crop-exact-phase-'+label+'.png')).convert('RGB'));images[label]=image;records.append({'label':label,'translationPointsDelta':delta,'x239y250':image[250,239].tolist()})
base=images['zero'];original_image=np.array(Image.open(root/'artifacts/local-increment-12/edit-resolved-path/edited-2-splash-2.png').convert('RGB'));assert np.array_equal(base,original_image)
for r in records:
 d=np.abs(images[r['label']].astype(int)-base.astype(int));q=d.max(axis=2);ys,xs=np.where(q>1);r.update({'maxChannelVsZero':int(q.max()),'pixelsOver1':len(xs),'bbox':None if not len(xs)else[int(xs.min()),int(ys.min()),int(xs.max()),int(ys.max())]})
report={'scope':'Authored raw classic PDF rebuild preserves all original dictionary/object bytes and full precision MediaBox. Only page2 global content x translation changes; zero variant exactly matches original Splash RGB. No pypdf reserialization of numbers.','zeroRGBExactOriginal':True,'records':records};(work/'crop-exact-phase.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
