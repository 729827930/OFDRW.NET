#!/usr/bin/env python3
"""Execute unchanged pinned CT_Dest getter bodies in a minimal value-lookup shim.

No Java OFD reader, XML parser, third-party jar, Maven cache or network is used.
The shim supplies raw leaf text only; this proves getter behavior, not general
Java/OFD/PDF interoperability. Keep the upstream MIT license/provenance.
"""
from pathlib import Path
import argparse,base64,hashlib,json,subprocess
PIN='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
REL='ofdrw-core/src/main/java/org/ofdrw/core/action/actionType/actionGoto/CT_Dest.java'
def method(source,name):
 start=source.index('public Double '+name+'()');brace=source.index('{',start);level=1;i=brace+1
 while level:
  level+=(source[i]=='{')-(source[i]=='}');i+=1
 return source[start:i]
def main():
 p=argparse.ArgumentParser();p.add_argument('--upstream',type=Path,required=True);p.add_argument('--work-dir',type=Path,required=True);p.add_argument('--report',type=Path,required=True);a=p.parse_args();head=subprocess.check_output(['git','-C',str(a.upstream),'rev-parse','HEAD'],text=True).strip();assert head==PIN
 source=(a.upstream/REL).read_bytes();text=source.decode();bodies=[method(text,n)for n in ['getLeft','getTop']];w=a.work_dir.resolve();w.mkdir(exist_ok=False);code='''import java.io.*;import java.util.*;import java.nio.charset.StandardCharsets;
public class XyzGetterOracle {
 String raw; XyzGetterOracle(String raw){this.raw=raw;}
 String getOFDElementText(String unused){return raw;}
'''+ '\n'.join(bodies)+'''
 public static void main(String[]args)throws Exception {
  BufferedReader input=new BufferedReader(new InputStreamReader(System.in,StandardCharsets.UTF_8));String line;
  while((line=input.readLine())!=null){String raw=line.equals("!")?null:new String(Base64.getDecoder().decode(line),StandardCharsets.UTF_8);XyzGetterOracle value=new XyzGetterOracle(raw);try{System.out.println("OK\\t"+value.getLeft()+"\\t"+value.getTop());}catch(NumberFormatException e){System.out.println("NumberFormatException");}}
 }
}
''';(w/'XyzGetterOracle.java').write_text(code)
 build=subprocess.run(['java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',str(w),str(w/'XyzGetterOracle.java')],capture_output=True,text=True,timeout=60);assert build.returncode==0,(build.stdout,build.stderr)
 values=[None,'',' ','\t\r\n','0','-0','12.5',' -4.75 ','1e2','\u00a0','\u00a00\u00a0','NaN','Infinity','0x1.0p2','1d','9999999999']
 payload='\n'.join('!'if x is None else base64.b64encode(x.encode()).decode()for x in values)+'\n';run=subprocess.run(['java','-cp',str(w),'XyzGetterOracle'],input=payload,capture_output=True,text=True,timeout=60);assert run.returncode==0,run.stderr;rows=run.stdout.splitlines();assert len(rows)==len(values)
 for i in range(5):assert rows[i]=='OK\t0.0\t0.0'
 assert rows[5]=='OK\t-0.0\t-0.0'and rows[6]=='OK\t12.5\t12.5'and rows[7]=='OK\t-4.75\t-4.75'and rows[8]=='OK\t100.0\t100.0'
 assert rows[9:11]==['NumberFormatException']*2
 version=subprocess.run(['java','-version'],capture_output=True,text=True,timeout=30);assert version.returncode==0
 report=dict(passed=True,pinned=PIN,source=REL,sourceSha256=hashlib.sha256(source).hexdigest(),unmodifiedGetterBodies=[dict(name=n,sha256=hashlib.sha256(body.encode()).hexdigest())for n,body in zip(['getLeft','getTop'],bodies)],shimScope='Raw text lookup only. No actual Java document reading, XML parsing or PDF navigation equivalence.',cases=[dict(raw=raw,actual=actual)for raw,actual in zip(values,rows)],javaVersion=version.stderr.strip(),buildCommand=['java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',str(w),str(w/'XyzGetterOracle.java')],javaCommand=['java','-cp',str(w),'XyzGetterOracle'],networkCalls=0,privateCacheReads=0,productJavaDependency=False)
 a.report.write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps(report,ensure_ascii=False,indent=2))
if __name__=='__main__':main()
