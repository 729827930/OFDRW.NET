#!/usr/bin/env python3
"""Real split-source keyword workflow; independent XML/string/geometry/PDF and Java-method checks."""
if not __debug__:raise RuntimeError('Optimized acceptance forbidden')
from pathlib import Path
import argparse,base64,copy,hashlib,json,os,subprocess,sys,xml.etree.ElementTree as E,zipfile
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--test-assets',type=Path,required=True);p.add_argument('--dotnet-root',type=Path,required=True);p.add_argument('--work-dir',type=Path,required=True);a=p.parse_args()
root=Path(__file__).resolve().parent.parent;sys.path.insert(0,str(root/'tests/reference'));from source_span_oracle import cases,u16
w=a.work_dir.resolve();w.mkdir(exist_ok=False);pub=a.published.resolve();env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin');q='{http://www.ofdspec.org/2016}';report=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,checks=[],sourceOnlyNotOCRVisibleInkOrRedaction=True,JavaProbeIsSourceExtractedMatchingNotAWTOrFullClass=True,originalThresholdsUnchanged=True)
def run(args,expected=0,external=False,stdin=None):
 cmd=list(map(str,args))if external else[str(pub/'Ofdrw.Cli'),*map(str,args)]
 v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,encoding='utf-8',input=stdin,timeout=180);report['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout,'Rejected query returned partial stdout'
 return v

def query(path,page=1,key='中文测试',expanded=True,box=(-1000,-1000,2000,2000),doc=None,old=False):
 args=['search-source'if old else'search-source-spans',path,page,*box,key]
 if doc is not None:args+=[doc]
 if expanded:args+=['--include-templates']
 return json.loads(run(args).stdout)
def signatures(m):return[[[f['CodeIndex'],f['Utf16Start'],f['Utf16Length']]for f in hit['Fragments']]for hit in m['Matches']]
def baselines(m):return[[[c['Baseline']['X'],c['Baseline']['Y']]for f in hit['Fragments']for c in f['Characters']]for hit in m['Matches']]
def rewrite(target,change):
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   data=z.read(name)
   if name.endswith('.xml'):data=change(name,data)
   out.writestr(name,data)
def png(path):return Image.open(path).convert('RGB')
def pdf(name,count):
 run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);d=PdfReader(w/(name+'.pdf'));assert len(d.pages)==count
 texts=[''.join((pg.extract_text()or'').split())for pg in d.pages];assert all(t=='测试'+'中文测试'*5 for t in texts),(name,texts)
 assert not any(pg.images for pg in d.pages),'Searchable vector text expected, not full-page bitmap'
 return texts
