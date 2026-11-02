"""Independent ZIP/XML occurrence oracle for the explicit drawing-source text mode.
Fixtures have unique global composite IDs and no PageRes; no font/glyph rendering,
annotation extraction, OCR, visual reading-order or authentication claim.
"""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path
import argparse,subprocess,os,json,zipfile,posixpath,xml.etree.ElementTree as E,time
p=argparse.ArgumentParser();p.add_argument('--published',required=True,type=Path);p.add_argument('--output',required=True,type=Path);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(os.environ,DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}';begun=time.monotonic();calls=[];report=dict(passed=False,calls=calls,scope='literal supported drawing-source occurrences, not visible ink or OCR')
def run(args,expected=0):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'{i:03d}.stdout').write_bytes(r.stdout);(w/f'{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.stderr[:600]);return r

def oracle(file):
 with zipfile.ZipFile(file)as z:parts={n:z.read(n)for n in z.namelist()if n.endswith('.xml')}
 root=E.fromstring(parts['OFD.xml']);docname=root.find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(parts[docname]);common=doc.find(q+'CommonData');base=posixpath.dirname(docname)
 def path(base,loc):
  assert ':'not in loc and '\\'not in loc;result=posixpath.normpath(loc.lstrip('/')if loc.startswith('/')else posixpath.join(base,loc));assert not result.startswith('../');return result
 units={}
 for r in list(common.findall(q+'PublicRes'))+list(common.findall(q+'DocumentRes')):
  name=path(base,r.text);res=E.fromstring(parts[name])
  for unit in res.iter(q+'CompositeGraphicUnit'):
   id=unit.attrib['ID'];assert id not in units;units[id]=unit
 templates={r.attrib['ID']:path(base,r.attrib['BaseLoc'])for r in common.findall(q+'TemplatePage')};order={'Background':0,'Body':1,'Foreground':2};pages=[path(base,n.attrib['BaseLoc'])for n in doc.find(q+'Pages')];host=[];scene=[]
 def contents(nodes,expand,stack=()):
  out=[]
  for n in nodes:
   if n.tag==q+'TextObject':out.extend(''.join(c.itertext())for c in n.findall(q+'TextCode'))
   elif n.tag==q+'PageBlock':out.extend(contents(n,expand,stack))
   elif n.tag==q+'CompositeObject'and expand:
    id=n.attrib['ResourceID'];assert id not in stack and len(stack)<16;out.extend(contents(units[id].find(q+'Content'),True,stack+(id,)))
  return out
 for name in pages:
  pg=E.fromstring(parts[name]);assert pg.find(q+'PageRes')is None,'Oracle fixture scope forbids local PageRes';layers=list(pg.find(q+'Content'));host.append(contents([c for layer in layers for c in layer],False));sources=[(order[t.attrib.get('ZOrder','Body')],i,templates[t.attrib['TemplateID']])for i,t in enumerate(pg.findall(q+'Template'))];sources.append((1,len(sources),name));text=[]
  for _,_,part in sorted(sources):
   source=E.fromstring(parts[part]);assert source.find(q+'PageRes')is None
   for layer in sorted(source.find(q+'Content'),key=lambda x:order[x.attrib.get('Type','Body')]):text.extend(contents(layer,True))
  scene.append(text)
 return host,scene

def encoded(pages,indexes):return ''.join(t+'\n'for i in indexes for t in pages[i]).encode('utf-8')
try:
 for k,relative in enumerate(['composites/source.ofd','template-links/base.ofd','page-blocks/source.ofd']):
  source=R/'samples/documents'/relative;host,scene=oracle(source);assert len(scene)>=2;selection=[len(scene)-1,0,len(scene)-1];selected=','.join(str(i+1)for i in selection)
  for flags,expected,label in [([],encoded(host,range(len(host))),'host'),(['--include-templates-and-composites'],encoded(scene,range(len(scene))),'scene'),([selected,'--include-templates-and-composites'],encoded(scene,selection),'selected')]:
   out=w/f'{k}-{label}.txt';run(['export-text',source,out,*flags]);assert out.read_bytes()==expected
  if k<2:assert encoded(scene,range(len(scene)))!=encoded(host,range(len(host)))and any(ord(c)>127 for c in encoded(scene,range(len(scene))).decode('utf-8'))
 source=R/'samples/documents/composites/source.ofd'
 # Existing merge contract explicitly rejects attachment string-ID collisions.
 # Keep that rejection, then prepare a second input with only attachment IDs renamed.
 run(['merge-ofd',w/'collision.ofd',source,source],1);assert not(w/'collision.ofd').exists()
 second=w/'second.ofd';renamed=0
 with zipfile.ZipFile(source)as before,zipfile.ZipFile(second,'w',compression=zipfile.ZIP_DEFLATED)as after:
  for name in before.namelist():
   data=before.read(name)
   if name.endswith('.xml'):
    x=E.fromstring(data)
    if x.tag==q+'Attachments':
     for attachment in x.findall(q+'Attachment'):attachment.set('ID',attachment.attrib['ID']+'-second');renamed+=1
     data=E.tostring(x,encoding='utf-8',xml_declaration=True)
   after.writestr(name,data)
 assert renamed==2
 with zipfile.ZipFile(source)as before,zipfile.ZipFile(second)as after:
  assert before.namelist()==after.namelist()
  for name in before.namelist():
   if name.endswith('.xml')and E.fromstring(before.read(name)).tag==q+'Attachments':
    x=E.fromstring(before.read(name));y=E.fromstring(after.read(name))
    for a,b in zip(x.findall(q+'Attachment'),y.findall(q+'Attachment'),strict=True):assert b.attrib['ID']==a.attrib['ID']+'-second';b.set('ID',a.attrib['ID'])
    assert E.tostring(x)==E.tostring(y)
   else:assert before.read(name)==after.read(name)
 assert oracle(second)==oracle(source)
 # The attachment-only variant still has colliding declared bookmark names.
 run(['merge-ofd',w/'bookmark-collision.ofd',source,second],1);assert not(w/'bookmark-collision.ofd').exists()
 third=w/'second-unique-metadata.ofd';bookmarks=0
 with zipfile.ZipFile(second)as before,zipfile.ZipFile(third,'w',compression=zipfile.ZIP_DEFLATED)as after:
  for name in before.namelist():
   data=before.read(name)
   if name.endswith('.xml'):
    x=E.fromstring(data);matches=list(x.iter(q+'Bookmark'))
    for bookmark in matches:bookmark.set('Name',bookmark.attrib['Name']+'-second');bookmarks+=1
    if matches:data=E.tostring(x,encoding='utf-8',xml_declaration=True)
   after.writestr(name,data)
 assert bookmarks==3 # one declaration, outline reference and template action reference
 with zipfile.ZipFile(second)as before,zipfile.ZipFile(third)as after:
  assert before.namelist()==after.namelist()
  for name in before.namelist():
   if name.endswith('.xml')and list(E.fromstring(before.read(name)).iter(q+'Bookmark')):
    x=E.fromstring(before.read(name));y=E.fromstring(after.read(name))
    for a,b in zip(x.iter(q+'Bookmark'),y.iter(q+'Bookmark'),strict=True):assert b.attrib['Name']==a.attrib['Name']+'-second';b.set('Name',a.attrib['Name'])
    assert E.tostring(x)==E.tostring(y)
   else:assert before.read(name)==after.read(name)
 assert oracle(third)==oracle(source)
 run(['merge-ofd',w/'merged.ofd',source,third]);_,scene=oracle(w/'merged.ofd');run(['export-text',w/'merged.ofd',w/'merged.txt','--include-templates-and-composites']);assert(w/'merged.txt').read_bytes()==encoded(scene,range(len(scene)))
 for flags in [['--include-templates-and-composites','--objects','1'],['--include-templates-and-composites','--include-templates-and-composites'],['--include-templates-and-composites','--document','99']]:
  target=w/'refused.txt';run(['export-text',source,target,*flags],1);assert not target.exists()and not list(w.glob('.ofdrw-text-*.tmp'))
 existing=w/'existing.txt';existing.write_bytes(b'keep');run(['export-text',source,existing,'--include-templates-and-composites'],1);assert existing.read_bytes()==b'keep'
 report.update(passed=True,defaultHostBytesUnchanged=True,expandedTemplateCompositeAndRepeatedPagesExact=True,mergedResourceRebindingAndOrderExact=True,ChineseSourceRetained=True,filterConflictAndNoOverwriteExplicit=True,browserStarted=False)
finally:report['elapsedSeconds']=time.monotonic()-begun;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
