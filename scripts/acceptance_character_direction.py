#!/usr/bin/env python3
"""Actual CJK CharDirection, ordinary-object affine controls, Unicode, page edits and refusals."""
import argparse,json,os,subprocess,zipfile,re,copy
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}';env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'};r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'environment':env,'windowsTested':False,'macosTested':False,'guiTested':False,'PDFUATested':False}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def save(name,d):p=w/(name+'.json');p.write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n');return p
def rgb(path):
 im=Image.open(path).convert('RGB');return im.size,im.tobytes()
def pdf_source_text(reader,page):
 maps={}
 for name,ref in page['/Resources']['/Font'].items():
  f=ref.get_object();cmap=f['/ToUnicode'].get_object().get_data().decode('ascii');mapping={}
  for section in re.findall(r'\d+\s+beginbfchar(.*?)endbfchar',cmap,re.S):
   for key,value in re.findall(r'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',section):mapping[bytes.fromhex(key)]=bytes.fromhex(value).decode('utf-16-be')
  assert mapping and all(len(k)==1 for k in mapping);maps[name]=mapping
 result=[];active=None;render=None;glyphs=0
 for args,op in ContentStream(page.get_contents(),reader).operations:
  if op==b'Tf':active=maps[args[0]]
  if op==b'Tr':render=int(args[0])
  if op in[b'Tj',b'TJ']:
   assert render==3,'All visible glyphs must remain vector Forms, no duplicate visible text layer'
   for token in(args[0]if op==b'TJ'else[args[0]]):
    if isinstance(token,(str,bytes)):
     raw=token.original_bytes if isinstance(token,str)else bytes(token);result.extend(active[bytes([b])]for b in raw);glyphs+=len(raw)
 return ''.join(result),glyphs
