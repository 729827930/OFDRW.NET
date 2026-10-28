from pathlib import Path
import zipfile,xml.etree.ElementTree as E,json,subprocess,hashlib,os
from PIL import Image,ImageChops
D=Path(__file__).resolve().parent;R=D.parents[2];W=D/'original-java-image';N='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',N[1:-1]);cp=(R/'artifacts/local-increment-18/awt-reference/classpath.txt').read_text().strip();(W/'home').mkdir(exist_ok=True);(W/'tmp').mkdir(exist_ok=True)
report={'commands':[],'controls':{},'reference':'Unmodified pinned org.ofdrw.converter.canvas.CanvasImageMaker, existing previously audited isolated classpath, no new downloads/dependencies','pixelsPerMm':8}
def run(cmd):
 p=subprocess.run(list(map(str,cmd)),capture_output=True,text=True,timeout=120);report['commands'].append({'args':list(map(str,cmd)),'exit':p.returncode,'stdout':p.stdout,'stderr':p.stderr});assert p.returncode==0;return p
run(['java','-Duser.home='+str(W/'home'),'-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-cp',cp,'-d',W,W/'IndependentImageAwt.java'])
with zipfile.ZipFile(D/'normal.ofd')as z:parts={n:z.read(n)for n in z.namelist()}
# Independently authored image-only document. No body graphics, TextObject or Font; PNG is the owned six-cell main fixture.
png=R/'artifacts/local-increment-22/images/corners.png';parts['Doc_0/img.png']=png.read_bytes();rgba=list(Image.open(png).convert('RGBA').get_flattened_data());assert len(rgba)==6
for rotation in [0,90,180,270]:
 pp=parts.copy();doc=E.fromstring(pp['Doc_0/Document.xml']);doc.find('.//'+N+'PhysicalBox').text='0 0 100 80';pp['Doc_0/Document.xml']=E.tostring(doc)
 root=E.fromstring(pp['Doc_0/Annots/Page.xml']);app=root.find('.//'+N+'Appearance');app.set('Boundary','54 16 24 36');obj=app.find(N+'ImageObject');obj.set('Boundary','0 0 24 36');obj.set('Alpha','160');obj.set('CTM',{0:'24 0 0 36 0 0',90:'0 36 -24 0 24 0',180:'-24 0 0 -36 24 36',270:'0 -36 24 0 0 36'}[rotation]);pp['Doc_0/Annots/Page.xml']=E.tostring(root)
 file=W/f'image-only-{rotation}.ofd'
 with zipfile.ZipFile(file,'w',zipfile.ZIP_DEFLATED)as z:
  for name,data in pp.items():z.writestr(name,data)
 assert not any(b'TextObject'in v or b'<ofd:Font 'in v for n,v in pp.items()if n.endswith('.xml'))
 p=run(['java','-Djava.awt.headless=true','-Duser.home='+str(W/'home'),'-Djava.io.tmpdir='+str(W/'tmp'),'-cp',str(W)+os.pathsep+cp,'IndependentImageAwt',file,W/f'image-only-{rotation}']);assert 'FONT_CACHE\t0'in p.stdout
 raw=Image.open(W/f'image-only-{rotation}-1.png').convert('RGBA');image=Image.alpha_composite(Image.new('RGBA',raw.size,'white'),raw).convert('RGB');image.save(W/f'image-only-{rotation}-white.png');expected=Image.new('RGB',(800,640),'white');px=expected.load()
 for yy in range(128,416):
  for xx in range(432,624):
   u=(xx+.5-432)/192;v=(yy+.5-128)/288;u,v={0:(u,v),90:(v,1-u),180:(1-u,1-v),270:(1-v,u)}[rotation];c=rgba[min(2,int(v*3))*2+min(1,int(u*2))];a=(c[3]*160+127)//255;px[xx,yy]=tuple((n*a+255*(255-a)+127)//255 for n in c[:3])
 expected.save(W/f'expected-{rotation}.png');diff=ImageChops.difference(image,expected);centers=[]
 for k in range(6):
  u=(k%2+.5)/2;v=(k//2+.5)/3;x,y={0:(24*u,36*v),90:(24*(1-v),36*u),180:(24*(1-u),36*(1-v)),270:(24*v,36*(1-u))}[rotation];pt=(round((54+x)*8),round((16+y)*8));a=image.getpixel(pt);b=expected.getpixel(pt);centers.append({'point':pt,'actual':a,'expected':b,'maxError':max(abs(x-y)for x,y in zip(a,b))})
 report['controls'][str(rotation)]={'noFonts':True,'size':image.size,'sixCenters':centers,'centerGatePassed':max(x['maxError']for x in centers)<=1,'rawCenterRGBA':[raw.getpixel(tuple(x['point']))for x in centers],'rawBackgroundRGBA':raw.getpixel((0,0)),'fullBufferMaxChannelError':max(t[1]for t in diff.getextrema()),'fullBufferGatePassed':max(t[1]for t in diff.getextrema())<=1,'sourceSHA256':hashlib.sha256(file.read_bytes()).hexdigest()}
report['allCenterGatesPassed']=all(c['centerGatePassed']for c in report['controls'].values())
report['fullVisualGatePassed']=all(c['fullBufferGatePassed']for c in report['controls'].values())
report['referenceBoundary']={'zeroAnd180RawPixelBuffersByteExact':Image.open(W/'image-only-0-1.png').tobytes()==Image.open(W/'image-only-180-1.png').tobytes(),'orientation180Discarded':True,'wholeImageFullBufferGateRemainsFalse':True,'interpolation':'Pinned AWTMaker draws with smoothing=true; Graphics2DRenderer uses bilinear interpolation; nearest-cell reference unchanged','whiteCompositeRequired':'CanvasImageMaker output is transparent RGBA. Comparison composites over white; initial alpha-discard analysis was invalid and retained separately.','sourceEvidence':{'AWTMaker.java':{'ctmMatchesBoundaryAbsDimensions':[768,784,785],'ctmRotatedOnlyOffDiagonals':[844,845],'positiveBoundaryScaleBranch':[846,850,888,891],'drawImageSmoothingTrue':906},'Graphics2DRenderer.java':{'drawImageBilinear':[682,687,701]}}}
for k,v in report['controls'].items():
 v['rawAlphaCenterErrors']=[abs(p[3]-a)for p,a in zip(v['rawCenterRGBA'],[160,80,40,160,0,120])]
 v['correctCellOrientationAt0_90_270']=k!='180' and max(x['maxError']for x in v['sixCenters'])<=2
report['classification']='Actual original no-font Java renderer, not full parity acceptance. 0/90/270 placement and alpha show bilinear/quantization differences. Original <=1 center/fullbuffer gates remain false where exceeded. 180 sign is discarded by pinned source and output equals0 exactly. No runtime/reference adjustment.'
report['setupFailures']=[{'file':'initial-rgb-drop-invalid.json','reason':'Owned first analysis discarded Canvas RGBA alpha; corrected with explicit white composite; invalid result retained.'},{'file':'../java-initial-root-path.log','reason':'Owned first repository root was one parent too high; failed before render; corrected harness only.'}]
(W/'acceptance.json').write_text(json.dumps(report,indent=2));print(json.dumps(report,indent=2))
