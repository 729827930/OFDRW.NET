#!/usr/bin/env python3
"""Actual unsigned TTC/OTC face selection -> standalone font -> CJK OFD/PDF/edit/merge."""
import argparse,pathlib,subprocess,json,os,copy,struct,zipfile,xml.etree.ElementTree as E,hashlib,io
from fontTools.ttLib import TTFont,TTCollection
from fontTools.pens.boundsPen import BoundsPen
from PIL import Image
from pypdf import PdfReader
p=argparse.ArgumentParser()
for n in['published','dotnet-root','test-assets','collections','work-dir']:p.add_argument('--'+n,type=pathlib.Path,required=True)
a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False);clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();pub=a.published.resolve()/'Ofdrw.Cli';assets=a.collections.resolve();env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'};q='{http://www.ofdspec.org/2016}';r={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'platformOnly':'Debian13linux-x64','windowsTested':False,'macosTested':False,'guiTested':False,'environment':env}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(pub),*map(str,args)];v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180);r['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr});assert v.returncode==expected and'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
save=lambda n,d:(w/(n+'.json')).write_text(json.dumps(d,ensure_ascii=True,indent=2)+'\n')
def pages(name):
 with zipfile.ZipFile(w/(name+'.ofd'))as z:
  assert z.testzip()is None;d=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+e.attrib['BaseLoc']))for e in d.findall(q+'Pages/'+q+'Page')]
