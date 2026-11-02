"""Independent ZIP/PurePosixPath tree oracle; metadata never implies payload validity."""
if not __debug__:raise RuntimeError('Assertions required')
from pathlib import Path,PurePosixPath
import argparse,zipfile,json,hashlib,subprocess,os,time,copy,xml.etree.ElementTree as E
p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);a=p.parse_args();R=Path(__file__).resolve().parents[2];w=a.output.absolute();w.mkdir();(w/'clean').mkdir();exe=a.published.resolve()/'Ofdrw.Cli';env=dict(os.environ,PATH='',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');calls=[];begun=time.monotonic();report=dict(passed=False,calls=calls,scope='ZIP directory metadata, not payload/OFD authenticity')
def run(args,expected=0):
 r=subprocess.run([str(exe),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,timeout=120);i=len(calls);(w/f'{i:03d}.stdout').write_bytes(r.stdout);(w/f'{i:03d}.stderr').write_bytes(r.stderr);calls.append(dict(args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr,(args,r.stderr[:500]);assert expected==0 or not r.stdout;return r
def write(path,parts):
 with zipfile.ZipFile(path,'x',compression=zipfile.ZIP_DEFLATED)as z:
  for n,b in parts.items():z.writestr(n,b)
def model(source):
 dirs={''};files=set();explicit=set()
 with zipfile.ZipFile(source)as z:
  for info in z.infolist():
   n=PurePosixPath(info.filename.rstrip('/'));parents=list(n.parents)
   for parent in parents:dirs.add(''if str(parent)=='.'else str(parent))
   if info.is_dir():dirs.add(str(n));explicit.add(str(n))
   else:files.add(str(n))
 return dirs,files,explicit
ordinal=lambda xs:sorted(xs,key=lambda s:s.encode('utf-16-be'))
def inspect(source,location):
 dirs,files,explicit=model(source);assert location in dirs
 raw=run(['inspect-directory',source,location]);v=json.loads(raw.stdout);parent=lambda x:''if str(PurePosixPath(x).parent)=='.'else str(PurePosixPath(x).parent)
 assert v['Location']==location and v['AbsoluteLocation']=='/'+location and v['Name']==(PurePosixPath(location).name if location else'')and v['IsExplicit']==(location in explicit)and v['Files']==ordinal(PurePosixPath(x).name for x in files if parent(x)==location)and v['Directories']==ordinal(PurePosixPath(x).name for x in dirs if x and parent(x)==location)
 assert v['scope']=='ZIP_DIRECTORY_METADATA_ONLY'and v['archiveInputBuffered']and not v['payloadsDecompressedOrVerified']and not v['xmlOrOFDConformanceChecked']and v['cryptographicSignatureStatus']=='NOT_VERIFIED'and not v['packageDirectoriesExtracted'];return v
try:
 source=w/'tree.zip';write(source,{'root.bin':b'x','Doc_0/Pages/P0/Content.xml':'<r>中文</r>'.encode(),'Doc_0/Res/图.bin':b'payload','Empty/':b'','😀.bin':b'emoji','\ue000.bin':b'bmp','é.bin':b'composed','e\u0301.bin':b'decomposed'})
 for directory in ordinal(model(source)[0]):inspect(source,directory)
 v=json.loads(run(['inspect-directory',source,'/Doc_0/Pages/../Res/']).stdout);assert v['Location']=='Doc_0/Res'
 for location in['missing','root.bin','../outside','http://example.invalid/path']:run(['inspect-directory',source,location],1)
 empty=w/'empty.zip';write(empty,{});inspect(empty,'')
 bad=w/'bad-payload.zip';write(bad,{'folder/data':b'original'})
 with zipfile.ZipFile(bad)as z:info=z.getinfo('folder/data');at=info.header_offset+30+len(info.filename.encode())+len(info.extra)
 raw=bytearray(bad.read_bytes());raw[at+2]^=1;bad.write_bytes(raw);inspect(bad,'folder');run(['export-part',bad,'folder/data',w/'must-not-exist'],1);assert not(w/'must-not-exist').exists()
 for label,parts in [('collision',{'a':b'one','a/f':b'two'}),('depth',{'/'.join(['d']*32)+'/f':b''}),('nodes',{f'x{i}/a/b/f':b''for i in range(6000)}),('output',{f'f{i:04d}':b''for i in range(4097)})]:
  f=w/(label+'.zip');write(f,parts);before=hashlib.sha256(f.read_bytes()).hexdigest();run(['inspect-directory',f],1);assert hashlib.sha256(f.read_bytes()).hexdigest()==before
 # Real licensed Chinese/template/composite/resource package, all actual directory scopes.
 real=R/'samples/documents/composites/source.ofd';before=hashlib.sha256(real.read_bytes()).hexdigest();dirs,files,_=model(real)
 for directory in ordinal(dirs):inspect(real,directory)
 assert {'Doc_0/Res/font-1.otf','Doc_0/Res/image-2.png','OFD.xml'}<=files
 # A valid two-DocBody fixture with colliding numeric IDs but independent directory scopes.
 plain=R/'samples/documents/plain-text/source.ofd'
 with zipfile.ZipFile(plain)as z:parts={n:z.read(n)for n in z.namelist()}
 q='{http://www.ofdspec.org/2016}';ofd=E.fromstring(parts['OFD.xml']);second=copy.deepcopy(ofd.find(q+'DocBody'));second.find(q+'DocRoot').text='Doc_1/Document.xml';second.find(q+'DocInfo/'+q+'DocID').text='DIRECTORY-MULTI-2';ofd.append(second);parts['OFD.xml']=E.tostring(ofd,encoding='utf-8',xml_declaration=True)
 for n,b in list(parts.items()):
  if n.startswith('Doc_0/'):parts[n.replace('Doc_0/','Doc_1/',1)]=b
 multi=w/'multi.ofd';write(multi,parts);v=json.loads(run(['inspect',multi]).stdout);assert len(v['documents'])==2 and all(d['pageCount']==7 for d in v['documents'])and all('中文'in d['text']for d in v['documents'])
 for d in['','Doc_0','Doc_1','Doc_0/Res','Doc_1/Res']:inspect(multi,d)
 assert hashlib.sha256(real.read_bytes()).hexdigest()==before and not list((w/'clean').iterdir())
 report.update(passed=True,inferredExplicitAndUnicodeOrdinalExact=True,realChineseTemplateResourceDirectoryScopes=len(dirs),twoActualReadableDocumentScopes=True,collisionDepthNodeAndOutputLimitsExplicit=True,corruptPayloadMetadataDoesNotClaimIntegrity=True,noFilesystemDirectoriesMaterialized=True,browserCalls=0,HTMLProbeCalls=0)
finally:report['elapsedSeconds']=time.monotonic()-begun;(w/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
