#!/usr/bin/env python3
"""Final page bands checked against independent FontTools ordinary-page prefixes.
No original Java total-page macro is claimed; pinned Java provides only a page callback.
"""
import argparse,copy,hashlib,importlib.util,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

p=argparse.ArgumentParser()
for arg in ['published','old-published','output']:p.add_argument('--'+arg,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];out=a.output.resolve();out.mkdir(exist_ok=False);(out/'clean').mkdir();(out/'empty-path').mkdir();q='{http://www.ofdspec.org/2016}'
spec=importlib.util.spec_from_file_location('independent_band_geometry',root/'tests/reference/page_text_oracle.py');oracle=importlib.util.module_from_spec(spec);spec.loader.exec_module(oracle)
font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
env=dict(DOTNET_ROOT='/workspace/.toolchains/dotnet',PATH=str(out/'empty-path'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(passed=False,checks=[],geometryToleranceMm=1e-9,pixelTolerance=0,geometryChecks=[],nativePairs=[],PDFBackendPairs=[],fullLibraryVisualAcceptancePassed=False,oldVisualFailureGatesInherited=True,signatureStatus='NOT_VERIFIED',WindowsTested=False,macOSTested=False,GUIValidated=False)
def run(*args,exit=0,old=False,external=False):
 cmd=list(map(str,args))if external else[str((a.old_published if old else a.published).resolve()/'Ofdrw.Cli'),*map(str,args)]
 s=subprocess.run(cmd,cwd=out/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=120);r['checks'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=exit,stderr=s.stderr));assert s.returncode==exit,(cmd,s.stdout,s.stderr);return s
def plan(name,value):
 path=out/(name+'.json');path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
def parts(path):
 with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def pages(data):
 d=E.fromstring(data['Doc_0/Document.xml']);return[(v.attrib['BaseLoc'],E.fromstring(data['Doc_0/'+v.attrib['BaseLoc']]))for v in d.find(q+'Pages')]
def layer(page):return page.find(q+'Content/'+q+'Layer')
def text(e):return''.join(v.text or''for v in e.findall('.//'+q+'TextCode'))
def tree(e):return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='ID'),e.text if not len(e)else None,[tree(c)for c in e])
def near(a,b):assert len(a)==len(b)and all(abs(float(x)-float(y))<=1e-9 for x,y in zip(a,b)),(a,b)
def geometry(actual,expected,number,header):
 assert text(actual)==text(expected);near(actual.attrib['Boundary'].split(),expected.attrib['Boundary'].split());near([actual.attrib['Size']],[expected.attrib['Size']]);assert actual.attrib['Font']==expected.attrib['Font']
 ac=actual.find(q+'TextCode');ec=expected.find(q+'TextCode');near([ac.attrib['X'],ac.attrib['Y']],[ec.attrib['X'],ec.attrib['Y']]);near(ac.attrib.get('DeltaX','').split(),ec.attrib.get('DeltaX','').split());r['geometryChecks'].append(dict(page=number,header=header,text=text(actual),boundary=actual.attrib['Boundary'],origin=[ac.attrib['X'],ac.attrib['Y']]))
def make_control(body,source,settings):
 plain=parts(body);made=parts(source);pp=pages(plain);ap=pages(made);assert len(pp)==len(ap)
 doc=E.fromstring(plain['Doc_0/Document.xml']);maximum=doc.find(q+'CommonData/'+q+'MaxUnitID');nextid=int(maximum.text)
 definitions={v.attrib['ID']:v.attrib['BaseLoc']for v in E.fromstring(made['Doc_0/Document.xml']).find(q+'CommonData').findall(q+'TemplatePage')}
 assert len(definitions)==len(pp)
 for number,((path,page),(_,actual))in enumerate(zip(pp,ap),1):
  assert tree(layer(page))==tree(layer(actual));ref=actual.find(q+'Template');assert ref.attrib['ZOrder']=='Background'
  bandpage=E.fromstring(made['Doc_0/'+definitions[ref.attrib['TemplateID']]]);band=list(layer(bandpage));assert len(band)==2
  for i,(header,key)in enumerate([(True,'header'),(False,'footer')]):
   value=settings[key];literal=('中文表单 '+str(len(pp)))if header else('页 '+str(number)+'/'+str(len(pp)))
   nextid+=1;expected=oracle.control_element(literal,value['size'],settings['page'],1,nextid,padding=value.get('padding',1),alignment=value['alignment'],header=header,font_path=font)
   geometry(band[i],expected,number,header);layer(page).insert(i,expected)
  plain['Doc_0/'+path]=E.tostring(page,encoding='utf-8',xml_declaration=True)
 maximum.text=str(nextid);plain['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8',xml_declaration=True)
 target=out/'independent-control.ofd'
 with zipfile.ZipFile(target,'x',zipfile.ZIP_DEFLATED)as z:
  for name,raw in plain.items():z.writestr(name,raw)
 return target,len(pp)
