# SPDX-License-Identifier: MIT. Independent ZIP/PDF extraction and actual Poppler/Java reference.
from pathlib import Path
import hashlib,json,zipfile,xml.etree.ElementTree as E,posixpath,subprocess,os,zlib,base64
from pypdf import PdfReader
from PIL import Image
r=Path('/workspace/OFDRW.NET');ind=r/'artifacts/local-increment-25/independent';work=ind/'pdf-fixed';work.mkdir(exist_ok=False);inputs=ind/'runtime-fixed';pub=r/'artifacts/local-increment-25/published-fixed';(work/'empty-path').mkdir();env={'PATH':str(work/'empty-path'),'DOTNET_ROOT':'/workspace/.toolchains/dotnet','LANG':'C.UTF-8'};calls=[];checks=[];records=[]
sha=lambda b:hashlib.sha256(b).hexdigest()
def check(name,ok,**detail):
 checks.append({'name':name,'passed':bool(ok),**detail});assert ok,name
def run(cmd,expected=0,app=False):
 a=subprocess.run(list(map(str,cmd)),cwd=work,env=env if app else None,capture_output=True,text=True);calls.append({'command':list(map(str,cmd)),'exitCode':a.returncode,'expected':expected,'stdout':a.stdout,'stderr':a.stderr});check('exit '+str(cmd[0]),a.returncode==expected);return a
ns={'o':'http://www.ofdspec.org/2016'}
def source_notes(path):
 with zipfile.ZipFile(path) as z:
  root=E.fromstring(z.read('OFD.xml'));docpath=root.find('o:DocBody/o:DocRoot',ns).text.lstrip('/');doc=E.fromstring(z.read(docpath));loc=doc.find('o:Attachments',ns).text;index=posixpath.normpath(loc.lstrip('/') if loc.startswith('/') else posixpath.dirname(docpath)+'/'+loc);notes=[]
  for a in E.fromstring(z.read(index)):
   loc=a.find('o:FileLoc',ns).text;part=posixpath.normpath(loc[1:] if loc.startswith('/') else posixpath.dirname(index)+'/'+loc);notes.append({'attributes':dict(a.attrib),'location':loc,'data':z.read(part)})
  return notes
