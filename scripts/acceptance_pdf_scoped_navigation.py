#!/usr/bin/env python3
"""Independent document-scoped XML reference resolution, PDF destinations and appearance.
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
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));assets=a.assets.resolve()/'pdf-scoped-navigation';ns={'o':'http://www.ofdspec.org/2016'}
r=dict(passed=False,calls=[],xmlChecks=[],pdfChecks=[],pairs=[],wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n)for n in ['Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout

def resolve(base,path):return posixpath.normpath(path.lstrip('/') if path.startswith('/') else posixpath.join(posixpath.dirname(base),path))
def model(path,document=0):
 with zipfile.ZipFile(path)as z:
  root=E.fromstring(z.read('OFD.xml'));doc=resolve('OFD.xml',root.findall('o:DocBody',ns)[document].find('o:DocRoot',ns).text);d=E.fromstring(z.read(doc));pages=list(d.find('o:Pages',ns));ids={e.attrib['ID']:i for i,e in enumerate(pages)}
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
 raw=pdf.trailer['/Root']['/Names']['/Dests']['/Names'];keys=[str(raw[i])for i in range(0,len(raw),2)];assert len(keys)==len(set(keys))and keys==sorted(keys,key=lambda x:x.encode('utf-16-be'))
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
def scoped(m,document,order=None):
 order=list(range(len(m['texts'])))if order is None else order
 first={}
 for i,page in enumerate(order):first.setdefault(page,i)
 v=mapped(m,first)
 return dict(v,books={f'doc{document+1}/'+n:d for n,d in v['books'].items()},texts=[m['texts'][i]for i in order],sizes=[m['sizes'][i]for i in order],links=[v['links'][i]for i in order])
def joined(models):
 result=dict(books={},outlines=[],links=[],texts=[],sizes=[]);offset=0
 for i,m in enumerate(models):
  v=mapped(m,{n:n+offset for n in range(len(m['texts']))});result['books'].update({f'doc{i+1}/'+n:d for n,d in v['books'].items()})
  for key in ['outlines','links']:result[key]+=v[key]
  for key in ['texts','sizes']:result[key]+=m[key]
  offset+=len(m['texts'])
 return result
try:
 multi=assets/'multi.ofd';models=[model(multi,i)for i in range(2)];before=hashlib.sha256(multi.read_bytes()).hexdigest()
 assert models[0]['books'].keys()==models[1]['books'].keys()
 refused=w/'default-must-not-exist.pdf';run(['convert-pdf',multi,refused],1);assert not refused.exists()
 output=w/'multi.pdf';run(['convert-pdf',multi,output,'--namespace-bookmarks']);checkpdf(output,joined(models))
 again=w/'again.pdf';run(['convert-pdf',multi,again,'--namespace-bookmarks']);assert again.read_bytes()==output.read_bytes()
 selection=w/'selected.pdf';run(['convert-pdf',multi,selection,'--document','2','--pages','2,1,2','--namespace-bookmarks']);checkpdf(selection,scoped(models[1],1,[1,0,1]))
 for i in range(2):
  single=w/f'single-{i}.pdf';run(['convert-pdf',multi,single,'--document',i+1]);checkpdf(single,models[i])
  named=w/f'named-{i}.pdf';run(['convert-pdf',multi,named,'--document',i+1,'--namespace-bookmarks']);checkpdf(named,scoped(models[i],i))
  for page in [1,2]:cairo(single,page,w/f'single-{i}-{page}');cairo(named,page,w/f'named-{i}-{page}');compare(f'single/scoped/{i}/{page}',w/f'single-{i}-{page}.png',w/f'named-{i}-{page}.png')
 for page,(doc,sourcepage)in enumerate([(0,1),(0,2),(1,1),(1,2)],1):
  cairo(output,page,w/f'multi-{page}');compare(f'multidoc/{page}',w/f'multi-{page}.png',w/f'single-{doc}-{sourcepage}.png')
 for page,sourcepage in enumerate([2,1,2],1):
  cairo(selection,page,w/f'selected-{page}');compare(f'selected/{page}',w/f'selected-{page}.png',w/f'single-1-{sourcepage}.png')
 for name in ['merged','edited']:
  source=assets/f'{name}.ofd';pdf=w/f'{name}.pdf';control=w/f'{name}-unscoped.pdf';m=model(source)
  run(['convert-pdf',source,pdf,'--namespace-bookmarks']);checkpdf(pdf,scoped(m,0))
  run(['convert-pdf',source,control]);checkpdf(control,m)
  for page in range(1,len(m['texts'])+1):
   cairo(pdf,page,w/f'{name}-{page}');cairo(control,page,w/f'{name}-control-{page}');compare(f'{name}/{page}',w/f'{name}-{page}.png',w/f'{name}-control-{page}.png')
 unicode=assets/'unicode.ofd';updf=w/'unicode.pdf';run(['convert-pdf',unicode,updf,'--namespace-bookmarks']);checkpdf(updf,joined([model(unicode,i)for i in range(2)]))
 for flags in [['--namespace-bookmarks','--namespace-bookmarks'],['--namespace-bookmarks','--pages','1'],['--namespace-bookmarks','--document','2','--pages','1'],['--namespace-bookmarks','--document','3']]:
  target=w/'invalid.pdf';run(['convert-pdf',multi,target,*flags],1);assert not target.exists()
 sentinel=w/'sentinel.pdf';sentinel.write_bytes(b'caller sentinel');run(['convert-pdf',multi,sentinel,'--namespace-bookmarks'],1);assert sentinel.read_bytes()==b'caller sentinel'
 assert hashlib.sha256(multi.read_bytes()).hexdigest()==before and not list((w/'clean').iterdir());r['sourceUnmodified']=True;r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),pdfPages=sum(v['pages']for v in r['pdfChecks']),pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed']else 1)
