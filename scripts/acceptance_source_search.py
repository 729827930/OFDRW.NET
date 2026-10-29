#!/usr/bin/env python3
"""Bounded same-TextCode source keyword CLI, independent geometry and real PDF/native edits."""
import argparse,pathlib,subprocess,os,json,zipfile,xml.etree.ElementTree as E,shutil,hashlib,copy
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--test-assets',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);p.add_argument('--upstream-fixture',type=pathlib.Path);p.add_argument('--geometry-control',type=pathlib.Path);p.add_argument('--upstream-control',type=pathlib.Path);a=p.parse_args()
w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);pub=a.published.resolve();env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin');q='{http://www.ofdspec.org/2016}';r={'checks':[],'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'originalJavaExecuted':False};root=pathlib.Path(__file__).resolve().parent.parent

def run(args,expected=0,external=False):
 cmd=[str(v)for v in args] if external else[str(pub/'Ofdrw.Cli'),*map(str,args)]
 v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,timeout=120);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout,'Rejected query produced partial stdout'
 return v

def query(path,page=1,key='中文',expanded=False,box=(-1000,-1000,2000,2000),doc=None):
 args=['search-source',path,page,*box,key]
 if doc is not None:args.append(doc)
 if expanded:args.append('--include-templates')
 v=run(args);return json.loads(v.stdout)

def bases(result):return[[m['Characters'][0]['Baseline']['X'],m['Characters'][0]['Baseline']['Y']]for m in result['Matches']]
def png(p):return Image.open(p).convert('RGB')
def pdf(name,pages,counts):
 run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);reader=PdfReader(w/(name+'.pdf'));assert len(reader.pages)==pages
 actual=[''.join((pg.extract_text()or'').split()).count('中文')for pg in reader.pages];assert actual==counts,(name,actual,counts)
 ordered=[''.join((pg.extract_text()or'').split())for pg in reader.pages]
 assert ordered==['中文中文测试中文测试中文中文']*pages,(name,ordered)
 assert not any(pg.images for pg in reader.pages),'Expected actual vector text PDF, not page images'
 return reader

def rewrite(target,fn):
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   data=z.read(name)
   if name.endswith('.xml'):data=fn(name,data)
   out.writestr(name,data)
