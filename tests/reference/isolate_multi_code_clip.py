#!/usr/bin/env python3
"""Reproduce the frozen241 redundant-mask failure and isolate that one operator.
Independent diagnostic only: never apply this operation to arbitrary PDFs.
"""
from pathlib import Path
from pypdf import PdfReader,PdfWriter
from pypdf.generic import DecodedStreamObject,NameObject
from PIL import Image
import argparse,json,hashlib,subprocess
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--work-dir',type=Path,required=True);args=p.parse_args();w=args.work_dir.resolve();w.mkdir(exist_ok=False)
base=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/MultiCodeAnnotations/PreFix';src=base/'edited.pdf';ref=base/'control-edited.pdf'
assert hashlib.sha256(src.read_bytes()).hexdigest()=='92f454687a2ccc6bcbfb828e9e70cbeac50a1d725527d3290ca169682b774736'
assert hashlib.sha256(ref.read_bytes()).hexdigest()=='7e00c821d47d18dd80f98a2484f784d8de47d2d18afe1ce4985feb0b6b092a82'
reader=PdfReader(src);writer=PdfWriter();writer.clone_document_from_reader(reader);page=writer.pages[1];data=page.get_contents().get_data();assert data.count(b'/Clip1 gs')==2
stream=DecodedStreamObject();stream.set_data(data.replace(b'/Clip1 gs',b''));page[NameObject('/Contents')]=writer._add_object(stream)
with(w/'without-redundant-mask.pdf').open('wb')as f:writer.write(f)
for name,file in [('original',src),('control',ref),('mask-removed',w/'without-redundant-mask.pdf')]:
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f','2','-l','2','-scale-to-x','160','-scale-to-y','120',str(file),str(w/name)],capture_output=True,text=True);assert v.returncode==0,v.stderr
rows=[]
for name in ['original','mask-removed']:
 with Image.open(w/(name+'.png'))as im:x=im.convert('RGBA').tobytes()
 with Image.open(w/'control.png')as im:y=im.convert('RGBA').tobytes()
 d=[abs(a-b)for a,b in zip(x,y)];rows.append(dict(name=name,differentChannels=sum(a!=0 for a in d),maxChannelError=max(d),tolerance=0))
j=dict(experiment='Only two /Clip1 gs removed on page2 of frozen PDF; coordinates and glyph content unchanged',results=rows,rawContentSha256=hashlib.sha256(data).hexdigest(),scope='This frozen input/tool version only, not a mask-removal feature or all-backend equivalence')
(w/'isolation.json').write_text(json.dumps(j,indent=2)+'\n');print(json.dumps(j))
assert rows[0]['differentChannels']==678 and rows[0]['maxChannelError']==116 and rows[1]['differentChannels']==0
