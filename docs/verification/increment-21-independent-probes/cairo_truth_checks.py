# Independent raw PDF construction and unchanged public-sample oracle. Repository MIT.
from pathlib import Path
import json,hashlib,subprocess,os,zipfile,xml.etree.ElementTree as E
from PIL import Image,ImageChops
from pypdf import PdfReader
R=Path('/workspace/OFDRW.NET');D=Path(__file__).resolve().parent;W=D/'cairo-truth';W.mkdir();CLI=R/'artifacts/local-increment-21/packaged-final/published/Ofdrw.Cli';commands=[];env=dict(os.environ,DOTNET_ROOT='/workspace/.toolchains/dotnet');Q='{http://www.ofdspec.org/2016}';sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
def run(c):
 p=subprocess.run(list(map(str,c)),env=env,capture_output=True,text=True,timeout=60);commands.append({'command':list(map(str,c)),'exit':p.returncode,'stderr':p.stderr});assert p.returncode==0,(c,p.stderr)
def pdf(name,paint):
 s=('q /BG gs '+ ' '.join(format(c/255,'.17g')for c in[10,20,30])+' rg 0 0 100 100 re f Q\n0 0 0 rg 0 0 m 100 33.37 l 0 100 l h f\n'+('q /FG gs '+' '.join(format(c/255,'.17g')for c in[240,100,20])+' rg 0 0 100 100 re f Q\n'if paint else'')).encode()
 objects=[b'<< /Type /Catalog /Pages 2 0 R >>',b'<< /Type /Pages /Count 1 /Kids [3 0 R] >>',b'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 100 100] /Resources << /ExtGState << /BG 5 0 R /FG 6 0 R >> >> /Contents 4 0 R >>',b'<< /Length '+str(len(s)).encode()+b' >>\nstream\n'+s+b'endstream',f'<< /Type /ExtGState /ca {150/255:.17g} >>'.encode(),f'<< /Type /ExtGState /ca {160/255:.17g} >>'.encode()];out=bytearray(b'%PDF-1.7\n');offset=[0]
 for i,b in enumerate(objects,1):offset.append(len(out));out.extend(f'{i} 0 obj\n'.encode()+b+b'\nendobj\n')
 xref=len(out);out.extend(f'xref\n0 {len(offset)}\n0000000000 65535 f \n'.encode())
 for x in offset[1:]:out.extend(f'{x:010d} 00000 n \n'.encode())
 out.extend(f'trailer\n<< /Size {len(offset)} /Root 1 0 R >>\nstartxref\n{xref}\n%%EOF\n'.encode());(W/(name+'.pdf')).write_bytes(out);assert len(PdfReader(W/(name+'.pdf'),strict=True).pages)==1
pdf('raw-body',False);pdf('raw-plain',True)
def load(p):return Image.open(p).convert('RGB')
def metrics(a,b):
 d=ImageChops.difference(a,b);return {'maxChannelError':max(v[1]for v in d.getextrema()),'pixelsOver1':sum(any(c>1 for c in v)for v in d.get_flattened_data())}
minimal={}
for tool in['pdftocairo','pdftoppm']:
 for n in['raw-body','raw-plain']:run(['/usr/bin/'+tool,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',800,W/(n+'.pdf'),W/(n+'-'+tool)])
 base=load(W/('raw-body-'+tool+'.png'));oracle=Image.new('RGB',base.size);oracle.putdata([tuple((a*160+b*95+127)//255 for a,b in zip([240,100,20],v))for v in base.get_flattened_data()]);minimal[tool]=metrics(load(W/('raw-plain-'+tool+'.png')),oracle);oracle.save(W/('raw-oracle-'+tool+'.png'))
assert minimal['pdftocairo']['maxChannelError']==2 and minimal['pdftocairo']['pixelsOver1']>0 and minimal['pdftoppm']['maxChannelError']<=1
source=R/'samples/documents/annotation-composition/edited.ofd';oldpdf=R/'samples/documents/annotation-composition/edited.pdf';before={str(p):sha(p)for p in[source,oldpdf]};run([CLI,'convert-pdf',source,W/'current-user.pdf','--flatten-annotations']);assert(W/'current-user.pdf').read_bytes()==oldpdf.read_bytes();user={}
with zipfile.ZipFile(source)as z:notes=E.fromstring(z.read('Doc_0/Annots/Page_0/Annotations.xml'))
for tool in['pdftocairo','pdftoppm']:
 run(['/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-png','-scale-to-x',640,'-scale-to-y',800,W/'current-user.pdf',W/('user-'+tool)]);oracle=load(R/f'artifacts/local-increment-20/composition-complete/composed-body-1-{tool}.png');px=oracle.load()
 for n in notes:
  assert n.get('Visible','true')=='true';a=n.find(Q+'Appearance');p=a.find(Q+'PathObject');assert p.get('Visible','true')=='true';bx,by,bw,bh=map(float,a.get('Boundary').split());fill=p.find(Q+'FillColor');rgb=list(map(int,fill.get('Value').split()));alpha=(int(p.get('Alpha','255'))*int(fill.get('Alpha','255'))+127)//255;v=[float(x)for x in p.find(Q+'Clips/'+Q+'Clip/'+Q+'Area/'+Q+'Path/'+Q+'AbbreviatedData').text.split()if x not in['M','S','L','C']];l=max(bx,bx+v[0],0);t=max(by,by+v[1],0);r=min(bx+bw,bx+v[2],80);b=min(by+bh,by+v[5],100)
  for yy in range(round(t*8),round(b*8)):
   for xx in range(round(l*8),round(r*8)):px[xx,yy]=tuple((c*alpha+old*(255-alpha)+127)//255 for c,old in zip(rgb,px[xx,yy]))
 oracle.save(W/('frozen-user-oracle-'+tool+'.png'));user[tool]=metrics(load(W/('user-'+tool+'.png')),oracle)
assert user['pdftocairo']=={'maxChannelError':2,'pixelsOver1':7};assert user['pdftoppm']['maxChannelError']<=1;assert all(sha(Path(p))==h for p,h in before.items())
report={'diagnosticChecksPassed':True,'visualAcceptancePassed':False,'acceptedProductFix':False,'minimalRawPdfNoFontImageClipOrProductParser':minimal,'unchangedPublicUserSample':user,'userPdfByteExactCommittedSample':True,'frozenSampleHashes':before,'actualCommands':commands,'gateMaxChannel':1,'noCoordinatesReferenceThresholdSourceMutation':True,'scope':'Reproduces Cairo source-over/AA discrepancy with raw authored PDF and unchanged exact public sample. Confirms no font, clip or product XML parser required for selected discrepancy; not a full backend arithmetic model or acceptance waiver.'};(D/'cairo-truth-checks.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
