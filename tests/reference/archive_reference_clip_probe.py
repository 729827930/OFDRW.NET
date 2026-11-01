#!/usr/bin/env python3
"""Independent lexical/rectangle oracle and offline Chinese published CLI workflow.

No Java-runtime, URI execution, payload fetch or full archival conformance claim.
"""
from pathlib import Path
import argparse,copy,hashlib,json,os,posixpath,re,subprocess,time,zipfile
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',required=True,type=Path);p.add_argument('--output',required=True,type=Path);a=p.parse_args()
R=Path(__file__).resolve().parents[2];w=a.output.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty-path').mkdir()
exe=a.published.resolve()/'Ofdrw.Cli';env=dict(DOTNET_ROOT=os.environ['DOTNET_ROOT'],PATH=str(w/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);calls=[];cases=[];start=time.monotonic()
report=dict(passed=False,commands=calls,cases=cases,scope='23 bounded diagnostic IDs, not full OFD-A/self-containment/effective clipping/schema/crypto verification',oracle='Independent Python ZIP/XML/URI lexical predicate, shoelace geometry, pypdf text and Cairo/native before-after pixels')
with zipfile.ZipFile(R/'samples/documents/archive-preflight/source.ofd')as z:base={n:z.read(n)for n in z.namelist()}
docpart=E.fromstring(base['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;docbase=posixpath.dirname(docpart)
def xml(n):return E.tostring(n,encoding='utf-8',xml_declaration=True)
def change(parts,name,fn):
 out=dict(parts);n=E.fromstring(out[name]);fn(n);out[name]=xml(n);return out
def save(name,parts):
 f=w/(name+'.ofd')
 with zipfile.ZipFile(f,'x',compression=zipfile.ZIP_STORED)as z:
  for n,v in sorted(parts.items()):z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),v)
 return f
def run(args,expected=0,parse=False,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=w/'clean',env=(os.environ if external else env),capture_output=True,timeout=120);i=len(calls)
 (w/f'call-{i:03d}.stdout').write_bytes(r.stdout);(w/f'call-{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),external=external,exitCode=r.returncode,expected=expected,stdoutSHA256=hashlib.sha256(r.stdout).hexdigest(),stderrSHA256=hashlib.sha256(r.stderr).hexdigest()))
 assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.returncode,r.stderr[:1000]);assert expected!=1 or not r.stdout
 return json.loads(r.stdout)if parse else r.stdout
def check(name,parts,id,state):
 f=save(name,parts);raw=f.read_bytes();r=run(['inspect-archive',f,'--rules',id],2 if state in['Failed','Violated']else 0,True);row=next(v for v in r['Rules']if v['Rule']==id)
 assert row['Status']==state and len(r['Rules'])==23 and not r['NotImplementedRules'] and not r['FullConformanceChecked']and r['CryptographicSignatureStatus']=='NOT_VERIFIED',(name,row)
 assert not r['Usage']['ImageParts']and f.read_bytes()==raw;cases.append(dict(name=name,rule=id,state=state));return f,r
def resource_parts(raw,basis='/'):
 parts=dict(base);res=E.Element(q+'Res',BaseLoc=basis);font=E.SubElement(E.SubElement(res,q+'Fonts'),q+'Font',ID='800001');E.SubElement(font,q+'FontFile').text=raw
 def add(n):E.SubElement(n.find(q+'CommonData'),q+'PublicRes').text='Archive105/Res.xml'
 parts=change(parts,docpart,add);parts[docbase+'/Archive105/Res.xml']=xml(res);return parts
def clipped(parts,raw):
 d=E.fromstring(parts[docpart]);ref=d.find(q+'Pages')[0];part=posixpath.normpath(posixpath.join(docbase,ref.get('BaseLoc')))
 def add(n):
  obj=next(x for x in n.iter()if x.tag==q+'TextObject');clips=E.SubElement(obj,q+'Clips',TransFlag='true');clip=E.SubElement(clips,q+'Clip');area=E.SubElement(clip,q+'Area');path=E.SubElement(area,q+'Path',Stroke='false',Fill='true');E.SubElement(path,q+'AbbreviatedData').text=raw
 return change(parts,part,add),part
try:
 for i,raw in enumerate(['https://invalid.example/NO-FETCH','file:///NO-READ.pfx','data:opaque','C:/NO-READ','//host/share','\\\\host\\share','../../outside']):
  assert bool(re.match(r'^[A-Za-z][A-Za-z0-9+.-]*:',raw))or raw.startswith(('//','\\'))or posixpath.normpath(raw).startswith('../')
  check('external-'+str(i),resource_parts(raw),'EXTERNAL_RESOURCE','Violated')
 for i,raw in enumerate(['/assets/NO-READ.pfx','literal%2e%2e.bin','assets/font.bin']):check('local-'+str(i),resource_parts(raw),'EXTERNAL_RESOURCE','Passed')
 check('external-base',resource_parts('../not-open','https://invalid.example/base'),'EXTERNAL_RESOURCE','Violated')
 # ICC is an attribute relative to Res.BaseLoc; it is never decoded.
 parts=resource_parts('font.bin');name=docbase+'/Archive105/Res.xml';n=E.fromstring(parts[name]);E.SubElement(E.SubElement(n,q+'ColorSpaces'),q+'ColorSpace',ID='800002',Profile='file:///NO-READ.der');parts[name]=xml(n);check('external-profile',parts,'EXTERNAL_RESOURCE','Violated')
 parts=dict(base);parts['orphan.xml']=b'<!DOCTYPE x [<!ENTITY e SYSTEM "file:///NO-READ">]><x>&e;</x>';check('orphan-not-read',parts,'EXTERNAL_RESOURCE','Passed')
 # Declared binary remains opaque even when its CRC is corrupt.
 parts=resource_parts('payload.bin');parts['payload.bin']=b'OPAQUE105-CRC-CONTROL';f=save('crc-original',parts);b=f.read_bytes();at=b.index(parts['payload.bin']);bad=w/'opaque-crc.ofd';bad.write_bytes(b[:at]+b'X'+b[at+1:]);r=run(['inspect-archive',bad,'--rules','EXTERNAL_RESOURCE'],parse=True);assert r['SelectedRulesPassed']
 try:
  with zipfile.ZipFile(bad)as z:z.read('payload.bin')
 except zipfile.BadZipFile:pass
 else:raise AssertionError('Independent CRC control failed')
 # Rectangle degeneracy is checked independently with a polygon area formula.
 for i,(points,state)in enumerate([([(0,0),(4,0),(4,3),(0,3)],'Passed'),([(0,0),(0,0),(0,3),(0,3)],'Warning'),([(2,2)]*4,'Warning'),([(0,0),(0,3),(-4,3),(-4,0)],'Passed')]):
  area=abs(sum(points[j][0]*points[(j+1)%4][1]-points[(j+1)%4][0]*points[j][1]for j in range(4)))/2;assert (area==0)==(state=='Warning')
  raw='M '+' L '.join(' '.join(map(str,v))for v in points)+' C';parts,_=clipped(base,raw);check('rect-'+str(i),parts,'CLIP_AREA',state)
 for i,raw in enumerate(['M 0 0 Q 1 1 2 2 C','M NaN 0 L 4 0 L 4 3 L 0 3 C','M 0 0 L 4 0 L 2 3 L 0 3 C','M 0 0 L 4 0 L 4 3 L 0 3']):
  parts,_=clipped(base,raw);check('unsupported-'+str(i),parts,'CLIP_AREA','Failed')
 # A zero rectangle union a covering rectangle must keep content visible.
 parts,first=clipped(base,'M -1000 -1000 L 1000 -1000 L 1000 1000 L -1000 1000 C')
 def zero(n):
  clip=n.find('.//'+q+'Clips/'+q+'Clip');area=E.SubElement(clip,q+'Area');path=E.SubElement(area,q+'Path',Stroke='false',Fill='true');E.SubElement(path,q+'AbbreviatedData').text='M 0 0 L 0 0 L 0 3 L 0 3 C'
 parts=change(parts,first,zero);source,r=check('source',parts,'CLIP_AREA','Warning');assert len(next(v for v in r['Rules']if v['Rule']=='CLIP_AREA')['Issues'])==1
 selected=run(['inspect-archive',source,'--rules','EXTERNAL_RESOURCE,CLIP_AREA'],parse=True);(w/'selected-report.json').write_text(json.dumps(selected,indent=2)+'\n');assert selected['SelectedRulesPassed']
 baseline=save('baseline',base)
 for name,f in [('source',source),('baseline',baseline)]:run(['convert-pdf',f,w/(name+'.pdf')]);run(['render',f,1,240,200,w/(name+'.png')])
 left=PdfReader(w/'source.pdf');right=PdfReader(w/'baseline.pdf');text=lambda p:(p.extract_text()or'').replace(' ','').replace('\n','')
 assert len(left.pages)==len(right.pages)==4 and[text(p)for p in left.pages]==[text(p)for p in right.pages]and any('中文'in text(p)for p in left.pages)
 assert Image.open(w/'source.png').convert('RGB').tobytes()==Image.open(w/'baseline.png').convert('RGB').tobytes()
 for name in['source','baseline']:run(['/usr/bin/pdftocairo','-f','1','-singlefile','-scale-to-x','240','-scale-to-y','200','-png',w/(name+'.pdf'),w/(name+'-cairo')],external=True)
 leftPixels=Image.open(w/'source-cairo.png').convert('RGB').tobytes();rightPixels=Image.open(w/'baseline-cairo.png').convert('RGB').tobytes();delta=[abs(x-y)for x,y in zip(leftPixels,rightPixels)];visual=dict(passed=leftPixels==rightPixels,tolerance=0,differingChannels=sum(v!=0 for v in delta),maximumChannelError=max(delta),scope='Original text-object covering/degenerate union control, Cairo240x200; no renderer change or relaxed threshold');report['cairoOriginalZeroDifferenceGate']=visual
 plan=w/'merge.json';plan.write_text(json.dumps(dict(selections=[dict(source=1,document=1,pages=[2,1]),dict(source=1,document=1,pages=[1])])));run(['merge-pages',plan,w/'merged.ofd',source]);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);assert[text(p)for p in PdfReader(w/'merged.pdf').pages]==[text(left.pages[i-1])for i in[2,1,1]]
 run(['inspect-archive',w/'merged.ofd','--rules','EXTERNAL_RESOURCE,CLIP_AREA'],parse=True);run(['convert-pdf',source,w/'source.pdf'],1)
 signed=change(parts,'OFD.xml',lambda n:E.SubElement(n.find(q+'DocBody'),q+'Signatures').__setattr__('text','NO-READ.pfx'));s=save('signed',signed)
 for ids in['EXTERNAL_RESOURCE','CLIP_AREA','SIGNATURE,CLIP_AREA']:run(['inspect-archive',s,'--rules',ids],1)
 assert not list((w/'clean').iterdir());report.update(passed=visual['passed'],functionalPassed=True,visualPassed=visual['passed'],realChinesePages=4,independentPDFTextExact=True,nativeBeforeAfterPixelsExact=True,actualDuplicateAndSelectionMergeTextOrderExact=True,opaqueBinaryBadCRCNotRead=True,zeroAreaDoesNotImplyInvisible=True,GUIUntested=True)
finally:report['elapsedSeconds']=time.monotonic()-start;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps(dict(passed=report['passed'],commands=len(calls),cases=len(cases))))