def text(ps):return[''.join(c.text or''for c in pg.findall('.//'+q+'TextCode'))for pg in ps]
def checksum(data):
 data+=b'\0'*((-len(data))%4);return sum(struct.unpack('>'+str(len(data)//4)+'I',data))&0xffffffff
fonts={};r['independentFaces']=[]
try:
  # No command prints public usage containing both new supported entry points.
 help=run([],2);assert 'font-extract-face'in help.stderr and 'font-collection-info'in help.stderr
 for filename in['synthetic-v1.ttc','synthetic-v2-zero-dsig.ttc','cjk-cff-v1.otc','mixed-v1.otc']:
  src=assets/filename;collection=TTCollection(src);info=json.loads(run(['font-collection-info',src]).stdout);assert info['Count']==len(collection.fonts)==2;assert info['Version']==(0x20000 if'v2'in filename else 0x10000)
  for index,original in enumerate(collection.fonts):
   tag=filename.replace('.ttc','').replace('.otc','')+'-'+str(index);out=w/(tag+('.otf'if original.sfntVersion=='OTTO'else'.ttf'));run(['font-extract-face',src,out,index]);actual=TTFont(out,checkChecksums=2);fonts[tag]=out
   assert checksum(out.read_bytes())==0xb1b0afba;assert set(original.reader.tables)==set(actual.reader.tables);assert info['faces'][index]['postScriptName']==actual['name'].getDebugName(6)
   for name in original.reader.tables:
    x=original.reader[name];y=actual.reader[name]
    if name=='head':x=x[:8]+b'\0'*4+x[12:];y=y[:8]+b'\0'*4+y[12:]
    assert x==y,(filename,index,name);assert checksum(y)==actual.reader.tables[name].checkSum
   assert original.getBestCmap()==actual.getBestCmap()and original['hmtx'].metrics==actual['hmtx'].metrics
   glyph=actual.getBestCmap()[0x4e2d];aPen=BoundsPen(actual.getGlyphSet());actual.getGlyphSet()[glyph].draw(aPen);oPen=BoundsPen(original.getGlyphSet());original.getGlyphSet()[glyph].draw(oPen);assert aPen.bounds==oPen.bounds
   r['independentFaces'].append({'collection':filename,'index':index,'postScriptName':actual['name'].getDebugName(6),'CJKadvance':actual['hmtx'][glyph][0],'CJKbounds':aPen.bounds,'allTablePayloadsExactExceptHeadAdjustment':True,'tableAndWholeChecksumsValid':True})
 # Synthetic collection faces have genuinely distinct metrics and outline geometry.
 r['syntheticInteriorSamples']=[]
 for i in[0,1]:
  font=fonts['synthetic-v1-'+str(i)];tt=TTFont(font);data={'rows':[[{'text':'中A'}]],'columnWeights':[1],'style':{'font':1,'size':10},'page':{'width':100,'height':50,'left':5,'right':5,'top':5,'bottom':5},'padding':1,'repeatHeader':False,'info':{'docId':'owned-ttc-face-'+str(i),'creator':'OFDRW.NET automatic flow'}};save('synthetic-'+str(i),data);run(['layout-table',w/('synthetic-'+str(i)+'.json'),w/('synthetic-'+str(i)+'.ofd'),font]);run(['convert-pdf',w/('synthetic-'+str(i)+'.ofd'),w/('synthetic-'+str(i)+'.pdf')]);run(['render',w/('synthetic-'+str(i)+'.ofd'),1,300,150,w/('synthetic-'+str(i)+'.png')]);pg=pages('synthetic-'+str(i))[0];o=pg.find('.//'+q+'TextObject');code=o.find(q+'TextCode');expected=tt['hmtx'][tt.getBestCmap()[0x4e2d]][0]*10/tt['head'].unitsPerEm;assert abs(float(code.attrib['DeltaX'])-expected)<1e-9;assert ''.join(PdfReader(w/('synthetic-'+str(i)+'.pdf')).pages[0].extract_text().split())=='中A'
  x,y,ww,hh=map(float,o.attrib['Boundary'].split());px=int((x+float(code.attrib['X'])+2.5)*3);py=int((y+float(code.attrib['Y'])-6)*3);color=Image.open(w/('synthetic-'+str(i)+'.png')).convert('RGB').getpixel((px,py));assert color==((0,0,0)if i==0 else(255,255,255));r['syntheticInteriorSamples'].append({'index':i,'advance':expected,'native':color})
 # Real licensed CJK face from collection drives existing paginated layout and document operations.
 base=root/'samples/documents/row-span-table';data=json.loads((base/'input.json').read_text());data['info']['docId']='owned-collection-cjk-form';save('input',data);narrow=json.loads((base/'narrow-input.json').read_text());narrow['info']['docId']='owned-collection-cjk-form';save('narrow-input',narrow);font=fonts['cjk-cff-v1-1'];imageargs=['--image',base/'logo.png','--image',base/'gray.jpg']
 for name,inp in[('source','input'),('narrow','narrow-input')]:
  run(['layout-table',w/(inp+'.json'),w/(name+'.ofd'),font,font,*imageargs]);run(['inspect',w/(name+'.ofd')]);run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')]);ps=pages(name);pdf=PdfReader(w/(name+'.pdf'));assert len(ps)==len(pdf.pages)==(4 if name=='source'else 8);assert[''.join((p.extract_text()or'').split())for p in pdf.pages]==[''.join(t.split())for t in text(ps)];r[name+'Pages']=len(ps)
  with zipfile.ZipFile(w/(name+'.ofd'))as z:
   fs=[z.read(n)for n in z.namelist()if n.endswith('.otf')];assert len(fs)==2 and all(f==font.read_bytes()for f in fs)
 run(['render',w/'source.ofd',1,240,260,w/'source.png']);assert Image.open(w/'source.png').convert('RGB').tobytes()==Image.open(base/'preview.png').convert('RGB').tobytes();r['originalCJKOutlineLayoutNativeExact']=True
 edit=json.loads((base/'edit.json').read_text());save('edit',edit);run(['edit-ofd',w/'edit.json',w/'edited.ofd',w/'source.ofd']);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);run(['render',w/'edited.ofd',2,260,240,w/'rotated.png']);assert Image.open(w/'source.png').transpose(Image.Transpose.ROTATE_270).convert('RGB').tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes();r['editedPages']=len(pages('edited'));assert r['editedPages']==5
 replacement=json.loads((base/'replace.json').read_text());save('replace',replacement);run(['edit-ofd',w/'replace.json',w/'replaced.ofd',w/'source.ofd']);run(['convert-pdf',w/'replaced.ofd',w/'replaced.pdf']);assert text(pages('replaced'))[0]==text(pages('source'))[0].replace('号1','号9',1)
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'narrow.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);run(['render',w/'merged.ofd',1,240,260,w/'merged.png']);assert text(pages('merged'))==text(pages('source'))+text(pages('narrow'));assert Image.open(w/'source.png').convert('RGB').tobytes()==Image.open(w/'merged.png').convert('RGB').tobytes();r['mergedPages']=len(pages('merged'));assert r['mergedPages']==12
 for tool in['pdftocairo','pdftoppm']:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','260',w/'source.pdf',w/tool],external=True)
 r['imageInteriors']={}
 for n in['source','pdftocairo','pdftoppm']:
  im=Image.open(w/(n+'.png')).convert('RGB');colors=[]
  for o in pages('source')[0].findall('.//'+q+'ImageObject'):
   x,y,ww,hh=map(float,o.attrib['Boundary'].split());colors.append(im.getpixel((int((x+ww*.25)*2),int((y+hh*.25)*2))))
  r['imageInteriors'][n]=colors
 assert r['imageInteriors']['source']==r['imageInteriors']['pdftocairo']==r['imageInteriors']['pdftoppm']
 protected=w/'protected.otf';protected.write_bytes(b'owned-sentinel');run(['font-extract-face',assets/'cjk-cff-v1.otc',protected,0],1);assert protected.read_bytes()==b'owned-sentinel'
 for index in['-1','2','1.5','true','2147483648','']:
  out=w/('bad-index-'+str(len(r['checks']))+'.otf');run(['font-extract-face',assets/'cjk-cff-v1.otc',out,index],1);assert not out.exists()
 corrupt=bytearray((assets/'cjk-cff-v1.otc').read_bytes());corrupt[TTCollection(assets/'cjk-cff-v1.otc').fonts[0].reader.tables['CFF '].offset+10]^=1;(w/'corrupt.otc').write_bytes(corrupt);run(['font-collection-info',w/'corrupt.otc'],1);run(['font-extract-face',w/'corrupt.otc',w/'corrupt.otf',0],1);assert not(w/'corrupt.otf').exists()
 raw=run(['layout-table',w/'input.json',w/'raw-collection.ofd',assets/'cjk-cff-v1.otc',font,*imageargs],1);assert'TTC'in raw.stderr and not(w/'raw-collection.ofd').exists()
 bad=copy.deepcopy(data);bad['rows'][1][1]['content'][0]['spans'][0]['text']='\ud800';save('bad-unicode',bad);run(['layout-table',w/'bad-unicode.json',w/'bad-unicode.ofd',font,font,*imageargs],1);assert not(w/'bad-unicode.ofd').exists()
 # Actual embedded collection bytes must not silently become the first face, even under .otf filename.
 with zipfile.ZipFile(w/'source.ofd')as old,zipfile.ZipFile(w/'raw-embedded.ofd','w')as out:
  for entry in old.infolist():out.writestr(entry,(assets/'cjk-cff-v1.otc').read_bytes()if entry.filename.endswith('.otf')else old.read(entry.filename))
 for command,target in[(['convert-pdf',w/'raw-embedded.ofd',w/'raw-embedded.pdf'],w/'raw-embedded.pdf'),(['render',w/'raw-embedded.ofd',1,240,260,w/'raw-embedded.png'],w/'raw-embedded.png')]:
  v=run(command,1);assert'TTC'in v.stderr and not target.exists()
 r['functionalPassed']=True;r['scope']='Explicit selected unsigned static TTC/OTC -> canonical standalone SFNT; real CJK OFD/native/PDF/editmerge. RawembeddedTTC automatic selection remainsUnsupported. OriginalJavaCFFcollectionink limitation retained; no backend fullvisual/Windows/macOS/GUI/PDFUA claim.'
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
