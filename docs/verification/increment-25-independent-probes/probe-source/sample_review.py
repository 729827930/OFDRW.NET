# SPDX-License-Identifier: MIT. Independent final sample recipe against unchanged published binary.
from pathlib import Path
import json,hashlib,subprocess,os
from pypdf import PdfReader
r=Path('/workspace/OFDRW.NET');p=r/'artifacts/local-increment-25/independent';work=p/'sample-replay';work.mkdir(exist_ok=False);(work/'empty-path').mkdir();sample=r/'samples/documents/attachment-pipeline';prior=r/'samples/documents/attachments';pub=r/'artifacts/local-increment-25/packaged-delivery/published';env={'PATH':str(work/'empty-path'),'DOTNET_ROOT':'/workspace/.toolchains/dotnet','LANG':'C.UTF-8'};calls=[];sha=lambda f:hashlib.sha256(f.read_bytes()).hexdigest()
def run(cmd,app=False):
 a=subprocess.run(list(map(str,cmd)),cwd=work,env=env if app else None,capture_output=True,text=True);calls.append({'command':list(map(str,cmd)),'exitCode':a.returncode,'stderr':a.stderr});assert a.returncode==0,a.stderr;return a
def cli(*args):return run([pub/'Ofdrw.Cli',*args],True)
m=json.loads((sample/'manifest.json').read_text());assert len(m['files'])==8
for f in m['files']:assert sha(sample/f['path'])==f['sha256']and(sample/f['path']).stat().st_size==f['bytes']
assert(sample/'FONT-LICENSE.txt').read_bytes()==(prior/'FONT-LICENSE.txt').read_bytes()
libs={f.name:sha(f)for f in pub.glob('*.dll')};assert all(sha(r/'artifacts/local-increment-25/published-fixed'/n)==s for n,s in libs.items())
cli('edit-attachments',sample/'source-b-plan.json',work/'source-b.ofd',r/'samples/documents/text-annotations/edited.ofd',prior/'replacement.txt',prior/'reference.pdf',prior/'empty.bin');cli('merge-ofd',work/'merged.ofd',prior/'edited.ofd',work/'source-b.ofd');cli('edit-ofd',sample/'page-plan.json',work/'edited.ofd',work/'merged.ofd');cli('convert-pdf',work/'edited.ofd',work/'edited.pdf','--flatten-annotations','--embed-attachments');a=cli('inspect-attachments',work/'edited.ofd');entries=json.loads(a.stdout);assert len(entries)==5;cli('extract-attachment',work/'edited.ofd','报告/中文',work/'report.txt');assert(work/'report.txt').read_bytes()==(prior/'replacement.txt').read_bytes();cli('render',work/'edited.ofd',1,400,320,work/'preview.png');out=work/'detached';out.mkdir();run(['/usr/bin/pdfdetach','-saveall','-o',out,work/'edited.pdf'])
for name in ['source-b.ofd','merged.ofd','edited.ofd','edited.pdf','preview.png']:assert(work/name).read_bytes()==(sample/name).read_bytes()
pdf=PdfReader(work/'edited.pdf',strict=True);assert len(pdf.pages)==6 and len(pdf.attachments)==5;assert len(list(out.iterdir()))==5
for name,values in pdf.attachments.items():assert len(values)==1 and(out/name).read_bytes()==values[0]
report={'passed':True,'manifestPayloads':8,'actualCalls':len(calls),'calls':calls,'allFiveProductOutputsByteExact':True,'allFivePDFPayloadsPopplerPypdfExact':True,'logicalRecords':5,'pages':6,'OFLNoticeSameAuditedAsset':True,'publishedDLLsAllEqualOwnReviewedFixed':True,'DLLsha256':libs,'sourceScope':'six README apphost calls + one preview reproduction + one explicit Poppler-saveall; no new build/fullsuite/GUI/formalISO claim'}
(p/'sample-review.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print({'passed':True,'calls':len(calls),'manifestFiles':8})
