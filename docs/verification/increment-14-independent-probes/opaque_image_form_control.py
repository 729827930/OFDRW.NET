# Equivalent isolated-transparency image Form control, not a product edit; MIT.
from pathlib import Path
from pypdf import PdfWriter,PdfReader
from pypdf.generic import DictionaryObject,NameObject,ArrayObject,NumberObject,BooleanObject,DecodedStreamObject
from PIL import Image
import subprocess,json,numpy as np
w=Path(__file__).resolve().parent;source=w/'object-alpha-reflection-basic.pdf';records=[]
for label,wrap in[('reencoded-control',False),('isolated-image-form',True)]:
 writer=PdfWriter(clone_from=str(source));page=writer.pages[0];xobjects=page['/Resources']['/XObject'];ref=xobjects.raw_get('/Im1')
 if wrap:
  assert ref.get_object()['/Subtype']=='/Image';form=DecodedStreamObject();form.set_data(b'/RawImage Do\n');form.update({NameObject('/Type'):NameObject('/XObject'),NameObject('/Subtype'):NameObject('/Form'),NameObject('/BBox'):ArrayObject([NumberObject(0),NumberObject(0),NumberObject(1),NumberObject(1)]),NameObject('/Group'):DictionaryObject({NameObject('/S'):NameObject('/Transparency'),NameObject('/CS'):NameObject('/DeviceRGB'),NameObject('/I'):BooleanObject(True)}),NameObject('/Resources'):DictionaryObject({NameObject('/XObject'):DictionaryObject({NameObject('/RawImage'):ref})})});xobjects[NameObject('/Im1')]=writer._add_object(form)
 path=w/(label+'.pdf');writer.write(path)
 for tool in['pdftocairo','pdftoppm']:
  prefix=w/(label+'-'+tool);subprocess.run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x','800','-scale-to-y','640',str(path),str(prefix)],check=True,capture_output=True);image=np.array(Image.open(str(prefix)+'.png').convert('RGB'));records.append({'variant':label,'renderer':tool,'redInteriorPixel720_520':image[520,720].tolist(),'greenInteriorPixel650_550':image[550,650].tolist()})
report={'scope':'Equivalent PDF XObject wrapper only, same sourcecontent/ca/softmask/CTM. Equallypypdf-reencoded control isolates ordinary numeric serialization. No geometry/color/source/reference/gate change and no product edit.','records':records,'expectedNativeRed':[255,127,127],'expectedNativeGreen':[127,255,127]};(w/'opaque-image-form-control.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report,indent=2))