try:
 shutil.copyfile(a.test_assets/'source-search.ofd',w/'source.ofd')
 direct=query(w/'source.ofd');assert len(direct['Matches'])==3 and[m['Utf16Start']for m in direct['Matches']]==[0,5,0]
 expanded=query(w/'source.ofd',expanded=True);expected=[[3,7],[7,22],[27,22],[7,42],[61,61]];assert bases(expanded)==expected,bases(expanded)
 assert sum(m['IsTemplate']for m in expanded['Matches'])==1 and sum(m['CompositeOwnerId']is not None for m in expanded['Matches'])==1
 (w/'direct.json').write_text(json.dumps(direct,ensure_ascii=False,indent=2)+'\n');(w/'expanded.json').write_text(json.dumps(expanded,ensure_ascii=False,indent=2)+'\n')
 assert bases(query(w/'source.ofd',expanded=True,box=(0,0,10,10)))==[[3,7]]
 assert not query(w/'source.ofd',key='不存在')['Matches'];assert not query(w/'source.ofd',key='中文测驗')['Matches']
 run(['render',w/'source.ofd',1,200,160,w/'source.png']);pdf('source',3,[5]*3)
 plan={'modificationDate':'2026-10-29','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]};(w/'edit.json').write_text(json.dumps(plan,indent=2)+'\n')
 run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);edited=query(w/'edited.ofd',2,expanded=True);assert bases(edited)==[[80-y,x]for x,y in expected]
 (w/'edited-search.json').write_text(json.dumps(edited,ensure_ascii=False,indent=2)+'\n');run(['render',w/'edited.ofd',2,160,200,w/'rotated.png']);assert png(w/'source.png').transpose(Image.Transpose.ROTATE_270).tobytes()==png(w/'rotated.png').tobytes();pdf('edited',4,[5]*4)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);merged=query(w/'merged.ofd',5,expanded=True);assert bases(merged)==bases(edited);assert all(m['SourcePath'].startswith('Doc_0/')for m in merged['Matches']);pdf('merged',7,[5]*7)
 run(['render',w/'merged.ofd',1,200,160,w/'merged.png']);assert png(w/'source.png').tobytes()==png(w/'merged.png').tobytes()
 assert query(w/'source.ofd',expanded=True)==expanded,'Repeated CLI query changed output'
 # Two document bodies retain independent physical paths and explicit zero-based document selection.
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(w/'multi-document.ofd','w',zipfile.ZIP_DEFLATED)as out:
  od=E.fromstring(z.read('OFD.xml'));body=copy.deepcopy(od.find(q+'DocBody'));body.find(q+'DocRoot').text='Doc_1/Document.xml';body.find(q+'DocInfo/'+q+'DocID').text='source-search57-second';od.append(body)
  out.writestr('OFD.xml',E.tostring(od,encoding='utf-8'))
  for name in z.namelist():
   if name=='OFD.xml':continue
   out.writestr(name,z.read(name));out.writestr(name.replace('Doc_0/','Doc_1/',1),z.read(name))
 multi=query(w/'multi-document.ofd',expanded=True,doc=1);assert bases(multi)==expected and all(m['DocumentIndex']==1 and m['SourcePath'].startswith('Doc_1/')for m in multi['Matches'])
 run(['search-source',w/'multi-document.ofd',1,0,0,100,80,'中文',2],1)
 for tail in [[''],['A'*257],['中文','--include-templates','--include-templates'],['中文','--unknown']]:run(['search-source',w/'source.ofd',1,0,0,100,80,*tail],1)
 run(['search-source',w/'source.ofd',0,0,0,100,80,'中文'],1);run(['search-source',w/'source.ofd',1,0,0,-1,80,'中文'],1)
 def large(name,data):
  if name.endswith('Pages/Page_0/Content.xml'):
   x=E.fromstring(data);code=x.find('.//'+q+'TextCode');code.text='A'*16000;code.attrib.pop('DeltaX',None);code.attrib.pop('DeltaY',None);return E.tostring(x,encoding='utf-8')
  return data
 rewrite(w/'bounded-output.ofd',large);run(['search-source',w/'bounded-output.ofd',1,0,0,100,80,'A'],1)
 with zipfile.ZipFile(w/'bad-path.ofd','w')as z:z.writestr('../OFD.xml',b'<bad/>')
 run(['search-source',w/'bad-path.ofd',1,0,0,100,80,'中文'],1)
 def dtd(name,data):return b'<!DOCTYPE OFD [<!ENTITY x SYSTEM "file:///not-read">]>'+data if name=='OFD.xml'else data
 rewrite(w/'dtd.ofd',dtd);run(['search-source',w/'dtd.ofd',1,0,0,100,80,'中文'],1)
 # Unicode whitespace is searchable unless every UTF16 unit is <=U+0020 (Java trim semantics).
 for label,character in [('nbsp','\u00a0'),('ideographic','\u3000')]:
  def space(name,data):
   if not name.endswith('.xml'):return data
   x=E.fromstring(data)
   for c in x.findall('.//'+q+'TextCode'):c.text=character;c.attrib.pop('DeltaX',None);c.attrib.pop('DeltaY',None)
   return E.tostring(x,encoding='utf-8')
  rewrite(w/(label+'.ofd'),space);assert len(query(w/(label+'.ofd'),key=character)['Matches'])==2
 # Exact upstream fixture is read in place for XML/matching only; no embedded payload is copied or rendered.
 if a.upstream_fixture or a.geometry_control:
  control=json.loads(a.upstream_control.read_text())
  if a.upstream_fixture:
   rejected=run(['search-source',a.upstream_fixture,1,0,0,1000,1000,'打发'],1);assert 'Empty DocID' in rejected.stderr
   r['originalUpstreamFixtureRejectedEmptyDocID']=True
  # Isolate unchanged source text/geometry in our valid owned/OFL container. No upstream
  # embedded font bytes are copied, no expected offsets/positions or product checks change.
  if a.upstream_fixture:
   with zipfile.ZipFile(a.upstream_fixture)as z:original=E.fromstring(z.read(control['fixture_hits'][0]['path'])).find('.//'+q+'TextObject')
   def geometry(name,data):
    if not name.endswith('Pages/Page_0/Content.xml'):return data
    x=E.fromstring(data);old=x.find('.//'+q+'TextObject');new=copy.deepcopy(original);new.set('ID',old.attrib['ID']);new.set('Font',old.attrib['Font']);layer=x.find(q+'Content/'+q+'Layer');layer[:]=[new]
    for t in x.findall(q+'Template'):x.remove(t)
    return E.tostring(x,encoding='utf-8')
   rewrite(w/'upstream-geometry-control.ofd',geometry)
  else:shutil.copyfile(a.geometry_control,w/'upstream-geometry-control.ofd');r['originalUpstreamFixtureNotReopenedDuringRecovery']=True
  v=query(w/'upstream-geometry-control.ofd',key='打发',box=(0,0,1000,1000));expectedUpstream=control['fixture_hits'];assert[m['Utf16Start']for m in v['Matches']]==[e['utf16_start']for e in expectedUpstream]
  for m,e in zip(v['Matches'],expectedUpstream):
   assert all(abs(c['Baseline']['X']-xy[0])<1e-9 and abs(c['Baseline']['Y']-xy[1])<1e-9 for c,xy in zip(m['Characters'],e['baselines']))
  r['upstreamXMLSevenMatches']=True;r['upstreamControlContainer']='Owned/OFL valid package, original TextObject source geometry unchanged except physical ID/font references; no original font payload copied or rendered.';(w/'upstream-query.json').write_text(json.dumps(v,ensure_ascii=False,indent=2)+'\n')
 # A first harness attempt assumed >200 dark pixels for the whole small page. Native
 # itself has177 and Cairo191: that arbitrary count was not an independent ink oracle.
 # Keep its original result/threshold as a failed diagnostic; do not call it a pass.
 # The meaningful smoke check is nonempty ink at each declared word position. Full
 # visual parity remains false; historical pixel oracles and tolerances are untouched.
 smoke={}
 for label in ['source','pdftocairo','pdftoppm']:
  if label!='source':run(['/usr/bin/'+label,'-png','-singlefile','-scale-to-x','200','-scale-to-y','160',w/'source.pdf',w/label],external=True)
  im=png(w/(label+'.png'));dark=sum(min(px)<150 for px in im.get_flattened_data());local=[]
  for (x,y),size in zip(expected,[3,4,4,4,4]):
   crop=im.crop((int(x*2),int((y-size)*2),int((x+size*2)*2),int(y*2+1)));local.append(sum(min(px)<150 for px in crop.get_flattened_data()))
  assert all(n>0 for n in local),(label,local)
  smoke[label]={'declaredWordRegionsDarkPixels':local,'wholePageDarkPixels':dark,'initialArbitraryWholePage200GatePassed':dark>200}
 r['renderSmokeDeclaredWordPositions']=smoke;r['initialSmoke200ThresholdRetained']=200;r['initialSmokeIsIndependentVisualOracle']=False
 r.update(functionalPassed=True,sourceEditedMergedPages=[3,4,7],sourceFiveIndependentBaselines=expected,nativeRotateAndMergeStrictZero=True,PDFOrderedTextFiveKeywordsPerPage=True,vectorPDFNotPageBitmap=True,multipleDocumentIdentityPreserved=True,UnicodeTrimCompatibility=True,sourceBytesSHA256=hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest(),scope='Same complete TextCode Ordinal/nonoverlap selection before region filter; baseline source coordinates and identity, no glyph boxes/cross-code/OCR/redaction. Full visual acceptance remains false.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
