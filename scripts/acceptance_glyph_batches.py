#!/usr/bin/env python3
"""Explicit glyph batches vs FontTools-selected nominal glyph controls; source Unicode stays distinct."""
import argparse,base64,copy,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for arg in ['published','old-published','java-output','output']:p.add_argument('--'+arg,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,checks=[],nativePairs=[],PDFBackendPairs=[],glyphDeclarations=[],fullLibraryVisualAcceptancePassed=False,oldVisualFailureGatesInherited=True,pixelTolerance=0,signatureStatus='NOT_VERIFIED',WindowsTested=False,macOSTested=False,GUIValidated=False)
def run(*args,exit=0,old=False,external=False):
 cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)]
 s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['checks'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write(name,data):
 path=out/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
 return path
def svg_tree(e):return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='data-ofd-source-text'),e.text,[svg_tree(c)for c in e])
def pdf_text(path):return[''.join((p.extract_text()or'').split())for p in PdfReader(path,strict=True).pages]
try:
 lines=a.java_output.read_text().splitlines();original=E.fromstring(base64.b64decode(lines[0]));assert original.attrib==dict(CodePosition='2',CodeCount='3',GlyphCount='3')and original.find(q+'Glyphs').text=='3 4 1'
 assert lines[1:]==['3|3|[3, 4, 1]','RAW_LOOKUP_ONLY_AT_DECLARATION_START','DUPLICATE_LAST_WINS:2','MISSING_POSITION_GETTER_THROWS:IllegalArgumentException']
 r['originalJavaBoundaries']=dict(rawLookupOnlyAtDeclarationStart=True,duplicatesLastWinsManagedRefuses=True,missingPositionGetterThrows=True,notGeneralPositioningOrShapingParity=True)
 source=out/'batch.ofd';control=out/'nominal.ofd';run('create-glyph-batch',font,source);run('create-glyph-batch',font,control,'--nominal-control');raw=parts(source)
 with TTFont(font)as ft:
  cmap=ft.getBestCmap();gid=lambda c:ft.getGlyphID(cmap[ord(c)])
  wanted={'中文A':(0,3),'文中B':(1,3),'中文':(0,2),'文A中':(0,3),'中文B':(0,3)};found=[]
  for name,b in raw.items():
   if not name.endswith('.xml'):continue
   for cg in E.fromstring(b).iter(q+'CGTransform'):
    ids=list(map(int,cg.find(q+'Glyphs').text.split()));position=int(cg.attrib['CodePosition']);count=int(cg.attrib['CodeCount']);choices=[s for s,(pos,n)in wanted.items()if(pos,n)==(position,count)and[gid(c)for c in s]==ids];assert len(choices)==1,(name,ids);found+=choices;r['glyphDeclarations'].append(dict(part=name,targetNominalGlyphs=choices[0],glyphIds=ids,sourceOffset=position))
  assert set(found)==set(wanted)and len(found)==5
 assert any(b'GlyphCount="3"'in b for n,b in raw.items()if n.endswith('.xml'))
 for label,path in [('batch',source),('nominal',control)]:
  run('inspect',path);run('convert-pdf',path,out/(label+'.pdf'))
  for n in[1,2]:run('render',path,n,400,320,out/(label+str(n)+'.png'));run('export-svg',path,n,4,out/(label+str(n)+'.svg'))
 assert pdf_text(out/'batch.pdf')==['ABCAABC','ABABCABC'];assert pdf_text(out/'nominal.pdf')!=pdf_text(out/'batch.pdf')
 for n in[1,2]:
  assert(out/('batch'+str(n)+'.png')).read_bytes()==(out/('nominal'+str(n)+'.png')).read_bytes();r['nativePairs'].append(['source',n]);assert svg_tree(E.parse(out/('batch'+str(n)+'.svg')).getroot())==svg_tree(E.parse(out/('nominal'+str(n)+'.svg')).getroot())
  for tool in['pdftocairo','pdftoppm']:
   for label in['batch','nominal']:run('/usr/bin/'+tool,'-f',n,'-l',n,'-singlefile','-scale-to-x',400,'-scale-to-y',320,'-png',out/(label+'.pdf'),out/(label+str(n)+'-'+tool),external=True)
   assert Image.open(out/('batch'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes()==Image.open(out/('nominal'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes();r['PDFBackendPairs'].append([n,tool])
 # Page edits/merges retain raw glyph mapping meaning and original Unicode.
 plan=out/'edit.json';plan.write_text(json.dumps(dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=3,degrees=90)])))
 for label,path in[('batch',source),('nominal',control)]:
  run('edit-ofd',plan,out/('edited-'+label+'.ofd'),path);run('convert-pdf',out/('edited-'+label+'.ofd'),out/('edited-'+label+'.pdf'));run('render',out/('edited-'+label+'.ofd'),3,320,400,out/('edited-'+label+'.png'))
  run('merge-ofd',out/('merged-'+label+'.ofd'),path,out/('edited-'+label+'.ofd'));run('convert-pdf',out/('merged-'+label+'.ofd'),out/('merged-'+label+'.pdf'));run('render',out/('merged-'+label+'.ofd'),5,320,400,out/('merged-'+label+'.png'))
 for label in['edited','merged']:assert(out/(label+'-batch.png')).read_bytes()==(out/(label+'-nominal.png')).read_bytes();r['nativePairs'].append([label,'last'])
 assert pdf_text(out/'edited-batch.pdf')==['ABCAABC','ABCAABC','ABABCABC'];assert pdf_text(out/'merged-batch.pdf')==['ABCAABC','ABABCABC','ABCAABC','ABCAABC','ABABCABC']
 # Old raw writer mode without maps is unchanged; all old single-glyph tests also ran in suite.
 for label,old in[('old',True),('new',False)]:run('create-writer-links',font,out/(label+'.ofd'),'--body-only',old=old)
 assert(out/'old.ofd').read_bytes()==(out/'new.ofd').read_bytes()
 def mutate(name,fn):
  data=dict(raw);page=E.fromstring(data['Doc_0/Pages/Page_0/Content.xml']);text=next(page.iter(q+'TextObject'));fn(text);data['Doc_0/Pages/Page_0/Content.xml']=E.tostring(page,encoding='utf-8',xml_declaration=True);return write(name,data)
 def first(t):return t.find(q+'CGTransform')
 bads=[('mismatch',lambda t:first(t).find(q+'Glyphs').__setattr__('text','1 2')),('no-delta',lambda t:t.find(q+'TextCode').attrib.pop('DeltaX')),('one-to-many',lambda t:first(t).set('CodeCount','1')),('surrogate',lambda t:t.find(q+'TextCode').__setattr__('text','A\U0001f600')),('bad-gid',lambda t:first(t).find(q+'Glyphs').__setattr__('text','65535 1 2')),('unknown',lambda t:first(t).set('Unknown','true')),('too-long',lambda t:first(t).find(q+'Glyphs').__setattr__('text',' '*4096+'1'))]
 for label,fn in bads:
  bad=mutate(label,fn)
  for cmd,suffix in[('render','.png'),('convert-pdf','.pdf'),('export-svg','.svg')]:
   target=out/(label+suffix);args=[cmd,bad,1,400,320,target]if cmd=='render'else[cmd,bad,target]if cmd=='convert-pdf'else[cmd,bad,1,4,target];run(*args,exit=1);assert not target.exists()
 # Legacy lexical controls remain exact, even in a new batch.
 def padded(t):
  first(t).set('CodePosition','0'*17);e=first(t).find(q+'Glyphs');e.text='\u00a0'+e.text+'\u00a0'
 lexical=mutate('lexical',padded);run('render',lexical,1,400,320,out/'lexical.png');assert(out/'lexical.png').read_bytes()==(out/'batch1.png').read_bytes()
 sentinel=out/'existing.ofd';sentinel.write_bytes(b'preserve-existing');run('create-glyph-batch',font,sentinel,exit=1);assert sentinel.read_bytes()==b'preserve-existing';assert not list(out.glob('.*.tmp'))and not list((out/'clean').iterdir())
 r.update(passed=True,sourcePages=2,editedPages=3,mergedPages=5,explicitGlyphIdsVerifiedWithFontTools=True,sourceUnicodeRetainedAndDistinctFromVisibleGlyphControl=True,svgRenderingTreesEqualIgnoringOnlySourceUnicodeMetadata=True,oldNoMapRawZipBytesEqual=True,legacyLexicalRasterBytesEqual=True,expectedNonzeroCalls=sum(c['expectedExitCode']!=0 for c in r['checks']),noFullRecoveryOrBundleCreated=True)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in ['checks','glyphDeclarations']},ensure_ascii=False))
