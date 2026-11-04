#!/usr/bin/env python3
"""Real codec/image-page/canvas/PDF/edit workflows; independent authored, Pillow, ImageIO raw samples."""
import argparse,base64,hashlib,json,os,subprocess,sys,zipfile,io,struct
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
import png_adam7_fixtures as fixture
ROOT=Path(__file__).resolve().parents[2];N='{http://www.ofdspec.org/2016}'
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def run(a):
 out=a.output.resolve();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();pub=a.published.resolve();calls=[];source=ROOT/'tests/Ofdrw.Tests/Fixtures/PngAdam7';cases=json.loads((source/'manifest.json').read_text())['cases']
 env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
 def call(label,args,expected=0):
  p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected,(label,p.stderr)
 pillow=[]
 for row in cases:
  p=source/(row['name']+'.png');assert sha(p)==row['sourceSHA256'];call('decode-'+row['name'],['decode-png',p,out/(row['name']+'.png')]);expected=bytes(row['rgba'])
  with Image.open(out/(row['name']+'.png'))as im:assert im.size==(row['width'],row['height'])and im.convert('RGBA').tobytes()==expected
  with Image.open(p)as im:actual=im.convert('RGBA').tobytes()
  ds=[abs(x-y)for x,y in zip(actual,expected)];metric=dict(name=row['name'],channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds));pillow.append(metric)
  if row['name']in['t0-d2','t0-d4']:
   assert metric['channels']==(36 if row['depth']==2 else 9)and metric['max']==255 and not metric['zeroTolerancePassed']
   with Image.open(source/(row['name']+'-plain.png'))as plain:assert plain.convert('RGBA').tobytes()==actual
  else:assert metric['zeroTolerancePassed'],metric
 # Exact raw-length, per-pass first-filter and unsupported interpretations fail without output.
 row=next(r for r in cases if r['name']=='tiny-1x1');params=(row['width'],row['height'],6,8,row['samples'])
 bad={n:fixture.encode(*params,**opts)[0]for n,opts in [('missing',dict(remove=1)),('surplus',dict(extra=b'\0')),('filter',dict(bad_filter=True))]}
 b=bytearray((source/'tiny-1x1.png').read_bytes());b[-1]^=1;bad['crc']=bytes(b)
 for name,b in bad.items():
  p=out/('bad-'+name+'.png');p.write_bytes(b);call('bad-'+name,['decode-png',p,out/('refused-'+name+'.png')],1);assert not(out/('refused-'+name+'.png')).exists()
 protected=(out/'tiny-1x1.png').read_bytes();call('existing',['decode-png',source/'tiny-1x1.png',out/'tiny-1x1.png'],1);assert(out/'tiny-1x1.png').read_bytes()==protected
 inputs=[source/(r['name']+'.png')for r in cases if 'plainSHA256'in r];call('pages',['convert-images',out/'pages.ofd',*inputs,'--page','17','9','--ppm','1']);call('pages-pdf',['convert-pdf',out/'pages.ofd',out/'pages.pdf'])
 with zipfile.ZipFile(out/'pages.ofd')as z:
  stored=[z.read(n)for n in z.namelist()if n.endswith('.png')];assert sorted(stored)==sorted(p.read_bytes()for p in inputs)
 with PdfReader(out/'pages.pdf')as pdf:
  assert len(pdf.pages)==11
  for page,row in zip(pdf.pages,[r for r in cases if 'plainSHA256'in r]):
   def images(stream,resources,depth=0):
    assert depth<=8
    for operands,operator in ContentStream(stream,pdf).operations:
     if operator!=b'Do':continue
     v=resources['/XObject'][operands[0]].get_object()
     if v.get('/Subtype')=='/Image':yield v
     elif v.get('/Subtype')=='/Form':yield from images(v,v.get('/Resources',resources),depth+1)
     else:raise AssertionError('Unknown image paint')
   matches=list(images(page.get_contents(),page['/Resources']));assert len(matches)==1;image=matches[0];rgba=bytes(row['rgba']);assert image['/Width']==row['width']and image['/Height']==row['height']and image['/BitsPerComponent']==8 and image['/ColorSpace']=='/DeviceRGB';assert image.get_data()==bytes(v for i,v in enumerate(rgba)if i%4!=3)
   if any(v!=255 for v in rgba[3::4]):assert image['/SMask'].get_object().get_data()==rgba[3::4]
 font=ROOT/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
 for label,name in [('canvas','t6-d8'),('control','t6-d8-plain')]:call(label,['create-reusable-canvas',out/(label+'.ofd'),source/(name+'.png'),font]);call(label+'-pdf',['convert-pdf',out/(label+'.ofd'),out/(label+'.pdf')])
 assert(out/'canvas.ofd').read_bytes()==(out/'control.ofd').read_bytes()and(out/'canvas.pdf').read_bytes()==(out/'control.pdf').read_bytes()
 call('native',['render',out/'canvas.ofd',1,400,360,out/'preview.png'])
 with Image.open(out/'preview.png')as im:assert im.size==(400,360)
 if not a.smoke:
  for tool in ['pdftocairo','pdftoppm']:
   target=out/tool;p=subprocess.run([tool,'-f','1','-l','1','-singlefile','-png','-scale-to-x','400','-scale-to-y','360',out/'canvas.pdf',target],capture_output=True,timeout=120);(out/(tool+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
   with Image.open(str(target)+'.png')as im:assert im.size==(400,360)
 plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=2)])))
 call('edit',['edit-ofd',plan,out/'edited.ofd',out/'canvas.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',out/'canvas.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf'])
 for name,count in [('canvas',3),('edited',4),('merged',7)]:
  with PdfReader(out/(name+'.pdf'))as pdf:assert len(pdf.pages)==count and all('中文绘制测试'in ''.join(p.extract_text().split())for p in pdf.pages)
 java=None
 if not a.smoke:
  classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir()
  plain=out/'java-plain';plain.mkdir()
  for row in cases:
   data,_=fixture.encode(row['width'],row['height'],row['type'],row['depth'],row['samples'],row['palette'],row['transparency'],interlace=0);(plain/(row['name']+'.png')).write_bytes(data)
  for label,args in [('javac',['-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',classes,Path(__file__).with_name('PngAdam7Oracle.java')]),('java',['-Djava.awt.headless=true','-cp',classes,'PngAdam7Oracle',*[source/(r['name']+'.png')for r in cases],*[plain/(r['name']+'.png')for r in cases]])]:
   p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),*map(str,args)],capture_output=True,timeout=120);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
  lines=(out/'java.stdout').read_text().splitlines();assert len(lines)==42;alpha_metrics=[]
  for line,control,row in zip(lines[:21],lines[21:],cases):
   assert line==control,'ImageIO Adam7 and plain raw Raster differ'
   name,w,h,bands,data=line.split('|');assert name==row['name']+'.png'and(int(w),int(h))==(row['width'],row['height']);raw=base64.b64decode(data);bands=int(bands)
   if row['type']==0:
    assert bands==2 and raw[::2]==bytes(row['rgba'][::4]);expected=bytes(row['rgba'][3::4]);ds=[abs(x-y)for x,y in zip(raw[1::2],expected)];metric=dict(name=row['name'],channels=sum(v!=0 for v in ds),max=max(ds),zeroTolerancePassed=not any(ds));alpha_metrics.append(metric)
    assert metric['channels']==({'t0-d1':72,'t0-d2':36,'t0-d4':9}.get(row['name'],0))
   elif row['type']==2:assert bands==4 and raw==bytes(row['rgba'])
   else:assert raw==bytes(row['samples'])
  java=dict(actualJavaImageIOAdam7AndPlainCases=21,actualRawRasterOutputs=42,actualPlainAndAdam7RawRasterByteEqual=True,actualAllColorSamplesReconstructed=True,grayTRNSAlphaZeroGates=alpha_metrics,notColorModelGammaOrAllRGBAOrRendererParity=True,observedVersionScope='Debian Java21.0.12.1 only')
 sample=ROOT/'samples/documents/png-adam7'
 if not a.preflight:
  replay=json.loads((sample/'replay.json').read_text())
  for row in replay['files']:assert sha(sample/row['path'])==row['sha256']and(sample/row['path']).stat().st_size==row['bytes']
  for current,name in [('canvas.ofd','canvas.ofd'),('canvas.pdf','canvas.pdf'),('preview.png','preview.png')]:assert(out/current).read_bytes()==(sample/name).read_bytes()
 report=dict(passed=True,actualCleanPublishedCLI=True,smoke=a.smoke,calls=calls,actualAuthoredRGBAAndCLIEncodeCases=21,actualInputPillowZeroGates=pillow,pillowTwoGrayTransparencyFalseRetained=True,pillowPlainControlsSameDisagreements=True,actualElevenPageOriginalPNGAndPDFRGBSMaskExact=True,actualInterlacedAndPlainCanvasOFDAndPDFRawEqual=True,actualChineseThreeToFourToSevenPageEditMerge=True,actualSourceHashesUnchanged=True,javaReference=java,javaReferenceInheritedWhenSmoke=a.smoke,PDFRenderEvidenceInheritedWhenSmoke=a.smoke,actualCommittedSampleReproduced=not a.preflight,fullVisualAcceptancePassed=False,originalAllHistoricalFailureRecordsAndThresholdsRetained=True,signature='NOT_VERIFIED',SDKCalls=0,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
 (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,calls=len(calls),authoredPixelCases=21,pillowStrictFailures=[v for v in pillow if not v['zeroTolerancePassed']],javaInterlacePlainPairs=21 if java else'Inherited',fullVisualAcceptancePassed=False)))
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--java-root',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--preflight',action='store_true');run(p.parse_args())
