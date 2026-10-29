#!/usr/bin/env python3
"""Real embedded TTC/OTC exact selection, independent fonts/PDF/pixels and bounded CLI failures."""
import argparse,pathlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E,io,copy,hashlib
from fontTools.ttLib import TTCollection
from fontTools.pens.boundsPen import BoundsPen
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','baseline','collections','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args()
for n in ['published','dotnet_root','test_assets','baseline','collections','work_dir']:setattr(a,n,getattr(a,n).resolve())
root=pathlib.Path(__file__).resolve().parent.parent;w=a.work_dir;w.mkdir(parents=True,exist_ok=False);(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}'
env={'PATH':str(w/'empty-path'),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','LANG':'C.UTF-8'}
r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'environment':env}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def rewrite(source,target,fontdata=None,names=None,family=None):
 with zipfile.ZipFile(source)as old,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for entry in old.infolist():
   data=old.read(entry.filename)
   if fontdata is not None and entry.filename.endswith('.otf'):continue
   if entry.filename.endswith('.xml'):
    x=E.fromstring(data)
    for i,f in enumerate(x.findall('.//'+q+'Font')):
     if names:f.set('FontName',names[i%len(names)])
     if family is not None:f.set('FamilyName',family)
     if fontdata is not None:f.find(q+'FontFile').text='/shared-cjk.otc'
    data=E.tostring(x,encoding='utf-8',xml_declaration=True)
   # Preserve each existing member's metadata as well as its content. Passing
   # only its filename would inject the current clock into every rewritten OFD.
   out.writestr(entry,data)
  if fontdata is not None:
   entry=zipfile.ZipInfo('shared-cjk.otc',(1980,1,1,0,0,0));entry.compress_type=zipfile.ZIP_DEFLATED;out.writestr(entry,fontdata)
def texts(path):
 with zipfile.ZipFile(path)as z:
  d=E.fromstring(z.read('Doc_0/Document.xml'));return[''.join(t.text or''for t in E.fromstring(z.read('Doc_0/'+pg.attrib['BaseLoc'])).findall('.//'+q+'TextCode'))for pg in d.findall(q+'Pages/'+q+'Page')]
def verify_pdf(name,expected_pages):
 pdf=PdfReader(w/(name+'.pdf'));expected=texts(w/(name+'.ofd'));assert len(pdf.pages)==len(expected)==expected_pages
 assert[''.join((pg.extract_text()or'').split())for pg in pdf.pages]==[''.join(t.split())for t in expected]
 return pdf
