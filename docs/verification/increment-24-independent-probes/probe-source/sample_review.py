# SPDX-License-Identifier: MIT
from pathlib import Path
import subprocess,json,hashlib,os
from pypdf import PdfReader
r=Path('/workspace/OFDRW.NET');ind=r/'artifacts/local-increment-24/independent';d=ind/'sample-replay';d.mkdir(exist_ok=False);(d/'empty-path').mkdir();s=r/'samples/documents/attachments';pub=r/'artifacts/local-increment-24/published-final';env={'PATH':str(d/'empty-path'),'DOTNET_ROOT':'/workspace/.toolchains/dotnet','LANG':'C.UTF-8'};calls=[]
def run(*args):
 a=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=d,env=env,capture_output=True,text=True);calls.append({'args':list(map(str,args)),'exitCode':a.returncode,'stderr':a.stderr});assert a.returncode==0,a.stderr;return a
sha=lambda p:hashlib.sha256(p.read_bytes()).hexdigest()
m=json.loads((s/'manifest.json').read_text())
for f in m['files']:assert (s/f['path']).stat().st_size==f['bytes'] and sha(s/f['path'])==f['sha256']
assert (s/'FONT-LICENSE.txt').read_bytes()==(r/'samples/documents/text-annotations/FONT-LICENSE.txt').read_bytes()
assert (s/'reference.pdf').read_bytes()==(r/'samples/documents/text-annotations/edited.pdf').read_bytes()
run('edit-attachments',s/'add-plan.json',d/'attached.ofd',r/'samples/documents/text-annotations/edited.ofd',s/'report.txt',s/'reference.pdf',s/'empty.bin');a=run('inspect-attachments',d/'attached.ofd');assert [x['Metadata']['Id']for x in json.loads(a.stdout)]==['报告/中文','pdf','empty'];run('extract-attachment',d/'attached.ofd','报告/中文',d/'extracted.txt');run('edit-attachments',s/'edit-plan.json',d/'edited.ofd',d/'attached.ofd',s/'replacement.txt');run('edit-attachments',s/'remove-plan.json',d/'removed.ofd',d/'edited.ofd');run('convert-pdf',d/'removed.ofd',d/'body.pdf','--flatten-annotations');run('render',d/'edited.ofd',1,400,320,d/'preview.png')
for a,b in [('attached.ofd','attached.ofd'),('edited.ofd','edited.ofd'),('body.pdf','reference.pdf'),('extracted.txt','report.txt'),('preview.png','preview.png')]:assert (d/a).read_bytes()==(s/b).read_bytes()
assert len(PdfReader(d/'body.pdf',strict=True).pages)==3
old=r/'artifacts/local-increment-24/packaged-crc/published';libs={p.name:sha(p)for p in pub.glob('*.dll') if p.name!='Ofdrw.Cli.dll'};assert all(v==sha(old/n) for n,v in libs.items())
result={'passed':True,'manifestPayloads':len(m['files']),'allPayloadHashesAndSizesVerified':True,'sameExistingOFLNotice':True,'referencePDFExactPreviouslyAuditedTextSample':True,'commands':calls,'apphostCalls':len(calls),'readmeApphostCalls':6,'additionalPreviewReproductionCalls':1,'sourceEditedOFDAndRemovedPDFByteExact':True,'explicitExportAndPreviewByteExact':True,'pdfPages':3,'runtimeLibraryDLLsEqualReviewedCRC':True,'runtimeLibrarySha256':libs,'publishedCliSha256':sha(pub/'Ofdrw.Cli.dll'),'claims':'No new publish/build/suite run; frozen final apphost six README operations plus independent preview; no GUI/UA/platform or full visual claim'}
(ind/'sample-review.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n');print({'passed':True,'payloads':len(m['files']),'calls':len(calls)})
