#!/usr/bin/env python3
"""Independent cmap14/width/cluster checks and one-glyph XML controls for rich UVS.
No SDK, downloads, browser, or modification of installed reference tools.
"""
if not __debug__:raise RuntimeError('Assertions required')
import argparse,copy,hashlib,importlib.metadata,io,json,os,posixpath,subprocess,sys,zipfile,xml.etree.ElementTree as ET
from pathlib import Path
from fontTools.ttLib import TTFont
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for key in ['published','assets','work-dir','dotnet-root']:p.add_argument('--'+key,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.resolve();w.mkdir(exist_ok=False)
for n in ['clean','empty']:(w/n).mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false' or not Path(os.environ.get('DOTNET_CLI_HOME','')).is_absolute():raise RuntimeError('Configure certificate disable and absolute CLI Home')
env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'));assets=a.assets.resolve()/'rich-variation';font=root/'tests/Ofdrw.Tests/Fixtures/VariationCmap/variation.ttf';O='http://www.ofdspec.org/2016';ns={'o':O};ET.register_namespace('ofd',O)
sys.path.insert(0,str(root/'tests/reference'));from svg_rasterizer import render,validate
r=dict(passed=False,calls=[],pairs=[],mappedObjects=0,mappedClusters=0,pdfPages=0,wholeLibraryVisualPassed=False,versions={n:importlib.metadata.version(n) for n in ['fonttools','Pillow','pypdf']})
def run(args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append(dict(args=list(map(str,args)),exit=v.returncode,expected=expected,stderr=v.stderr));assert v.returncode==expected,(args,v.stdout,v.stderr);return v.stdout
def resolve(base,path):return posixpath.normpath(path.lstrip('/') if path.startswith('/') else posixpath.join(posixpath.dirname(base),path))
def clusters(ft,text):
 cmap=ft.getBestCmap();uvs=next((t.uvsDict for t in ft['cmap'].tables if t.format==14),{});out=[];at=unit=0
 while at<len(text):
  cp=ord(text[at]);name=cmap[cp];s=text[at];at+=1;variant=False
  if at<len(text) and ord(text[at]) in uvs:
   choices=dict(uvs[ord(text[at])]);assert cp in choices;name=choices[cp] or name;s+=text[at];at+=1;variant=True
  length=len(s.encode('utf-16-le'))//2;out.append(dict(text=s,start=unit,length=length,gid=ft.getGlyphID(name),width=ft['hmtx'][name][0]/ft['head'].unitsPerEm,variant=variant));unit+=length
 return out

def control(source,target):
 with zipfile.ZipFile(source) as z:
  files={n:z.read(n) for n in z.namelist()};docpath=resolve('OFD.xml',ET.fromstring(files['OFD.xml']).find('o:DocBody/o:DocRoot',ns).text);doc=ET.fromstring(files[docpath]);fonts={}
  for res in doc.findall('o:CommonData/o:PublicRes',ns):
   path=resolve(docpath,res.text);rx=ET.fromstring(files[path]);base=resolve(path,rx.attrib.get('BaseLoc','')+'/dummy')
   for f in rx.findall('o:Fonts/o:Font',ns):fonts[f.attrib['ID']]=TTFont(io.BytesIO(files[resolve(base,f.find('o:FontFile',ns).text)]))
  maxid=doc.find('o:CommonData/o:MaxUnitID',ns);nextid=int(maxid.text);texts=[];pages=[]
  for p in doc.findall('o:Pages/o:Page',ns):
   path=resolve(docpath,p.attrib['BaseLoc']);page=ET.fromstring(files[path]);texts.append(''.join(tc.text or '' for tc in page.findall('.//o:TextCode',ns)));pages.append(path)
   for parent in page.iter():
    for obj in list(parent):
     maps=obj.findall('o:CGTransform',ns)
     if not maps:continue
     assert obj.tag=='{'+O+'}TextObject';tc=obj.find('o:TextCode',ns);assert len(obj.findall('o:TextCode',ns))==1
     expected=clusters(fonts[obj.attrib['Font']],tc.text or '');actual=[(int(m.attrib['CodePosition']),int(m.attrib['CodeCount']),[int(v) for v in m.find('o:Glyphs',ns).text.split()]) for m in maps]
     assert actual==[(c['start'],c['length'],[c['gid']]) for c in expected if c['variant']],(actual,expected)
     dx=[float(x) for x in tc.attrib.get('DeltaX','').split()];assert len(dx)==len(tc.text)-1 and all(v==0 for v in dx[max(0,len(expected)-1):])
     size=float(obj.attrib['Size'])
     # Fixture permits no spacing or0.2mm per output cluster, not per selector.
     for i,c in enumerate(expected[:-1]):assert min(abs(dx[i]-c['width']*size-v) for v in [0,.2])<1e-9
     x=float(tc.attrib['X']);index=list(parent).index(obj);parent.remove(obj)
     for i,c in enumerate(expected):
      cp=copy.deepcopy(obj);nextid+=1;cp.set('ID',str(nextid))
      for node in list(cp):
       if node.tag in ['{'+O+'}TextCode','{'+O+'}CGTransform']:cp.remove(node)
      m=ET.SubElement(cp,'{'+O+'}CGTransform',dict(CodePosition='0',CodeCount=str(c['length']),GlyphCount='1'));ET.SubElement(m,'{'+O+'}Glyphs').text=str(c['gid']);code=ET.SubElement(cp,'{'+O+'}TextCode',dict(X=format(x,'.17g'),Y=tc.attrib['Y']));code.text=c['text'];parent.insert(index+i,cp)
      if i+1<len(expected):x+=dx[i]
     r['mappedObjects']+=1;r['mappedClusters']+=len(expected)
   files[path]=ET.tostring(page,encoding='utf-8',xml_declaration=True)
  maxid.text=str(nextid);files[docpath]=ET.tostring(doc,encoding='utf-8',xml_declaration=True)
  with zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED) as out:
   for n,data in files.items():out.writestr(n,data)
  for f in fonts.values():f.close()
  return texts

def compact(text):return ''.join(text.split())
def image(path):
 with Image.open(path) as im:return im.convert('RGBA').copy()
def document(label,actual,controlfile,texts):
 for kind,ofd in [('actual',actual),('control',controlfile)]:
  pdf=w/f'{label}-{kind}.pdf';run(['convert-pdf',ofd,pdf]);pr=PdfReader(pdf,strict=True);assert len(pr.pages)==len(texts)
  for number,text in enumerate(texts,1):
   assert compact(pr.pages[number-1].extract_text())==compact(text),(label,kind,number,pr.pages[number-1].extract_text(),text);r['pdfPages']+=1
   prefix=w/f'{label}-{kind}-{number}';run(['render',ofd,number,140,120,prefix.with_suffix('.png')]);run(['export-svg',ofd,number,2,prefix.with_suffix('.svg')]);validate(prefix.with_suffix('.svg').read_bytes());render(prefix.with_suffix('.svg'),w/(prefix.name+'-svg.png'))
   v=subprocess.run(['pdftocairo','-png','-singlefile','-f',str(number),'-l',str(number),'-scale-to-x','140','-scale-to-y','120',str(pdf),str(w/(prefix.name+'-cairo'))],capture_output=True,text=True,timeout=120);assert v.returncode==0,v.stderr
 for number in range(1,len(texts)+1):
  for suffix,backend in [('.png','Native'),('-svg.png','RSVG'),('-cairo.png','Cairo')]:
   x=image(w/f'{label}-actual-{number}{suffix}');y=image(w/f'{label}-control-{number}{suffix}');assert x.size==y.size;d=[abs(a-b) for a,b in zip(x.tobytes(),y.tobytes())];r['pairs'].append(dict(label=f'{label}/{number}/{backend}',differentChannels=sum(v!=0 for v in d),maxChannelError=max(d),tolerance=0))
try:
 flow=json.loads((assets/'wrapping.json').read_text());ft=TTFont(font);gs=clusters(ft,flow['source']);at=0;expected=[]
 while at<len(gs):
  first=not expected;room=57 if first else 60;start=at;width=0
  while at<len(gs) and width+gs[at]['width']*8+.3<=room+1e-9:width+=gs[at]['width']*8+.3;at+=1
  assert at>start;text=''.join(g['text'] for g in gs[start:at]);expected.append(dict(text=text,start=gs[start]['start'],length=len(text.encode('utf-16-le'))//2,width=width,x=(8 if first else 5)+(room-width)/2))
 assert len(expected)==len(flow['Lines'])
 for i,(e,l) in enumerate(zip(expected,flow['Lines'])):
  assert (e['text'],e['start'],e['length'])==(l['Text'],l['SourceStart'],l['SourceLength']);assert abs(e['width']-l['Width'])<1e-9 and abs(e['x']-l['X'])<1e-9;assert l['Page']==i//4+1 and abs(l['Y']-(8+i%4*9.6))<1e-9
 r['fontToolsWrapping']=dict(passed=True,lines=len(expected),pages=flow['PageCount'],sourceUtf16=len(flow['source'].encode('utf-16-le'))//2);ft.close()
 cli=w/'cli.ofd';run(['layout-rich',assets/'plan.json',cli,font]);texts=control(cli,w/'cli-control.ofd');document('cli',cli,w/'cli-control.ofd',texts)
 sentinel=w/'sentinel.ofd';sentinel.write_bytes(b'caller sentinel')
 for name,change in [('no-optin',lambda s:s.pop('unicodeVariations')),('unknown',lambda s:s.update(text='一\U000E0102')),('lone',lambda s:s.update(text='\uFE00')),('wrong-type',lambda s:s.update(unicodeVariations='true'))]:
  plan=json.loads((assets/'plan.json').read_text());change(plan['paragraphs'][0]['spans'][0]);path=w/(name+'.json');path.write_text(json.dumps(plan,ensure_ascii=False));run(['layout-rich',path,sentinel,font],1);assert sentinel.read_bytes()==b'caller sentinel'
 for label in ['source','edited','merged']:
  actual=assets/(label+'.ofd');target=w/(label+'-control.ofd');texts=control(actual,target);document(label,actual,target,texts)
 assert not list((w/'clean').iterdir());r['passed']=all(p['differentChannels']==0 for p in r['pairs'])
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(dict(passed=r['passed'],calls=len(r['calls']),mappedObjects=r['mappedObjects'],mappedClusters=r['mappedClusters'],pdfPages=r['pdfPages'],pairs=len(r['pairs']))))
raise SystemExit(0 if r['passed'] else 1)
