#!/usr/bin/env python3
"""Independent FontTools/handwritten PDF control, never an OFD or runtime reference override."""
from pathlib import Path
from fontTools.ttLib import TTFont
from fontTools.pens.basePen import BasePen
from fractions import Fraction as F
from PIL import Image
import subprocess,json,zlib,hashlib,argparse,re
from pypdf import PdfReader
args=argparse.ArgumentParser();args.add_argument('--output',type=Path,required=True);a=args.parse_args();R=Path(__file__).resolve().parents[2];out=a.output.resolve();out.mkdir(mode=0o700);font=TTFont(R/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf');gs=font.getGlyphSet();cmap=font.getBestCmap()
def n(v):return str(v)if isinstance(v,int)else repr(float(v))
class Pen(BasePen):
 def __init__(self):super().__init__(gs);self.body=[];self.points=[]
 def point(self,p):self.points.append(p);return' '.join(n(v)for v in p)
 def _moveTo(self,p):self.body.append(self.point(p)+' m')
 def _lineTo(self,p):self.body.append(self.point(p)+' l')
 def _curveToOne(self,a,b,c):self.body.append(' '.join(self.point(p)for p in[a,b,c])+' c')
 def _closePath(self):self.body.append('h')
 def _endPath(self):pass
class PDF:
 def __init__(self):self.objects=[b'',b'']
 def add(self,b):self.objects.append(b.encode()if isinstance(b,str)else b);return len(self.objects)
 def stream(self,d,b):b=b.encode();return self.add(f'<< {d} /Length {len(b)} >>\nstream\n'.encode()+b+b'endstream')
 def finish(self):
  b=bytearray(b'%PDF-1.7\n');offsets=[]
  for i,o in enumerate(self.objects,1):offsets.append(len(b));b+=f'{i} 0 obj\n'.encode()+o+b'\nendobj\n'
  start=len(b);b+=f'xref\n0 {len(offsets)+1}\n0000000000 65535 f \n'.encode()+b''.join(f'{v:010} 00000 n \n'.encode()for v in offsets);b+=f'trailer\n<< /Size {len(offsets)+1} /Root 1 0 R >>\nstartxref\n{start}\n%%EOF\n'.encode();return bytes(b)
metrics=[];interiors=[]
for mode in ['nonisolated','isolated-all','opaque-only']:
 isolated=mode!='nonisolated';pdf=PDF();forms={};ordinary={}
 for ch in '中文绘制测试A<&>B':
  pen=Pen();gs[cmap[ord(ch)]].draw(pen);points=pen.points;bbox=[min(x for x,y in points),min(y for x,y in points),max(x for x,y in points),max(y for x,y in points)]
  group='/Group << /S /Transparency /CS /DeviceRGB /I true /K false >>'if isolated else'';forms[ch]=pdf.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox ['+' '.join(map(n,bbox))+'] /Resources << >> '+group,'\n'.join(pen.body)+'\nf\n')
  if mode=='opaque-only':ordinary[ch]=pdf.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox ['+' '.join(map(n,bbox))+'] /Resources << >>','\n'.join(pen.body)+'\nf\n')
 group='/Group << /S /Transparency /CS /DeviceRGB /I true /K false >>'if mode=='isolated-all'else''
 donut=pdf.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1000 1000] /Resources << >> '+group,'0 0 1000 1000 re 300 300 m 300 700 l 700 700 l 700 300 l h f\n')
 box=pdf.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 1000 1000] /Resources << >> '+group,'0 0 1000 1000 re f\n')
 def mask(body,res=''):return pdf.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 100 90] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << '+res+' >>',body)
 viewport=mask('1 g 10 15 80 60 re f\n');physical=mask('1 g 0 0 100 90 re f\n');clip=mask('1 g 30 33 m 70 43 l 79 61 l 39 51 l h f\n')
 def smask(oid):return pdf.add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {oid} 0 R >> >>')
 physicalState=smask(physical);both=mask('/Next gs /Previous Do\n',f'/ExtGState << /Next {physicalState} 0 R >> /XObject << /Previous {viewport} 0 R >>');bothState=smask(both);clipState=smask(clip);clippedBoth=mask('/Next gs /Previous Do\n',f'/ExtGState << /Next {bothState} 0 R >> /XObject << /Previous {clip} 0 R >>');clippedBothState=smask(clippedBoth)
 alpha=pdf.add('<< /Type /ExtGState /ca '+n(F(127*160,255**2))+' >>');half=pdf.add('<< /Type /ExtGState /ca '+n(F(128,255))+' >>');pages=[]
 for page in [1,2]:
  b=['q 2.834645669291339 0 0 -2.834645669291339 0 255.1181102362205 cm','q 10 15 80 60 re W n','0.9411764705882353 0.9568627450980393 0.9803921568627451 rg 10 15 80 60 re f Q']
  for text,size,x,y,green in [('中文绘制测试',4,4,12,False),('A<&>B',4,4,24,False),('中文测试',5,2,10,True),('测试',4,52,45,False)]:
   b+=['q '+('10 15 80 60'if page==1 else'0 0 100 90')+' re W n']
   if green:b+=['/'+('C'if page==1 else'CB')+' gs','1 0.25 0.5 1 30 33 cm','/A gs','0.0784313725490196 0.47058823529411764 0.23529411764705882 rg']
   else:
    if page==2:b+=['/B gs']
    b+=['1 0 0 1 10 15 cm','0.0784313725490196 0.11764705882352941 0.27450980392156865 rg']
   for ch in text:
    b+=['q '+n(size/1000)+' 0 0 '+n(-size/1000)+' '+n(x)+' '+n(y)+' cm /'+('OG'if green and mode=='opaque-only'else'G')+str(ord(ch))+' Do Q'];x+=gs[cmap[ord(ch)]].width/1000*size
   b+=['Q']
  b+=['1 g 15 60 25 12 re f','q /H gs 0 g']
  for x in [20,25]:b+=['q 0.01 0 0 -0.01 '+str(x)+' 70 cm /Box Do Q']
  b+=['Q','q 50 60 5 10 re W n /A gs 0.0784313725490196 0.47058823529411764 0.23529411764705882 rg','q 0.01 0 0 -0.01 50 70 cm /Donut Do Q','Q','Q'];content=pdf.stream('','\n'.join(b)+'\n');res='/XObject << '+' '.join('/G'+str(ord(ch))+' '+str(oid)+' 0 R'for ch,oid in forms.items())+' '.join('/OG'+str(ord(ch))+' '+str(oid)+' 0 R'for ch,oid in ordinary.items())+f' /Donut {donut} 0 R /Box {box} 0 R >> /ExtGState << /B {bothState} 0 R /C {clipState} 0 R /CB {clippedBothState} 0 R /A {alpha} 0 R /H {half} 0 R >>'
  pages.append(pdf.add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 283.46456692913387 255.1181102362205] /Resources << {res} >> /Contents {content} 0 R >>'))
 pdf.objects[0]=b'<< /Type /Catalog /Pages 2 0 R >>';pdf.objects[1]=f'<< /Type /Pages /Count 2 /Kids [{" ".join(str(p)+" 0 R"for p in pages)}] >>'.encode();name=mode;p=out/(name+'.pdf');p.write_bytes(pdf.finish())
 for tool in ['pdftocairo','pdftoppm']:
  imgs=[]
  for page in [1,2]:
   target=out/f'{name}-{tool}-{page}';q=subprocess.run([tool,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',p,target],capture_output=True);(out/(target.name+'.stderr')).write_bytes(q.stderr);assert q.returncode==0;im=Image.open(str(target)+'.png').convert('RGB');imgs.append(im)
   interiors.append(dict(variant=name,backend=tool,page=page,single=list(im.getpixel((88,260))),overlap=list(im.getpixel((108,260))),expectedSingle=[127]*3,expectedOverlap=[63]*3,alphaProductColor=list(im.getpixel((204,244))),expectedAlphaProductColor=[int(F(bg)*(1-F(127*160,255**2))+F(fg)*F(127*160,255**2)+F(1,2))for bg,fg in zip([240,244,250],[20,120,60])],hole=list(im.getpixel((216,260))),expectedHole=[240,244,250],clippedOutside=list(im.getpixel((232,244))),expectedClippedOutside=[240,244,250]))
  ds=[abs(a-b)for a,b in zip(imgs[0].tobytes(),imgs[1].tobytes())];metrics.append(dict(variant=name,backend=tool,channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds)))
def canonical_page(page):
 forms=page['/Resources']['/XObject']
 def glyph(m):
  form=forms['/'+m.group(1)].get_object()
  return '/Ink'+hashlib.sha256(form.get_data()+str(form['/BBox']).encode()).hexdigest()+' Do'
 return re.sub(r'/((?:OG|G)[0-9]+|Box|Donut) Do',glyph,page.get_contents().get_data().decode())
with PdfReader(out/'nonisolated.pdf')as reference:
 for mode in ['isolated-all','opaque-only']:
  with PdfReader(out/(mode+'.pdf'))as current:
   assert all(canonical_page(old)==canonical_page(new)for old,new in zip(reference.pages,current.pages))
for v in interiors:
 v['alphaProductStrictZeroPassed']=v['alphaProductColor']==v['expectedAlphaProductColor'];assert v['single']==v['expectedSingle']and v['overlap']==v['expectedOverlap']and v['hole']==v['expectedHole']and v['clippedOutside']==v['expectedClippedOutside']
for tool in ['pdftocairo','pdftoppm']:
 for page in [1,2]:
  old=next(v for v in interiors if v['variant']=='nonisolated'and v['backend']==tool and v['page']==page);new=next(v for v in interiors if v['variant']=='opaque-only'and v['backend']==tool and v['page']==page);assert old['alphaProductColor']==new['alphaProductColor']
report=dict(alphaProductRoundingFailuresRetained=True,nonopaqueInteriorAndClipHolePixelsPreservedByOpaqueOnly=True,noOFDOrManagedSDKOrManagedFontParserUsed=True,FontToolsGlyphPathsIndependent=True,variantDifferencesLimitedToGroupChoiceAndEquivalentFormResourceCopies=True,actualNormalizedPaintPathsBBoxMatrixAlphaContentsIdentical=True,metrics=metrics,overlappingGlyphAlphaInterior=interiors);(out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(report))
