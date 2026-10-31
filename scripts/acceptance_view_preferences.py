#!/usr/bin/env python3
"""Bounded initial-view OFD/PDF chain; independent catalog/XML, Unicode, page graphs, pixels.
Viewer UI adoption is explicitly untested. No external actions or full-library parity claim.
"""
from pathlib import Path
import argparse,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import IndirectObject,StreamObject
if not __debug__:raise RuntimeError('Optimized acceptance forbidden')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';base=root/'samples/documents/permissions/source.ofd';q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIAdoptionTested=False,pixelTolerance=0,checks=[],catalogChecks=[],nativeZeroPairs=[],PDFZeroPairs=[],orderedUnicode=[],pageGraphsExact=[])
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v

def plan(name,data):
 p=w/(name+'.json');p.write_text(json.dumps(data,indent=2,ensure_ascii=False)+'\n');return p

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def doc(path):return E.fromstring(parts(path)['Doc_0/Document.xml'])
def shape(e):return None if e is None else(e.tag,sorted(e.attrib.items()),e.text if len(e)==0 else None,[shape(c)for c in e])
def graph(pr):
 objects={}
 def node(v):
  if isinstance(v,IndirectObject):
   key=str(v.idnum)+':'+str(v.generation)
   if key not in objects:objects[key]=None;objects[key]=node(v.get_object())
   return dict(ref=key)
  if isinstance(v,dict):
   result={str(k):node(x)for k,x in sorted(v.items())}
   if isinstance(v,StreamObject):result['decodedSHA256']=hashlib.sha256(v.get_data()).hexdigest();result['encodedSHA256']=hashlib.sha256(v._data).hexdigest()
   return result
  if isinstance(v,list):return[node(x)for x in v]
  return str(v)
 root=pr.trailer['/Root'];return dict(pages=node(root.raw_get('/Pages')),objects=objects)
def check_catalog(path,pdf,prefs):
 pr=PdfReader(pdf);cat=pr.trailer['/Root'];raw=pr.metadata.get('/OfdVPreferences0');node=doc(path).find(q+'VPreferences');assert(raw is None)==(node is None)
 if node is None:
  assert not any(k in cat for k in ['/PageLayout','/PageMode','/ViewerPreferences','/OpenAction']);return pr
 assert shape(E.fromstring(raw))==shape(node)
 layouts=dict(OnePage='SinglePage',OneColumn='OneColumn',TwoPageL='TwoPageLeft',TwoColumnL='TwoColumnLeft',TwoPageR='TwoPageRight',TwoColumnR='TwoColumnRight');modes=dict(None_='UseNone',FullScreen='FullScreen',UseOutlines='UseOutlines',UseThumbs='UseThumbs',UseAttatchs='UseAttachments')
 assert cat['/PageLayout']=='/'+layouts[prefs.get('pageLayout','OneColumn')];assert cat['/PageMode']=='/'+modes.get(prefs.get('pageMode','None'),modes['None_']);view=cat['/ViewerPreferences'];title=E.fromstring(parts(path)['OFD.xml']).find(q+'DocBody/'+q+'DocInfo/'+q+'Title')
 for name in ['hideToolbar','hideMenubar','hideWindowUI']:
  key='/'+name[0].upper()+name[1:];assert view[key].value==prefs.get(name,False)
 assert view['/DisplayDocTitle'].value==(prefs.get('tabDisplay','FileName')=='DocTitle'and title is not None)
 mode=prefs.get('zoomMode','Default');action=cat.get('/OpenAction')
 if 'zoom'in prefs or mode!='Default':
  assert action and isinstance(action[0],IndirectObject)and action[0].idnum==pr.pages[0].indirect_reference.idnum
  if 'zoom'in prefs:assert action[1]=='/XYZ'and float(action[2])==0 and action[3]==pr.pages[0].mediabox[3]and float(action[4])==prefs['zoom']
  elif mode=='FitWidth':assert action[1]=='/FitH'and action[2]==pr.pages[0].mediabox[3]
  elif mode=='FitHeight':assert action[1]=='/FitV'and float(action[2])==0
 else:assert action is None
 assert not any(k in cat for k in ['/AA','/AcroForm']);assert '/JavaScript'not in cat.get('/Names',{})
 r['catalogChecks'].append(dict(file=Path(pdf).name,pages=len(pr.pages),sourceViewXMLExact=True,firstPageReferenceAndNormalizedBoxExact=True,layout=cat['/PageLayout'],mode=cat['/PageMode'],noExternalAction=True));return pr
