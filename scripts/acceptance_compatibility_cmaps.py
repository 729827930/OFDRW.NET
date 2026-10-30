#!/usr/bin/env python3
"""Licensed real CJK format6/13 -> layout, embedded collections, native/PDF/edit/merge.
Independent format4/12 controls preserve the same explicit glyph map and outlines.
"""
from pathlib import Path
import argparse, json, subprocess, os, hashlib, struct, zipfile, copy, posixpath, io
import xml.etree.ElementTree as E
from fontTools.ttLib import TTFont, TTCollection, newTable
from fontTools.ttLib.tables._c_m_a_p import CmapSubtable
from fontTools.pens.boundsPen import BoundsPen
from pypdf import PdfReader
from PIL import Image

ap=argparse.ArgumentParser()
for name in ['published','dotnet-root','work-dir']:ap.add_argument('--'+name,type=Path,required=True)
a=ap.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.resolve();w.mkdir(parents=True,exist_ok=False)
clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir();pub=a.published.resolve()/'Ofdrw.Cli'
env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home'}
q='{http://www.ofdspec.org/2016}';report={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'environment':env,'platform':'Debian13linux-x64','windowsTested':False,'macosTested':False,'guiTested':False}
def run(args,expected=0,external=False):
 cmd=list(map(str,args))if external else[str(pub),*map(str,args)]
 v=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180)
 report['checks'].append({'command':cmd,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr})
 assert v.returncode==expected and 'Unhandled exception'not in v.stderr,(cmd,v.stdout,v.stderr)
 if expected:assert not v.stdout
 return v
def save(name,data):
 p=w/(name+'.json');p.write_text(json.dumps(data,ensure_ascii=True,indent=2)+'\n');return p
def rgb(p):
 im=Image.open(p).convert('RGB');return im.size,im.tobytes()
def source_pages(p):
 with zipfile.ZipFile(p)as z:
  assert z.testzip()is None;doc=E.fromstring(z.read('Doc_0/Document.xml'))
  return [E.fromstring(z.read('Doc_0/'+n.attrib['BaseLoc']))for n in doc.findall(q+'Pages/'+q+'Page')]
