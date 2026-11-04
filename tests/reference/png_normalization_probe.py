#!/usr/bin/env python3
"""Keep original zero-difference failures; independently inspect explicit RGBA8 import output."""
import argparse,base64,hashlib,io,json,os,struct,subprocess,zipfile
from pathlib import Path
from PIL import Image
import PIL
from pypdf import PdfReader
from pypdf.generic import ContentStream
import png_adam7_fixtures as fixture
ROOT=Path(__file__).resolve().parents[2]
def sha(b):return hashlib.sha256(b).hexdigest()
def metric(actual,expected):
 assert len(actual)==len(expected)
 ds=[abs(x-y)for x,y in zip(actual,expected)]
 return dict(channels=sum(v!=0 for v in ds),max=max(ds,default=0),zeroTolerancePassed=not any(ds))
def pdf_images(pdf,page):
 def walk(stream,res,depth=0):
  assert depth<=8
  for args,op in ContentStream(stream,pdf).operations:
   if op!=b'Do':continue
   v=res['/XObject'][args[0]].get_object()
   if v.get('/Subtype')=='/Image':yield v
   elif v.get('/Subtype')=='/Form':yield from walk(v,v.get('/Resources',res),depth+1)
   else:raise AssertionError('Unknown painted XObject')
 return list(walk(page.get_contents(),page['/Resources']))
