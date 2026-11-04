#!/usr/bin/env python3
"""Frozen old CLI reproduction and output-ordinal controls with FontTools/pypdf.
No network/browser; Java references original lookup, not full AWT pixel parity.
"""
import argparse,copy,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for name in ['published','old-published','java-classpath','output']:p.add_argument('--'+name,required=True)
p.add_argument('--resume-controls',action='store_true')
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=Path(a.output).resolve();out.mkdir(exist_ok=a.resume_controls);(out/'clean').mkdir(exist_ok=a.resume_controls);(out/'empty-path').mkdir(exist_ok=a.resume_controls);q='{http://www.ofdspec.org/2016}'
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,checks=[],oldZeroDifferenceGates=[],nativePairs=[],pdfBackendPairs=[],originalSourceUnicode=[],positions=[],fullLibraryVisualAcceptancePassed=False,pixelTolerance=0,oldVisualFailureGatesInherited=True,signatureStatus='NOT_VERIFIED')
def run(*args,old=False,external=False,exit=0):
 cmd=list(map(str,args))if external else[str(Path(a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)]
 s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['checks'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s.stdout
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def pixels(path):return Image.open(path).convert('RGB').tobytes()
def text(path):return[''.join((p.extract_text()or'').split())for p in PdfReader(path,strict=True).pages]
def svg(e):return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='data-ofd-source-text'),e.text,[svg(c)for c in e])
try:
 if a.resume_controls:
  saved=(out/'report.json').read_bytes();prior=next(out/('report-prior-failed-'+str(n)+'.json')for n in range(1,9)if not(out/('report-prior-failed-'+str(n)+'.json')).exists());prior.write_bytes(saved);r=json.loads(saved);assert r['passed']is False and len(r['nativePairs'])==6 and len(r['pdfBackendPairs'])==12
 else:
  # The old sample writer is unchanged; seeds contain the same embedded licensed font.
  run('create-glyph-batch',font,out/'seed.ofd',old=True);run('create-glyph-batch',font,out/'seed-control.ofd','--nominal-control',old=True)
  seeds=[parts(out/'seed.ofd'),parts(out/'seed-control.ofd')]
  # source, nominal, X/Y, deltas. Map positions/counts address UTF16, not scalar indices.
  cases=[
   ('adjacent',[('ABCD','中文','0','14','12 13 14','2 7 9')],[(0,2,'中'),(2,2,'文')],0),
   ('mixed',[('XABYCDZ','X中Y文Z','0','14','8 9 10 11 12 13','1 -2 3 -4 5 6')],[(1,2,'中'),(4,2,'文')],0),
   ('codes',[('AB','中','0','10','5','0'),('CDX','文X','25','14','9 17','2 6'),('','','12','17','',''),('EFY','AY',None,None,'7 19','1 4')],[(0,2,'中'),(2,2,'文'),(5,2,'A')],0),
   ('supplementary',[('A\U0001f600BCD','A中文D','0','14','8 9 10 11','0 1 -1 2')],[(1,2,'中'),(3,2,'文')],0),
   ('empty',[('ABCD',' 中','0','14','12 13 14','2 7 9')],[(0,2,' '),(2,2,'中')],0),
   ('repeat90',[('ABCD','中文','12','14','g 3 11','g 3 2')],[(0,2,'中'),(2,2,'文')],90)
  ]
  with TTFont(font)as ft:
   cmap=ft.getBestCmap();gid=lambda c:ft.getGlyphID(cmap[ord(c)])
   for name,codes,maps,direction in cases:
    for control,seed in enumerate(seeds):
     raw=dict(seed);page=E.fromstring(raw['Doc_0/Pages/Page_0/Content.xml']);owner=next(page.iter(q+'TextObject'));owner.set('CharDirection',str(direction));owner.set('HScale','.75')
     for c in list(owner):
      if c.tag in[q+'TextCode',q+'CGTransform']:owner.remove(c)
     if not control:
      for pos,count,target in maps:
       cg=E.SubElement(owner,q+'CGTransform',CodePosition=str(pos),CodeCount=str(count),GlyphCount='1');E.SubElement(cg,q+'Glyphs').text=str(gid(target))
     for source,nominal,x,y,dx,dy in codes:
      attrs={'DeltaX':dx,'DeltaY':dy}
      if x is not None:attrs['X']=x
      if y is not None:attrs['Y']=y
      E.SubElement(owner,q+'TextCode',attrs).text=nominal if control else source
     raw['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page,encoding='utf-8',xml_declaration=True);write(out/(name+('-control'if control else'')+'.ofd'),raw)
    source=out/(name+'.ofd');control=out/(name+'-control.ofd')
    java=json.loads(run('/usr/bin/java','-cp',a.java_classpath,'GlyphClusterPositionOracle',source,external=True));assert len(java)==sum(len(c[1])for c in codes)
    # Independently accumulate the caller's finite deltas by output ordinal in Python.
    expected=[];offset=0;ox=oy=0
    def delta(raw):
     t=raw.split();v=[];i=0
     while i<len(t):
      n=1
      if t[i]=='g':n=int(t[i+1]);i+=2
      v.extend([float(t[i])]*n);i+=1
     return v
    for ci,(value,nominal,x,y,dx,dy)in enumerate(codes):
     ox=ox if x is None else float(x);oy=oy if y is None else float(y);xx,yy=ox,oy;xs,ys=delta(dx),delta(dy);local=0
     while local<len(value.encode('utf-16-le'))//2:
      m=next((m for m in maps if m[0]==offset),None);count=m[1]if m else 1;glyph=gid(m[2])if m else-1;ordinal=sum(e[0]==ci for e in expected)
      if ordinal:xx+=xs[min(ordinal-1,len(xs)-1)]if xs else 0;yy+=ys[min(ordinal-1,len(ys)-1)]if ys else 0
      expected.append([ci,offset,count,glyph,xx,yy]);offset+=count;local+=count
    assert java==expected;r['positions'].append(dict(case=name,originalLookupPlusOrdinalArithmetic=java))
    for label,path in[(name,source),(name+'-control',control)]:
     run('render',path,1,400,320,out/(label+'.png'));run('convert-pdf',path,out/(label+'.pdf'));run('export-svg',path,1,4,out/(label+'.svg'))
    assert pixels(out/(name+'.png'))==pixels(out/(name+'-control.png'));r['nativePairs'].append(name)
    assert svg(E.parse(out/(name+'.svg')).getroot())==svg(E.parse(out/(name+'-control.svg')).getroot())
    expectedText=''.join(c[0]for c in codes)+'AABC';assert text(out/(name+'.pdf'))[0]==''.join(expectedText.split());r['originalSourceUnicode'].append(dict(case=name,text=expectedText))
    for tool in['pdftocairo','pdftoppm']:
     for label in[name,name+'-control']:run('/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-scale-to-x',400,'-scale-to-y',320,'-png',out/(label+'.pdf'),out/(label+'-'+tool),external=True)
     assert pixels(out/(name+'-'+tool+'.png'))==pixels(out/(name+'-control-'+tool+'.png'));r['pdfBackendPairs'].append([name,tool])
    # Retain actual old failures, using identical source/control packages and threshold0.
    if name=='adjacent':
     for label,path in[('old-source',source),('old-control',control)]:run('render',path,1,400,320,out/(label+'.png'),old=True);run('convert-pdf',path,out/(label+'.pdf'),old=True)
     aa,bb=pixels(out/'old-source.png'),pixels(out/'old-control.png');different=sum(x!=y for x,y in zip(aa,bb));maximum=max(abs(x-y)for x,y in zip(aa,bb));assert different>0;r['oldZeroDifferenceGates'].append(dict(scope='native-adjacent',passed=False,differingChannels=different,maxDifference=maximum,tolerance=0,sourceSHA256=hashlib.sha256(source.read_bytes()).hexdigest()))
 # Both no-map and existing one-glyph-per-code shaped output must remain byte identical.
 for mode in['plain','shaped','equal-batch']:
  for old in[False,True]:
   label=mode+('-old'if old else'-new');target=out/(label+'.ofd')
   args=['create-writer-links',font,target,'--body-only']if mode=='plain'else['create-drawing',root/'tests/Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf',target]if mode=='shaped'else['create-glyph-batch',font,target]
   if not a.resume_controls or not target.exists():run(*args,old=old)
   if not a.resume_controls or not(out/(label+'.png')).exists():run('render',target,1,400,320,out/(label+'.png'),old=old)
  if mode=='shaped':
   oldparts=parts(out/(mode+'-old.ofd'));newparts=parts(out/(mode+'-new.ofd'));assert oldparts.keys()==newparts.keys();assert all(oldparts[n]==newparts[n]for n in oldparts if n!='OFD.xml')
   x,y=E.fromstring(oldparts['OFD.xml']),E.fromstring(newparts['OFD.xml']);xx,yy=x.find('.//'+q+'DocID'),y.find('.//'+q+'DocID');assert xx.text!=yy.text;xx.text=yy.text='ONLY_NONDETERMINISTIC_DOCID';assert E.tostring(x)==E.tostring(y);r['shapedRawZipBytesEqual']=False;r['shapedDifferenceOnlyFreshDocID']=True
  else:assert(out/(mode+'-old.ofd')).read_bytes()==(out/(mode+'-new.ofd')).read_bytes()
  assert pixels(out/(mode+'-old.png'))==pixels(out/(mode+'-new.png'))
 # Actual visible path matrices avoid mistaking compact TJ runs for one glyph.
 # Skip only font outlines independently proved empty, while retaining their positions.
 r['actualPDFVisiblePositions']=[]
 from fontTools.pens.recordingPen import RecordingPen
 from decimal import Decimal
 with TTFont(font)as ft:
  glyphset=ft.getGlyphSet();cmap=ft.getBestCmap()
  for evidence in r['positions']:
   source=parts(out/(evidence['case']+'.ofd'));owner=next(E.fromstring(source['Doc_0/Pages/Page_0/Content.xml']).iter(q+'TextObject'));value=''.join(c.text or ''for c in owner.findall(q+'TextCode')).encode('utf-16-le');expected=[]
   for ci,start,count,gid,x,y in evidence['originalLookupPlusOrdinalArithmetic']:
    if gid<0:gid=ft.getGlyphID(cmap[ord(value[start*2:(start+count)*2].decode('utf-16-le'))])
    pen=RecordingPen();glyphset[ft.getGlyphName(gid)].draw(pen)
    if pen.value:expected.append([x,y])
   size=Decimal(owner.attrib['Size'])/ft['head'].unitsPerEm;h=Decimal(owner.attrib['HScale']);direction=int(owner.attrib['CharDirection']);linear=[size*h,Decimal(0),Decimal(0),-size]if direction==0 else[Decimal(0),size*h,size,Decimal(0)];xy=[]
   for operands,op in PdfReader(out/(evidence['case']+'.pdf'),strict=True).pages[0].get_contents().operations:
    if op==b'BT':break
    if op==b'cm'and[Decimal(str(v))for v in operands[:4]]==linear:xy.append([float(operands[-2]),float(operands[-1])])
   assert xy==expected,(evidence['case'],xy,expected);r['actualPDFVisiblePositions'].append(dict(case=evidence['case'],positions=xy))
 # Reject the formerly ambiguous cluster crossing TextCodes before creating output.
 bad=parts(out/'adjacent.ofd');page=E.fromstring(bad['Doc_0/Pages/Page_0/Content.xml']);owner=next(page.iter(q+'TextObject'));owner.find(q+'TextCode').text='A';E.SubElement(owner,q+'TextCode',X='40',Y='20',DeltaX='4').text='BCD';bad['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page,encoding='utf-8');write(out/'cross-code.ofd',bad)
 for cmd,suffix in[('render','.png'),('convert-pdf','.pdf'),('export-svg','.svg')]:
  target=out/('bad'+suffix);args=[cmd,out/'cross-code.ofd',1,400,320,target]if cmd=='render'else[cmd,out/'cross-code.ofd',target]if cmd=='convert-pdf'else[cmd,out/'cross-code.ofd',1,4,target];run(*args,exit=1);assert not target.exists()
 r.update(passed=True,sourceUnicodePreserved=True,svgTreesEqualIgnoringOnlySourceUnicodeMetadata=True,legacyPlainAndEqualBatchRawZipAndNativeUnchanged=True,legacyShapedDrawingPartsAndNativeUnchangedExceptRandomDocID=True,javaOracleScope='Direct original CGTransformMap/model lookup plus independent output-ordinal arithmetic; not actual AWT pixel rendering.',noFullRestoreOrBundle=True)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['checks','positions']},ensure_ascii=False))
