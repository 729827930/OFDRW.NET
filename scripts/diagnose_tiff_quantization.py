#!/usr/bin/env python3
"""Reproduce original zero-threshold TIFF failures, then isolate Q16->8 steps.
No product source/output or frozen expected/failed reference is changed. All
alternative command order/raw-depth runs are controls, never replacement gates.
"""
from pathlib import Path
from decimal import Decimal,localcontext,ROUND_HALF_UP,ROUND_FLOOR
import argparse,hashlib,json,os,struct,subprocess,zlib
from PIL import Image
if not __debug__:raise RuntimeError('Do not disable diagnostic assertions')
ROOT=Path(__file__).resolve().parents[1];F=ROOT/'tests/Ofdrw.Tests/Fixtures/Tiff';ORIGINAL=ROOT/'tests/Ofdrw.Tests/Fixtures/TiffMagickOriginal'
def sha(b):return hashlib.sha256(b).hexdigest()
def curve(n):
 with localcontext()as c:
  c.prec=80;x=Decimal(n)/255
  if n in[0,255]:return x
  return x*Decimal('12.92')if x<=Decimal('0.0031308')else Decimal('1.055')*x**(Decimal(5)/12)-Decimal('0.055')
def nearest(v):return int(v.to_integral_value(rounding=ROUND_HALF_UP))
def scalar_rgba(values):return bytes(c for v in values for c in[v,v,v,255])
def png_chunks(data):
 assert data.startswith(b'\x89PNG\r\n\x1a\n');at=8;rows=[]
 while at<len(data):
  size=int.from_bytes(data[at:at+4],'big');tag=data[at+4:at+8];body=data[at+8:at+8+size];assert at+12+size<=len(data)and zlib.crc32(tag+body)==int.from_bytes(data[at+8+size:at+12+size],'big');name=tag.decode('ascii');key=body.split(b'\0',1)[0].decode('ascii')if tag==b'tEXt'else'';rows.append(dict(tag=name,key=key,bytes=size,sha256=sha(body),volatileTimestamp=name=='tIME'or name=='tEXt'and key in['date:create','date:modify','date:timestamp']));at+=size+12
 assert at==len(data)and rows[-1]['tag']=='IEND';return rows

