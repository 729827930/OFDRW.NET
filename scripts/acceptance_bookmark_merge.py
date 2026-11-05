#!/usr/bin/env python3
"""Independent XML reference resolution, PDF destinations and same-backend appearance.
No SDK, browser or external resource requests. Caller provides already published CLI.
"""
import argparse,hashlib,importlib.metadata,json,os,posixpath,subprocess,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Safe development environment required')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));assets=a.assets.resolve()/'bookmark-merge';ns={'o':'http://www.ofdspec.org/2016'}
r=dict(passed=False,calls=[],xmlChecks=[],pdfChecks=[],pairs=[],wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def resolve(base,path):return posixpath.normpath(path.lstrip('/') if path.startswith('/') else posixpath.join(posixpath.dirname(base),path))
def model(path):
 with zipfile.ZipFile(path)as z:
  root=E.fromstring(z.read('OFD.xml'));doc=resolve('OFD.xml',root.find('o:DocBody/o:DocRoot',ns).text);d=E.fromstring(z.read(doc));pages=list(d.find('o:Pages',ns));ids={e.attrib['ID']:i for i,e in enumerate(pages)}
  def dest(e):return dict(page=ids[e.attrib['PageID']],kind=e.attrib['Type'],**{v.tag.split('}')[1]:float(v.text)for v in e})
  books={e.attrib['Name']:dest(e.find('o:Dest',ns))for e in d.find('o:Bookmarks',ns)}
  def target(e):
   q=e.find('o:Dest',ns);return dest(q)if q is not None else books[e.find('o:Bookmark',ns).attrib['Name']]
  def node(e):
   g=e.find('o:Actions/o:Action/o:Goto',ns);return dict(title=e.attrib['Title'],expanded=e.attrib.get('Expanded'),count=e.attrib.get('Count'),target=target(g)if g is not None else None,children=[node(c)for c in e.findall('o:OutlineElem',ns)])
  outlines=[node(e)for e in d.find('o:Outlines',ns)];texts=[];links=[];sizes=[]
  for e in pages:
   page=E.fromstring(z.read(resolve(doc,e.attrib['BaseLoc'])));texts.append(''.join(t.text or '' for t in page.findall('.//o:TextCode',ns)));sizes.append(list(map(float,page.find('o:Area/o:PhysicalBox',ns).text.split())))
   links.append([target(g)for g in page.findall('.//o:Actions/o:Action/o:Goto',ns)])
  return dict(books=books,outlines=outlines,texts=texts,links=links,sizes=sizes)
def mapped(m,targets):
 def dest(d):return dict(d,page=targets[d['page']])
 def node(n):return dict(n,target=dest(n['target'])if n['target']else None,children=list(map(node,n['children'])))
 return dict(books={k:dest(v)for k,v in m['books'].items()},outlines=list(map(node,m['outlines'])),links=[[dest(d)for d in row]for row in m['links']])
def rotated(d):
 if d['page']!=0 or d['kind']=='Fit':return d
 v=dict(d);kind=d['kind']
 if kind=='XYZ':v.update(Left=40-d.get('Top',0),Top=d.get('Left',0))
 elif kind=='FitV':v.pop('Left',None);v.update(kind='FitH',Top=d.get('Left',0))
 elif kind=='FitH':v.pop('Top',None);v.update(kind='FitV',Left=40-d.get('Top',0))
 elif kind=='FitR':v.update(Left=40-d['Bottom'],Top=d['Left'],Right=40-d['Top'],Bottom=d['Right'])
 else:raise AssertionError(kind)
 return v

def checkpdf(path,m):
 pdf=PdfReader(path,strict=True);assert len(pdf.pages)==len(m['texts']);k=72/25.4
 def checkdest(array,d):
  assert pdf.pages[d['page']].indirect_reference==array[0] and str(array[1])=='/'+d['kind'],(array,d)
  box=m['sizes'][d['page']];x,y,width,height=box;kind=d['kind']
  expected=[]
  if kind=='XYZ':expected=[(d.get('Left',0)-x)*k,(y+height-d.get('Top',0))*k,d.get('Zoom')]
  if kind=='FitH':expected=[(y+height-d.get('Top',0))*k]
  if kind=='FitV':expected=[(d.get('Left',0)-x)*k]
  if kind=='FitR':expected=[(d['Left']-x)*k,(y+height-d['Bottom'])*k,(d['Right']-x)*k,(y+height-d['Top'])*k]
  assert len(array)==len(expected)+2
  for actual,value in zip(array[2:],expected):
   if value is None:assert actual.__class__.__name__=='NullObject'
   else:assert abs(float(actual)-value)<=0.00000051,(actual,value) # existing PDF six-decimal serialization, not pixel tolerance
 assert set(pdf.named_destinations)==set(m['books'])
 for name,d in m['books'].items():checkdest(pdf.named_destinations[name].dest_array,d)
 def walk(ref,nodes):
  for n in nodes:
   node=ref.get_object();assert str(node['/Title'])==n['title'];checkdest(node['/Dest'],n['target'])
   if n['children']:assert int(node['/Count'])<0;walk(node['/First'],n['children'])
   ref=node.get('/Next')
  assert ref is None
 walk(pdf.trailer['/Root']['/Outlines']['/First'],m['outlines'])
 for page,text,links in zip(pdf.pages,m['texts'],m['links']):
  assert(page.extract_text()or'').strip()==text
  annotations=[x.get_object()for x in page.get('/Annots',[])];assert len(annotations)==len(links)
  for annotation,d in zip(annotations,links):checkdest(annotation['/Dest'],d)
 r['pdfChecks'].append(dict(file=path.name,pages=len(pdf.pages),bookmarks=len(m['books']),links=sum(map(len,m['links'])),passed=True))
def cairo(path,page,prefix):
 v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(page),'-l',str(page),'-scale-to-x','120','-scale-to-y','80',str(path),str(prefix)],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr

