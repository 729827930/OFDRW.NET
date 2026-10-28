#!/usr/bin/env python3
"""Published appearance editing: owned CJK/GRAY16/palette/Relative pens,
independent strict XML/PDF/analytic pixels/Java. No network or installation.
"""
import argparse,base64,hashlib,json,os,pathlib,platform,subprocess,zipfile,re
import xml.etree.ElementTree as ET
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','work-dir','java-classpath']:p.add_argument('--'+n,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=pathlib.Path(a.work_dir).resolve();work.mkdir(parents=True,exist_ok=False);empty=work/'empty-path';empty.mkdir();cli=pathlib.Path(a.published).resolve()/'Ofdrw.Cli';assets=pathlib.Path(a.test_assets).resolve();ns={'o':'http://www.ofdspec.org/2016'};q='{'+ns['o']+'}';env={'DOTNET_ROOT':str(pathlib.Path(a.dotnet_root).resolve()),'PATH':str(empty),'LANG':'C.UTF-8','DOTNET_CLI_TELEMETRY_OPTOUT':'1'}
report={'platform':platform.platform(),'windowsTested':False,'macosTested':False,'guiSelectionTested':False,'checks':[],'scope':'direct original host RGB8 color/line width/alpha/visibility patches, inherited Gray16/palette/Relative pens; no paint toggle/reset/content/annotation/signature parity; not redaction'}
def run(args,expected=0,native=True):
 cmd=[str(cli),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=work,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr.strip(),'passed':r.returncode==expected});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.returncode,r.stdout,r.stderr);return r
def parts(path):
 with zipfile.ZipFile(path)as z:return{n:z.read(n)for n in z.namelist()}
def plan(ops,name,source='source.ofd',expected=0):
 (work/(name+'.json')).write_text(json.dumps({'modificationDate':'2026-10-28','metadata':{'title':'Actual object appearance'},'operations':ops},indent=2)+'\n');return run(['edit-ofd',name+'.json',name+'.ofd',source],expected)
def logical(page):
 maps={}
 for name,font in page['/Resources']['/Font'].items():
  d={}
  for block in re.findall(rb'beginbfchar(.*?)endbfchar',font.get_object()['/ToUnicode'].get_object().get_data(),re.S):
   for code,value in re.findall(rb'<([0-9A-Fa-f]+)>\s*<([0-9A-Fa-f]+)>',block):d[int(code,16)]=bytes.fromhex(value.decode()).decode('utf-16-be')
  maps[name]=d
 text=[];font=None;mode=0
 for v,op in page.get_contents().operations:
  if op==b'Tf':font=v[0]
  elif op==b'Tr':mode=int(v[0])
  elif op==b'TJ':
   assert mode==3;text.append(''.join(maps[font][c]for item in v[0]if not isinstance(item,(int,float))for c in(bytes(item)if isinstance(item,bytes)else item.original_bytes)))
 return''.join(text)