def main():
 p=argparse.ArgumentParser()
 for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
 a=p.parse_args();guard=Path('/tmp/ofdrw-env42.sh');assert sha(guard.read_bytes())=='8218f05eef2abb703ff9ff5b4e1a10126fa80e42dbfae311008e9cd8516e472c'and os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')=='false'and os.environ.get('DOTNET_CLI_HOME')=='/tmp/ofdrw-dotnet-home','Use env42 with explicit certificatefalse and existing CLI Home before any test work';w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();classes=w/'java-classes';classes.mkdir()
 env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
 report=dict(guardScriptSHA256=sha(guard.read_bytes()),SDKEnvironment={k:os.environ[k]for k in['DOTNET_GENERATE_ASPNET_CERTIFICATE','DOTNET_CLI_HOME']},diagnosticsPassed=False,originalMagickPassed=False,threshold=0,productImplementationChanged=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,checks=[],cases=[],controls=[])
 def run(args,product=False):
  cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)]if product else list(map(str,args));r=subprocess.run(cmd,cwd=w/'clean',env=env if product else os.environ,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=r.returncode,stderr=r.stderr));assert r.returncode==0,(cmd,r.stderr);return r.stdout
 try:
  version=run(['/usr/bin/convert','--version']);assert'ImageMagick 7.1.1-43 Q16 'in version and'HDRI'not in version
  report.update(magickVersion=version,magickExecutableSHA256=sha(Path('/usr/bin/convert').resolve().read_bytes()),scope='Measured ImageMagick7.1.1-43 non-HDRI Q16 explicit post-transfer-depth8 pipeline; not all Magick builds/defaults')
  records=json.loads((F/'provenance.json').read_text())['records']+[dict(file=f'gray-ramp-p{photo}.tif',photo=photo,sha256=sha((F/f'gray-ramp-p{photo}.tif').read_bytes()))for photo in[0,1]]
  frozen=json.loads((ORIGINAL/'cases.json').read_text());assert frozen['threshold']==0 and not frozen['originalPassed']and len(frozen['records'])==14;old={v['file']:v for v in frozen['records']}
  run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,ROOT/'tests/reference/TiffImageIOReference.java'])
  j=run(['/usr/bin/java','-cp',classes,'TiffImageIOReference',*[F/v['file']for v in records]]);(w/'java-original.jsonl').write_text(j);java={v['file']:v for v in map(json.loads,j.splitlines())};assert len(java)==26
  with localcontext()as context:
   context.prec=80
   q16=[nearest(curve(v)*65535)for v in range(256)];q8=[nearest(curve(v)*255)for v in range(256)];floor=[int((curve(v)*255).to_integral_value(rounding=ROUND_FLOOR))for v in range(256)];two=[v//257 for v in q16]
  assert sum(a!=b for a,b in zip(q8,two))==121
  report['independentDecimalModel']=dict(precision=80,rounding='nearest positive half-up',q16=q16,productNearest8=q8,magickPostDepth8=two,originalFailingScalarValues=[i for i in range(256)if q8[i]!=two[i]],twoStageVersusExactDirectFloorIndices=[i for i in range(256)if two[i]!=floor[i]],endpointsExplicitlyExact=True)
  # External raw-Q16 controls isolate SetImageDepth over its entire unsigned domain.
  # They do not add any product TIFF depth/format support.
  ramp=w/'all65536-quantums.raw16';ramp.write_bytes(struct.pack('>65536H',*range(65536)))
  for label,operations in [('identity',[]),('depth8-then16',['-depth','8','-depth','16'])]:
   dest=w/('all65536-'+label+'.raw16');run(['/usr/bin/convert','-size','256x256','-depth','16','-endian','MSB','gray:'+str(ramp),*operations,'-endian','MSB','gray:'+str(dest)]);values=struct.unpack('>65536H',dest.read_bytes());predicted=range(65536)if label=='identity'else[(v//257)*257 for v in range(65536)];assert all(a==b for a,b in zip(values,predicted))and len(values)==65536
   report['controls'].append(dict(label=label,fullUnsignedQ16Domain=65536,actualExact=True,inputSHA256=sha(ramp.read_bytes()),outputSHA256=sha(dest.read_bytes())))
  for row in records:
   path=F/row['file'];assert sha(path.read_bytes())==row['sha256'];raw=Image.open(path.with_suffix('.png')).convert('RGBA');expected=Image.open(path.with_suffix('.srgb.png')).convert('RGBA');rgba=raw.tobytes();width,height=raw.size;gray=row['photo']!=2
   original=w/(path.stem+'-original.png');prefix=['/usr/bin/convert',path];transform=['-set','colorspace','RGB','-colorspace','sRGB']if gray else[]
   run([*prefix,*transform,*(['-depth','8']if gray else[]),original]);actual=Image.open(original).convert('RGBA').tobytes();expected_bytes=expected.tobytes();original_pass=actual==expected_bytes
   if path.name in old:
    prior=old[path.name];assert sha(path.read_bytes())==prior['inputSHA256']and sha(path.with_suffix('.srgb.png').read_bytes())==prior['expectedPNG_SHA256'];frozen_output=ORIGINAL/prior['rawOutputPreserved'];assert sha(frozen_output.read_bytes())==prior['originalByteSHA256']and Image.open(frozen_output).convert('RGBA').tobytes()==actual and not original_pass;frozen_chunks=png_chunks(frozen_output.read_bytes());new_chunks=png_chunks(original.read_bytes());assert[{k:v for k,v in c.items()if k!='volatileTimestamp'}for c in frozen_chunks if not c['volatileTimestamp']]==[{k:v for k,v in c.items()if k!='volatileTimestamp'}for c in new_chunks if not c['volatileTimestamp']]
   else:assert original_pass
   out=w/(path.stem+'-product.png');run(['decode-tiff',path,out],product=True);product=Image.open(out).convert('RGBA').tobytes();assert product==expected_bytes==bytes.fromhex(java[path.name]['rgbaHex'])
   coder='gray'if gray else'rgb';nchannels=1 if gray else 3;raw_values=[rgba[i]for i in range(0,len(rgba),4)]if gray else[v for i,v in enumerate(rgba)if i%4!=3]
   def raw16(label,args):
    dest=w/(path.stem+'-'+label+'.raw16');run([*prefix,*args,'-endian','MSB',coder+':'+str(dest)]);data=dest.read_bytes();assert len(data)==width*height*nchannels*2;return list(struct.unpack('>'+str(width*height*nchannels)+'H',data))
   decoded=raw16('decoded',['-depth','16']);assert decoded==[v*257 for v in raw_values]
   before=raw16('before-depth',[*transform,'-depth','16']);expected16=[q16[v]if gray else v*257 for v in raw_values];assert before==expected16
   after=raw16('after-depth',[*transform,'-depth','8','-depth','16']);assert after==[(v//257)*257 for v in before]
   ordered=raw16('depth-before-curve',(['-set','colorspace','RGB','-depth','8','-colorspace','sRGB','-depth','16']if gray else['-depth','8','-depth','16']));assert ordered==before
   projected=scalar_rgba([v//257 for v in before])if gray else bytes(c for i in range(0,len(before),3)for c in[before[i]//257,before[i+1]//257,before[i+2]//257,255]);assert actual==projected
   nearest_from16=[(v+128)//257 for v in before];projected_nearest=scalar_rgba(nearest_from16)if gray else bytes(c for i in range(0,len(before),3)for c in[nearest_from16[i],nearest_from16[i+1],nearest_from16[i+2],255]);assert product==projected_nearest
   mismatches=[i for i,(a,b)in enumerate(zip(actual,expected_bytes))if a!=b];maximum=max(abs(a-b)for a,b in zip(actual,expected_bytes));oldrow=old.get(path.name)
   if oldrow:assert len(mismatches)==oldrow['differingChannels']and maximum==oldrow['maximumChannelError']
   report['cases'].append(dict(file=path.name,photo=row['photo'],inputSHA256=sha(path.read_bytes()),expectedPNG_SHA256=sha(path.with_suffix('.srgb.png').read_bytes()),originalPNG_SHA256=sha(original.read_bytes()),frozenOriginalRGBAByteExact=oldrow is not None,originalEncodedPNGBytesNeverModified=True,PNGChunkMetadataOriginal=png_chunks((ORIGINAL/oldrow['rawOutputPreserved']).read_bytes())if oldrow else None,PNGChunkMetadataRerun=png_chunks(original.read_bytes()),originalEncodedContainerByteEqual=(ORIGINAL/oldrow['rawOutputPreserved']).read_bytes()==original.read_bytes()if oldrow else None,originalPassed=original_pass,threshold=0,differingChannels=len(mismatches),maximumChannelError=maximum,photometricDecodeAndGamma16StandardExact=True,postTransferDepth8EqualsFloorQuantumOver257=True,depth8BeforeTransferDoesNotLoseGamma16Precision=True,allOriginalFailuresPredictedWithoutChangingBytes=True,productAndJavaNearest8StandardExact=True))
  assert sum(not v['originalPassed']for v in report['cases'])==14
  report.update(diagnosticsPassed=True,originalCases=26,originalMagickFailures=14,originalMagickPasses=12,originalMagickPassed=False,all14FrozenOriginalRGBABytesReproduced=True,all14OriginalEncodedPNGBytesStillHashVerified=True,PNGContainerTimestampChangesRecordedSeparately=True,all26PhotometricAndGamma16StagesExact=True,all26PostTransferDepth8ExplainedByIntegerFloor=True,both256RampsFullyObserved=True,all65536QuantumDepthConversionsActuallyVerified=True,productAndJavaAll26Exact=True,allRuntimeChildrenAndReadHandlesClosed=True,noReferenceOutputCorrectedOrReplaced=True)
 finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
 print(json.dumps({k:v for k,v in report.items()if k not in['checks','cases','controls','independentDecimalModel','magickVersion']}))
if __name__=='__main__':main()
