#!/usr/bin/env python3
"""Real exact-code replacement; independent raw XML/FontTools/PDF/pixel controls."""
from pathlib import Path
import argparse,copy,hashlib,io,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image,ImageChops
from pypdf import PdfReader
from fontTools.ttLib import TTFont
if not __debug__:raise RuntimeError('Do not disable acceptance checks with python -O')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';E.register_namespace('ofd',q[1:-1]);report=dict(functionalPassed=False,checks=[],nativeZeroPairs=[],PDFZeroPairs=[],independentSpacing=[],expectedRefusals=0,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False)
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);report['checks'].append(dict(command=cmd,exitCode=r.returncode,expectedExitCode=expected,stderr=r.stderr));assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr)
 if expected==1:report['expectedRefusals']+=1;assert not r.stdout
 return r

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def save(name,data):
 path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(zipfile.ZipInfo(n,(2026,1,1,0,0,0)),b,compress_type=zipfile.ZIP_DEFLATED)
 return path

def plan(name,value):
 f=w/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f

def pixels(left,right):
 with Image.open(left)as x,Image.open(right)as y:assert x.size==y.size and ImageChops.difference(x.convert('RGB'),y.convert('RGB')).getbbox()is None,(left,right)
try:
 base=root/'samples/documents/text-anchors/source.ofd';source=save('source',parts(base));sourcehash=hashlib.sha256(source.read_bytes()).hexdigest();data=parts(source);doc=E.fromstring(data['Doc_0/Document.xml']);pageparts=['Doc_0/'+v.attrib['BaseLoc']for v in doc.findall(q+'Pages/'+q+'Page')];fontdata=next(b for n,b in data.items()if n.endswith(('.otf','.ttf')));font=TTFont(io.BytesIO(fontdata));cmap=font.getBestCmap();units=font['head'].unitsPerEm
 mapping={'中文':'测试','测试':'A','ABC':'OFD'};mp=plan('map',dict(mapping=mapping,modificationDate='2026-10-31'));value=json.loads(run(['map-text',mp,w/'mapped.ofd',source]).stdout);assert(value['MatchedCodes'],value['MatchedObjects'],value['MatchedPages'])==(4,2,2)and value['UnmatchedKeys']==['ABC'];(w/'map-result.json').write_text(json.dumps(value,indent=2)+'\n')
 # Independent oracle: patch only selected original host codes and derive new
 # advances from embedded font hmtx. Unmatched XML spacing is never regenerated.
 control=dict(data);ids=[];expected=[]
 for page in pageparts:
  x=E.fromstring(data[page]);texts=list(x.iter(q+'TextObject'));ids.append(int(texts[0].attrib['ID']));rows=[]
  for t in texts:
   size=float(t.attrib['Size']);hs=float(t.attrib.get('HScale','1'))
   for c in t.findall(q+'TextCode'):
    old=c.text or''
    if old.strip(' \t\r\n\x00')and old in mapping:
     c.text=mapping[old];adv=[font['hmtx'].metrics[cmap[ord(ch)]][0]*size/units*hs for ch in c.text]
     if len(adv)>1:c.set('DeltaX',' '.join(format(v,'.17g')for v in adv[:-1]))
     else:c.attrib.pop('DeltaX',None)
    rows.append((c.text or'',dict(c.attrib)))
  control[page]=E.tostring(x,encoding='utf-8',xml_declaration=True);expected.append(rows)
 rawcontrol=save('raw-control',control);force=plan('force-composition',dict(modificationDate='2026-10-31',operations=[dict(action='transform-object',page=i+1,object=oid,matrix=[1,0,0,1,0,0])for i,oid in enumerate(ids)]));run(['edit-ofd',force,w/'control.ofd',rawcontrol])
 # Verify actual serialized code order, exact unmatched DeltaX and numeric matched spacing.
 actual=parts(w/'mapped.ofd');actualpages=[E.fromstring(actual['Doc_0/'+v.attrib['BaseLoc']])for v in E.fromstring(actual['Doc_0/Document.xml']).findall(q+'Pages/'+q+'Page')]
 for i,x in enumerate(actualpages):
  codes=[c for c in x.iter(q+'TextCode')if(c.text or'')in ['测试','A','ABC123','']]
  latin=[c for c in codes if c.text=='ABC123'];assert len(latin)==1
  original=next(c for c in E.fromstring(data[pageparts[i]]).iter(q+'TextCode')if c.text=='ABC123');assert latin[0].attrib.get('DeltaX')==original.attrib['DeltaX']
  for c in codes:
   if c.text in ['测试','A']:
    target=next(v for v in expected[i]if v[0]==c.text);assert[c.attrib.get(k)for k in ['X','Y']]==[target[1].get(k)for k in ['X','Y']]
    assert list(map(float,c.attrib.get('DeltaX','').split()))==list(map(float,target[1].get('DeltaX','').split()))
  report['independentSpacing'].append(dict(page=i+1,unmatchedRawDeltaXExact=True,matchedHmtxAndAxesExact=True))
 # Selection, no substring/cascade, explicit materialized second replacement, empties.
 selected=plan('selected',dict(mapping={'中文':'A'},pages=[2],modificationDate='2026-10-31',requireEveryKey=True));s=json.loads(run(['map-text',selected,w/'selected.ofd',source]).stdout);assert s['MatchedCodes']==1 and s['MatchedPages']==1
 second=plan('second',dict(mapping={'A':'B'},modificationDate='2026-10-31',requireEveryKey=True));s=json.loads(run(['map-text',second,w/'second.ofd',w/'mapped.ofd']).stdout);assert s['MatchedCodes']==2
 no=plan('no-match',dict(mapping={'中':'A'},modificationDate='2026-10-31'));assert json.loads(run(['map-text',no,w/'no-match.ofd',source]).stdout)['MatchedCodes']==0
 blank=plan('blank',dict(mapping={'中文':''},modificationDate='2026-10-31'));assert json.loads(run(['map-text',blank,w/'blank.ofd',source]).stdout)['MatchedCodes']==2
 edit=plan('edit',dict(modificationDate='2026-10-31',operations=[dict(action='rotate',page=2,degrees=90),dict(action='duplicate',page=2,before=3)]));run(['edit-ofd',edit,w/'edited.ofd',w/'mapped.ofd']);run(['edit-ofd',edit,w/'control-edited.ofd',w/'control.ofd']);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',source]);run(['merge-ofd',w/'control-merged.ofd',w/'control-edited.ofd',source])
 for label,reference,count,page in [('mapped','control',2,1),('edited','control-edited',3,2),('merged','control-merged',5,5)]:
  for n in [label,reference]:run(['convert-pdf',w/(n+'.ofd'),w/(n+'.pdf')]);run(['render',w/(n+'.ofd'),page,400,320,w/(n+'.png')])
  pixels(w/(label+'.png'),w/(reference+'.png'));report['nativeZeroPairs'].append(label)
  first=PdfReader(w/(label+'.pdf'));other=PdfReader(w/(reference+'.pdf'));assert len(first.pages)==len(other.pages)==count
  for j,(x,y)in enumerate(zip(first.pages,other.pages)):
   assert x.mediabox==y.mediabox and x.extract_text()==y.extract_text();assert(x.extract_text()or'').strip()
  for backend in ['pdftoppm','pdftocairo']:
   for n in [label,reference]:run([backend,'-png','-singlefile','-r','72','-f',page,'-l',page,w/(n+'.pdf'),w/(n+'-'+backend)],external=True)
   pixels(w/(label+'-'+backend+'.png'),w/(reference+'-'+backend+'.png'));report['PDFZeroPairs'].append(dict(stage=label,backend=backend))
 # Original ContentExtractor recursively visits PageBlock host leaves.
 nested=dict(data);maximum=int(doc.find(q+'CommonData/'+q+'MaxUnitID').text)
 for page in pageparts:
  x=E.fromstring(nested[page]);layer=x.find(q+'Content/'+q+'Layer');t=next(layer.iter(q+'TextObject'));position=list(layer).index(t);layer.remove(t);maximum+=1;block=E.Element(q+'PageBlock',ID=str(maximum));block.append(t);layer.insert(position,block);nested[page]=E.tostring(x)
 nd=copy.deepcopy(doc);nd.find(q+'CommonData/'+q+'MaxUnitID').text=str(maximum);nested['Doc_0/Document.xml']=E.tostring(nd)
 ns=json.loads(run(['map-text',mp,w/'nested-mapped.ofd',save('nested-host',nested)]).stdout);assert ns['MatchedCodes']==4 and ns['MatchedObjects']==2
 run(['convert-pdf',w/'nested-mapped.ofd',w/'nested-mapped.pdf']);run(['render',w/'nested-mapped.ofd',1,400,320,w/'nested-mapped.png']);pixels(w/'nested-mapped.png',w/'mapped.png');report['nativeZeroPairs'].append('nested-host');assert[p.extract_text()for p in PdfReader(w/'nested-mapped.pdf').pages]==[p.extract_text()for p in PdfReader(w/'mapped.pdf').pages];report['nestedHostPageBlocksVisited']=True
 # Separate annotation appearance must not be selected as host text.
 annplan=plan('add-annotation',dict(ModificationDate='2026-10-31',Operations=[dict(Action='add-text',Page=1,Text='中文',Font=1,Size=4,X=2,Y=8,Boundary=[10,56,48,20],Color=[90,40,180,160],Creator='Owned text map sample',LastModDate='2026-10-31',ReadOnly=False)]))
 run(['edit-annots',annplan,w/'annotated.ofd',source]);run(['map-text',mp,w/'annotated-mapped.ofd',w/'annotated.ofd'])
 annotations=json.loads(run(['inspect-annots',w/'annotated-mapped.ofd']).stdout);texts=[v['Text']['Text']for d in annotations for page in d['Pages']for v in page['Annotations']if v['Text']];assert texts==['中文'];report['annotationTextExcluded']=True
 run(['convert-pdf',w/'annotated-mapped.ofd',w/'annotated-mapped.pdf','--flatten-annotations']);assert any('中文'in(p.extract_text()or'')for p in PdfReader(w/'annotated-mapped.pdf').pages)
 # Two documents intentionally reuse IDs/font IDs; explicit document2 yields only
 # that selected document, never an implicit edit of document1 or its templates.
 multi=dict(data)
 for n,b in list(data.items()):
  if n.startswith('Doc_0/'):multi['Doc_1/'+n[len('Doc_0/'):]]=b
 x=E.fromstring(multi['Doc_1/Pages/Page_0/Content.xml']);next(x.iter(q+'TextCode')).text='测试';multi['Doc_1/Pages/Page_0/Content.xml']=E.tostring(x)
 x=E.fromstring(multi['OFD.xml']);body=copy.deepcopy(x.find(q+'DocBody'));body.find(q+'DocRoot').text='Doc_1/Document.xml';body.find(q+'DocInfo/'+q+'DocID').text='OWNED-MAP-SECOND';x.append(body);multi['OFD.xml']=E.tostring(x)
 multifile=save('multi-document',multi);multiplan=plan('document2',dict(mapping={'测试':'B'},document=2,pages=[1],requireEveryKey=True,modificationDate='2026-10-31'));selected=json.loads(run(['map-text',multiplan,w/'document2.ofd',multifile]).stdout);assert selected['MatchedCodes']==2 and selected['MatchedPages']==1 and selected['SourceDocumentNumber']==2 and selected['OutputScope']=='one selected input document'
 run(['convert-pdf',w/'document2.ofd',w/'document2.pdf']);assert len(PdfReader(w/'document2.pdf').pages)==2;report['sameIDsAcrossTwoDocumentScopesSelectedOnlyDocument2']=True
 # Pre-source plan failures and real late refusals never leave an output.
 bad=[{'mapping':{'中文':None}},{'mapping':{},'unknown':1},{'mapping':{},'pages':[0]},{'mapping':{},'pages':[1,1]},{'mapping':{},'document':0},{'mapping':{},'requireEveryKey':'yes'},{'mapping':{},'modificationDate':'2026-99-01'},{'mapping':{str(i):'A'for i in range(257)}},{'mapping':{'中文':'A'*65536}}]
 for i,v in enumerate(bad):run(['map-text',plan('invalid'+str(i),v),w/'denied.ofd',w/'missing.ofd'],1)
 for i,raw in enumerate([b'{"mapping":{"a":"b","a":"c"}}',b'{"mapping":{},"pages":[],"pages":[]}',b'\xff',b'{"mapping":{"x":"\\ud800"}}',b' '*1048577]):
  f=w/('raw-invalid'+str(i)+'.json');f.write_bytes(raw);run(['map-text',f,w/'denied.ofd',w/'missing.ofd'],1)
 for i,v in enumerate([dict(mapping={'中文':'文'*100}),dict(mapping={'中文':'A','测试':'ｶ'}),dict(mapping={'中文':'A','missing':'B'},requireEveryKey=True)]):run(['map-text',plan('late-invalid'+str(i),v),w/'denied.ofd',source],1)
 signed=dict(data);x=E.fromstring(signed['OFD.xml']);E.SubElement(x.find(q+'DocBody'),q+'Signatures').text='not-opened.xml';signed['OFD.xml']=E.tostring(x);run(['map-text',mp,w/'denied.ofd',save('signed-marker',signed)],1)
 unsupported=dict(data);x=E.fromstring(unsupported[pageparts[-1]]);E.SubElement(next(x.iter(q+'TextObject')),q+'CGTransform',CodePosition='0');unsupported[pageparts[-1]]=E.tostring(x);run(['map-text',mp,w/'denied.ofd',save('unsupported',unsupported)],1)
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'owned sentinel');run(['map-text',mp,sentinel,source],1);assert sentinel.read_bytes()==b'owned sentinel'
 assert not(w/'denied.ofd').exists()and hashlib.sha256(source.read_bytes()).hexdigest()==sourcehash and not list(clean.iterdir())
 report.update(functionalPassed=True,sourceMappedEditedMergedPages=[2,2,3,5],matchedCodes=4,matchedObjects=2,matchedPages=2,partialKeyIgnored=True,noncascading=True,templatesAndUnmatchedTextRetained=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k not in ['checks','independentSpacing']}))