try:
 (work/'source.ofd').write_bytes((assets/'appearance-source.ofd').read_bytes());data=parts(work/'source.ofd');hashes={n:hashlib.sha256(b).hexdigest()for n,b in data.items()};ins=json.loads(run(['inspect-objects','source.ofd',1]).stdout);path=next(v['Id']for v in ins['Objects']if v['Kind']=='PathObject'and v['Boundary']['X']==10);text=next(v['Id']for v in ins['Objects']if v['Kind']=='TextObject');image=next(v['Id']for v in ins['Objects']if v['Kind']=='ImageObject')
 base=[{'action':'set-appearance','page':1,'object':path,'fill':[20,160,80,128],'stroke':[20,40,200,191],'lineWidth':2,'alpha':171},{'action':'set-appearance','page':1,'object':text,'fill':[180,40,20,191],'alpha':223},{'action':'set-appearance','page':1,'object':image,'alpha':128}];ops=base+[{'action':'duplicate','page':1,'before':2},{'action':'set-appearance','page':2,'object':path,'fill':[200,100,10],'alpha':255,'visible':False},{'action':'set-appearance','page':2,'object':path,'visible':True},{'action':'rotate','page':2,'degrees':90}];plan(ops,'edited');run(['inspect','edited.ofd']);run(['convert-pdf','edited.ofd','edited.pdf']);run(['render','edited.ofd',1,800,640,'edited-native.png'])
 output=parts(work/'edited.ofd');doc=ET.fromstring(output['Doc_0/Document.xml']);assert len(doc.findall('o:Pages/o:Page',ns))==2;resources=[e for n,b in output.items()if n.startswith('Doc_0/Resources/')for e in ET.fromstring(b).iter()if'ID'in e.attrib];rgb=[e for e in resources if e.tag==q+'ColorSpace'and e.attrib['Type']=='RGB'and e.find('o:Palette',ns)is None];assert len(rgb)==1 and rgb[0].attrib['BitsPerComponent']=='8';rgbid=rgb[0].attrib['ID'];assert len([e for e in resources if e.tag==q+'DrawParam'])==2 and any(e.get('Relative')for e in resources if e.tag==q+'DrawParam');assert{hashlib.sha256(b).hexdigest()for n,b in data.items()if not n.endswith('.xml')}=={hashlib.sha256(b).hexdigest()for n,b in output.items()if n.startswith('Doc_0/Res/')}
 page=ET.fromstring(output['Doc_0/Pages/Page_0/Content.xml']);target=next(e for e in page.iter(q+'PathObject')if e.attrib['Boundary']=='10 30 30 20');color=target.find('o:FillColor',ns);assert color.attrib=={'Value':'20 160 80','ColorSpace':rgbid,'Alpha':'128'};assert target.attrib['LineWidth']=='2'and target.attrib['Alpha']=='171'and target.attrib['Stroke']=='true'and target.attrib['Fill']=='true';second=ET.fromstring(output['Doc_0/Pages/Page_1/Content.xml']);target2=next(e for e in second.iter(q+'PathObject')if e.get('Alpha')=='255');assert target2.attrib['Visible']=='true'and target2.find('o:FillColor',ns).attrib['Value']=='200 100 10';assert second.find('o:Area/o:PhysicalBox',ns).text=='0 0 80 100'
 ids=[int(e.attrib['ID'])for n,b in output.items()if n.endswith('.xml')for e in ET.fromstring(b).iter()if'ID'in e.attrib];assert len(ids)==len(set(ids))and max(ids)==int(doc.find('o:CommonData/o:MaxUnitID',ns).text);pdf=PdfReader(work/'edited.pdf',strict=True);assert len(pdf.pages)==2 and all(logical(pg)=='OFDRW.NET中文测试'for pg in pdf.pages)and all('中文测试'in pg.extract_text()for pg in pdf.pages)
 images={'native':Image.open(work/'edited-native.png').convert('RGB')}
 for tool in ['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-f',1,'-l',1,'-singlefile','-png','-scale-to-x',800,'-scale-to-y',640,'edited.pdf',tool],native=False);images[tool]=Image.open(work/(tool+'.png')).convert('RGB')
 def composite(rgb,alpha):return tuple((v*alpha+255*(255-alpha)+127)//255 for v in rgb)
 regions=[('fill',(15,35,35,45),composite((20,160,80),(128*171+127)//255)),('stroke',(15,31.25,35,31.75),composite((20,40,200),(191*171+127)//255)),('inheritedGray',(60,35,80,45),composite((117,117,117),181)),('imageRed',(62,62,68,68),(255,127,127)),('imageGreen',(72,62,78,68),(127,255,127))];result=[]
 for name,(x0,y0,x1,y1),expected in regions:
  maximum={n:0 for n in images};count=0
  for y in range(round(y0*8),round(y1*8)):
   for x in range(round(x0*8),round(x1*8)):
    for n,img in images.items():maximum[n]=max(maximum[n],max(abs(v-e)for v,e in zip(img.getpixel((x,y)),expected)))
    count+=1
  assert count>100 and maximum['native']==0 and max(maximum.values())<=1,(name,expected,maximum);result.append({'region':name,'pixels':count,'expectedRGB':expected,'maxChannelError':maximum})
 report['analyticPixels']=result
 # The copied page has a different fill and a real quarter-turn, so validate its
 # actual second-page pixels too, not only page count and rotated XML bounds.
 run(['render','edited.ofd',2,640,800,'edited-2-native.png']);rotated={'native':Image.open(work/'edited-2-native.png').convert('RGB')}
 for tool in ['pdftocairo','pdftoppm']:
  run(['/usr/bin/'+tool,'-f',2,'-l',2,'-singlefile','-png','-scale-to-x',640,'-scale-to-y',800,'edited.pdf',tool+'-2'],native=False);rotated[tool]=Image.open(work/(tool+'-2.png')).convert('RGB')
 maximum={n:0 for n in rotated};count=0
 for y in range(15*8,35*8):
  for x in range(35*8,45*8):
   for n,img in rotated.items():maximum[n]=max(maximum[n],max(abs(v-e)for v,e in zip(img.getpixel((x,y)),(200,100,10))))
   count+=1
 assert count==12800 and max(maximum.values())==0,maximum
 report['rotatedCopiedPagePixels']={'pixels':count,'expectedRGB':[200,100,10],'maxChannelError':maximum}
 plan([{'action':'set-appearance','page':1,'object':image,'visible':False}],'hidden');run(['convert-pdf','hidden.ofd','hidden.pdf']);hidden=parts(work/'hidden.ofd');assert any(n.endswith('.png')for n in hidden);assert'中文测试'in PdfReader(work/'hidden.pdf',strict=True).pages[0].extract_text()
 plan([{'action':'set-appearance','page':1,'object':path,'alpha':0,'visible':False},{'action':'set-appearance','page':1,'object':path,'visible':True}],'zero');zero=ET.fromstring(parts(work/'zero.ofd')['Doc_0/Pages/Page_0/Content.xml']);assert any(e.get('Alpha')=='0'and e.get('Visible')=='true'for e in zero.iter(q+'PathObject'))
 for fields in [{},{'fill':[1,2]},{'fill':[256,0,0]},{'fill':[1,2,3,4,5]},{'fill':None},{'alpha':-1},{'alpha':256},{'alpha':None},{'visible':None},{'lineWidth':0},{'lineWidth':1001},{'reset':True},{'fill':[1,2,3],'stroke':None}]:
  plan([{'action':'set-appearance','page':1,'object':path,**fields}],'bad',expected=1);assert not(work/'bad.ofd').exists()
 for target,fields in [(image,{'fill':[1,2,3]}),(image,{'lineWidth':1}),(text,{'stroke':[1,2,3]}),(4294967295,{'visible':False})]:
  plan([{'action':'set-appearance','page':1,'object':target,**fields}],'bad',expected=1);assert not(work/'bad.ofd').exists()
 plan([{'action':'overlay','page':1,'source':1,'sourcePage':1},base[0]],'bad',expected=1);assert not(work/'bad.ofd').exists();(work/'protected.ofd').write_bytes(b'protected');plan(base,'protected',expected=1);assert(work/'protected.ofd').read_bytes()==b'protected';assert hashes=={n:hashlib.sha256(b).hexdigest()for n,b in parts(work/'source.ofd').items()}
 cp=pathlib.Path(a.java_classpath).read_text().strip();r=run(['java','-Duser.home='+str(work/'java-home'),'-Djava.awt.headless=true','-cp',cp,'ReferenceRead',work/'source.ofd',work/'edited.ofd'],native=False);rows=[s.split('\t')for s in r.stdout.splitlines()if s.startswith('OK\t')];assert[int(s[2])for s in rows]==[1,2]and'中文测试'in base64.b64decode(rows[1][3]).decode();report['javaReference']={'stdout':r.stdout,'scope':'pinned original Java reader/font/ImageIO, not full Java rendering'};report['sourceHashesUnchanged']=True;report['explicitOneRgbResource']=True;report['paintFlagsAndRelativeDrawParamsPreserved']=True;report['passed']=True
except Exception as e:report['passed']=False;report['failure']=repr(e);raise
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({'passed':report.get('passed'),'checks':len(report['checks']),'report':str(work/'acceptance.json')}))