def pdf_text(p):return [''.join((v.extract_text()or'').split())for v in PdfReader(p).pages]
def checksum(data):
 data+=b'\0'*((-len(data))%4);return sum(struct.unpack('>'+str(len(data)//4)+'I',data))&0xffffffff
def make_font(source,path,fmt,mapping,family):
 f=TTFont(source,recalcTimestamp=False);f['cmap']=newTable('cmap');f['cmap'].tableVersion=0
 t=CmapSubtable.newSubtable(fmt);t.platformID=0;t.platEncID=6 if fmt==13 else 4 if fmt==12 else 3;t.language=0;t.cmap=mapping;f['cmap'].tables=[t]
 f['name'].names=[n for n in f['name'].names if n.nameID not in[1,2,3,4,6]]
 for id,text in [(1,family),(2,'Regular'),(3,family+'-Regular'),(4,family+' Regular'),(6,family+'-Regular')]:f['name'].setName(text,id,3,1,0x409)
 if 'CFF 'in f:
  c=f['CFF '].cff;c.fontNames=[family+'-Regular'];c.topDictIndex[0].FamilyName=family;c.topDictIndex[0].FullName=family+' Regular'
 f.save(path);f.close();actual=TTFont(path,checkChecksums=2,recalcTimestamp=False)
 assert actual.getBestCmap()==mapping and actual['cmap'].tables[0].format==fmt and checksum(path.read_bytes())==0xb1b0afba
 return actual
def embedded_collection(source,target,collection,families):
 with zipfile.ZipFile(source)as z:
  payload={n:z.read(n)for n in z.namelist()};font_count=0;dest=None
  for name,data in list(payload.items()):
   if not name.endswith('.xml'):continue
   tree=E.fromstring(data);fonts=tree.findall('.//'+q+'Font')
   if not fonts:continue
   base=posixpath.normpath(posixpath.join(posixpath.dirname(name),tree.attrib.get('BaseLoc','')))
   for font in fonts:
    file=font.find(q+'FontFile');assert file is not None
    payload.pop(posixpath.normpath(posixpath.join(base,file.text)),None)
    family=families[int(font.attrib['ID'])-1];font.set('FontName',family+'-Regular');font.set('FamilyName',family);file.text='CompatibilityFaces.otc';font_count+=1
   dest=base+'/CompatibilityFaces.otc';payload[name]=E.tostring(tree,encoding='utf-8',xml_declaration=True)
  assert font_count==2 and dest is not None;payload[dest]=collection.read_bytes()
  with zipfile.ZipFile(target,'x',compression=zipfile.ZIP_DEFLATED)as out:
   for name,data in payload.items():
    entry=zipfile.ZipInfo(name,(1980,1,1,0,0,0));entry.compress_type=zipfile.ZIP_DEFLATED;out.writestr(entry,data)
def replace_fonts(source,target,replacements):
 with zipfile.ZipFile(source)as old,zipfile.ZipFile(target,'x')as out:
  for e in old.infolist():out.writestr(e,replacements.get(e.filename,old.read(e.filename)))
try:
 original=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';base=TTFont(original,recalcTimestamp=False)
 han={ord(c):base.getBestCmap()[ord(c)]for c in '中文测试'};many=dict(han);many.update({0x20000:han[ord('中')],0x20001:han[ord('中')]})
 fonts={};report['independentFontTools']=[]
 for label,fmt,mapping,family in [('six',6,han,'OfdrwCmapSixCJK'),('four-control',4,han,'OfdrwCmapSixCJK'),('thirteen',13,many,'OfdrwCmapThirteenCJK'),('twelve-control',12,many,'OfdrwCmapThirteenCJK')]:
  path=w/(label+'.otf');actual=make_font(original,path,fmt,mapping,family);fonts[label]=path
  for cp,glyph in mapping.items():
   original_glyph=base.getBestCmap()[cp]if cp in base.getBestCmap()else han[ord('中')]
   expected=BoundsPen(base.getGlyphSet());base.getGlyphSet()[original_glyph].draw(expected)
   found=BoundsPen(actual.getGlyphSet());actual.getGlyphSet()[glyph].draw(found)
   assert found.bounds==expected.bounds and actual['hmtx'][glyph]==base['hmtx'][original_glyph]
  report['independentFontTools'].append({'font':label,'format':fmt,'mappedScalars':len(mapping),'explicitGIDs':{str(cp):actual.getGlyphID(g)for cp,g in mapping.items()},'allMappingsMetricsAndRealCJKBoundsVerified':True,'wholeChecksumValid':True})
  actual.close()
 base.close()
 data={'rows':[[{'text':'中文'},{'text':'中文','style':{'font':2}}]]+[[{'text':'中文测试'},{'text':'中文测试𠀀𠀁','style':{'font':2}}]for i in range(11)],'columnWeights':[1,1],'style':{'font':1,'size':4},'page':{'width':100,'height':75,'left':5,'right':5,'top':5,'bottom':5},'padding':2,'repeatHeader':True,'info':{'docId':'owned-cmap-compatibility-cjk','creator':'OFDRW.NET controlled compatibility fonts'}}
 input=save('input',data)
 for label,args in [('source',[fonts['six'],fonts['thirteen']]),('control',[fonts['four-control'],fonts['twelve-control']])]:
  run(['layout-table',input,w/(label+'.ofd'),*args]);run(['inspect',w/(label+'.ofd')]);run(['convert-pdf',w/(label+'.ofd'),w/(label+'.pdf')]);run(['render',w/(label+'.ofd'),1,240,180,w/(label+'.png')])
 source=source_pages(w/'source.ofd');control=source_pages(w/'control.ofd');assert len(source)==len(control)>=2
 assert rgb(w/'source.png')==rgb(w/'control.png');texts=pdf_text(w/'source.pdf');assert texts==pdf_text(w/'control.pdf')
 assert len(texts)==len(source) and all(v.startswith('中文中文')for v in texts)
 assert ''.join(v[4:]for v in texts)=='中文测试中文测试𠀀𠀁'*11
 for page in PdfReader(w/'source.pdf').pages:
  objects=page['/Resources'].get('/XObject',{}).get_object()
  assert all(v.get_object().get('/Subtype')!='/Image'for v in objects.values())
 report.update(sourcePages=len(source),independentInputOrderedUnicodeExact=True,supplementaryDistinctUnicodeSharedGlyphPreserved=True,nativeControlStrictZero=True,vectorPDFNoPageImage=True)
 col=TTCollection();col.fonts=[TTFont(fonts[n],recalcTimestamp=False)for n in ['six','thirteen']];col.save(w/'faces.otc');col.close()
 embedded_collection(w/'source.ofd',w/'collection.ofd',w/'faces.otc',['OfdrwCmapSixCJK','OfdrwCmapThirteenCJK'])
 info=json.loads(run(['inspect-fonts',w/'collection.ofd']).stdout);assert [f['FaceIndex']for f in info['fonts']]==[0,1] and info['usage']['Sources']==1 and info['usage']['Faces']==2
 run(['convert-pdf',w/'collection.ofd',w/'collection.pdf']);run(['render',w/'collection.ofd',1,240,180,w/'collection.png']);assert rgb(w/'collection.png')==rgb(w/'source.png')and pdf_text(w/'collection.pdf')==texts
 report['sharedEmbeddedCollectionDistinctFacesPreserved']=True
 edit=save('edit',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]})
 run(['edit-ofd',edit,w/'edited.ofd',w/'collection.ofd']);run(['convert-pdf',w/'edited.ofd',w/'edited.pdf']);run(['render',w/'edited.ofd',2,180,240,w/'rotated.png'])
 assert Image.open(w/'source.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'rotated.png').convert('RGB').tobytes()
 assert len(PdfReader(w/'edited.pdf').pages)==len(source)+1
 run(['merge-ofd',w/'merged.ofd',w/'source.ofd',w/'edited.ofd']);run(['convert-pdf',w/'merged.ofd',w/'merged.pdf']);run(['render',w/'merged.ofd',1,240,180,w/'merged.png'])
 assert rgb(w/'merged.png')==rgb(w/'source.png') and pdf_text(w/'merged.pdf')==texts+pdf_text(w/'edited.pdf')
 report.update(editedPages=len(source)+1,mergedPages=2*len(source)+1,nativeRotateMergeStrictZero=True)
 report['independentPDFRendererControls']={}
 for tool in ['pdftocairo','pdftoppm']:
  for label in ['source','control']:run(['/usr/bin/'+tool,'-png','-singlefile','-scale-to-x','240','-scale-to-y','180',w/(label+'.pdf'),w/(tool+'-'+label)],external=True)
  assert rgb(w/(tool+'-source.png'))==rgb(w/(tool+'-control.png'))
  report['independentPDFRendererControls'][tool]={'all43200PixelsExactToSameMappingFormat4or12Control':True,'crossBackendNativeParityNotClaimed':True}
 # Corrupt selected mapped GID and group endpoint; repeat failure and protect existing destination.
 for label in ['six','thirteen']:
  font=TTFont(fonts[label],recalcTimestamp=False);offset=font.reader.tables['cmap'].offset;sub=offset+struct.unpack_from('>I',fonts[label].read_bytes(),offset+8)[0];bytes_=bytearray(fonts[label].read_bytes());glyphs=len(font.getGlyphOrder());font.close()
  struct.pack_into('>H'if label=='six'else'>I',bytes_,sub+(10 if label=='six'else 24),glyphs)
  corrupt=w/('bad-'+label+'.otf');corrupt.write_bytes(bytes_)
  for i in range(2):
   target=w/('bad-'+label+'-'+str(i)+'.ofd');run(['layout-table',input,target,corrupt,fonts['thirteen']],1);assert not target.exists()
  with zipfile.ZipFile(w/'source.ofd')as z:names=[n for n in z.namelist()if n.endswith('.otf')];assert len(names)==2
  bad=w/('bad-embedded-'+label+'.ofd');replace_fonts(w/'source.ofd',bad,{names[0 if label=='six'else 1]:bytes(bytes_)})
  sentinel=w/('protected-'+label+'.pdf');sentinel.write_bytes(b'owned-sentinel')
  run(['convert-pdf',bad,sentinel],1);assert sentinel.read_bytes()==b'owned-sentinel'
  target=w/('bad-'+label+'.png');run(['render',bad,1,240,180,target],1);assert not target.exists()
 missing=copy.deepcopy(data);missing['rows'][1][0]['text']='A';save('missing',missing);run(['layout-table',w/'missing.json',w/'missing.ofd',fonts['six'],fonts['thirteen']],1);assert not(w/'missing.ofd').exists()
 malformed=copy.deepcopy(data);malformed['rows'][1][0]['text']='\ud800';save('malformed',malformed);run(['layout-table',w/'malformed.json',w/'malformed.ofd',fonts['six'],fonts['thirteen']],1);assert not(w/'malformed.ofd').exists()
 report.update(functionalPassed=True,scope='Selected Unicode cmap6 explicit BMP arrays and cmap13 constant groups; existing cmap4/12 priority; real renamed OFL CJK outlines, two faces, shared glyph distinct Unicode, native/PDF/editmerge and explicit CLI refusal. Same-renderer control equivalence is not full cross-renderer visual parity.')
finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
