#!/usr/bin/env python3
"""Real localized Unicode family selectors, source records, CJK PDF/native/edit and failures."""
import argparse,pathlib,json,subprocess,os,zipfile,struct,io,shutil,xml.etree.ElementTree as E
from fontTools.ttLib import TTCollection
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','test-assets','baseline','collections','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args()
for k,v in vars(a).items():setattr(a,k,v.resolve())
w=a.work_dir;w.mkdir(parents=True,exist_ok=False);(w/'clean').mkdir();(w/'empty-path').mkdir();exe=a.published/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';env={'PATH':str(w/'empty-path'),'DOTNET_ROOT':str(a.dotnet_root),'DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','LANG':'C.UTF-8'};r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False,'guiTested':False,'checks':[],'environment':env}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(exe),*map(str,args)];v=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def rewrite(src,target,data=None,names=None,family=None):
 with zipfile.ZipFile(src)as old,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
  for e in old.infolist():
   b=old.read(e.filename)
   if data is not None and e.filename in ['shared-cjk.otc','shared-localized.otc']:continue
   if e.filename.endswith('.xml'):
    xml=E.fromstring(b)
    for i,f in enumerate(xml.findall('.//'+q+'Font')):
     if names:f.set('FontName',names[i%len(names)])
     if family is not None:f.set('FamilyName',family)
     if data is not None:f.find(q+'FontFile').text='/shared-localized.otc'
    b=E.tostring(xml,encoding='utf-8',xml_declaration=True)
   out.writestr(e,b)
  if data is not None:e=zipfile.ZipInfo('shared-localized.otc',(1980,1,1,0,0,0));e.compress_type=zipfile.ZIP_DEFLATED;out.writestr(e,data)
def records(raw):
 fmt,count,storage=struct.unpack_from('>3H',raw);tags=[];result=[]
 if fmt==1:
  n=struct.unpack_from('>H',raw,6+12*count)[0]
  for i in range(n):length,off=struct.unpack_from('>2H',raw,8+12*count+4*i);tags.append(raw[storage+off:storage+off+length].decode('utf-16-be'))
 for i in range(count):
  platform,encoding,lang,nid,length,off=struct.unpack_from('>6H',raw,6+12*i)
  if nid not in [1,6]or not(platform==0 and encoding<=6 or platform==3 and encoding in [0,1,10]):continue
  result.append({'PlatformId':platform,'EncodingId':encoding,'LanguageId':lang,'NameId':nid,'Text':raw[storage+off:storage+off+length].decode('utf-16-be'),'LanguageTag':tags[lang-0x8000]if lang>=0x8000 else None})
 return sorted(result,key=lambda x:(x['NameId'],x['PlatformId'],x['EncodingId'],x['LanguageId'],x['Text']))
def info(path):return json.loads(run(['inspect-font-aliases',path]).stdout)
def png(path):return Image.open(path).convert('RGB').tobytes()
def texts(ofd):
 with zipfile.ZipFile(ofd)as z:
  d=E.fromstring(z.read('Doc_0/Document.xml'));return[''.join(c.text or''for c in E.fromstring(z.read('Doc_0/'+pg.attrib['BaseLoc'])).findall('.//'+q+'TextCode'))for pg in d.findall(q+'Pages/'+q+'Page')]
def pdf(name,count):
 run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);p=PdfReader(w/(name+'.pdf'));assert len(p.pages)==count;assert[''.join((pg.extract_text()or'').split())for pg in p.pages]==[''.join(t.split())for t in texts(w/(name+'.ofd'))]
 notices=[str(value)for key,value in p.metadata.items()if key.startswith('/OfdFontNotice')];assert len(notices)==2 and all('SIL OPEN FONT LICENSE Version 1.1'in n and'Adobe'in n for n in notices);return p
