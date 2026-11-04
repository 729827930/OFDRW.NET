#!/usr/bin/env python3
"""Fresh local CLI and independent raw XML/pypdf XYZ default-axis checks.

No browser or external actions. Same-backend body controls keep tolerance0;
PDF numeric coordinates use the established1e-10 point conversion check.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,copy,hashlib,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import NullObject
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','source','control','body','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty';empty.mkdir();q='{http://www.ofdspec.org/2016}';k=72/25.4
assert os.environ['DOTNET_GENERATE_ASPNET_CERTIFICATE']=='false'and os.environ['DOTNET_CLI_HOME']=='/tmp/ofdrw-dotnet-home'
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8')
r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,calls=[],pdfChecks={},pixelPairs=[],browserCalls=0,externalTargetsVisited=0,push=False,deployment=False)
def run(args,expected=0):
 cmd=[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(command=cmd,exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(cmd,v.stdout,v.stderr);return v

def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return {n:z.read(n)for n in z.namelist()}
def relative(base,name):return name.lstrip('/')if name.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(base),name))
def records(path):
 raw=parts(path);dp=E.fromstring(raw['OFD.xml']).find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(raw[dp]);nom=doc.find(q+'CommonData/'+q+'PageArea/'+q+'PhysicalBox').text;pages=[]
 for p in doc.find(q+'Pages'):
  name=relative(dp,p.attrib['BaseLoc']);pg=E.fromstring(raw[name]);box=pg.find(q+'Area/'+q+'PhysicalBox');pages.append(dict(id=int(p.attrib['ID']),box=list(map(float,(box.text if box is not None else nom).split())),path=name,xml=pg))
 return raw,dp,doc,pages

def scalar(d,n):
 x=d.find(q+n)
 if x is None or not x.text:return 0
 text=x.text.strip(' \t\r\n');return 0 if not text else float(text)
def pdf_check(label,ofd,pdf,selection=None):
 raw,dp,doc,ps=records(ofd);selection=selection or list(range(1,len(ps)+1));d=PdfReader(pdf,strict=True);assert len(d.pages)==len(selection);indices={}
 for i,n in enumerate(selection):indices.setdefault(ps[n-1]['id'],i)
 books={v.attrib['Name']:v.find(q+'Dest')for v in doc.findall(q+'Bookmarks/'+q+'Bookmark')};root=d.trailer['/Root'];names=root.get('/Names',{});destnames=names.get('/Dests',{}).get('/Names',[]);actual={str(n):v.get_object()['/D']for n,v in zip(destnames[::2],destnames[1::2])};assert set(actual)==set(books);pdf_indices={p.indirect_reference.idnum:i for i,p in enumerate(d.pages)};checked=0
 def target(e,arr):
  nonlocal checked
  assert e.attrib['Type']=='XYZ'and str(arr[1])=='/XYZ'and len(arr)==5;n=indices[int(e.attrib['PageID'])];assert pdf_indices[arr[0].idnum]==n;box=ps[selection[n]-1]['box'];x=(scalar(e,'Left')-box[0])*k;y=(box[1]+box[3]-scalar(e,'Top'))*k
  assert not isinstance(arr[2],NullObject)and not isinstance(arr[3],NullObject);assert abs(float(arr[2])-x)<1e-10 and abs(float(arr[3])-y)<1e-10,(label,E.tostring(e),arr,(x,y));zoom=scalar(e,'Zoom');assert isinstance(arr[4],NullObject)if zoom==0 else float(arr[4])==zoom;checked+=1
 def dest(go):return go.find(q+'Dest')if go.find(q+'Dest')is not None else books[go.find(q+'Bookmark').attrib['Name']]
 for name,e in books.items():target(e,actual[name])
 def outlines(nodes,parent):
  ref=parent.get('/First')
  for node in nodes:
   v=ref.get_object();assert str(v['/Title'])==node.attrib['Title'];go=node.find(q+'Actions/'+q+'Action/'+q+'Goto')
   if go is not None:target(dest(go),v['/Dest'])
   children=node.findall(q+'OutlineElem')
   if children:outlines(children,v)
   ref=v.get('/Next')
  assert ref is None
 nodes=doc.findall(q+'Outlines/'+q+'OutlineElem')
 if nodes:outlines(nodes,root['/Outlines'])
 template_by_id={v.attrib['ID']:v for v in doc.findall(q+'CommonData/'+q+'TemplatePage')}
 for pg,n in zip(d.pages,selection):
  rawpage=ps[n-1]['xml'];expected=[]
  # These owned templates are backgrounds, matching the source traversal.
  for use in rawpage.findall(q+'Template'):
   t=template_by_id[use.attrib['TemplateID']];assert t.attrib.get('ZOrder','Background')=='Background';tx=E.fromstring(raw[relative(dp,t.attrib['BaseLoc'])]);expected += [dest(go)for go in tx.findall('.//'+q+'Goto')]
  expected += [dest(go)for go in rawpage.findall('.//'+q+'Goto')];anns=[v.get_object()for v in pg.get('/Annots',[])];assert len(anns)==len(expected),(label,len(anns),len(expected))
  for e,ann in zip(expected,anns):assert ann['/Subtype']=='/Link';target(e,ann['/Dest'])
 texts=[''.join(p.extract_text().split())for p in d.pages];assert all(t in ['中文测试XYZ','中文表单Go']for t in texts)
 r['pdfChecks'][label]=dict(pages=len(d.pages),numericTargetsChecked=checked,allAxesNumeric=True,zoomRetentionIndependent=True,selectedPageOrder=selection,sourceUnicode=texts)
 return d

def convert(label,source,selection=None):
 path=w/(label+'.pdf');args=['convert-pdf',source,path]
 if selection:args+=['--pages',','.join(map(str,selection))]
 run(args);return pdf_check(label,source,path,selection)
def plan(name,value):
 path=w/(name+'.json');path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path

def rewrite(name,source,edit):
 raw,dp,doc,_=records(source);edit(doc);raw[dp]=E.tostring(doc);path=w/(name+'.ofd')
 with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
  for n,v in raw.items():z.writestr(n,v)
 return path

def pixel_pair(x,y,label):
 with Image.open(x)as a,Image.open(y)as b:
  assert a.size==b.size;aa=a.convert('RGB').tobytes();bb=b.convert('RGB').tobytes();ds=[abs(v-u)for v,u in zip(aa,bb)];r['pixelPairs'].append(dict(label=label,differentChannels=sum(v!=0 for v in ds),maxChannelError=max(ds),tolerance=0,passed=aa==bb));assert aa==bb,label
try:
 source=a.source.resolve();control=a.control.resolve();body=a.body.resolve();sr,dp,sx,ps=records(source);cr,_,cx,_=records(control)
 for name,v in sr.items():
  if name!=dp and not name.endswith('Content.xml'):assert v==cr[name],name
 books=sx.findall(q+'Bookmarks/'+q+'Bookmark');assert len(books)==3;dd=books[0].find(q+'Dest');assert dd.find(q+'Left')is None and dd.find(q+'Top')is None;assert books[1].find(q+'Dest/'+q+'Left')is None and books[2].find(q+'Dest/'+q+'Top')is None
 run(['inspect-navigation',source]);run(['inspect-links',source]);convert('source',source);convert('explicit',control)
 assert(w/'source.pdf').read_bytes()==(w/'explicit.pdf').read_bytes();run(['convert-pdf',body,w/'body.pdf']);bp=PdfReader(w/'body.pdf',strict=True);sp=PdfReader(w/'source.pdf',strict=True)
 for i,(x,y)in enumerate(zip(sp.pages,bp.pages),1):
  assert x.get_contents().get_data()==y.get_contents().get_data()and x.extract_text()==y.extract_text()
  for ofd,label in[(source,'source'),(body,'body')]:run(['render',ofd,i,200,160,w/f'{label}-native-{i}.png'])
  pixel_pair(w/f'source-native-{i}.png',w/f'body-native-{i}.png',f'Native-navigation-body-{i}')
  for path,label in[(w/'source.pdf','source'),(w/'body.pdf','body')]:
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','200','-scale-to-y','160',str(path),str(w/f'{label}-cairo-{i}')],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
  pixel_pair(w/f'source-cairo-{i}.png',w/f'body-cairo-{i}.png',f'Cairo-navigation-body-{i}')
 # Real template edit and repeated use: no GUI or automatic action invocation.
 t=sx.find(q+'CommonData/'+q+'TemplatePage');tx=E.fromstring(sr[relative(dp,t.attrib['BaseLoc'])]);obj=tx.find('.//'+q+'PathObject');lp=plan('template-link',dict(Operations=[dict(Template=int(t.attrib['ID']),Object=int(obj.attrib['ID']),DestinationPage=2,Type='XYZ',Left=15)]));run(['edit-links',lp,w/'template-linked.ofd',source]);convert('template-linked',w/'template-linked.ofd');assert all(len(v['Links'])==2 for v in json.loads(run(['inspect-links',w/'template-linked.ofd']).stdout))
 ep=plan('edit',dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=3),dict(action='rotate',page=2,degrees=90)]));run(['edit-ofd',ep,w/'edited.ofd',w/'template-linked.ofd']);convert('edited',w/'edited.ofd');bs=records(w/'edited.ofd')[2].findall(q+'Bookmarks/'+q+'Bookmark');origin=bs[0].find(q+'Dest');assert scalar(origin,'Left')==50 and scalar(origin,'Top')==-10
 run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',body]);convert('merged',w/'merged.ofd');convert('selected',source,[2,1,2])
 run(['convert-pdf',source,w/'missing-target.pdf','--pages','1'],1);assert not(w/'missing-target.pdf').exists()
 def first(x):return x.find(q+'Bookmarks/'+q+'Bookmark/'+q+'Dest')
 for name,value in [('empty',''),('ascii-empty',' \t\r\n')]:
  raw=rewrite(name,source,lambda x:[E.SubElement(first(x),q+n).__setattr__('text',value)for n in ['Left','Top']]);convert(name,raw);assert(w/(name+'.pdf')).read_bytes()==(w/'source.pdf').read_bytes()
 for name,value in [('nan','NaN'),('nbsp','\u00a0'),('outside','999999999'),('infinite','Infinity')]:
  raw=rewrite(name,source,lambda x:E.SubElement(first(x),q+'Left').__setattr__('text',value));run(['inspect-navigation',raw],1);run(['convert-pdf',raw,w/(name+'.pdf')],1);assert not(w/(name+'.pdf')).exists()
 # Effective zero outside a positive-origin page refuses; it is never clamped.
 # Page Area takes precedence over template/default fallback. Explicitly set
 # the target page's own PhysicalBox; changing only CommonData is ineffective
 # when this fixture inherits its first template's page area.
 badparts,_,_,badpages=records(source);target=badpages[1];pagexml=target['xml'];area=E.Element(q+'Area');E.SubElement(area,q+'PhysicalBox').text='1 1 100 80';pagexml.insert(0,area);badparts[target['path']]=E.tostring(pagexml);wrong=w/'positive-origin.ofd'
 with zipfile.ZipFile(wrong,'x',zipfile.ZIP_DEFLATED)as z:
  for n,v in badparts.items():z.writestr(n,v)
 assert records(wrong)[3][1]['box']==[1,1,100,80];run(['inspect-navigation',wrong],1)
 crop=plan('crop-default-point',dict(modificationDate='2026-11-04',operations=[dict(action='crop',page=2,box=[1,1,30,30])]));run(['edit-ofd',crop,w/'bad-crop.ofd',source],1);assert not(w/'bad-crop.ofd').exists()
 sentinel=w/'sentinel.pdf';sentinel.write_bytes(b'keep');run(['convert-pdf',source,sentinel],1);assert sentinel.read_bytes()==b'keep'
 assert not list(clean.iterdir());r['functionalPassed']=True;r['strictBodyControlsPassed']=all(v['passed']for v in r['pixelPairs']);r['declarationOmissionPreserved']=True;r['explicitZeroPdfByteIdentical']=True;r['fullLibraryVisualAcceptancePassed']=False;r['scope']='Declared OFD XYZ default0, not PDF retained axes. Pypdf raw targets, selected first occurrence, template/edit/merge and unchanged body checks; no GUI/broadinterop/fullvisual claim.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps(r,ensure_ascii=False,indent=2))
