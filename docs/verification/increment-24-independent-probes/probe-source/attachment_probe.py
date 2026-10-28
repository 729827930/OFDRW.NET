# SPDX-License-Identifier: MIT
# Authored independent owned fixtures. No upstream attachment payloads are reused.
from pathlib import Path
import json,zipfile,hashlib,subprocess,os,sys,xml.etree.ElementTree as E
ROOT=Path('/workspace/OFDRW.NET')
OUT=Path(sys.argv[2]).resolve() if len(sys.argv)>2 else ROOT/'artifacts/local-increment-24/independent/runtime'
PUB=Path(sys.argv[1]).resolve() if len(sys.argv)>1 else ROOT/'artifacts/local-increment-24/packaged-final/published'
OUT.mkdir(parents=True,exist_ok=True); (OUT/'empty-path').mkdir(exist_ok=True)
NS='http://www.ofdspec.org/2016';E.register_namespace('ofd',NS)
def x(name,attrs=None,text=None):
 e=E.Element('{'+NS+'}'+name,attrs or {});e.text=text;return e
def xml(e):return E.tostring(e,encoding='utf-8',xml_declaration=True)
def base():
 root=x('OFD',{'Version':'1.2','DocType':'OFD'});body=x('DocBody');info=x('DocInfo');info.append(x('DocID',text='0123456789abcdef0123456789abcdef'));info.append(x('Title',text='独立附件原件'));info.append(x('ModDate',text='2026-10-28'));body.extend([info,x('DocRoot',text='Doc/Document.xml')]);root.append(body)
 doc=x('Document');common=x('CommonData');common.append(x('MaxUnitID',text='1'));area=x('PageArea');area.append(x('PhysicalBox',text='0 0 100 80'));common.append(area);pages=x('Pages');pages.append(x('Page',{'ID':'1','BaseLoc':'Pages/1.xml'}));doc.extend([common,pages]);page=x('Page');page.append(x('Content'))
 return {'OFD.xml':xml(root),'Doc/Document.xml':xml(doc),'Doc/Pages/1.xml':xml(page)}
def index(items):
 r=x('Attachments')
 for attrs,loc in items:
  a=x('Attachment',attrs)
  if loc is not None:a.append(x('FileLoc',text=loc))
  r.append(a)
 return r
def write(name,items=None,extras=None,change=None,parts=None):
 parts=dict(parts or base())
 if items is not None:
  d=E.fromstring(parts['Doc/Document.xml']);d.append(x('Attachments',text='Nested/List/Attachments.xml'));parts['Doc/Document.xml']=xml(d);parts['Doc/Nested/List/Attachments.xml']=xml(index(items))
 parts.update(extras or {})
 if change:change(parts)
 p=OUT/(name+'.ofd')
 with zipfile.ZipFile(p,'w',zipfile.ZIP_DEFLATED) as z:
  for k,v in parts.items():z.writestr(k,v)
 return p
COMMANDS=[];CHECKS=[]
def check(name,truth,**detail):
 CHECKS.append({'name':name,'passed':bool(truth),**detail})
 if not truth:raise AssertionError(name)
def run(args,expected=0):
 env=os.environ.copy();env['PATH']=str(OUT/'empty-path');env['DOTNET_ROOT']='/workspace/.toolchains/dotnet';p=subprocess.run([str(PUB/'Ofdrw.Cli'),*map(str,args)],env=env,cwd=OUT,capture_output=True,text=True)
 COMMANDS.append({'args':list(map(str,args)),'code':p.returncode,'stdout':p.stdout,'stderr':p.stderr,'expected':expected})
 check('CLI '+str(args[0])+' exit',p.returncode==expected,code=p.returncode)
 return p
def readparts(p):
 with zipfile.ZipFile(p) as z:return {n:z.read(n) for n in z.namelist()}
def reject(name,items,extras=None,change=None):
 p=write(name,items,extras,change);run(['inspect-attachments',p],1)
 target=OUT/(name+'.export');run(['extract-attachment',p,'a',target],1);check(name+' no output',not target.exists())
