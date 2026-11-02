"""Independent HTML/SVG/CLI checks; optional real Chromium rendering.
--static-only never launches a browser and leaves full/browser acceptance false.
Independent HTML parser, SVG extraction and browser comparisons remain separate
from pre-existing absolute SVG/native/PDF pixel parity (including known failures).
"""
from pathlib import Path
import argparse,subprocess,os,time,json,base64,hashlib,io,select,zipfile,xml.etree.ElementTree as E
from lxml import html
from PIL import Image
from html_preview_checks import validate_svg,document_info_from_ofd,assert_reordered_svg
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--static-only',action='store_true',help='Run independent static/CLI checks only; never starts a browser and never passes browser/full acceptance.');a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(os.environ,DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');calls=[];report=dict(passed=False,calls=calls,browser=False,staticOnly=a.static_only,staticPassed=False,fullFeatureAcceptancePassed=False,fullVisualParityPassed=False,browserStatus='NOT_RUN_EXPLICIT_STATIC_MODE'if a.static_only else'PENDING');begun=time.monotonic()
def run(args,expected=0):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'{i:03d}.stdout').write_bytes(r.stdout);(w/f'{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.stderr[:1000]);return r
class Browser:
 def __init__(self):
  self.profile=w/'browser-profile';self.profile.mkdir();browserenv=dict(os.environ)
  for key in ['XDG_CONFIG_HOME','XDG_CACHE_HOME','XDG_RUNTIME_DIR','XDG_DATA_HOME']:
   folder=self.profile/key.lower();folder.mkdir(mode=0o700);browserenv[key]=str(folder)
  self.log=(w/'browser.stderr').open('xb');self.n=0;self.buf=b'';self.events=[]
  # Only our self-generated local HTML/SVG is loaded. Pipe CDP has no listening port.
  self.child=subprocess.Popen(['bash','-c','exec 3<&0 4>&1; exec chromium "$@" </dev/null >/dev/null','chromium','--headless','--no-sandbox','--disable-gpu','--remote-debugging-pipe','--no-first-run','--no-default-browser-check','--disable-background-networking','--disable-component-update','--disable-sync','--disable-extensions','--disable-features=Translate,MediaRouter,OptimizationHints','--password-store=basic','--use-mock-keychain','--incognito','--host-resolver-rules=MAP * ~NOTFOUND','--user-data-dir='+str(self.profile),'--disk-cache-size=1','about:blank'],stdin=subprocess.PIPE,stdout=subprocess.PIPE,stderr=self.log,env=browserenv)
 def call(self,method,params=None,session=None):
  self.n+=1;request=dict(id=self.n,method=method,params=params or{});
  if session:request['sessionId']=session
  self.child.stdin.write(json.dumps(request).encode()+b'\0');self.child.stdin.flush();end=time.monotonic()+30
  while time.monotonic()<end:
   while b'\0'in self.buf:
    row,self.buf=self.buf.split(b'\0',1)
    if not row:continue
    v=json.loads(row)
    if v.get('id')==self.n:
     assert'error'not in v,v;return v.get('result',{})
    self.events.append(v)
   assert self.child.poll()is None,'Chromium exited'
   if select.select([self.child.stdout],[],[],max(0,end-time.monotonic()))[0]:
    b=os.read(self.child.stdout.fileno(),1024*1024);assert b;self.buf+=b
  raise TimeoutError(method)
 def page(self,path):
  target=self.call('Target.createTarget',dict(url='about:blank'))['targetId'];session=self.call('Target.attachToTarget',dict(targetId=target,flatten=True))['sessionId'];self.call('Network.enable',session=session);self.call('Network.setBlockedURLs',dict(urls=['http://*','https://*','ftp://*']),session);self.call('Page.enable',session=session);self.call('Emulation.setDeviceMetricsOverride',dict(width=400,height=300,deviceScaleFactor=1,mobile=False),session);self.navigation=self.call('Page.navigate',dict(url=path.as_uri()),session)
  if self.navigation.get('errorText'):raise PermissionError('Browser navigation refused: '+self.navigation['errorText']+' '+path.as_uri())
  for _ in range(300):
   result=self.call('Runtime.evaluate',dict(expression="location.href==="+json.dumps(path.as_uri())+" && document.readyState==='complete' && Array.from(document.querySelectorAll('img')).every(i=>i.complete&&i.naturalWidth>0)",returnByValue=True),session)
   if result.get('result',{}).get('value'):break
   time.sleep(.02)
  else:raise AssertionError('HTML/SVG not actually loaded')
  return target,session
 def eval(self,s,expr):return self.call('Runtime.evaluate',dict(expression=expr,returnByValue=True),s)['result']['value']
 def png(self,s,clip):return base64.b64decode(self.call('Page.captureScreenshot',dict(format='png',captureBeyondViewport=True,clip=dict(**clip,scale=1)),s)['data'])
 def close(self):
  try:
   try:
    if self.child.poll()is None:self.call('Browser.close');self.child.wait(timeout=30)
   finally:
    if self.child.poll()is None:
     self.child.terminate()
     try:self.child.wait(timeout=10)
     except subprocess.TimeoutExpired:self.child.kill();self.child.wait(timeout=30)
  finally:
   for stream in [self.child.stdin,self.child.stdout,self.log]:
    try:stream.close()
    except OSError:pass

try:
 source=R/'samples/documents/paragraph-boxes/source.ofd';target=w/'preview.html';run(['export-html',source,target,'--width','240','--pages','3,1,2,3']);raw=target.read_bytes();tree=html.fromstring(raw);images=tree.xpath('//main/figure/img');assert len(images)==4 and tree.xpath('//figure/@data-page')==['3','1','2','3'];assert not tree.xpath('//script|//object|//iframe|//a|//link|//base');assert len(tree.xpath('//meta[@http-equiv="Content-Security-Policy"]'))==1
 texts=[]
 for i,n in enumerate([3,1,2,3]):
  data=images[i].attrib['src'];assert data.startswith('data:image/svg+xml;base64,');svg=base64.b64decode(data.split(',',1)[1],validate=True);(w/f'page-{i}.svg').write_bytes(svg);root=validate_svg(svg);assert root.attrib['width']=='240';texts.append(''.join(e.attrib.get('data-ofd-source-text','')for e in root.iter()));
  with zipfile.ZipFile(source)as z:pg=E.fromstring(z.read(f'Doc_0/Pages/Page_{n-1}/Content.xml'));expected=''.join(e.text or''for e in pg.iter('{http://www.ofdspec.org/2016}TextCode'))
  assert texts[-1]==expected and expected
 assert texts[0]==texts[3]and any(any(ord(c)>127 for c in t)for t in texts)
 if not a.static_only:
  browser=Browser()
  try:
   report['browserVersion']=browser.call('Browser.getVersion')['product'];t,s=browser.page(target);geometry=browser.eval(s,"Array.from(document.images,i=>({width:i.naturalWidth,height:i.naturalHeight,rect:{x:i.getBoundingClientRect().x+scrollX,y:i.getBoundingClientRect().y+scrollY,width:i.getBoundingClientRect().width,height:i.getBoundingClientRect().height}}))");assert len(geometry)==4
   for i,g in enumerate(geometry):
    assert g['width']==240 and g['height']==int(images[i].attrib['height']);actual=browser.png(s,g['rect']);(w/f'page-{i}-browser.png').write_bytes(actual);ct,cs=browser.page(w/f'page-{i}.svg');control=browser.png(cs,dict(x=0,y=0,width=g['width'],height=g['height']));(w/f'page-{i}-standalone.png').write_bytes(control)
    assert Image.open(io.BytesIO(actual)).convert('RGB').tobytes()==Image.open(io.BytesIO(control)).convert('RGB').tobytes();browser.call('Target.closeTarget',dict(targetId=ct))
   browser.call('Target.closeTarget',dict(targetId=t));assert not any(e.get('method')=='Network.requestWillBeSent'and e['params']['request']['url'].startswith(('http:','https:','ftp:'))for e in browser.events)
   report.update(browser=True,browserStatus="PASSED_CONTROLLED_INTEGRATION",allImagesLoadedAtExpectedNaturalDimensions=True,chromiumEmbeddedVsStandaloneSVGZeroDifference=True,monitoredPageExternalRequests=0,browserSandboxDisabledForLocalSelfGeneratedInputs=True,globalBrowserNetworkAuditClaimed=False,CDPPipeNoListeningPort=True)
  finally:
   report['lastBrowserNavigation']=getattr(browser,'navigation',None);browser.close()
 for flags in [['--pages','0'],['--pages','1,,2'],['--pages','99'],['--pages','1','--pages','2'],['--document','99'],['--width','0'],['--width','4097']]:
  out=w/'refused.html';run(['export-html',source,out,*flags],1);assert not out.exists()and not list(w.glob('.ofdrw-html-*.tmp'))
 sentinel=w/'existing.html';sentinel.write_bytes(b'keep');run(['export-html',source,sentinel],1);assert sentinel.read_bytes()==b'keep'
 # The new route also consumes actual page editing/merge results with re-bound resources.
 plan=w/'edit.json';plan.write_text(json.dumps(dict(operations=[dict(action='reorder',pages=[3,1,2])])));edited=w/'edited.ofd';run(['edit-ofd',plan,edited,source]);run(['export-html',edited,w/'edited.html','--width','240']);ep=html.fromstring((w/'edited.html').read_bytes()).xpath('//main/figure/img/@src');assert len(ep)==3
 with zipfile.ZipFile(source)as z:before_info=document_info_from_ofd({'OFD.xml':z.read('OFD.xml')})
 with zipfile.ZipFile(edited)as z:after_info=document_info_from_ofd({'OFD.xml':z.read('OFD.xml')})
 for i,u in enumerate(ep):assert_reordered_svg(base64.b64decode(u.split(',',1)[1],validate=True),(w/f'page-{i}.svg').read_bytes(),i+1,[3,1,2][i],after_info,before_info)

 merged=w/'merged.ofd';run(['merge-ofd',merged,source,edited]);run(['export-html',merged,w/'merged.html','--width','240','--pages','4,1']);assert len(html.fromstring((w/'merged.html').read_bytes()).xpath('//main/figure/img'))==2
 run(['convert-pdf',merged,w/'merged.pdf']);from pypdf import PdfReader
 mp=PdfReader(w/'merged.pdf');assert len(mp.pages)==6;by_page={3:texts[0],1:texts[1],2:texts[2]};assert [''.join((p.extract_text()or'').split())for p in mp.pages]==[''.join(by_page[n].split())for n in [1,2,3,3,1,2]]
 nav=R/'samples/documents/page-selection/navigation.ofd';run(['export-html',nav,w/'navigation.html'],1);assert not(w/'navigation.html').exists()
 assert not list((w/'clean').iterdir());report.update(passed=bool(report['browser']),staticPassed=True,fullFeatureAcceptancePassed=bool(report['browser']),sourceUnicodeAndOrderExact=True,isolatedSVGIds=True,explicitUnsupportedNavigation=True,allFailureTargetsAbsentAndExistingUntouched=True,originalVisualFailuresInherited=True,HTMLSelectableTextSupported=False)
finally:report['elapsedSeconds']=time.monotonic()-begun;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