try:
 prefs=dict(pageMode='UseOutlines',pageLayout='TwoColumnL',tabDisplay='DocTitle',hideToolbar=True,hideMenubar=False,hideWindowUI=True,zoomMode='FitWidth');vp=plan('view',dict(viewPreferences=prefs));clear=plan('clear',dict(viewPreferences=None));source=w/'source.ofd';run(['edit-view',vp,source,base]);original=parts(base);modified=parts(source);assert original.keys()==modified.keys()and all(original[k]==modified[k]for k in original if k!='Doc_0/Document.xml')
 assert shape(doc(source).find(q+'Permissions'))==shape(doc(base).find(q+'Permissions'));inspection=json.loads(run(['inspect-view',source]).stdout);assert inspection['Present']and inspection['Effective']['PageLayout']=='TwoColumnL'
 repeated=w/'repeated.ofd';run(['edit-view',vp,repeated,source]);assert parts(repeated)==modified;cleared=w/'cleared.ofd';run(['edit-view',clear,cleared,source]);assert doc(cleared).find(q+'VPreferences')is None
 edit=plan('edit',dict(modificationDate='2026-10-31',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]))
 for label,s in [('control',base),('',source)]:
  prefix=label+'-'if label else'';ed=w/(prefix+'edited.ofd');mg=w/(prefix+'merged.ofd');run(['edit-ofd',edit,ed,s]);run(['merge-ofd',mg,ed,s])
 for label,count in [('source',4),('edited',5),('merged',9)]:
  paths=[base if label=='source'else w/('control-'+label+'.ofd'),w/(label+'.ofd')];readers=[]
  for i,path in enumerate(paths):
   prefix='control-'if i==0 else'';pdf=w/(prefix+label+'.pdf');run(['convert-pdf',path,pdf]);pr=check_catalog(path,pdf,{}if i==0 else prefs);assert len(pr.pages)==count;readers.append(pr)
  assert graph(readers[0])==graph(readers[1]);r['pageGraphsExact'].append(label)
  txt=[[''.join((p.extract_text()or'').split())for p in pr.pages]for pr in readers];assert txt[0]==txt[1]and any('中文'in s for s in txt[1]);r['orderedUnicode'].append(label)
  for page in [1,2,count]:
   size=(180,200)if label!='source'and page==2 else(200,180);images=[]
   for i,path in enumerate(paths):
    name=('control-'if i==0 else'')+label+'-'+str(page)+'.png';png=w/name;run(['render',path,page,*size,png]);images.append(Image.open(png).convert('RGB'))
   assert images[0].size==images[1].size and images[0].tobytes()==images[1].tobytes();r['nativeZeroPairs'].append([label,page])
  for tool in ['pdftoppm','pdftocairo']:
   images=[]
   for prefix in ['control-','']:
    out=w/(prefix+label+'-'+tool);run(['/usr/bin/'+tool,'-f','1','-l','1','-png','-singlefile','-scale-to-x','200','-scale-to-y','180',w/(prefix+label+'.pdf'),out],external=True);images.append(Image.open(out.with_suffix('.png')).convert('RGB'))
   assert images[0].tobytes()==images[1].tobytes();r['PDFZeroPairs'].append([label,tool])
 # Each enum and zoom arm independently checked, avoiding redundant Cartesian expansion.
 variants=[dict(pageLayout=v)for v in ['OnePage','OneColumn','TwoPageL','TwoColumnL','TwoPageR','TwoColumnR']]+[dict(pageMode=v)for v in ['None','FullScreen','UseOutlines','UseThumbs','UseAttatchs']]+[dict(zoom=v)for v in[.01,3.5,64]]+[dict(zoomMode=v)for v in['Default','FitHeight','FitWidth']]
 for i,value in enumerate(variants):
  name='variant'+str(i);path=w/(name+'.ofd');pdf=w/(name+'.pdf');run(['edit-view',plan(name,dict(viewPreferences=value)),path,base]);run(['convert-pdf',path,pdf]);check_catalog(path,pdf,value)
 for i,value in enumerate([dict(pageMode=m)for m in ['UseCustomTags','UseLayers','UseBookmarks']]+[dict(zoomMode='FitRect')]):
  name='unmapped'+str(i);path=w/(name+'.ofd');run(['edit-view',plan(name,dict(viewPreferences=value)),path,base]);v=run(['convert-pdf',path,w/'denied.pdf'],1);assert 'Unsupported:'in v.stderr and not(w/'denied.pdf').exists();run(['inspect-view',path])
 # Refuse conflicting global preferences; caller can explicitly align or clear sources.
 for command in[['merge-ofd',w/'denied.ofd',source,base],['edit-ofd',plan('insert',dict(modificationDate='2026-10-31',operations=[dict(action='insert',source=2,before=2)])),w/'denied.ofd',source,base]]:
  v=run(command,1);assert 'Unsupported:'in v.stderr and not(w/'denied.ofd').exists()
 bad=[{'viewPreferences':{'zoom':0}},{'viewPreferences':{'zoom':65}},{'viewPreferences':{'zoom':2,'zoomMode':'Default'}},{'viewPreferences':{'hideToolbar':'true'}},{'viewPreferences':{'pageLayout':1}},{'viewPreferences':{'zoomMode':'fitwidth'}},{'viewPreferences':{'pageMode':'UseAttachments'}},{'viewPreferences':{'unknown':True}}]
 for i,data in enumerate(bad):
  v=run(['edit-view',plan('bad'+str(i),data),w/'denied.ofd',w/'missing-source.ofd'],1);assert'missing-source.ofd'not in v.stderr and not(w/'denied.ofd').exists()
 dup=w/'dup.json';dup.write_text('{"viewPreferences":{},"viewPreferences":null}');run(['edit-view',dup,w/'denied.ofd',w/'missing-source.ofd'],1)
 assert not list(clean.iterdir());r.update(functionalPassed=True,sourceEditedMergedPages=[4,5,9],expectedRefusals=sum(c['expectedExitCode']!=0 for c in r['checks']),otherPackagePayloadsRawUnchanged=True,restrictionDeclarationPreserved=True,absentVersusPresentGlobalPreferenceConflictExplicit=True,firstPDFPhysicalPageUsed=True,UIHintsNotGeometryOrDRM=True)
finally:(w/'report.json').write_text(json.dumps(r,indent=2,ensure_ascii=False)+'\n')
print(json.dumps({k:v for k,v in r.items()if k!='checks'},ensure_ascii=False))
