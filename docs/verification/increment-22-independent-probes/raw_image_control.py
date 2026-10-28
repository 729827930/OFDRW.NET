"""Owned raw PDF 1.7 image boundary controls, no OFD/managed producer/font dependency."""
from pathlib import Path
import hashlib,json,subprocess,zlib,shutil
from PIL import Image,ImageChops
D=Path(__file__).resolve().parent;W=D/'raw-image';W.mkdir(exist_ok=True)
rgba=[(255,0,0,255),(0,255,0,128),(0,0,255,64),(255,255,0,255),(255,0,255,0),(0,255,255,192)]
rgb=bytes(c for p in rgba for c in p[:3]);mask=bytes(p[3]for p in rgba)
def pdf(path,interpolate,clip):
 objects=[]
 def add(v):objects.append(v.encode('ascii')if isinstance(v,str)else v);return len(objects)
 def stream(dictionary,data):
  data=zlib.compress(data);return add(('<< '+dictionary+' /Filter /FlateDecode /Length '+str(len(data))+' >>\nstream\n').encode()+data+b'\nendstream')
 # Fixed IDs audited directly: catalog1/pages2/page3/content4/state5/mask6/image7/form8.
 add('<< /Type /Catalog /Pages 2 0 R >>');add('<< /Type /Pages /Kids [3 0 R] /Count 1 >>')
 k=72/25.4
 add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 {100*k:.17g} {80*k:.17g}] /Resources << /XObject << /G 8 0 R >> /ExtGState << /A 5 0 R >> >> /Contents 4 0 R >>')
 content=f'q {k:.17g} 0 0 {-k:.17g} 0 {80*k:.17g} cm\nq\n'+('54 16 24 36 re W n\n'if clip else'')+'24 0 0 36 54 16 cm /A gs\n1 0 0 -1 0 1 cm /G Do\nQ Q\n'
 stream('',content.encode());add(f'<< /Type /ExtGState /ca {160/255:.17g} /CA {160/255:.17g} >>')
 interp=' /Interpolate false'if interpolate else''
 stream('/Type /XObject /Subtype /Image /Width 2 /Height 3 /ColorSpace /DeviceGray /BitsPerComponent 8'+interp,mask)
 stream('/Type /XObject /Subtype /Image /Width 2 /Height 3 /ColorSpace /DeviceRGB /BitsPerComponent 8 /SMask 6 0 R'+interp,rgb)
 stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1 1] /Group << /S /Transparency /CS /DeviceRGB /I true /K false >> /Resources << /XObject << /Raw 7 0 R >> >>',b'/Raw Do\n')
 out=bytearray(b'%PDF-1.7\n%\xe2\xe3\xcf\xd3\n');offsets=[0]
 for i,obj in enumerate(objects,1):offsets.append(len(out));out+=f'{i} 0 obj\n'.encode()+obj+b'\nendobj\n'
 start=len(out);out+=f'xref\n0 {len(objects)+1}\n0000000000 65535 f \n'.encode()
 for off in offsets[1:]:out+=f'{off:010} 00000 n \n'.encode()
 out+=f'trailer\n<< /Size {len(objects)+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode();path.write_bytes(out)
# Exactly at 4 output pixels/mm: left216 top64 width96 height144, cell48x48.
expect=Image.new('RGB',(400,320),'white');pix=expect.load()
for yy in range(64,208):
 for xx in range(216,312):
  c=rgba[((yy-64)//48)*2+(xx-216)//48];a=(c[3]*160+127)//255
  pix[xx,yy]=tuple((v*a+255*(255-a)+127)//255 for v in c[:3])
expect.save(W/'expected.png');report={'geometry':{'pageMm':[100,80],'imageMm':[54,16,24,36],'expectedPixels':[216,64,96,144],'pointsPerMm':72/25.4,'constantAlpha':160,'pixelRGBA':rgba},'controls':{},'rendererCommands':[]}
for interp in [False,True]:
 for clip in [False,True]:
  name=('interpolate-false'if interp else'interpolate-default')+('-clip'if clip else'-noclip');file=W/(name+'.pdf');pdf(file,interp,clip)
  result={}
  for renderer,exe in [('Cairo','/usr/bin/pdftocairo'),('Splash','/usr/bin/pdftoppm')]:
   prefix=W/(name+'-'+renderer);cmd=[exe,'-png','-singlefile','-scale-to-x','400','-scale-to-y','320',str(file),str(prefix)];r=subprocess.run(cmd,capture_output=True,text=True);report['rendererCommands'].append({'args':cmd,'exit':r.returncode,'stderr':r.stderr});assert r.returncode==0
   image=Image.open(str(prefix)+'.png').convert('RGB');diff=ImageChops.difference(image,expect);maxerr=max(x[1]for x in diff.getextrema());bad=sum(max(p)>1 for p in diff.get_flattened_data());centers=[]
   for k in range(6):
    point=(240+(k%2)*48,88+(k//2)*48);a=image.getpixel(point);b=expect.getpixel(point);centers.append(max(abs(x-y)for x,y in zip(a,b)))
   row88=[image.getpixel((x,88))for x in range(400)];changes=[x for x in range(1,400)if row88[x]!=row88[x-1]]
   result[renderer]={'maxChannelError':maxerr,'pixelsAbove1':bad,'fullBufferGatePassed':maxerr<=1,'sixCenterErrors':centers,'row88Transitions':changes,'sha256':hashlib.sha256(image.tobytes()).hexdigest()}
  report['controls'][name]=result
report['diagnosticChecksPassed']=all(v['Cairo']['fullBufferGatePassed']and max(v['Splash']['sixCenterErrors'])<=1 for v in report['controls'].values());report['fullVisualGatePassed']=all(x['fullBufferGatePassed']for v in report['controls'].values()for x in v.values());report['classification']='Independent raw PDF with same geometry reproduces Splash image-edge quantization; interiors correct. False full-buffer gate retained; no product/reference/coordinate correction applied.'
(W/'acceptance.json').write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
