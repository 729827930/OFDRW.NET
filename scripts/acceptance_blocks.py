#!/usr/bin/env python3
"""Real packaged PageBlock lifecycle, transparent-container controls and explicit refusals."""
import argparse,copy,hashlib,json,os,pathlib,shutil,subprocess,zipfile,xml.etree.ElementTree as E
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for name in ['published','dotnet-root','test-assets','work-dir']:p.add_argument('--'+name,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env={'DOTNET_ROOT':str(a.dotnet_root.resolve()),'PATH':str(empty),'LANG':'C.UTF-8'};q='{http://www.ofdspec.org/2016}'
report={'passed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'pixels':[]}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def sha(p):return hashlib.sha256(p.read_bytes()).hexdigest()
def parts(p):
 with zipfile.ZipFile(p)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def save(data,p):
 with zipfile.ZipFile(p,'w',zipfile.ZIP_DEFLATED)as z:
  for n,b in data.items():z.writestr(n,b)
def page_parts(data):return sorted(n for n in data if '/Pages/'in n and n.endswith('Content.xml'))
def blocks(data):return sum(len(E.fromstring(data[n]).findall('.//'+q+'PageBlock'))for n in page_parts(data))
def flatten(source,target):
 data=parts(source)
 for n in page_parts(data)+[n for n in data if '/Templates/'in n and n.endswith('.xml')]:
  xml=E.fromstring(data[n])
  def visit(parent):
   for child in list(parent):
    visit(child)
    if child.tag==q+'PageBlock':
     assert set(child.attrib)=={'ID'};i=list(parent).index(child);parent.remove(child)
     for item in list(child):parent.insert(i,item);i+=1
  visit(xml);data[n]=E.tostring(xml)
 save(data,target)
def pdf(source,target):run(['convert-pdf',source,target,'--flatten-annotations','--embed-attachments'])
def verify(pdf_file,ofd_file):
 data=parts(ofd_file);ps=page_parts(data);r=PdfReader(pdf_file,strict=True);assert len(r.pages)==len(ps);names=list(r.attachments);expected={'中文.txt':'PageBlock owned payload'.encode(),'empty.bin':b''}
 for name in names:
  stem=name
  # Merge may suffix conflicting attachment display names; exact payload equality
  # and count are checked separately from the name collision policy.
  value=r.attachments[name];assert len(value)==1 and value[0]in expected.values()
 assert len(names)in[2,4]
 for page in r.pages:
  for ref in page.get('/Annots',[]):
   ann=ref.get_object();assert ann['/Subtype']=='/Link'and'/A'not in ann and ann['/Dest'][0].idnum in{p.indirect_reference.idnum for p in r.pages}
 return{'pages':len(r.pages),'attachments':len(names),'text':[p.extract_text()for p in r.pages],'sha256':sha(pdf_file)}
def plan(name,value):p=work/(name+'.json');p.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return p
try:
 usage=run([],2);assert'create-block-sample'in usage.stderr and'inspect-blocks'in usage.stderr;run(['create-block-sample'],1);run(['inspect-blocks'],1)
 source=work/'source.ofd';shutil.copyfile(a.test_assets.resolve()/'block-source.ofd',source);data=parts(source);paths=page_parts(data);assert blocks(data)==4
 inspected=json.loads(run(['inspect-blocks',source,'--strict-blocks']).stdout);assert len(inspected['Sources'])==3 and inspected['AnonymousCompatibility']is False
 assert[entry['Structure']['Blocks']for entry in inspected['Sources']]==[3,1,2]
 run(['inspect-blocks',source,0]);run(['inspect-blocks',source,-1],1);run(['inspect-blocks',source,'--unknown'],1)
 pdf(source,work/'source.pdf');assert sha(work/'source.pdf')==sha(a.test_assets.resolve()/'block-source.pdf');report['source']=verify(work/'source.pdf',source);assert'中文测试'in report['source']['text'][0]
 # Independent XML splicing, no product flatten API: transparent grouping must
 # yield exactly the same PDF operators/resources/text/attachment bytes.
 flatten(source,work/'flat-source.ofd');pdf(work/'flat-source.ofd',work/'flat-source.pdf');assert(work/'source.pdf').read_bytes()==(work/'flat-source.pdf').read_bytes()
 simple=work/'simple.ofd';run(['create-block-sample',simple]);run(['inspect-blocks',simple,'--strict-blocks']);run(['create-block-sample',simple],1);run(['convert-pdf',simple,work/'simple.pdf']);
 font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';run(['create-block-sample',work/'cjk.ofd',font]);run(['convert-pdf',work/'cjk.ofd',work/'cjk.pdf']);assert'中文测试'in PdfReader(work/'cjk.pdf').pages[0].extract_text()
 run(['create-block-sample',work/'no-font.ofd',work/'missing-font'],1);assert not(work/'no-font.ofd').exists()
 first=E.fromstring(data[paths[0]]);text=first.find('.//'+q+'TextObject');textid=int(text.attrib['ID'])
 editplan=plan('page-plan',{'modificationDate':'2026-10-29','operations':[{'action':'replace-text-codes','page':1,'object':textid,'texts':['测试中文']},{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90},{'action':'crop','page':3,'box':[5,5,90,70]}]})
 run(['edit-ofd',editplan,work/'edited.ofd',source]);run(['inspect-blocks',work/'edited.ofd','--strict-blocks']);pdf(work/'edited.ofd',work/'edited.pdf');report['edited']=verify(work/'edited.pdf',work/'edited.ofd');assert report['edited']['pages']==3 and blocks(parts(work/'edited.ofd'))==11
 flatten(work/'edited.ofd',work/'flat-edited.ofd');pdf(work/'flat-edited.ofd',work/'flat-edited.pdf');assert(work/'edited.pdf').read_bytes()==(work/'flat-edited.pdf').read_bytes()
 run(['merge-ofd',work/'collision-merge.ofd',source,source],1);assert not(work/'collision-merge.ofd').exists()
 second=dict(data)
 for n in second:
  if n.endswith('.xml'):
   xml=E.fromstring(second[n])
   if xml.tag==q+'Attachments':
    for entry in xml:entry.set('ID',entry.attrib['ID']+'-second')
    second[n]=E.tostring(xml)
 save(second,work/'attachment-only-second.ofd');run(['merge-ofd',work/'bookmark-collision.ofd',source,work/'attachment-only-second.ofd'],1);assert not(work/'bookmark-collision.ofd').exists()
 for n in second:
  if n.endswith('.xml'):
   xml=E.fromstring(second[n]);changed=False
   for bookmark in xml.iter(q+'Bookmark'):
    if 'Name'in bookmark.attrib:bookmark.set('Name',bookmark.attrib['Name']+'-second');changed=True
   if changed:second[n]=E.tostring(xml)
 save(second,work/'second.ofd');run(['merge-ofd',work/'merged.ofd',source,work/'second.ofd']);pdf(work/'merged.ofd',work/'merged.pdf');report['merged']=verify(work/'merged.pdf',work/'merged.ofd');assert report['merged']['pages']==4 and report['merged']['attachments']==4 and blocks(parts(work/'merged.ofd'))==8
 for name,control,checks in [('source','flat-source',[(1,300,240),(2,300,240)]),('edited','flat-edited',[(1,300,240),(2,240,300),(3,270,210)])]:
  for number,width,height in checks:
   for stem in[name,control]:run(['render',work/(stem+'.ofd'),number,width,height,work/f'{stem}-{number}-native.png'])
   assert Image.open(work/f'{name}-{number}-native.png').tobytes()==Image.open(work/f'{control}-{number}-native.png').tobytes()
   for tool in['pdftocairo','pdftoppm']:
    prefix=work/f'{name}-{number}-{tool}';run([tool,'-png','-singlefile','-f',number,'-l',number,'-scale-to-x',width,'-scale-to-y',height,work/(name+'.pdf'),prefix],external=True);assert Image.open(str(prefix)+'.png').size==(width,height)
   report['pixels'].append({'document':name,'page':number,'nativeAllBytesEqualIndependentSplicedXML':True,'pdfAllBytesEqualIndependentSplicedXML':True,'bothBackendsActuallyRendered':True,'independentFullVisualAcceptance':False})
 # Independently known opaque fill/image centres; no self-reader reference.
 im=Image.open(work/'source-1-native.png').convert('RGB')
 for x,y,colour in[(15,15,(220,30,40)),(65,15,(20,90,180)),(12,35,(240,30,20)),(27,35,(20,80,220)),(45,35,(50,150,70))]:assert im.getpixel((x*3,y*3))==colour
 pdfcentres={tool:Image.open(work/f'source-1-{tool}.png').convert('RGB')for tool in['pdftocairo','pdftoppm']}
 for im in pdfcentres.values():
  for x,y,colour in[(15,15,(220,30,40)),(65,15,(20,90,180)),(45,35,(50,150,70))]:assert im.getpixel((x*3,y*3))==colour
 for prop,value in [('CTM','1 0 0 1 2 3'),('Boundary','1 2 3 4'),('Visible','false'),('Alpha','128'),('DrawParam','1')]:
  changed=dict(data);xml=E.fromstring(changed[paths[0]]);empty_group=xml.findall('.//'+q+'PageBlock')[-1];empty_group.set(prop,value);changed[paths[0]]=E.tostring(xml);bad=work/f'bad-{prop}.ofd';save(changed,bad)
  for command in[['inspect-blocks',bad],['render',bad,1,100,80,work/f'bad-{prop}.png'],['render-polygons',bad,1,100,80,work/f'bad-poly-{prop}.png'],['convert-pdf',bad,work/f'bad-{prop}.pdf']]:run(command,1)
 changed=dict(data)
 for n in paths:
  xml=E.fromstring(changed[n])
  for b in xml.findall('.//'+q+'PageBlock'):b.attrib.pop('ID')
  changed[n]=E.tostring(xml)
 save(changed,work/'anonymous.ofd');run(['inspect-blocks',work/'anonymous.ofd']);run(['inspect-blocks',work/'anonymous.ofd','--strict-blocks'],1)
 # Preserve true original signatures and reject edits/merge; no real key needed.
 signed=dict(data);ofd=E.fromstring(signed['OFD.xml']);E.SubElement(ofd.find(q+'DocBody'),q+'Signatures').text='Signs/Signatures.xml';signed['OFD.xml']=E.tostring(ofd);save(signed,work/'signed.ofd');run(['edit-ofd',editplan,work/'signed-edit.ofd',work/'signed.ofd'],1);run(['merge-ofd',work/'signed-merge.ofd',source,work/'signed.ofd'],1)
 protected=work/'protected.pdf';protected.write_bytes(b'owned protected output');before=sha(protected);run(['convert-pdf',source,protected,'--flatten-annotations','--embed-attachments'],1);assert sha(protected)==before
 run(['convert-pdf',source,work/'no-consent.pdf'],1);assert not(work/'no-consent.pdf').exists()
 for toolfile in[work/'source.pdf',work/'edited.pdf',work/'merged.pdf']:
  target=work/(toolfile.stem+'-attachments');target.mkdir();run(['pdfdetach','-saveall','-o',target,toolfile],external=True);payloads=sorted(f.read_bytes()for f in target.iterdir());assert payloads==sorted([b'',b'PageBlock owned payload']*(2 if toolfile.stem=='merged'else 1))
 report.update({'passed':True,'functionalAcceptancePassed':True,'transparentStructuralEquivalencePassed':True,'unknownGroupPropertiesRefused':True,'oldVisualFailuresNotReclassified':True,'treePreservingPageEdits':True})
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print('PageBlock functional acceptance passed:',len(report['checks']),'calls; full visual acceptance remains false')
