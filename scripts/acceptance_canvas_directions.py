#!/usr/bin/env python3
"""Run pinned Java TextMeasureTool unmodified with supplied font widths; verify published CLI/XML/PDF.
Java is a test-only oracle; product needs no Java or FontTools. No browser/network requests.
"""
import argparse,json,subprocess,os,shutil,hashlib,zipfile,xml.etree.ElementTree as E
from pathlib import Path
from fontTools.ttLib import TTFont
from pypdf import PdfReader
from PIL import Image
if not __debug__:raise RuntimeError('Assertions required')
p=argparse.ArgumentParser()
for n in ['published','matrix','upstream','font','work-dir','dotnet-root']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();w=a.work_dir.resolve();w.mkdir(exist_ok=False);(w/'clean').mkdir();(w/'empty').mkdir();j=w/'java';j.mkdir()
if os.environ.get('DOTNET_GENERATE_ASPNET_CERTIFICATE')!='false':raise RuntimeError('Certificate suppression required')
assert subprocess.check_output(['git','rev-parse','HEAD'],cwd=a.upstream,text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3'
r={'passed':False,'javaSourceHashes':{},'javaMatrixChecks':0,'xmlTextChecks':0,'calls':[],'pairs':[],'wholeLibraryVisualPassed':False}
r['javaVersion']=subprocess.run(['java','-version'],capture_output=True,text=True,check=True).stderr.strip()
base=a.upstream/'ofdrw-layout/src/main/java/org/ofdrw/layout/element/canvas'
for n in ['TextMeasureTool.java','MeasureBody.java','TextMetricsArea.java']:
 b=(base/n).read_bytes();(j/n).write_bytes(b);r['javaSourceHashes'][n]=hashlib.sha256(b).hexdigest()
(j/'FontSetting.java').write_text('''package org.ofdrw.layout.element.canvas;
public class FontSetting {int r,c;double s,l;String t;double[] w;
public int getReadDirection(){return r;} public int getCharDirection(){return c;}
public Double getFontSize(){return s;} public Double getLetterSpacing(){return l;}
public double charWidth(char x){return w[t.indexOf(x)];}
public java.awt.geom.Rectangle2D box(char x){return new java.awt.geom.Rectangle2D.Double(0,0,charWidth(x),s);}}
''')
(j/'Oracle.java').write_text('''package org.ofdrw.layout.element.canvas;
public class Oracle {public static void main(String[] a){FontSetting f=new FontSetting();f.t=a[0];f.s=Double.parseDouble(a[1]);f.l=Double.parseDouble(a[2]);f.w=new double[a.length-3];for(int i=3;i<a.length;i++)f.w[i-3]=Double.parseDouble(a[i]);
for(int r=0;r<360;r+=90)for(int c=0;c<360;c+=90){f.r=r;f.c=c;MeasureBody b=TextMeasureTool.measureWithWith(f.t,f);System.out.print(r+" "+c+" "+b.width+" "+b.firstCharOffsetX+" "+b.firstCharOffsetY);for(double v:b.offset)System.out.print(" "+v);System.out.println();}}}
''')
subprocess.run(['java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-d',str(j),*map(str,j.glob('*.java'))],check=True,capture_output=True)
def oracle(t,size,spacing,widths):
 o=subprocess.check_output(['java','-cp',str(j),'org.ofdrw.layout.element.canvas.Oracle',t,str(size),str(spacing),*map(str,widths)],text=True)
 return {(int(v[0]),int(v[1])):v[2:]for v in [list(map(float,line.split()))for line in o.splitlines()]}
def near(x,y):assert abs(x-y)<=1e-10,(x,y) # numeric serialization only; all pixel gates remain zero
model=oracle('A中B',4,.5,[2.4,4,2.8])
for row in json.loads(a.matrix.read_text()):
 read=row['read'];char=row['character'];width,x,y,*delta=model[read,char];shift=0 if row['align']in ['Start','Left']else -width/(2 if row['align']=='Center'else 1);shift*=(-1 if read in [180,270]else 1)
 near(row['Advance'],width);near(row['Origin']['X'],50+x+(shift if read in [0,180]else 0));near(row['Origin']['Y'],50+y+(shift if read in [90,270]else 0))
 for key,expected in [('DeltaX',delta if read in [0,180]else [0]*len(delta)),('DeltaY',delta if read in [90,270]else [0]*len(delta))]:
  assert len(row[key])==len(expected)
  for x,y in zip(row[key],expected):near(x,y)
 r['javaMatrixChecks']+=1
env=dict(os.environ,PATH=str(w/'empty'),DOTNET_ROOT=str(a.dotnet_root.resolve()))
def run(*args,expected=0):
 v=subprocess.run([str(a.published.resolve()/'Ofdrw.Cli'),*map(str,args)],cwd=w/'clean',env=env,capture_output=True,text=True,timeout=120);r['calls'].append({'args':list(map(str,args)),'exit':v.returncode,'expected':expected});assert v.returncode==expected,(args,v.stdout,v.stderr)
def pixels(x,y,label):
 with Image.open(x)as im:bx=im.convert('RGBA').tobytes();sx=im.size
 with Image.open(y)as im:by=im.convert('RGBA').tobytes();sy=im.size
 assert sx==sy;diff=[abs(a-b)for a,b in zip(bx,by)];v={'label':label,'differentChannels':sum(x!=0 for x in diff),'maxError':max(diff),'tolerance':0};r['pairs'].append(v);assert not any(diff),v
try:
 sample=w/'directed.ofd';run('create-directed-canvas',sample,a.font.resolve());run('inspect',sample)
 font=TTFont(a.font);cmap=font.getBestCmap();size=3;text='中文测试AB';widths=[font['hmtx'][cmap[ord(c)]][0]/font['head'].unitsPerEm*size for c in text];m=oracle(text,size,.5,widths)
 ns={'o':'http://www.ofdspec.org/2016'}
 with zipfile.ZipFile(sample)as z:
  for name in z.namelist():
   if not name.endswith('.xml'):continue
   root=E.fromstring(z.read(name));objects=root.findall('.//o:TextObject',ns)
   for i,obj in enumerate(objects):
    read=(i//4)*90;char=(i%4)*90;assert int(obj.get('ReadDirection','0'))==read and int(obj.get('CharDirection','0'))==char
    code=obj.find('o:TextCode',ns);assert code.text==text;width,x,y,*delta=m[read,char];shift=(-1 if read in [0,90]else 1)*width/2
    near(float(code.get('X')),20+(i%4)*40+x+(shift if read in [0,180]else 0));near(float(code.get('Y')),20+(i//4)*40+y+(shift if read in [90,270]else 0))
    def expand(value):
     tokens=value.split();result=[];k=0
     while k<len(tokens):
      if tokens[k]=='g':result.extend([float(tokens[k+2])]*int(tokens[k+1]));k+=3
      else:result.append(float(tokens[k]));k+=1
     return result
    actual=expand(code.get('DeltaX'if read in [0,180]else 'DeltaY'));assert len(actual)==len(delta)
    for x,y in zip(actual,delta):near(x,y)
    r['xmlTextChecks']+=1
 assert r['xmlTextChecks']==32
 run('convert-pdf',sample,w/'directed.pdf');run('merge-ofd',w/'merged.ofd',sample,sample);run('convert-pdf',w/'merged.ofd',w/'merged.pdf')
 for source,count in [('directed',2),('merged',4)]:
  pdf=PdfReader(w/(source+'.pdf'),strict=True);assert len(pdf.pages)==count
  for i,page in enumerate(pdf.pages,1):
   extracted=page.extract_text()or'';assert all(extracted.count(c)>=16 for c in text)
   run('render',w/(source+'.ofd'),i,320,320,w/f'{source}-{i}-native.png')
   subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','320','-scale-to-y','320',str(w/(source+'.pdf')),str(w/f'{source}-{i}-pdf')],check=True,capture_output=True)
 for kind in ['native','pdf']:
  pixels(w/f'directed-1-{kind}.png',w/f'directed-2-{kind}.png',f'template/{kind}')
  for i in range(1,5):pixels(w/f'directed-{(i-1)%2+1}-{kind}.png',w/f'merged-{i}-{kind}.png',f'merge/{i}/{kind}')
 plan=w/'edit.json';plan.write_text(json.dumps({'modificationDate':'2026-11-05','operations':[{'action':'rotate','page':1,'degrees':90},{'action':'duplicate','page':1,'before':2}]}))
 run('edit-ofd',plan,w/'edited.ofd',sample);run('convert-pdf',w/'edited.ofd',w/'edited.pdf');pdf=PdfReader(w/'edited.pdf',strict=True);assert len(pdf.pages)==3
 for page in pdf.pages:
  extracted=page.extract_text()or'';assert all(extracted.count(c)>=16 for c in text)
 for i in range(1,4):
  run('render',w/'edited.ofd',i,320,320,w/f'edited-{i}-native.png')
  subprocess.run(['pdftocairo','-png','-singlefile','-f',str(i),'-l',str(i),'-scale-to-x','320','-scale-to-y','320',str(w/'edited.pdf'),str(w/f'edited-{i}-pdf')],check=True,capture_output=True)
 for kind in ['native','pdf']:
  pixels(w/f'edited-1-{kind}.png',w/f'edited-2-{kind}.png',f'edited-duplicate/{kind}')
  pixels(w/f'directed-2-{kind}.png',w/f'edited-3-{kind}.png',f'edited-template/{kind}')
 before=hashlib.sha256(sample.read_bytes()).hexdigest();run('create-directed-canvas',sample,a.font.resolve(),expected=1);assert hashlib.sha256(sample.read_bytes()).hexdigest()==before
 r['pdfPages']=9;r['passed']=True
finally:
 (w/'probe.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n');print(json.dumps(r,ensure_ascii=False))