try:
 assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
 import shutil
 shutil.copyfile(a.test_assets/'source-spans.ofd',w/'source.ofd')
 direct=query(w/'source.ofd',expanded=False);expanded=query(w/'source.ofd');old=query(w/'source.ofd',old=True)
 assert len(direct['Matches'])==4 and len(expanded['Matches'])==5 and len(old['Matches'])==2 and expanded['SignatureState']=='NOT_VERIFIED'
 expected=[[[7,22],[11,22],[15,22],[19,22]],[[7,42],[11,42],[15,42],[19,42]],[[23,42],[27,42],[31,42],[35,42]],[[7,57],[11,57],[7,67],[11,67]],[[61,61],[65,61],[69,61],[73,61]]]
 assert baselines(expanded)==expected,baselines(expanded);assert[len(m['Fragments'])for m in expanded['Matches']]==[3,1,1,2,2]
 assert all(''.join(f['Keyword']for f in m['Fragments'])==m['Keyword']=='中文测试'for m in expanded['Matches'])
 assert all(f['CompositeOwnerId']is not None for f in expanded['Matches'][-1]['Fragments']);assert any(all(f['IsTemplate']for f in m['Fragments'])for m in query(w/'source.ofd',key='测试')['Matches'])
 assert len(query(w/'source.ofd',box=(7,22,13,1))['Matches'])==1 and not query(w/'source.ofd',box=(7,22,12,1))['Matches']
 (w/'expanded.json').write_text(json.dumps(expanded,ensure_ascii=False,indent=2)+'\n');(w/'direct.json').write_text(json.dumps(direct,ensure_ascii=False,indent=2)+'\n')
 run(['render',w/'source.ofd',1,200,160,w/'source.png']);pdf('source',3)
 plan=dict(modificationDate='2026-10-31',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]);(w/'edit.json').write_text(json.dumps(plan,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);edited=query(w/'edited.ofd',page=2)
 assert baselines(edited)==[[[80-y,x]for x,y in m]for m in expected];(w/'edited-search.json').write_text(json.dumps(edited,ensure_ascii=False,indent=2)+'\n');run(['render',w/'edited.ofd',2,160,200,w/'rotated.png']);assert png(w/'source.png').transpose(Image.Transpose.ROTATE_270).tobytes()==png(w/'rotated.png').tobytes();pdf('edited',4)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);merged=query(w/'merged.ofd',page=5);assert baselines(merged)==baselines(edited);assert all(f['SourcePath'].startswith('Doc_0/')for m in merged['Matches']for f in m['Fragments']);pdf('merged',7);run(['render',w/'merged.ofd',1,200,160,w/'merged.png']);assert png(w/'source.png').tobytes()==png(w/'merged.png').tobytes()
 # The query is read-only: bytes before/after and repeated JSON stay identical.
 initial=hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest();assert query(w/'source.ofd')==expanded;assert hashlib.sha256((w/'source.ofd').read_bytes()).hexdigest()==initial
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(w/'multi.ofd','w',zipfile.ZIP_DEFLATED)as out:
  od=E.fromstring(z.read('OFD.xml'));b=copy.deepcopy(od.find(q+'DocBody'));b.find(q+'DocRoot').text='Doc_1/Document.xml';b.find(q+'DocInfo/'+q+'DocID').text='span91-second';od.append(b);out.writestr('OFD.xml',E.tostring(od,encoding='utf-8'))
  for name in z.namelist():
   if name=='OFD.xml':continue
   out.writestr(name,z.read(name));out.writestr(name.replace('Doc_0/','Doc_1/',1),z.read(name))
 multi=query(w/'multi.ofd',doc=1);assert baselines(multi)==expected and all(f['DocumentIndex']==1 and f['SourcePath'].startswith('Doc_1/')for m in multi['Matches']for f in m['Fragments'])
 # Test-only exact original Java methods, independent of the .NET product and Python oracle.
 classes=w/'java-classes';classes.mkdir();run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',classes,root/'tests/reference/SourceSpanOracle.java'],external=True);version=run(['/usr/bin/java','-version'],external=True);(w/'java-version.txt').write_text(version.stdout+version.stderr)
 inputs=cases();b64=lambda s:base64.b64encode(s.encode()).decode();protocol='\n'.join('\t'.join([b64(c['keyword']),*['1:'+b64(t)for t in c['codes']]])for c in inputs)+'\n';java=run(['/usr/bin/java','-cp',classes,'SourceSpanOracle'],external=True,stdin=protocol);answers=[json.loads(x)for x in java.stdout.splitlines()];assert len(answers)==len(inputs)
 (w/'java-original-method-results.json').write_text(json.dumps(answers,ensure_ascii=False,indent=2)+'\n');(w/'independent-cases.json').write_text(json.dumps(inputs,ensure_ascii=False,indent=2)+'\n')
 case_results=[]
 for i,(case,reference)in enumerate(zip(inputs,answers)):
  assert reference==case['expected'],('Java/Python matching disagreement',i,reference,case)
  def replace(name,data):
   if not name.endswith('Pages/Page_0/Content.xml'):return data
   x=E.fromstring(data);old=copy.deepcopy(x.find('.//'+q+'TextObject'));old.set('Boundary','0 0 100 80');old[:]=[]
   for ci,t in enumerate(case['codes']):E.SubElement(old,q+'TextCode',{'X':str(1+ci*3),'Y':'5','DeltaX':'1'}).text=t
   content=x.find(q+'Content');content[:]=[E.Element(q+'Layer',dict(content[0].attrib))];content[0].append(old)
   for t in list(x.findall(q+'Template')):x.remove(t)
   return E.tostring(x,encoding='utf-8')
  target=w/f'case-{i:03d}.ofd';rewrite(target,replace);actual=query(target,key=case['keyword'],expanded=False);assert signatures(actual)==case['expected'],('Product/Python mismatch',i,actual,case)
  assert all(''.join(f['Keyword']for f in m['Fragments'])==case['keyword']for m in actual['Matches']);case_results.append(dict(case=i,matches=signatures(actual),rawOriginalJavaAndIndependentPythonExact=True))
 # No joining over a page boundary, regardless of geometric proximity.
 def pages(name,data):
  if not name.endswith('Content.xml')or'Pages/Page_'not in name:return data
  idx=int(name.split('Pages/Page_')[1].split('/')[0]);x=E.fromstring(data);old=copy.deepcopy(x.find('.//'+q+'TextObject'));old[:]=[E.Element(q+'TextCode',{'X':'1','Y':'5'})];old[0].text=['A','B','X'][idx];content=x.find(q+'Content');content[:]=[E.Element(q+'Layer',dict(content[0].attrib))];content[0].append(old)
  for t in list(x.findall(q+'Template')):x.remove(t)
  return E.tostring(x,encoding='utf-8')
 rewrite(w/'pages.ofd',pages);assert not query(w/'pages.ofd',key='AB',expanded=False)['Matches']
 # Explicit rejection, no partial JSON, including resource and package boundaries.
 for tail in [[''],['A'*257],['中文测试','--include-templates','--include-templates'],['中文测试','--unknown']]:run(['search-source-spans',w/'source.ofd',1,0,0,100,80,*tail],1)
 for page,box,doc in[(0,(0,0,100,80),0),(1,(0,0,-1,80),0),(1,(0,0,100,80),2)]:run(['search-source-spans',w/'source.ofd',page,*box,'中文测试',doc],1)
 bad=run(['search-source-spans',w/'does-not-exist.ofd',1,0,0,100,80,''],1);assert 'UTF16' in bad.stderr,'Input syntax should fail before opening missing file'
 def restricted(name,data):
  if name.endswith('Document.xml'):x=E.fromstring(data);E.SubElement(E.SubElement(x,q+'Permissions'),q+'Export').text='false';return E.tostring(x,encoding='utf-8')
  return data
 rewrite(w/'restricted.ofd',restricted);run(['search-source-spans',w/'restricted.ofd',1,0,0,100,80,'中文测试'],1)
 def dtd(name,data):return b'<!DOCTYPE OFD [<!ENTITY x SYSTEM "file:///not-read">]>'+data if name=='OFD.xml'else data
 rewrite(w/'dtd.ofd',dtd);run(['search-source-spans',w/'dtd.ofd',1,0,0,100,80,'中文测试'],1)
 with zipfile.ZipFile(w/'bad-path.ofd','w')as z:z.writestr('../OFD.xml',b'<bad/>')
 run(['search-source-spans',w/'bad-path.ofd',1,0,0,100,80,'中文测试'],1)
 def many(name,data):
  if not name.endswith('Pages/Page_0/Content.xml'):return data
  x=E.fromstring(data);t=copy.deepcopy(x.find('.//'+q+'TextObject'));t[:]=[E.Element(q+'TextCode',{'X':'1','Y':'5','DeltaX':'0'})];t[0].text='A'*16000;content=x.find(q+'Content');content[:]=[E.Element(q+'Layer',dict(content[0].attrib))];content[0].append(t)
  for node in list(x.findall(q+'Template')):x.remove(node)
  return E.tostring(x,encoding='utf-8')
 rewrite(w/'many.ofd',many);run(['search-source-spans',w/'many.ofd',1,0,0,100,80,'A'],1)
 # Independent renderers verify actual exported vector pages contain nonempty matched regions.
 visual={}
 for label in['native','pdftocairo','pdftoppm']:
  if label=='native':path=w/'source.png'
  else:run(['/usr/bin/'+label,'-png','-singlefile','-scale-to-x','200','-scale-to-y','160',w/'source.pdf',w/label],external=True);path=w/(label+'.png')
  im=png(path);counts=[]
  for points in expected:
   count=0
   for x,y in points:count+=sum(min(px)<150 for px in im.crop((int(x*2),int((y-4)*2),int((x+4)*2),int((y+1)*2))).get_flattened_data())
   assert count>0;counts.append(count)
  visual[label]=dict(nonemptyDeclaredFragmentPixels=counts,smokeOnlyNotFullVisualParity=True)
 report.update(functionalPassed=True,sourceEditedMergedPages=[3,4,7],defaultMatches=4,expandedMatches=5,legacySameCodeMatchesStill2=True,independentExpectedBaselines=expected,fragmentCounts=[3,1,1,2,2],nativeQuarterTurnAndMergeZero=True,independentPDFPagesAndOrderedUnicodeText=True,vectorPDFNotPageBitmap=True,readOnlySourceBytesAndRepeatJSONExact=True,multipleDocumentScopeAndNoCrossPageJoin=True,independentMatchingCases=case_results,originalJavaMethodDisagreements=[],JavaMethodSourceCommit='cfff87a210109080fbdf2bdf4025da5c3a70d3a3',visualSmoke=visual,expectedRefusals=sum(c['expectedExitCode']==1 for c in report['checks']),SDKEnvironment={k:os.environ[k]for k in['DOTNET_CLI_HOME','DOTNET_GENERATE_ASPNET_CERTIFICATE']})
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
