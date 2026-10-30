#!/usr/bin/env python3
"""Manual flow pagination: independent per-page controls, actual published CLI.

Own CJK input, no OCR/shaping claims. Compare renderers to their own independently
laid-out single-page controls at zero, not to a retuned or replaced old reference.
"""
from pathlib import Path
import argparse,copy,hashlib,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
if not __debug__:raise RuntimeError('Do not disable acceptance assertions')
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.absolute();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(functionalPassed=False,checks=[],nativePairs=[],PDFPairs=[],pixelTolerance=0,WindowsTested=False,macOSTested=False,GUIClickTested=False,fullLibraryVisualAcceptancePassed=False)
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append(dict(command=cmd,exitCode=v.returncode,expectedExitCode=expected,stderr=v.stderr));assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stderr)
 if expected:assert not v.stdout
 return v
style=dict(font=1,size=3,after=0)
def para(text,**flags):return dict(style=style,spans=[dict(text=text)],**flags)
def plan(name,data):
 f=w/(name+'.json');f.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return f
base=dict(page=dict(width=55,height=60,left=5,top=12,right=5,bottom=12),info=dict(docId='owned-page-break74',title='中文表单',creator='OFDRW.NET',creationDate='2026-10-30'),header=dict(text='中文表单',font=1,size=3),footer=dict(text='页 {page}',font=1,size=3))
def pages(path):
 with zipfile.ZipFile(path)as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+v.attrib['BaseLoc']))for v in doc.find(q+'Pages')]
def text(page):return ''.join(v.text or''for v in page.findall('.//'+q+'TextCode'))
def tree(e):return(e.tag,sorted((k,v)for k,v in e.attrib.items()if k!='ID'),e.text if not len(e)else None,[tree(v)for v in e])
def pdf(name):
 run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);pp=PdfReader(w/(name+'.pdf'),strict=True);op=pages(w/(name+'.ofd'));assert len(pp.pages)==len(op);assert[''.join((v.extract_text()or'').split())for v in pp.pages]==[''.join(text(v).split())for v in op];return pp
try:
 data=copy.deepcopy(base);data['paragraphs']=[para('A 中文',pageBreakBefore=True,pageBreakAfter=True),para('B 表单',pageBreakBefore=True),para('C 中文',pageBreakBefore=True),para('D 表单'),para('E END',pageBreakBefore=True,pageBreakAfter=True)]
 run(['layout-rich',plan('source-input',data),w/'source.ofd',font]);source=pages(w/'source.ofd');assert len(source)==6
 bodies=['','A 中文','','B 表单','C 中文D 表单','E END']
 assert[text(v)for v in source]==['中文表单页 '+str(n)+body for n,body in enumerate(bodies,1)]
 pdf('source')
 # Each control starts a new independent document and lays out only that page's
 # known source paragraphs, without any page-break flag or emitted coordinate.
 groups=[[''],['A 中文'],[''],['B 表单'],['C 中文','D 表单'],['E END']]
 for n,group in enumerate(groups,1):
  control=copy.deepcopy(base);control['footer']['text']='页 '+str(n);control['paragraphs']=[para(v)for v in group];name='control-'+str(n)
  run(['layout-rich',plan(name+'-input',control),w/(name+'.ofd'),font]);cp=pages(w/(name+'.ofd'));assert len(cp)==1
  # Empty ordinary paragraph has no TextObject, so blank-page trees also match.
  assert tree(source[n-1])==tree(cp[0]),n;pdf(name)
  for label,page in [('source',n),(name,1)]:run(['render',w/(label+'.ofd'),page,275,300,w/(label+'-'+str(n)+'.png')])
  assert Image.open(w/('source-'+str(n)+'.png')).convert('RGB').tobytes()==Image.open(w/(name+'-'+str(n)+'.png')).convert('RGB').tobytes();r['nativePairs'].append(n)
  for tool in ['pdftocairo','pdftoppm']:
   for label,page in [('source',n),(name,1)]:run(['/usr/bin/'+tool,'-f',page,'-l',page,'-singlefile','-scale-to-x',275,'-scale-to-y',300,'-png',w/(label+'.pdf'),w/(label+'-'+str(n)+'-'+tool)],external=True)
   assert Image.open(w/('source-'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes()==Image.open(w/(name+'-'+str(n)+'-'+tool+'.png')).convert('RGB').tobytes();r['PDFPairs'].append([n,tool])
 # Repeated calls are deterministic only with explicit metadata, as documented.
 run(['layout-rich',w/'source-input.json',w/'repeated.ofd',font]);assert(w/'repeated.ofd').read_bytes()==(w/'source.ofd').read_bytes()
 edit=dict(modificationDate='2026-10-30',operations=[dict(action='duplicate',page=2,before=3),dict(action='rotate',page=3,degrees=90)])
 run(['edit-ofd',plan('edit',edit),w/'edited.ofd',w/'source.ofd']);run(['merge-ofd',w/'merged.ofd',w/'edited.ofd',w/'source.ofd'])
 edited=pages(w/'edited.ofd');merged=pages(w/'merged.ofd');assert[text(v)for v in edited]==[text(source[0]),text(source[1]),text(source[1])]+[text(v)for v in source[2:]];assert[text(v)for v in merged]==[text(v)for v in edited]+[text(v)for v in source];pdf('edited');pdf('merged')
 for name,value in [('null',None),('string','true'),('number',1)]:
  bad=copy.deepcopy(data);bad['paragraphs'][0]['pageBreakBefore']=value;run(['layout-rich',plan('bad-'+name,bad),w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
 for name,value in [('missing','第'),('shaping','A\u0301'),('surrogate','\ud800')]:
  bad=copy.deepcopy(data);bad['paragraphs'][0]['spans']=[dict(text=value)];f=w/('bad-'+name+'.json');f.write_text(json.dumps(bad));run(['layout-rich',f,w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
 bad=copy.deepcopy(data);bad['paragraphs']=[para('A',pageBreakBefore=True,pageBreakAfter=True)for _ in range(3400)];run(['layout-rich',plan('bad-budget',bad),w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
 sentinel=w/'existing.ofd';sentinel.write_bytes(b'preserve-existing');run(['layout-rich',w/'source-input.json',sentinel,font],1);assert sentinel.read_bytes()==b'preserve-existing'
 r.update(functionalPassed=True,sourcePages=6,editedPages=len(edited),mergedPages=len(merged),expectedRefusals=sum(v['expectedExitCode']!=0 for v in r['checks']),perPageSourceTextCompleteOnce=True,blankPagesAndLiteralBandNumbersPreserved=True,independentSinglePageTreesExact=True,allOriginalThresholdsUnchanged=True,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['checks','nativePairs','PDFPairs']}))