def compare(label,x,y):
 with Image.open(x)as im:sx=im.size;bx=im.convert('RGBA').tobytes()
 with Image.open(y)as im:sy=im.size;by=im.convert('RGBA').tobytes()
 assert sx==sy;diff=[abs(a-b)for a,b in zip(bx,by)];row=dict(label=label,differentChannels=sum(v!=0 for v in diff),maxChannelError=max(diff),tolerance=0);r['pairs'].append(row);assert not any(diff),row
try:
 sources=[assets/'a.ofd',assets/'b.ofd'];original=[model(p)for p in sources];hashes=[hashlib.sha256(p.read_bytes()).hexdigest()for p in sources]
 output=w/'merged.ofd';trace=json.loads(run(['merge-pages',assets/'merge.json',output,*sources]));assert trace['PageCount']==6
 expectedTrace=[]
 for selection,source in [(1,2),(2,1)]:
  for i,name in enumerate(original[source-1]['books'],1):expectedTrace.append(dict(Selection=selection,Source=source,Document=1,OriginalName=name,OutputName=f'bookmark-{selection}-{i}'))
 assert trace['BookmarkIdentities']==expectedTrace
 am,bm=mapped(original[0],{0:2,1:3}),mapped(original[1],{0:1,1:0});m=model(output)
 books={}
 for i,source in enumerate([bm,am],1):books.update({f'bookmark-{i}-{n}':v for n,v in enumerate(source['books'].values(),1)})
 expected=dict(books=books,outlines=bm['outlines']+am['outlines'],links=[bm['links'][1],bm['links'][0],am['links'][0],am['links'][1],bm['links'][0],bm['links'][1]],texts=[original[1]['texts'][1],original[1]['texts'][0],*original[0]['texts'],*original[1]['texts']],sizes=[[0,0,60,40]]*6)
 assert m==expected,(m,expected);r['xmlChecks'].append(dict(file='merged.ofd',passed=True,bookmarks=len(books),links=6))
 duplicate=w/'duplicate.ofd';run(['merge-pages',assets/'merge.json',duplicate,*sources]);assert duplicate.read_bytes()==output.read_bytes()
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel');bad=w/'bad.json'
 for key,value in [('namespaceBookmarks',False),('namespaceAttachments',False),('namespaceBookmarks','true'),('namespaceBookmarks',None)]:
  plan=json.loads((assets/'merge.json').read_text());plan[key]=value;bad.write_text(json.dumps(plan));run(['merge-pages',bad,sentinel,*sources],1);assert sentinel.read_bytes()==b'caller sentinel'
 bad.write_text('{"namespaceBookmarks":true,"namespaceBookmarks":true,"selections":[{"source":1}]}');run(['merge-pages',bad,sentinel,*sources],1);assert sentinel.read_bytes()==b'caller sentinel'
 plan=json.loads((assets/'merge.json').read_text());plan['selections']=[dict(source=1,pages=[1])];bad.write_text(json.dumps(plan));run(['merge-pages',bad,sentinel,*sources],1);assert sentinel.read_bytes()==b'caller sentinel'
 pdf=w/'merged.pdf';run(['convert-pdf',output,pdf,'--embed-attachments']);checkpdf(pdf,m)
 editplan=w/'edit.json';editplan.write_text(json.dumps(dict(modificationDate='2026-11-05',operations=[dict(action='rotate',page=1,degrees=90)])));edited=w/'edited.ofd';run(['edit-ofd',editplan,edited,output]);em=model(edited)
 def rotatenode(n):return dict(n,target=rotated(n['target']),children=list(map(rotatenode,n['children'])))
 expectedEdit=dict(m,books={k:rotated(v)for k,v in books.items()},outlines=list(map(rotatenode,m['outlines'])),links=[[rotated(d)for d in row]for row in m['links']],sizes=[[0,0,40,60]]+m['sizes'][1:]);assert em==expectedEdit;r['xmlChecks'].append(dict(file='edited.ofd',passed=True,bookmarks=len(books),links=6))
 epdf=w/'edited.pdf';run(['convert-pdf',edited,epdf,'--embed-attachments']);checkpdf(epdf,em)
 for i,s in enumerate(sources):
  spdf=w/f'source-{i}.pdf';run(['convert-pdf',s,spdf,'--embed-attachments']);checkpdf(spdf,original[i])
  for pg in [1,2]:run(['render',s,pg,120,80,w/f'source-{i}-{pg}.png']);cairo(spdf,pg,w/f'source-{i}-{pg}-cairo')
 for page,(i,pg)in enumerate([(1,2),(1,1),(0,1),(0,2),(1,1),(1,2)],1):
  run(['render',output,page,120,80,w/f'merged-{page}.png']);compare(f'merged/{page}/Native',w/f'merged-{page}.png',w/f'source-{i}-{pg}.png');cairo(pdf,page,w/f'merged-{page}-cairo');compare(f'merged/{page}/Cairo',w/f'merged-{page}-cairo.png',w/f'source-{i}-{pg}-cairo.png')
 assert hashes==[hashlib.sha256(p.read_bytes()).hexdigest()for p in sources];assert not list((w/'clean').iterdir());r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=sum(v['pages']for v in r['pdfChecks']),pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