try:
 plans=pathlib.Path(__file__).resolve().parent.parent/'samples/documents/embedded-collection'
 for plan in ['edit.json','replace.json']:shutil.copyfile(plans/plan,w/plan)
 r['independentRecords']=[]
 for fmt,names in [(0,['迁移验证简体1','遷移驗證繁體0']),(1,['语言标签简体1','語言標籤繁體0'])]:
  data=(a.collections/f'localized-cjk-format{fmt}.otc').read_bytes();rewrite(a.baseline/'source.ofd',w/f'format{fmt}.ofd',data,names);actual=info(w/f'format{fmt}.ofd');assert[f['FaceIndex']for f in actual['fonts']]==[1,0]
  independent=TTCollection(io.BytesIO(data));expected={i:records(f.reader['name'])for i,f in enumerate(independent.fonts)}
  for font in actual['fonts']:assert sorted(font['collectionAliases'],key=lambda x:(x['NameId'],x['PlatformId'],x['EncodingId'],x['LanguageId'],x['Text']))==expected[font['FaceIndex']]
  assert actual['nameUsage']['Records']>0 and actual['nameUsage']['Work']>0;r['independentRecords'].append({'format':fmt,'faces':expected,'selected':[1,0]});run(['convert-pdf',w/f'format{fmt}.ofd',w/f'format{fmt}.pdf']);run(['render',w/f'format{fmt}.ofd',1,240,260,w/f'format{fmt}.png']);assert png(w/f'format{fmt}.png')==png(a.baseline/'source.png')
 data=(a.collections/'localized-cjk-format1.otc').read_bytes()
 for name,count in [('source',4),('narrow',8)]:rewrite(a.baseline/(name+'.ofd'),w/(name+'.ofd'),data,['迁移验证简体1','语言标签简体0']);pdf(name,count)
 selected=info(w/'source.ofd');assert[f['FaceIndex']for f in selected['fonts']]==[1,0];r['sourceAliasInfo']=selected;run(['render',w/'source.ofd',1,240,260,w/'source.png']);assert png(w/'source.png')==png(a.baseline/'source.png')
 run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);pdf('edited',5);run(['render',w/'edited.ofd',2,260,240,w/'rotated.png']);assert Image.open(w/'source.png').transpose(Image.Transpose.ROTATE_270).convert('RGB').tobytes()==png(w/'rotated.png')
 run(['edit-ofd',w/'replace.json',w/'replaced.ofd',w/'source.ofd']);pdf('replaced',4);assert texts(w/'replaced.ofd')[0]==texts(w/'source.ofd')[0].replace('号1','号9',1)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);pdf('merged',12);run(['render',w/'merged.ofd',1,240,260,w/'merged.png']);assert png(w/'merged.png')==png(w/'source.png');assert[f['FaceIndex']for f in info(w/'merged.ofd')['fonts']]==[1,0,1,0]
 for label,probes,family,expected in [('supplementary',['补充平面𠀀1','补充平面𠀀0'],None,[1,0]),('family',['missing'],'遷移驗證繁體1',[1,1]),('same-face',['迁移验证简体0','語言標籤繁體0'],None,[0,0])]:
  rewrite(w/'source.ofd',w/(label+'.ofd'),names=probes,family=family);assert[f['FaceIndex']for f in info(w/(label+'.ofd'))['fonts']]==expected
 for label,probes in [('ambiguous',['跨面重复别名']),('fuzzy',['迁移验证简体']),('un-normalized',['迁移验证简体１']),('unknown-after-cache',['迁移验证简体1','missing'])]:
  rewrite(w/'source.ofd',w/(label+'.ofd'),names=probes,family='no-family')
  for command,suffix in [('convert-pdf','pdf'),('render','png')]:
   out=w/(label+'.'+suffix);args=[command,w/(label+'.ofd'),out]if suffix=='pdf'else[command,w/(label+'.ofd'),1,240,260,out];run(args,1);assert not out.exists()
 illegal=(a.collections/'nonstandard-postscript-cjk-format0.otc').read_bytes();rewrite(w/'source.ofd',w/'illegal-ps.ofd',illegal,['迁移验证简体0']);v=run(['convert-pdf',w/'illegal-ps.ofd',w/'illegal-ps.pdf'],1);assert'PostScript'in v.stderr and not(w/'illegal-ps.pdf').exists()
 protected=w/'protected.pdf';protected.write_bytes(b'owned-sentinel');run(['convert-pdf',w/'source.ofd',protected],1);assert protected.read_bytes()==b'owned-sentinel'
 for tool in ['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','260',w/'source.pdf',w/tool],external=True)
 with zipfile.ZipFile(w/'source.ofd')as z:d=E.fromstring(z.read('Doc_0/Document.xml'));pg=d.find(q+'Pages/'+q+'Page');page=E.fromstring(z.read('Doc_0/'+pg.attrib['BaseLoc']))
 colors={}
 for label in ['source','pdftocairo','pdftoppm']:
  im=Image.open(w/(label+'.png')).convert('RGB');colors[label]=[]
  for img in page.findall('.//'+q+'ImageObject'):
   x,y,ww,hh=map(float,img.attrib['Boundary'].split());colors[label].append(im.getpixel((int((x+ww*.25)*2),int((y+hh*.25)*2))))
 assert colors['source']==colors['pdftocairo']==colors['pdftoppm'];r.update(functionalPassed=True,sourceNarrowEditedMergedPages=[4,8,5,12],nativeOriginalRotateMergeStrictZero=True,imageInteriors=colors,PDFCopyrightAndOFLNoticesRetained=True,scope='Supported Unicode name1/name6 records only; strict unique exact alias selection. No fuzzy/normalization/legacy codepage/system discovery or complete font parity. Name work is a separate bounded category, not relabeled old font work.')
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