try:
 data=b'\x00\xffowned payload\r\n'+ '中文附件'.encode();small=b'old-shared'
 items=[({'ID':'opaque:../一','Name':'../../outside.txt','Size':'999','Visible':'false','Usage':'none','CreationDate':'2026/1/2 3:4:5'},'../data/payload.bin'),({'ID':'1','Name':'same'},'/Doc/Pages/1.xml'),({'ID':'shared','Name':'same'},'../data/./payload.bin'),({'ID':'zero','Name':'zero'},'/zero.bin'),({'ID':'meta','Name':'metadata'},None),({'ID':'index','Name':'index'},'Attachments.xml')]
 src=write('owned-source',items,{'Doc/Nested/data/payload.bin':data,'zero.bin':b''})
 p=run(['inspect-attachments',src]);entries=json.loads(p.stdout);check('index order opaque IDs',[a['Metadata']['Id'] for a in entries]==[a[0]['ID'] for a in items]);check('actual length not declared KiB',entries[0]['ByteLength']==len(data));check('index relative resolution',entries[0]['PartPath']=='Doc/Nested/data/payload.bin');check('metadata only',entries[4]['PartPath'] is None)
 for ident,expect in [('opaque:../一',data),('shared',data),('1',readparts(src)['Doc/Pages/1.xml']),('zero',b''),('index',readparts(src)['Doc/Nested/List/Attachments.xml'])]:
  target=OUT/('export-'+str(len(COMMANDS))+'.bin');run(['extract-attachment',src,ident,target]);check('export bytes '+ident,target.read_bytes()==expect)
 check('display name not host path',not (OUT.parent/'outside.txt').exists())
 run(['extract-attachment',src,'meta',OUT/'no-meta.bin'],1);check('metadata export no target',not (OUT/'no-meta.bin').exists())
 old=OUT/'existing.bin';old.write_bytes(b'preserve');run(['extract-attachment',src,'zero',old],1);check('existing target unchanged',old.read_bytes()==b'preserve')
 symlink=OUT/'existing-link.bin';symlink.symlink_to(old);run(['extract-attachment',src,'opaque:../一',symlink],1);check('symlink target unchanged',old.read_bytes()==b'preserve' and symlink.is_symlink())
 check('temporary export cleanup',not list(OUT.glob('.ofdrw-attachment-*.tmp')))
 replacement=OUT/'caller-payload.bin';replacement.write_bytes(b'new\x00\xffbytes');empty=OUT/'empty.bin';empty.write_bytes(b'')
 plan={'Operations':[{'Action':'replace','Id':'1','Name':'same','Payload':0},{'Action':'remove','Id':'shared'},{'Action':'metadata','Id':'opaque:../一','Name':'改名','Visible':False},{'Action':'add','Id':'new:2','Name':'same','Payload':1}]};planfile=OUT/'owned-plan.json';planfile.write_text(json.dumps(plan,ensure_ascii=False));edited=OUT/'owned-edited.ofd';run(['edit-attachments',planfile,edited,src,replacement,empty]);before=readparts(src);after=readparts(edited);check('all source parts except Document byteexact',all(after[k]==v for k,v in before.items() if k!='Doc/Document.xml'));check('OFD metadata/identity exact',after['OFD.xml']==before['OFD.xml']);check('old shared payload exact',after['Doc/Nested/data/payload.bin']==data);check('aliased page retained exact',after['Doc/Pages/1.xml']==before['Doc/Pages/1.xml'])
 e=json.loads(run(['inspect-attachments',edited]).stdout);check('remove/order/add semantics',[a['Metadata']['Id'] for a in e]==['opaque:../一','1','zero','meta','index','new:2']);check('same-name independent IDs',sum(a['Metadata']['Name']=='same' for a in e)==2)
 for args in [['convert-pdf',src,OUT/'refused.pdf'],['merge-ofd',OUT/'refused-merge.ofd',src],['edit-ofd',OUT/'page-plan.json',OUT/'refused-edit.ofd',src]]:
  if args[0]=='edit-ofd':(OUT/'page-plan.json').write_text(json.dumps({'Operations':[{'Action':'duplicate','Page':1,'Before':2}]}))
  run(args,1)
 check('refusal no outputs',not any((OUT/n).exists() for n in ['refused.pdf','refused-merge.ofd','refused-edit.ofd']))
 reject('duplicate-opaque', [({'ID':'a','Name':'one'},None),({'ID':'a','Name':'two'},None)])
 reject('escape', [({'ID':'a','Name':'n'},'../../../../escape')])
 reject('uri', [({'ID':'a','Name':'n'},'https://example.invalid/file')])
 reject('missing', [({'ID':'a','Name':'n','Visible':'false'},'missing')])
 reject('nonfinite', [({'ID':'a','Name':'n','Size':'NaN'},None)])
 reject('bad-visible', [({'ID':'a','Name':'n','Visible':'TRUE'},None)])
 reject('bad-date', [({'ID':'a','Name':'n','CreationDate':'2026-10-28T12:01:02Z'},None)])
 reject('hidden-foreign', [({'ID':'a','Name':'n','Visible':'false','Unknown':'x'},None)])
 def duplicateptr(parts):
  doc=E.fromstring(parts['Doc/Document.xml']);doc.append(x('Attachments',text='Nested/List/Attachments.xml'));parts['Doc/Document.xml']=xml(doc)
 reject('duplicate-pointer',[({'ID':'a','Name':'n'},None)],change=duplicateptr)
 def nestedloc(parts):
  r=E.fromstring(parts['Doc/Nested/List/Attachments.xml']);r[0].append(x('FileLoc',text='/zero.bin'));r[0][-1].append(x('Unknown'));parts['Doc/Nested/List/Attachments.xml']=xml(r)
 reject('nested-fileloc',[({'ID':'a','Name':'n'},None)],extras={'zero.bin':b''},change=nestedloc)
 check('remaining export temp cleanup',not list(OUT.glob('.ofdrw-attachment-*.tmp')))
 result={'passed':True,'commands':COMMANDS,'checks':CHECKS,'source':str(src),'edited':str(edited),'publishedSha256':{p.name:hashlib.sha256(p.read_bytes()).hexdigest() for p in PUB.glob('*.dll')},'platform':'Linux empty PATH fresh cwd','sourcePayloadSha256':hashlib.sha256(data).hexdigest(),'claims':['opaque data only, no file execution','independent ZIP source preservation and explicit export checks','DocID/ModDate unchanged is explicit editor policy'],'fullVisualAcceptanceClaim':False}
except Exception as ex:
 result={'passed':False,'exception':repr(ex),'commands':COMMANDS,'checks':CHECKS};raise
finally:(OUT/'cli-checks.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n')
