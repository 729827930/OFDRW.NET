#!/usr/bin/env python3
"""Owned CJK array keyword searches, independent source geometry, PDF/native/edit/merge."""
import argparse,pathlib,json,subprocess,os,shutil,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--test-assets',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args();w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);pub=a.published.resolve();env=dict(os.environ,DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH='/usr/bin:/bin');q='{http://www.ofdspec.org/2016}';report={'checks':[],'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'originalJavaExecuted':False}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(pub/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w,env=env,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout,'Refusal emitted partial stdout'
 return v

def plan(name,**overrides):
 data={'page':1,'document':0,'region':[-1000,-1000,2000,2000],'keywords':['中文','测试','中文'],'includeTemplatesAndComposites':True};data.update(overrides);p=w/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=True,indent=2)+'\n');return p

def search(name,source='source.ofd',**overrides):
 v=run(['search-source-many',w/source,plan(name,**overrides)]);d=json.loads(v.stdout);(w/(name+'-matches.json')).write_text(json.dumps(d,ensure_ascii=False,indent=2)+'\n');return d

def signatures(data):return[(m['KeywordIndex'],m['Match']['Utf16Start'],m['Match']['Characters'][0]['Baseline']['X'],m['Match']['Characters'][0]['Baseline']['Y'])for m in data['Matches']]
def png(path):return Image.open(path).convert('RGB')
def pdf(name,count):
 run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);d=PdfReader(w/(name+'.pdf'));assert len(d.pages)==count;assert[''.join((pg.extract_text()or'').split())for pg in d.pages]==['中文中文测试中文中文测试']*count;assert not any(pg.images for pg in d.pages)
try:
 shutil.copyfile(a.test_assets/'source-keywords.ofd',w/'source.ofd')
 expanded=search('expanded');expected=[(0,0,3,7),(2,0,3,7),(0,0,7,22),(0,4,23,22),(1,2,15,22),(2,0,7,22),(2,4,23,22),(0,0,7,42),(2,0,7,42),(1,0,61,61)];assert signatures(expanded)==expected
 assert expanded['BatchUsage']['Queries']==1 and expanded['BatchUsage']['Keywords']==3 and expanded['SearchUsage']['Queries']==3
 direct=search('direct',includeTemplatesAndComposites=False);assert len(direct['Matches'])==7
 assert signatures(search('region',region=[0,0,10,10]))==expected[:2]
 assert not search('absent',keywords=['不存在','CHINESE'])['Matches']
 assert search('expanded-repeat')==expanded
 pdf('source',2);run(['render',w/'source.ofd',1,200,160,w/'source.png'])
 edit={'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]};(w/'edit.json').write_text(json.dumps(edit,indent=2)+'\n');run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);edited=search('edited',source='edited.ofd',page=2);assert signatures(edited)==[(i,u,80-y,x)for i,u,x,y in expected]
 pdf('edited',3);run(['render',w/'edited.ofd',2,160,200,w/'rotated.png']);assert png(w/'source.png').transpose(Image.Transpose.ROTATE_270).tobytes()==png(w/'rotated.png').tobytes()
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);merged=search('merged',source='merged.ofd',page=4);assert signatures(merged)==signatures(edited);pdf('merged',5);run(['render',w/'merged.ofd',1,200,160,w/'merged.png']);assert png(w/'merged.png').tobytes()==png(w/'source.png').tobytes()
 # Whole plan semantics must reject before even trying a missing source file.
 for name,fields,marker in [('total',{'keywords':['A'*256]*5},'UTF16'),('region-limit',{'region':[1e10,0,1,1]},'bounds'),('page-zero',{'page':0},'pageNumber'),('negative-document',{'document':-1},'pageNumber'),('empty',{'keywords':[]},'count'),('empty-last',{'keywords':['中文','']},'keyword'),('surrogate',{'keywords':['中文','\ud800']},None),('too-many',{'keywords':['中']*17},'count')]:
  v=run(['search-source-many',w/'missing.ofd',plan(name,**fields)],1);assert'Could not find file'not in v.stderr
  if marker:assert marker.lower()in v.stderr.lower(),(name,v.stderr)
 for name,data in [('duplicate','{"page":1,"region":[0,0,100,80],"keywords":["中文"],"keywords":["测试"]}'),('unknown','{"page":1,"region":[0,0,100,80],"keywords":["中文"],"output":"forbidden"}')]:
  p=w/(name+'.json');p.write_text(data);run(['search-source-many',w/'missing.ofd',p],1)
 with zipfile.ZipFile(w/'source.ofd')as z,zipfile.ZipFile(w/'budget.ofd','w',zipfile.ZIP_DEFLATED)as out:
  for name in z.namelist():
   data=z.read(name)
   if name.endswith('Pages/Page_0/Content.xml'):
    x=E.fromstring(data);c=x.find('.//'+q+'TextCode');c.text='A'*100;c.attrib.pop('DeltaX',None);c.attrib.pop('DeltaY',None);data=E.tostring(x,encoding='utf-8')
   out.writestr(name,data)
 run(['search-source-many',w/'budget.ofd',plan('budget',keywords=['A']*16,includeTemplatesAndComposites=False)],1)
 for tool in ['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','200','-scale-to-y','160',w/'source.pdf',w/tool],external=True);im=png(w/(tool+'.png'));assert any(min(px)<150 for px in im.crop((6,8,18,15)).get_flattened_data())
 report.update(functionalPassed=True,sourceEditedMergedPages=[2,3,5],independentExpectedOrderedSignatures=expected,orderedPDFUnicode=True,nativeRotateMergeStrictZero=True,duplicateKeywordsPreserved=True,allInvalidPlansPreSourceRefused=True,scope='1..16 keywords, 1024 totalUTF16; same-Code source baselines and input order, not cross-Code/AWT boxes/OCR/redaction. Per-word single queries and all shared budgets remain charged.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