try:
 rows=[[dict(text='编号',minimumHeight=9),dict(text='内容',minimumHeight=9)]]+[[dict(text=str(i),minimumHeight=9),dict(text='中文表单 '+str(i),minimumHeight=9)]for i in range(1,42)]
 data=dict(rows=rows,columnWeights=[1,3],style=dict(font=1,size=3),page=dict(width=80,height=60,left=5,top=12,right=5,bottom=12),padding=1,repeatHeader=True,info=dict(docId='owned-final-total157',title='中文多页表单',creator='OFDRW.NET'),header=dict(text='中文表单 {pages}',font=1,size=3,alignment='left'),footer=dict(text='页 {page}/{pages}',font=1,size=3,alignment='right'))
 source=out/'中文总页数.ofd';run('layout-table',plan('input',data),source,font);bodydata=copy.deepcopy(data);bodydata.pop('header');bodydata.pop('footer');body=out/'body.ofd';run('layout-table',plan('body',bodydata),body,font)
 control,count=make_control(body,source,data);assert count>=10
 for label,path in [('source',source),('control',control)]:run('convert-pdf',path,out/(label+'.pdf'))
 pdf=PdfReader(out/'source.pdf',strict=True);ref=PdfReader(out/'control.pdf',strict=True);assert len(pdf.pages)==len(ref.pages)==count
 for n,(page,expected)in enumerate(zip(pdf.pages,ref.pages),1):
  compact=lambda t:''.join(t.split());assert compact(page.extract_text())==compact(expected.extract_text());assert '页'+str(n)+'/'+str(count)in compact(page.extract_text())
 actualbody=[text(page)for _,page in pages(parts(source))];assert ''.join(actualbody).count('中文表单')==41 and all(t.startswith('编号内容')for t in actualbody)
 for n in sorted({1,9,10,count}):
  for label,path in [('source',source),('control',control)]:run('render',path,n,320,240,out/(label+str(n)+'.png'))
  assert(out/('source'+str(n)+'.png')).read_bytes()==(out/('control'+str(n)+'.png')).read_bytes();r['nativePairs'].append(n)
  for tool in['pdftocairo','pdftoppm']:
   for label in['source','control']:run('/usr/bin/'+tool,'-f',n,'-l',n,'-singlefile','-scale-to-x',320,'-scale-to-y',240,'-png',out/(label+'.pdf'),out/(label+str(n)+'-'+tool),external=True)
   assert Image.open(out/('source'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes()==Image.open(out/('control'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes();r['PDFBackendPairs'].append([n,tool])
 # Legacy current-page/escaped total mode remains exactly the old emitted package.
 legacy=copy.deepcopy(data);legacy['header']['text']='{{pages}} {page}';legacy['footer']['text']='页 {page}';lp=plan('legacy',legacy)
 for label,old in[('old',True),('new',False)]:run('layout-table',lp,out/(label+'-legacy.ofd'),font,old=old)
 assert(out/'old-legacy.ofd').read_bytes()==(out/'new-legacy.ofd').read_bytes()
 edit=plan('edit',dict(modificationDate='2026-11-04',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]));run('edit-ofd',edit,out/'edited.ofd',source);run('convert-pdf',out/'edited.ofd',out/'edited.pdf');ep=PdfReader(out/'edited.pdf',strict=True);assert len(ep.pages)==count+1 and '页1/'+str(count)in''.join(ep.pages[1].extract_text().split());run('render',out/'edited.ofd',2,240,320,out/'edited2.png')
 assert Image.open(out/'source1.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(out/'edited2.png').convert('RGB').tobytes()
 run('merge-ofd',out/'merged.ofd',out/'edited.ofd',source);run('convert-pdf',out/'merged.ofd',out/'merged.pdf');merged=PdfReader(out/'merged.pdf',strict=True);assert len(merged.pages)==count*2+1 and '页1/'+str(count)in''.join(merged.pages[count+1].extract_text().split())
 # Actual final9/10 digit width:9 fits,10 must refuse before creating/replacing output.
 for n,expected in[(9,0),(10,1)]:
  value=dict(page=dict(width=3,height=30,left=0,top=12,right=0,bottom=12),paragraphs=[dict(style=dict(font=1,size=3,after=0),spans=[dict(text='\n'.join('A'for _ in range(n)))])],footer=dict(text='{pages}',font=1,size=3));target=out/('digits'+str(n)+'.ofd');run('layout-rich',plan('digits'+str(n),value),target,font,exit=expected);assert target.exists()==(expected==0)
 for token in['{total}','{pages:00}','{pages','{PAGES}']:
  bad=copy.deepcopy(data);bad['footer']['text']=token;target=out/'bad.ofd';run('layout-table',plan('bad'+str(len(r['checks'])),bad),target,font,exit=1);assert not target.exists()
 sentinel=out/'existing.ofd';sentinel.write_bytes(b'preserve-existing');run('layout-table',out/'input.json',sentinel,font,exit=1);assert sentinel.read_bytes()==b'preserve-existing'
 assert not list(out.glob('.*.tmp'))and not list((out/'clean').iterdir())
 r.update(passed=True,sourcePages=count,editedPages=count+1,mergedPages=count*2+1,bodyRows=41,allBodyRowsAndRepeatedHeadersRetained=True,bodyGeometryUnchangedByBands=True,finalBandAlignmentCheckedIndependently=True,legacyEscapedTotalAndCurrentTokenRawZipEqual=True,editedMergedLiteralNumbersPreserved=True,generatedBackgroundTemplates=count,expectedNonzeroCalls=sum(c['expectedExitCode']!=0 for c in r['checks']),originalJavaTotalMacroClaimed=False,noFullRecoveryOrBundleCreated=True)
finally:(out/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in ['checks','geometryChecks']},ensure_ascii=False))