def run(a):
 out=a.output.resolve();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();pub=a.published.resolve();calls=[]
 source=ROOT/'tests/Ofdrw.Tests/Fixtures/PngAdam7';cases=json.loads((source/'manifest.json').read_text())['cases']
 env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
 def call(label,args,expected=0):
  p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected,(label,p.stderr)
 inputs=[source/(r['name']+'.png')for r in cases];pillow_original=[]
 for p,r in zip(inputs,cases):
  assert sha(p.read_bytes())==r['sourceSHA256']
  with Image.open(p)as im:m=metric(im.convert('RGBA').tobytes(),bytes(r['rgba']))
  pillow_original.append(dict(name=r['name'],**m))
 assert [(r['name'],r['channels'],r['max'])for r in pillow_original if not r['zeroTolerancePassed']]==[('t0-d2',36,255),('t0-d4',9,255)]
 pages=[*inputs,inputs[1]];page_cases=[*cases,cases[1]]
 for label,options in [('original',[]),('normalized',['--normalize-png'])]:
  call(label,['convert-images',out/(label+'.ofd'),*pages,'--page','17','9','--ppm','1',*options]);call(label+'-pdf',['convert-pdf',out/(label+'.ofd'),out/(label+'.pdf')]);call(label+'-native',['render',out/(label+'.ofd'),2,68,36,out/(label+'.png')])
  report=json.loads((out/(label+'.stdout')).read_text());assert report['PageCount']==22 and report['Pages'][1]['ResourceId']==report['Pages'][-1]['ResourceId']
  with PdfReader(out/(label+'.pdf'))as pdf:
   assert len(pdf.pages)==22
   for page,r in zip(pdf.pages,page_cases):
    images=pdf_images(pdf,page);assert len(images)==1;image=images[0];rgba=bytes(r['rgba']);assert image['/Width']==r['width']and image['/Height']==r['height']and image['/BitsPerComponent']==8 and image['/ColorSpace']=='/DeviceRGB'
    assert image.get_data()==bytes(v for i,v in enumerate(rgba)if i%4!=3)
    if any(v!=255 for v in rgba[3::4]):assert image['/SMask'].get_object().get_data()==rgba[3::4]
 assert(out/'original.png').read_bytes()==(out/'normalized.png').read_bytes()
 with zipfile.ZipFile(out/'original.ofd')as z:assert sorted(z.read(n)for n in z.namelist()if n.endswith('.png'))==sorted(p.read_bytes()for p in inputs)
 original_report=json.loads((out/'original.stdout').read_text());assert 'NormalizePng'not in original_report and'TranscodedBytes'not in original_report and all('InputFormat'not in r for r in original_report['Pages'])
 normalized_dir=out/'normalized-assets';normalized_dir.mkdir();normalized_report=json.loads((out/'normalized.stdout').read_text());assert normalized_report['NormalizePng']
 with zipfile.ZipFile(out/'normalized.ofd')as z:
  payloads=[z.read(n)for n in z.namelist()if n.endswith('.png')];resources={sha(b):b for b in payloads}
  assert len(payloads)==len(cases)and normalized_report['TranscodedBytes']==sum(map(len,payloads))
  for r,t in zip(cases,normalized_report['Pages']):
   assert t['InputFormat']=='PNG'and t['InputEncodedSHA256'].lower()==r['sourceSHA256'];b=resources[t['EncodedSHA256'].lower()];assert b[24:26]==bytes([8,6])and b[28]==0
   with Image.open(io.BytesIO(b))as im:assert im.mode=='RGBA'and im.tobytes()==bytes(r['rgba'])
   (normalized_dir/(r['name']+'.png')).write_bytes(b)
 jpeg=out/'owned.jpg';Image.new('RGB',(3,2),(13,57,119)).save(jpeg,format='JPEG');call('mixed',['convert-images',out/'mixed.ofd',inputs[1],jpeg,inputs[1],'--normalize-png'])
 mixed=json.loads((out/'mixed.stdout').read_text());assert mixed['Pages'][0]['ResourceId']==mixed['Pages'][2]['ResourceId']and'InputFormat'not in mixed['Pages'][1]
 with zipfile.ZipFile(out/'mixed.ofd')as z:assert[z.read(n)for n in z.namelist()if n.endswith(('.jpg','.jpeg'))]==[jpeg.read_bytes()]
 bad=out/'bad-crc.png';b=bytearray(inputs[0].read_bytes());b[-1]^=1;bad.write_bytes(b)
 gamma=out/'unsupported-gamma.png';b=inputs[1].read_bytes();gamma.write_bytes(b[:33]+fixture.chunk(b'gAMA',struct.pack('>I',45455))+b[33:])
 for label,bad_input in [('late-crc',bad),('late-interpretation',gamma)]:call(label,['convert-images',out/(label+'.ofd'),inputs[1],bad_input,'--normalize-png'],1);assert not(out/(label+'.ofd')).exists()
 protected=(out/'normalized.ofd').read_bytes();call('existing',['convert-images',out/'normalized.ofd',inputs[1],'--normalize-png'],1);assert(out/'normalized.ofd').read_bytes()==protected
 call('duplicate-option',['convert-images',out/'duplicate.ofd',inputs[1],'--normalize-png','--normalize-png'],1);assert not(out/'duplicate.ofd').exists()
 plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=2,before=23),dict(action='rotate',page=23,degrees=90)])))
 call('edit',['edit-ofd',plan,out/'edited.ofd',out/'normalized.ofd']);call('edit-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);call('merge',['merge-ofd',out/'merged.ofd',out/'original.ofd',out/'edited.ofd']);call('merge-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf'])
 for name,count in [('edited',23),('merged',45)]:
  with PdfReader(out/(name+'.pdf'))as pdf:assert len(pdf.pages)==count
 font=ROOT/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf';call('canvas',['create-reusable-canvas',out/'canvas.ofd',normalized_dir/'t0-d2.png',font]);call('canvas-pdf',['convert-pdf',out/'canvas.ofd',out/'canvas.pdf']);call('canvas-native',['render',out/'canvas.ofd',1,400,360,out/'preview.png'])
 with PdfReader(out/'canvas.pdf')as pdf:assert len(pdf.pages)==3 and all('中文绘制测试'in ''.join(p.extract_text().split())for p in pdf.pages)
 if not a.smoke:
  for tool in ['pdftocairo','pdftoppm']:
   p=subprocess.run([tool,'-f','1','-l','1','-singlefile','-png','-scale-to-x','400','-scale-to-y','360',out/'canvas.pdf',out/tool],capture_output=True,timeout=120);(out/(tool+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
   with Image.open(out/(tool+'.png'))as im:assert im.size==(400,360)
 # Minimal causal controls: same source samples, all representative keys, both interlace modes.
 # Tool outputs remain untouched. The metadata-rescaled Pillow copy is a separate experiment only.
 causal=None;java_original=None
 if not a.smoke:
  controls=out/'minimal-controls';controls.mkdir();control_rows=[]
  for depth in[1,2,4,8]:
   maximum=(1<<depth)-1;samples=[0,1,maximum,0 if depth==1 else 2]
   for key in sorted({0,1,maximum}):
    for interlace in[0,1]:
     name=f'd{depth}-key{key}-i{interlace}';b,_=fixture.encode(4,1,0,depth,samples,alpha=list(struct.pack('>H',key)),interlace=interlace);path=controls/(name+'.png');path.write_bytes(b);expected=bytes(v for n in samples for v in[n*255//maximum]*3+[0 if n==key else 255])
     with Image.open(path)as im:
      im.load();original=im.convert('RGBA').tobytes();reported=im.info.get('transparency');copy=im.copy();copy.info['transparency']=key*255//maximum;rescaled=copy.convert('RGBA').tobytes()
     assert rescaled==expected
     assert original==bytes(v for n in samples for v in[n*255//maximum]*3+[0 if n*255//maximum==reported else 255])
     call('minimal-'+name,['decode-png',path,controls/(name+'-product.png')])
     with Image.open(controls/(name+'-product.png'))as im:assert im.tobytes()==expected
     control_rows.append(dict(name=name,path=str(path),depth=depth,key=key,interlace=interlace,samples=samples,expectedRGBA=list(expected),inputSHA256=sha(b),pillowReportedKey=reported,pillowOriginal=metric(original,expected),separateMetadataRescaleControl=metric(rescaled,expected)))
  classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir()
  paths=[*inputs,*[normalized_dir/p.name for p in inputs],*[Path(r['path'])for r in control_rows]]
  for label,args in [('javac',['-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',classes,Path(__file__).with_name('PngAdam7Oracle.java')]),('java',['-Djava.awt.headless=true','-cp',classes,'PngAdam7Oracle',*paths])]:
   p=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),*map(str,args)],capture_output=True,timeout=120);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);assert p.returncode==0,p.stderr
  lines=(out/'java.stdout').read_text().splitlines();assert len(lines)==42+len(control_rows);java_original=[]
  for line,r in zip(lines[:21],cases):
   name,w,h,bands,data=line.split('|');raw=base64.b64decode(data)
   if r['type']==0:
    assert int(bands)==2 and raw[::2]==bytes(r['rgba'][::4]);java_original.append(dict(name=r['name'],**metric(raw[1::2],bytes(r['rgba'][3::4]))))
  assert [(r['name'],r['channels'],r['max'])for r in java_original if not r['zeroTolerancePassed']]==[('t0-d1',72,255),('t0-d2',36,255),('t0-d4',9,255)]
  for line,r in zip(lines[21:42],cases):
   name,w,h,bands,data=line.split('|');assert int(bands)==4 and base64.b64decode(data)==bytes(r['rgba'])
  for line,r in zip(lines[42:],control_rows):
   name,w,h,bands,data=line.split('|');raw=base64.b64decode(data);assert int(bands)==2 and raw[::2]==bytes(r['expectedRGBA'][::4]);r['javaOriginal']=metric(raw[1::2],bytes(r['expectedRGBA'][3::4]));scaled=[n*255//((1<<r['depth'])-1)for n in r['samples']];assert raw[1::2]==bytes(0 if v==r['key']else 255 for v in scaled)
  causal=dict(actualMinimalControls=len(control_rows),actualInterlacePairs=11,rows=control_rows,javaBeforeCompareScalingModelActuallyMatchesAllControls=True,separatePillowMetadataRescaleControlsAllExact=True,originalToolOutputsNotModified=True,pillowVersion=PIL.__version__,javaVersionScope='Debian21.0.12.1 only',bytecodeEvidenceSealedSeparately=True)
  (out/'gray-trns-causal-controls.json').write_text(json.dumps(causal,indent=2)+'\n')
 sample=ROOT/'samples/documents/png-normalization'
 if not a.preflight:
  replay=json.loads((sample/'replay.json').read_text())
  for r in replay['files']:assert(sample/r['path']).stat().st_size==r['bytes']and sha((sample/r['path']).read_bytes())==r['sha256']
  for name in['canvas.ofd','canvas.pdf','preview.png','normalized.ofd','normalized.pdf']:assert(out/name).read_bytes()==(sample/name).read_bytes()
 report=dict(passed=True,actualCleanPublishedCLI=True,smoke=a.smoke,calls=calls,actual21NormalizedRGBA8PillowExact=True,actualOriginalPillowZeroGates=pillow_original,actualOriginalJavaGrayAlphaZeroGates=java_original,actual21NormalizedJavaRGBA8Exact=not a.smoke,javaEvidenceInheritedWhenSmoke=a.smoke,renderEvidenceInheritedWhenSmoke=a.smoke,actual22OriginalAndNormalizedPDFRGBSMaskPagesExact=True,actualSameNativeBytesBeforeAndAfterNormalization=True,nativeEqualityScope=dict(page=2,size=[68,36],comparedPages=1),actualSourceBytesLegacyAndJPEGPreserved=True,actualDistinctAssetAndRepeatedOccurrenceAccounting=True,actual23Edited45MergedAndChineseThreePageCanvas=True,actualMinimalControlCount=causal['actualMinimalControls']if causal else 0,actualCommittedSampleReproduced=not a.preflight,originalFiveZeroToleranceFailuresRetained=True,fullVisualAcceptancePassed=False,originalAllHistoricalFailureRecordsAndThresholdsRetained=True,signature='NOT_VERIFIED',SDKCalls=0,browserCalls=0,HTMLProbeCalls=0,pushAttempted=False)
 (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(dict(passed=True,calls=len(calls),normalizedExactCases=21,minimalControls=report['actualMinimalControlCount'],originalPillowFailures=2,originalJavaFailures=3 if java_original else'Inherited',fullVisualAcceptancePassed=False)))
if __name__=='__main__':
 p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--java-root',type=Path);p.add_argument('--smoke',action='store_true');p.add_argument('--preflight',action='store_true');run(p.parse_args())