def contents(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def write_zip(path,data):
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():
   i=zipfile.ZipInfo(n,(1980,1,1,0,0,0));i.compress_type=zipfile.ZIP_DEFLATED;z.writestr(i,b)
def change(path,mutate):
 payload=contents(w/'source.ofd')
 for n,b in list(payload.items()):
  if n.endswith('Content.xml')and '/Pages/'in n:
   tree=E.fromstring(b);mutate(tree);payload[n]=E.tostring(tree,encoding='utf-8',xml_declaration=True)
 write_zip(path,payload)
try:
 run(['create-direction-sample',font,w/'source.ofd']);run(['create-direction-sample',font,w/'control.ofd','--affine-control']);run(['create-direction-sample',font,w/'repeat.ofd']);assert(w/'source.ofd').read_bytes()==(w/'repeat.ofd').read_bytes()
 texts=[]
 for name in ['source','control']:
  run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);pdf=PdfReader(w/(name+'.pdf'));assert len(pdf.pages)==2
  for page in [1,2]:run(['render',w/(name+'.ofd'),page,240,200,w/(name+str(page)+'.png')])
  texts.append([pdf_source_text(pdf,page)for page in pdf.pages])
 assert texts[0]==texts[1]and texts[0][0]==('中A文B'*8,32)and texts[0][1]==('中A文B'*2+'中文',10)
 r['sourcePDFExactOrderedUnicodeOncePerSourceScalar']=texts[0]
 run(['/usr/bin/pdftotext','-raw',w/'source.pdf',w/'poppler-text.txt'],external=True);assert ''.join((w/'poppler-text.txt').read_text().split())=='中A文B'*10+'中文';r['independentPopplerAll42ScalarsExtractedInSourceOrder']=True
 # These controls express the same glyph transforms via ordinary per-glyph object CTMs.
 for page in [1,2]:assert rgb(w/('source'+str(page)+'.png'))==rgb(w/('control'+str(page)+'.png'))
 r['nativeIndependentAffineControl']={'pages':2,'pixelsEach':48000,'tolerance':0,'failures':0}
 for tool in ['pdftocairo','pdftoppm']:
  for name in ['source','control']:run(['/usr/bin/'+tool,'-png','-r','50.8',w/(name+'.pdf'),w/(tool+'-'+name)],external=True)
  for page in [1,2]:assert rgb(w/(tool+'-source-'+str(page)+'.png'))==rgb(w/(tool+'-control-'+str(page)+'.png'))
 r['sameRendererPDFAffineControl']={'Cairo':{'pages':2,'tolerance':0,'failures':0},'Splash':{'pages':2,'tolerance':0,'failures':0}}
 # Explicit source baseline semantics: glyph rotation must not rotate text origins or move deltas.
 anchors=json.loads(run(['extract-region',w/'source.ofd',1,0,0,120,100,'--include-templates']).stdout);save('anchors',anchors);assert len(anchors['Hits'])==8
 for i,hit in enumerate(anchors['Hits']):
  assert hit['Text']=='中A文B';x=10 if i%2==0 else 65;y=15+20*(i//2);assert[(c['Baseline']['X'],c['Baseline']['Y'])for c in hit['Characters']]==[(x+8*j,y)for j in range(4)]
 r['sourceAnchorsUnchangedByCharDirection']=True
 edit=save('edit',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]});run(['edit-ofd',edit,w/'edited.ofd',w/'source.ofd']);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);run(['render',w/'edited.ofd',2,200,240,w/'rotated.png']);assert Image.open(w/'source1.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes()
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);run(['render',w/'merged.ofd',1,240,200,w/'merged.png']);assert rgb(w/'merged.png')==rgb(w/'source1.png');assert len(PdfReader(w/'merged.pdf').pages)==5
 ep=PdfReader(w/'edited.pdf');mp=PdfReader(w/'merged.pdf');assert len(ep.pages)==3;assert[pdf_source_text(mp,p)for p in mp.pages]==texts[0]+[pdf_source_text(ep,p)for p in ep.pages]
 # Replace actual nonzero-direction direct host text, preserving CharDirection and font identity.
 payload=contents(w/'source.ofd');page_path='Doc_0/'+E.fromstring(payload['Doc_0/Document.xml']).find(q+'Pages/'+q+'Page').attrib['BaseLoc'];page=E.fromstring(payload[page_path]);rotated=next(t for t in page.findall('.//'+q+'TextObject')if t.attrib.get('CharDirection')=='90');obj=int(rotated.attrib['ID']);replacement=save('replace',{'modificationDate':'2026-10-30','operations':[{'action':'replace-text-codes','page':1,'object':obj,'texts':['文B中A']}]});run(['edit-ofd',replacement,w/'replaced.ofd',w/'source.ofd']);run(['convert-pdf',w/'replaced.ofd',w/'replaced.pdf']);run(['render',w/'replaced.ofd',1,240,200,w/'replaced.png']);replacepdf=PdfReader(w/'replaced.pdf');assert pdf_source_text(replacepdf,replacepdf.pages[0])[0]==('中A文B'*2+'文B中A'+'中A文B'*5)
 modified=E.fromstring(contents(w/'replaced.ofd')[page_path]);assert any(t.attrib.get('CharDirection')=='90'and''.join(c.text or''for c in t.findall(q+'TextCode'))=='文B中A'for t in modified.findall('.//'+q+'TextObject'))
 r.update(sourcePages=2,editedPages=3,mergedPages=5,nativePageRotationAndMergeExact=True,rotatedTextReplacementPreservesDirectionAndUnicode=True,templateAndNestedVectorDirectionControls=True,repeatedOutputDeterministic=True)
 for label,value in [('fraction','90.0'),('unsupported','45'),('negative','-90'),('space',' 90 '),('unicode-space','\u00a0')]:
  path=w/('bad-'+label+'.ofd');change(path,lambda page:[t.set('CharDirection',value)for t in page.findall('.//'+q+'TextObject')])
  for command,target in [(['render',path,1,240,200,w/(label+'.png')],w/(label+'.png')),(['convert-pdf',path,w/(label+'.pdf')],w/(label+'.pdf')),(['merge-ofd',w/(label+'-merge.ofd'),path],w/(label+'-merge.ofd'))]:run(command,1);assert not target.exists()
 # Original frozen stage62 negative file remains byte-identical; stage66 now supports
 # its metadata without rotating its already explicit horizontal positions a second time.
 path=w/'read-direction.ofd';change(path,lambda page:[t.set('ReadDirection','90')for t in page.findall('.//'+q+'TextObject')]);run(['convert-pdf',path,w/'read-direction.pdf']);run(['render',path,1,240,200,w/'read-direction.png']);assert(w/'read-direction.pdf').read_bytes()==(w/'source.pdf').read_bytes();assert rgb(w/'read-direction.png')==rgb(w/'source1.png')
 path=w/'invalid-read-direction.ofd';change(path,lambda page:[t.set('ReadDirection','45')for t in page.findall('.//'+q+'TextObject')]);run(['convert-pdf',path,w/'unsupported-read.pdf'],1);run(['render',path,1,240,200,w/'unsupported-read.png'],1);assert not(w/'unsupported-read.pdf').exists()and not(w/'unsupported-read.png').exists()
 r['stage62OriginalReadDirection90NegativeBecomesExplicitPositionPositiveWithoutByteChange']=True
 # Existing output remains protected; unsupported content fails repeatedly before creating outputs.
 (w/'existing.pdf').write_bytes(b'owned sentinel');run(['convert-pdf',w/'source.ofd',w/'existing.pdf'],1);assert(w/'existing.pdf').read_bytes()==b'owned sentinel'
 r.update(functionalPassed=True,invalidAndUnsupportedCLIInputsRefused=True,existingDestinationPreserved=True,scope='Clockwise per-glyph CharDirection quarter-turns after font horizontal scale, then existing object/ancestor CTM; TextCode positions/deltas unchanged. ReadDirection metadata now preserves explicit positions; vertical shaping/canvas alignment/annotation appearance extension remain unsupported. Full visual acceptance including oldfailures staysfalse; GUIcopy/PDFUA not tested.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
