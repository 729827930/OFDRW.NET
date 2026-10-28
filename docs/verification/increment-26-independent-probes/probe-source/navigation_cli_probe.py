# SPDX-License-Identifier: MIT. Authored malformed owned XML/JSON and fresh apphost checks.
from pathlib import Path
import xml.etree.ElementTree as E,zipfile,json,subprocess,os,copy,hashlib
r=Path('/workspace/OFDRW.NET');ind=r/'artifacts/local-increment-26/independent';source=ind/'runtime-final/source.ofd';pub=r/'artifacts/local-increment-26/published-final';out=ind/'cli-controls';out.mkdir(exist_ok=False);(out/'empty-path').mkdir();env={'PATH':str(out/'empty-path'),'DOTNET_ROOT':'/workspace/.toolchains/dotnet','LANG':'C.UTF-8'};ns={'o':'http://www.ofdspec.org/2016'};tag=lambda s:'{'+ns['o']+'}'+s;calls=[];checks=[]
def check(name,ok):checks.append({'name':name,'passed':bool(ok)});assert ok,name
def run(*args,code=0):
 a=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=out,env=env,capture_output=True,text=True);calls.append({'args':list(map(str,args)),'exitCode':a.returncode,'expected':code,'stdout':a.stdout,'stderr':a.stderr});check(str(args[0])+' exit',a.returncode==code);return a
try:
 a=run('inspect-navigation',source);nav=json.loads(a.stdout);check('source bookmark order Unicode exact',[b['Name']for b in nav['Bookmarks']]==['中章','Z Fit','😀 last'])
 plan=out/'set.json';plan.write_text(json.dumps({'Bookmarks':[{'Name':'CLI 中','Page':2,'Type':'XYZ','Left':35,'Top':55,'Zoom':0}],'Outlines':[{'Title':'CLI 目录','Bookmark':'CLI 中','Expanded':False}]},ensure_ascii=False));edited=out/'edited.ofd';run('edit-navigation',plan,edited,source);a=run('inspect-navigation',edited);check('CLI complete replacement actual model',len(json.loads(a.stdout)['Bookmarks'])==1 and json.loads(a.stdout)['Outlines'][0]['Title']=='CLI 目录')
 clear=out/'clear.json';clear.write_text('{"Bookmarks":[],"Outlines":[]}');cleared=out/'cleared.ofd';run('edit-navigation',clear,cleared,source);body=out/'cleared.pdf';run('convert-pdf',cleared,body,'--embed-attachments');check('CLI clear restores exact baseline PDF',body.read_bytes()==(ind/'runtime-final/bare.pdf').read_bytes())
 remove=out/'clear-remove.json';remove.write_text(json.dumps({'modificationDate':'2026-10-28','operations':[{'action':'clear-navigation'},{'action':'remove','pages':[1]}]}));run('edit-ofd',remove,out/'removed.ofd',source);a=run('inspect-navigation',out/'removed.ofd');check('explicit clear before target deletion',json.loads(a.stdout)['Bookmarks']==[] and json.loads(a.stdout)['Outlines']==[])
 with zipfile.ZipFile(source)as z:parts={n:z.read(n)for n in z.namelist()}
 docpath=E.fromstring(parts['OFD.xml']).find('o:DocBody/o:DocRoot',ns).text.lstrip('/');book=lambda d:d.find('o:Bookmarks/o:Bookmark',ns);dest=lambda d:book(d).find('o:Dest',ns);outline=lambda d:d.find('o:Outlines/o:OutlineElem',ns);action=lambda d:d.find('.//o:Action',ns);go=lambda d:d.find('.//o:Goto',ns)
 def mutate(name,fn):
  d=E.fromstring(parts[docpath]);fn(d);bad=out/(name+'.ofd')
  with zipfile.ZipFile(bad,'w',zipfile.ZIP_DEFLATED)as z:
   for n,data in parts.items():z.writestr(n,E.tostring(d,encoding='utf-8',xml_declaration=True)if n==docpath else data)
  return bad
 def add_uri(d):
  g=go(d);g.clear();E.SubElement(g,tag('URI'),{'URI':'https://not-requested.invalid/'})
 cases=[('scalar-attribute-instead-child',lambda d:dest(d).set('Left','35')),('nested-coordinate',lambda d:E.SubElement(dest(d).find('o:Left',ns),tag('Unknown'))),('duplicate-coordinate',lambda d:dest(d).append(copy.deepcopy(dest(d).find('o:Left',ns)))),('automatic-DO',lambda d:action(d).set('Event','DO')),('external-URI',add_uri),('region',lambda d:E.SubElement(action(d),tag('Region'))),('unknown-page-id',lambda d:dest(d).set('PageID','9999')),('missing-xyz-axis',lambda d:dest(d).remove(dest(d).find('o:Left',ns))),('fit-with-xyz',lambda d:dest(d).set('Type','Fit')),('duplicate-bookmarks-container',lambda d:d.append(copy.deepcopy(d.find('o:Bookmarks',ns)))),('undefined-named-target',lambda d:go(d).find('o:Bookmark',ns).set('Name','undefined')),('foreign-outline',lambda d:setattr(outline(d),'tag','{urn:foreign}OutlineElem')),('negative-advisory',lambda d:outline(d).set('Count','-1')),('bad-expanded',lambda d:outline(d).set('Expanded','TRUE'))]
 for name,fn in cases:
  bad=mutate(name,fn);a=run('inspect-navigation',bad,code=1);target=out/(name+'.pdf');run('convert-pdf',bad,target,'--embed-attachments',code=1);check(name+' leaves no PDF',not target.exists())
  if name=='automatic-DO':
   target=out/'cannot-clear-invalid.ofd';run('edit-navigation',clear,target,bad,code=1);check('clear cannot bypass invalid source',not target.exists())
 for name,text in [('unknown-json-property','{"Bookmarks":[],"Outlines":[],"Path":"/not-opened"}'),('duplicate-json-property','{"Bookmarks":[],"Bookmarks":[],"Outlines":[]}'),('missing-array','{"Bookmarks":[]}'),('partial-XYZ','{"Bookmarks":[{"Name":"x","Page":1,"Type":"XYZ","Left":1}],"Outlines":[]}')]:
  p=out/(name+'.json');p.write_text(text);target=out/(name+'.ofd');run('edit-navigation',p,target,source,code=1);check(name+' no edit output',not target.exists())
 keep=out/'existing.ofd';keep.write_bytes(b'preserved destination');run('edit-navigation',clear,keep,source,code=1);check('protected target unchanged',keep.read_bytes()==b'preserved destination');check('no temporary output leftovers',not list(out.glob('.*.tmp')))
 report={'passed':True,'calls':calls,'checks':checks,'malformedSourceKinds':len(cases),'sourceActualSHA256':hashlib.sha256(source.read_bytes()).hexdigest(),'scope':'Fresh emptyPATH CLI; own finite malformed XML/JSON; no URI/external action requested; source remains unchanged'}
except Exception as e:report={'passed':False,'error':repr(e),'calls':calls,'checks':checks};raise
finally:(ind/'cli-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print({'passed':True,'calls':len(calls),'checks':len(checks)})