def rgb(path):return Image.open(path).convert('RGB').tobytes()
def save(name,value):(w/(name+'.json')).write_text(json.dumps(value,ensure_ascii=True,indent=2)+'\n')
try:
 source=a.test_assets.resolve()/'font-loader-source.ofd';assert source.is_file()
 info=json.loads(run(['inspect-fonts',source]).stdout);assert[f['FaceIndex']for f in info['fonts']]==[0,1];assert len({f['Path']for f in info['fonts']})==1;r['syntheticSelectedFaces']=info
 with zipfile.ZipFile(source)as z:collection=TTCollection(io.BytesIO(z.read(info['fonts'][0]['Path'])))
 r['independentSynthetic']=[]
 for i,f in enumerate(collection.fonts):
  glyph=f.getBestCmap()[ord('A')];pen=BoundsPen(f.getGlyphSet());f.getGlyphSet()[glyph].draw(pen);advance=f['hmtx'][glyph][0]
  # FontTools glyphSet applies the source hmtx LSB (20) when glyf.xMin is0;
  # compare its real normalized bounds, while raw source widths remain500/800.
  assert advance==[600,901][i]and pen.bounds==[(20,0,520,700),(20,0,820,700)][i];r['independentSynthetic'].append({'face':i,'advance':advance,'fontToolsLSBNormalizedBounds':pen.bounds,'rawSourceWidth':[500,800][i]})
 run(['convert-pdf',source,w/'synthetic.pdf','--flatten-annotations']);run(['render',source,1,400,320,w/'synthetic.png']);assert rgb(w/'synthetic.png')==rgb(a.test_assets/'font-loader-source.png')
 pdf=PdfReader(w/'synthetic.pdf');assert len(pdf.pages)==2;assert ''.join(pdf.pages[0].extract_text().split())=='A中AA中AA中A中';widths={float(x)for pg in pdf.pages for f in pg['/Resources']['/Font'].values()for x in f.get_object()['/Widths']};assert{600.,901.,1000.,1301.}<=widths;r['independentPDFDistinctWidths']=sorted(widths)
 # Same physical collection and descriptor aliases, one face each: no first-face/path-cache fallback.
 collection_bytes=(a.collections/'cjk-cff-v1.otc').read_bytes();names=[f['name'].getDebugName(6)for f in TTCollection(io.BytesIO(collection_bytes)).fonts]
 for name,count in [('source',4),('narrow',8)]:
  rewrite(a.baseline/(name+'.ofd'),w/(name+'.ofd'),collection_bytes,[names[1],names[0]])
  inf=json.loads(run(['inspect-fonts',w/(name+'.ofd')]).stdout);assert[f['FaceIndex']for f in inf['fonts']]==[1,0]and len({f['Path']for f in inf['fonts']})==1 and inf['usage']['Sources']==1;r[name+'Selection']=inf
  run(['inspect',w/(name+'.ofd')]);run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);verify_pdf(name,count)
 run(['render',w/'source.ofd',1,240,260,w/'source.png']);assert rgb(w/'source.png')==rgb(a.baseline/'source.png');r['nativeCJKOriginalStrictZero']=True
 run(['edit-ofd',a.baseline/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);verify_pdf('edited',5);run(['render',w/'edited.ofd',2,260,240,w/'rotated.png']);assert Image.open(w/'source.png').transpose(Image.Transpose.ROTATE_270).convert('RGB').tobytes()==rgb(w/'rotated.png')
 run(['edit-ofd',a.baseline/'replace.json',w/'replaced.ofd',w/'source.ofd']);run(['convert-pdf',w/'replaced.ofd',w/'replaced.pdf']);verify_pdf('replaced',4);assert texts(w/'replaced.ofd')[0]==texts(w/'source.ofd')[0].replace('号1','号9',1)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);verify_pdf('merged',12);run(['render',w/'merged.ofd',1,240,260,w/'merged.png']);assert rgb(w/'merged.png')==rgb(w/'source.png')
 selected=json.loads(run(['inspect-fonts',w/'merged.ofd']).stdout);assert len(selected['fonts'])==4 and[f['FaceIndex']for f in selected['fonts']]==[1,0,1,0];r['mergedSelection']=selected
 run(['convert-pdf',w/'source.ofd',w/'repeated.pdf']);assert(w/'source.pdf').read_bytes()==(w/'repeated.pdf').read_bytes()
 # Descriptor aliases resolve every time, even after successful selection from the same file.
 rewrite(w/'source.ofd',w/'case.ofd',names=[names[1].lower(),names[0].upper()]);assert[f['FaceIndex']for f in json.loads(run(['inspect-fonts',w/'case.ofd']).stdout)['fonts']]==[1,0]
 families=[f['name'].getDebugName(1)for f in TTCollection(io.BytesIO(collection_bytes)).fonts];rewrite(w/'source.ofd',w/'family.ofd',names=['not-a-font'],family=families[1]);assert[f['FaceIndex']for f in json.loads(run(['inspect-fonts',w/'family.ofd']).stdout)['fonts']]==[1,1]
 for label,names_bad,family in [('unknown',['not-a-font'],None),('cached-alias',[names[1],'not-a-font'],None),('fuzzy',[names[1][:-4]],None),('control',['bad\tname'],None)]:
  # Clear family hints so unknown/fuzzy values cannot legitimately match another exact probe.
  rewrite(w/'source.ofd',w/(label+'.ofd'),names=names_bad,family=family if family is not None else'unknown-family')
  for command,suffix in [('convert-pdf','pdf'),('render','png')]:
   target=w/(label+'.'+suffix);args=[command,w/(label+'.ofd'),target]if suffix=='pdf'else[command,w/(label+'.ofd'),1,240,260,target];run(args,1);assert not target.exists()
 run(['inspect-fonts',w/'source.ofd',0],1);run(['inspect-fonts',w/'source.ofd','2147483648'],1)
 corrupted=bytearray(collection_bytes);c=TTCollection(io.BytesIO(collection_bytes));corrupted[c.fonts[0].reader.tables['CFF '].offset+10]^=1;rewrite(a.baseline/'source.ofd',w/'corrupt.ofd',bytes(corrupted),names)
 run(['convert-pdf',w/'corrupt.ofd',w/'corrupt.pdf'],1);assert not(w/'corrupt.pdf').exists()
 protected=w/'protected.pdf';protected.write_bytes(b'owned-sentinel');run(['convert-pdf',w/'source.ofd',protected],1);assert protected.read_bytes()==b'owned-sentinel'
 # Independent renderer checks are limited image interiors, not full-page visual parity.
 for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','260',w/'source.pdf',w/tool],external=True)
 with zipfile.ZipFile(w/'source.ofd')as z:
  doc=E.fromstring(z.read('Doc_0/Document.xml'));first=doc.find(q+'Pages/'+q+'Page');page=E.fromstring(z.read('Doc_0/'+first.attrib['BaseLoc']))
 colors={}
 for label in ['source','pdftocairo','pdftoppm']:
  im=Image.open(w/(label+'.png')).convert('RGB');colors[label]=[]
  for img in page.findall('.//'+q+'ImageObject'):
   x,y,ww,hh=map(float,img.attrib['Boundary'].split());colors[label].append(im.getpixel((int((x+ww*.25)*2),int((y+hh*.25)*2))))
 assert colors['source']==colors['pdftocairo']==colors['pdftoppm'];r['imageInteriors']=colors
 r.update(functionalPassed=True,sourceNarrowEditedMergedPages=[4,8,5,12],nativeRotateMergeStrictZero=True,repeatedPDFBytesExact=True,scope='Exact unique Unicode PS/family collection names only. No fuzzy/default/indexclamp/system/font replacement. Cached immutable font identity is owning reader + package path + selected face; all candidates must be supported. Standalone alias behavior retained.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
