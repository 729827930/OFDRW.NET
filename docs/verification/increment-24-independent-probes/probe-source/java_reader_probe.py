# SPDX-License-Identifier: MIT
from pathlib import Path
import subprocess,json,base64,hashlib,xml.etree.ElementTree as E,zipfile,posixpath,shutil
r=Path('/workspace/OFDRW.NET');p=r/'artifacts/local-increment-24/independent';out=p/'original-java'
if (out/'reader-checks.json').exists():shutil.copy2(out/'reader-checks.json',out/'noncanonical-folder-reader.json');shutil.copy2(out/'run.log',out/'noncanonical-folder-reader.log')
with zipfile.ZipFile(out/'payload-only.ofd') as z:parts={n.replace('Doc/','Doc_0/',1):z.read(n).replace(b'Doc/',b'Doc_0/') if n.endswith('.xml') else z.read(n) for n in z.namelist()}
source=out/'canonical-folder-payloads.ofd'
with zipfile.ZipFile(source,'w',zipfile.ZIP_DEFLATED) as z:
 for name,data in parts.items():z.writestr(name,data)
cp=(r/'artifacts/local-increment-12/tools/java/classpath.txt').read_text().strip();command=['/usr/bin/java','--class-path',cp,str(p/'probe-source/AttachmentReference.java'),str(source)]
a=subprocess.run(command,cwd=out,capture_output=True,text=True);(out/'canonical-reader.log').write_text(a.stdout+a.stderr)
records=[]
for line in a.stdout.splitlines():
 if not line.startswith('ATT\t'):continue
 _,id,name,vis,usage,size,sha=line.split('\t');dec=lambda s:None if s=='-' else base64.b64decode(s).decode();records.append({'id':dec(id),'name':dec(name),'visible':vis=='true','usage':dec(usage),'size':int(size) if size!='-' else None,'sha256':sha})
expected=[];ns='{http://www.ofdspec.org/2016}'
with zipfile.ZipFile(source) as z:
 index=E.fromstring(z.read('Doc_0/Nested/List/Attachments.xml'))
 for note in index:
  loc=note.find(ns+'FileLoc').text;target=posixpath.normpath(loc[1:] if loc.startswith('/') else 'Doc_0/Nested/List/'+loc);data=z.read(target)
  expected.append({'id':note.attrib['ID'],'name':note.attrib['Name'],'visible':note.attrib.get('Visible','true')=='true','usage':note.attrib.get('Usage','none'),'size':len(data),'sha256':hashlib.sha256(data).hexdigest()})
result={'passed':a.returncode==0 and records==expected,'exitCode':a.returncode,'records':records,'expected':expected,'source':str(source),'classpathFile':'artifacts/local-increment-12/tools/java/classpath.txt','scope':'pinned unmodified Java reader five actual payloads; metadata, opaque ID, relative+absolute+shared+zero+self-index bytes','notFullParity':True,'excludedMetadataOnly':'CT_Attachment.FileLoc optional, but original getAttachmentList unconditionally getAbsTo(null); not used as payload oracle','separateDocumentFolderBoundary':{'source':'noncanonical-folder-reader.json','retainedFailure':True,'exception':'ClassCastException VirtualContainer cannot be cast to DocDir','sourceProof':['ResourceLocator.getChildContainer recognizes Doc_ prefix at lines851-853','ResourceManage.loadDocRes caches generic Doc container during constructor','OFDDir.obtainDocDefault250 casts cached container to DocDir'],'controlledDifference':'Doc/ renamed to Doc_0/ in separate equivalent owned file, original failure retained'},'command':command}
(out/'reader-checks.json').write_text(json.dumps(result,ensure_ascii=False,indent=2)+'\n');print(json.dumps(result,ensure_ascii=False,indent=2));assert result['passed']