try:
 cli_pdf=work/'cli-merged.pdf';run([pub/'Ofdrw.Cli','convert-pdf',inputs/'merged.ofd',cli_pdf,'--embed-attachments'],app=True);check('CLI PDF exact API bytes',cli_pdf.read_bytes()==(inputs/'merged.pdf').read_bytes())
 no=work/'no-consent.pdf';run([pub/'Ofdrw.Cli','convert-pdf',inputs/'merged.ofd',no],1,True);check('default refuses nooutput',not no.exists())
 for method in ('stored','deflated'):
  bad=r/'artifacts/local-increment-24/independent/crc-before'/f'{method}-stale-crc.ofd';target=work/(method+'-bad.pdf');run([pub/'Ofdrw.Cli','convert-pdf',bad,target,'--embed-attachments'],1,True);check(method+' source CRC nooutput',not target.exists())
 for name in ['source-a','merged','composed','selected-doc1']:
  pdf=inputs/(name+'.pdf');reader=PdfReader(pdf,strict=True);catalog=reader.trailer['/Root'];check(name+' no actions/AF',all(k not in catalog for k in ['/OpenAction','/AA','/AF']));check(name+' no page icons',all('/Annots'not in p for p in reader.pages));tree=catalog['/Names']['/EmbeddedFiles'];items=tree['/Names'];keys=[items[i] for i in range(0,len(items),2)];rawkeys=[k.get_original_bytes() for k in keys];check(name+' keys encoded byte sorted and unique',rawkeys==sorted(rawkeys) and len(set(rawkeys))==len(rawkeys));check(name+' pypdf no duplicate name aliases',len(reader.attachments)==len(keys));
  if name=='selected-doc1':
   expected=[{'attributes':{'ID':'second-body','Name':'same-name'},'location':None,'data':source_notes(inputs/'source-a.ofd')[0]['data']}]
  else:expected=source_notes(inputs/(name+'.ofd'))
  check(name+' whole ordered records count',len(expected)==len(keys))
  saveall=work/(name+'-poppler-all');saveall.mkdir();listing=run(['/usr/bin/pdfdetach','-list',pdf]);all_extract=run(['/usr/bin/pdfdetach','-saveall','-o',saveall,pdf]);check(name+' Poppler all files count',len(list(saveall.iterdir()))==len(keys));
  streams={};entry_rows=[]
  for i in range(0,len(items),2):
   ordinal=i//2;fs=items[i+1].get_object();e=fs['/EF']['/F'].get_object();streamid=fs['/EF'].raw_get('/F').idnum;check(name+f' EF F/UF same reference{ordinal}',streamid==fs['/EF'].raw_get('/UF').idnum);check(name+f' Filespec/stream typed{ordinal}',fs['/Type']=='/Filespec' and e['/Type']=='/EmbeddedFile');raw=e._data
   if '/Filter'in e:
    check(name+f' strict actual zlib stream{ordinal}',e['/Filter']=='/FlateDecode' and zlib.decompress(raw)==expected[ordinal]['data'])
   else:check(name+f' unfiltered raw stream{ordinal}',raw==expected[ordinal]['data'])
   check(name+f' actual byte size {ordinal}',e['/Params']['/Size']==len(expected[ordinal]['data']));check(name+f' pypdf extracted bytes{ordinal}',e.get_data()==expected[ordinal]['data']);safe=str(fs['/UF']);check(name+f' safe filename/name-tree key{ordinal}',str(items[i])==safe and '/'not in safe and '\\'not in safe and '..'not in safe and safe not in ['.','..']);check(name+f' generated F{ordinal}',str(fs['/F']).startswith('attachment-') and str(fs['/F']).endswith('.bin'));check(name+f' Poppler extracted bytes{ordinal}',(saveall/safe).read_bytes()==expected[ordinal]['data']);check(name+f' pypdf high level attachment single bytes{ordinal}',reader.attachments[safe]==[expected[ordinal]['data']]);
   metadata=E.fromstring(fs['/OfdAttachment']['/XML']);check(name+f' original ID/name retained{ordinal}',all(metadata.attrib.get(k)==v for k,v in expected[ordinal]['attributes'].items()));check(name+f' source document provenance{ordinal}',fs['/OfdAttachment']['/DocumentIndex']==(1 if name=='selected-doc1'else 0));check(name+f' arbitrary Format not MIME guessed{ordinal}','/Subtype'not in e);check(name+f' original desc name retained{ordinal}',str(fs['/Desc'])==expected[ordinal]['attributes']['Name']);streams.setdefault(streamid,sha(e.get_data()));entry_rows.append({'name':safe,'ID':metadata.attrib['ID'],'bytes':len(e.get_data()),'sha256':sha(e.get_data()),'streamId':streamid})
  if name=='merged':check('duplicate payload shares one stream',len(streams)==4 and len(keys)==5)
  records.append({'PDF':name,'records':entry_rows,'uniqueStreams':len(streams),'PopplerAllExit':all_extract.returncode})
 # Attachments must leave body content and same-backend page pixels unchanged, including nonzero page origin.
 bare=PdfReader(inputs/'bare-a.pdf',strict=True);attached=PdfReader(inputs/'source-a.pdf',strict=True);check('page content exact excluding attachment tree',all(a.get_contents().get_data()==b.get_contents().get_data() and a.mediabox==b.mediabox for a,b in zip(bare.pages,attached.pages)))
 for renderer in ('pdftocairo','pdftoppm'):
  for name in ('bare-a','source-a'):run(['/usr/bin/'+renderer,'-png','-r','101.6',inputs/(name+'.pdf'),work/(name+'-'+renderer)])
  for page in (1,2):
   aa=Image.open(work/f'bare-a-{renderer}-{page}.png').convert('RGB');bb=Image.open(work/f'source-a-{renderer}-{page}.png').convert('RGB');check(renderer+f' body pixels exact page{page}',aa.size==bb.size and aa.tobytes()==bb.tobytes())
 cp=(r/'artifacts/local-increment-18/awt-reference/classpath.txt').read_text().strip();java=run(['/usr/bin/java','--class-path',cp,ind/'probe-source/PdfAttachmentReference.java',inputs/'merged.pdf']);rows=[line.split('\t')for line in java.stdout.splitlines()if line.startswith('OK\t')];check('existing audited PDFBox five actual payloads incl empty',len(rows)==5 and any(row[3]=='0'for row in rows));expected=source_notes(inputs/'merged.ofd');check('PDFBox all actual payload lengths/SHA',all(int(row[3])==len(note['data'])and row[4]==sha(note['data'])for row,note in zip(rows,expected)))
 report={'passed':True,'claims':'actual pypdf strict+strict zlib streams+Poppler+existing PDFBox extraction; no formalISO/PDF-A/UA/interactive or fullvisual claim','checks':checks,'calls':calls,'records':records,'PdfBoxDependency':'existing audited Apache PDFBox2.0.27 test only; no new download/product link','oldProductZeroFlateDefectRetained':'zero-stream-before/zero-stream-before.json','publishedHashes':{f.name:sha(f.read_bytes())for f in pub.glob('*.dll')}}
except Exception as e:report={'passed':False,'error':repr(e),'checks':checks,'calls':calls,'records':records};raise
finally:(ind/'pdf-extract-checks.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print({'passed':True,'assertions':len(checks),'commands':len(calls)})
