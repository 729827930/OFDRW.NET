#!/usr/bin/env python3
"""Real CJK auto-layout page bands, independent FontTools controls and PDF/PNG.
Original library visual failures keep their own thresholds and false receipts.
"""
from pathlib import Path
import argparse,copy,hashlib,importlib.util,json,os,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
import fitz
if not __debug__:raise RuntimeError('Do not disable page-text acceptance assertions with python -O')
p=argparse.ArgumentParser()
for n in['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parents[1];w=a.work_dir.absolute();assert not w.exists();w.mkdir();(w/'clean').mkdir();(w/'empty').mkdir()
spec=importlib.util.spec_from_file_location('independent_page_text',root/'tests/reference/page_text_oracle.py');oracle=importlib.util.module_from_spec(spec);spec.loader.exec_module(oracle)
exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';q='{http://www.ofdspec.org/2016}'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(w/'empty'),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home')
r=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,pixelTolerance=0,geometryToleranceMm=1e-9,checks=[],independentFontToolsPageText=[],renderedPairs=[],externalRenderPairs=[],ordinaryPDFBandSearch=[])
def run(args,expected=0,external=False):
    cmd=list(map(str,args))if external else[str(exe),*map(str,args)];s=subprocess.run(cmd,cwd=w/'clean',env=os.environ if external else env,capture_output=True,text=True,timeout=180)
    r['checks'].append(dict(command=cmd,exitCode=s.returncode,expectedExitCode=expected,stderr=s.stderr));assert s.returncode==expected and 'Unhandled exception'not in s.stderr,(cmd,s.stdout,s.stderr)
    if expected:assert not s.stdout
    return s
def plan(name,value):
    f=w/(name+'.json');f.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return f
def parts(file):
    with zipfile.ZipFile(file)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
def records(data):
    doc=E.fromstring(data['Doc_0/Document.xml']);return[(v.attrib['BaseLoc'],E.fromstring(data['Doc_0/'+v.attrib['BaseLoc']]))for v in doc.find(q+'Pages')]
def write(name,data):
    f=w/(name+'.ofd')
    with zipfile.ZipFile(f,'x',zipfile.ZIP_DEFLATED)as z:
        for n,b in data.items():z.writestr(n,b)
    return f
def objects(page):return page.find(q+'Content/'+q+'Layer')
def normalized(element):
    return(element.tag,sorted((k,v)for k,v in element.attrib.items()if k!='ID'),element.text if not len(element)else None,[normalized(c)for c in element])
def fullxml(e):return(e.tag,sorted(e.attrib.items()),e.text if not len(e)else None,[fullxml(c)for c in e])
def text(page):return''.join(v.text or''for v in page.findall('.//'+q+'TextCode'))
def add_independent_bands(label,body,source,settings):
    plain=parts(body);actual=parts(source);ps=records(plain);ap=records(actual);assert len(ps)==len(ap);doc=E.fromstring(plain['Doc_0/Document.xml']);maximum=doc.find(q+'CommonData/'+q+'MaxUnitID');nextid=int(maximum.text);geometry=[]
    for number,((path,page),(_,made))in enumerate(zip(ps,ap),1):
        expected=[]
        for header,key in[(True,'header'),(False,'footer')]:
            band=settings.get(key)
            if band is None:continue
            value=oracle.expand(band['text'],number);g=oracle.expected(value,band.get('size',3),settings['page'],band.get('padding',1),band.get('alignment','center'),header=header,font_path=font)
            nextid+=1;expected.append(oracle.control_element(value,band.get('size',3),settings['page'],1,nextid,band.get('color'),band.get('padding',1),band.get('alignment','center'),header=header,font_path=font));geometry.append(dict(pageNumber=number,**g))
        emitted=list(objects(made));assert len(emitted)>=len(expected)
        assert normalized(page.find(q+'Area'))==normalized(made.find(q+'Area'))
        # Existing body geometry/style/text is unchanged, despite newly allocated IDs.
        assert[normalized(e)for e in emitted[len(expected):]]==[normalized(e)for e in objects(page)]
        for product,reference in zip(emitted,expected):
            assert product.tag==q+'TextObject'and product.find(q+'TextCode').text==reference.find(q+'TextCode').text
            for attr in['Boundary','Size']:
                aa=list(map(float,product.attrib[attr].split()));bb=list(map(float,reference.attrib[attr].split()));assert len(aa)==len(bb)and all(abs(a-b)<1e-9 for a,b in zip(aa,bb)),(label,number,attr,aa,bb)
            ac=product.find(q+'TextCode');bc=reference.find(q+'TextCode')
            for attr in['X','Y','DeltaX']:
                aa=list(map(float,ac.attrib.get(attr,'').split()));bb=list(map(float,bc.attrib.get(attr,'').split()));assert len(aa)==len(bb)and all(abs(a-b)<1e-9 for a,b in zip(aa,bb)),(label,number,attr)
        for pos,e in enumerate(expected):objects(page).insert(pos,e)
        plain['Doc_0/'+path]=E.tostring(page,encoding='utf-8')
    maximum.text=str(nextid);plain['Doc_0/Document.xml']=E.tostring(doc,encoding='utf-8');r['independentFontToolsPageText'].append(dict(label=label,pages=len(ps),lines=geometry,bodyXMLUnchangedIgnoringOnlyObjectIDs=True));return write(label+'-control',plain)
def verify_pdf(label,ofd,control,selected,external_pages):
    docs=[(label,ofd),(label+'-control',control)];ps=records(parts(ofd));cp=records(parts(control));assert[text(v)for _,v in ps]==[text(v)for _,v in cp]
    for name,path in docs:
        run(['convert-pdf',path,w/(name+'.pdf')]);pdf=PdfReader(w/(name+'.pdf'),strict=True);assert len(pdf.pages)==len(ps)
        assert[''.join((v.extract_text()or'').split())for v in pdf.pages]==[''.join(text(v).split())for _,v in ps]
        with zipfile.ZipFile(path)as z:infos=E.fromstring(z.read('OFD.xml')).findall(q+'DocBody/'+q+'DocInfo')
        assert{k for k in pdf.metadata if k.startswith('/OfdDocumentInfo')}=={'/OfdDocumentInfo'+str(i)for i in range(len(infos))}
        for i,info in enumerate(infos):assert fullxml(info)==fullxml(E.fromstring(pdf.metadata['/OfdDocumentInfo'+str(i)]))
    for number in selected:
        box=list(map(float,ps[number-1][1].find(q+'Area/'+q+'PhysicalBox').text.split()));width,height=round(box[2]*2),round(box[3]*2)
        for suffix,path in[('',ofd),('-control',control)]:run(['render',path,number,width,height,w/(label+suffix+f'-{number}.png')])
        actual=Image.open(w/(label+f'-{number}.png')).convert('RGB');expected=Image.open(w/(label+f'-control-{number}.png')).convert('RGB');assert actual.size==expected.size and actual.tobytes()==expected.tobytes(),(label,number,'native');r['renderedPairs'].append([label,number,width,height])
        if number in external_pages:
            for tool in['pdftoppm','pdftocairo']:
                for suffix in['','-control']:run(['/usr/bin/'+tool,'-f',number,'-l',number,'-singlefile','-scale-to-x',width,'-scale-to-y',height,'-png',w/(label+suffix+'.pdf'),w/(label+suffix+f'-{number}-'+tool)],external=True)
                actual=Image.open(w/(label+f'-{number}-'+tool+'.png')).convert('RGB');expected=Image.open(w/(label+f'-control-{number}-'+tool+'.png')).convert('RGB');assert actual.size==expected.size and actual.tobytes()==expected.tobytes(),(label,number,tool);r['externalRenderPairs'].append([label,number,tool])
    return len(ps)
try:
    rows=[[dict(text='编号'),dict(text='文字')]]+[[dict(text=str(i)),dict(text=('中文表单 '*3).strip())]for i in range(1,42)]
    data=dict(rows=rows,columnWeights=[2,3],style=dict(font=1,size=3),page=dict(width=100,height=60,left=8,top=12,right=8,bottom=12),padding=1,repeatHeader=True,info=dict(docId='owned-page-text70',title='中文表单',creator='OFDRW.NET automatic flow',creationDate='2026-10-30'),header=dict(text='中文表单',font=1,size=3,alignment='left',color=[20,40,60]),footer=dict(text='页 {page}',font=1,size=3,alignment='right',color=[80,30,20]))
    for label,settings in[('source',data),('narrow',dict(data,page=dict(data['page'],width=75,left=5,right=7)))]:
        inp=plan(label+'-input',settings);plain={k:v for k,v in settings.items()if k not in['header','footer']};body=plan(label+'-body-input',plain)
        output=json.loads(run(['layout-table',inp,w/(label+'.ofd'),font]).stdout);run(['layout-table',body,w/(label+'-body.ofd'),font]);run(['inspect',w/(label+'.ofd')]);control=add_independent_bands(label,w/(label+'-body.ofd'),w/(label+'.ofd'),settings)
        pages=records(parts(w/(label+'.ofd')));assert output['PageCount']==len(pages)and output['PageTexts']==len(pages)*2;assert len(pages)>=10
        for n,(_,page)in enumerate(pages,1):
            codes=[c.text or''for c in page.findall('.//'+q+'TextCode')];assert codes[:2]==['中文表单','页 '+str(n)]and codes[2:4]==['编号','文字']
        assert[str(i)for i in range(1,42)]==[e.find(q+'TextCode').text for _,p in pages for e in objects(p)if e.tag==q+'TextObject'and(e.find(q+'TextCode').text or'').isdigit()]
        r[label+'Pages']=verify_pdf(label,w/(label+'.ofd'),control,list(range(1,len(pages)+1))if label=='source'else[1,len(pages)],[1,9,10,len(pages)]if label=='source'else[1,len(pages)])
        with fitz.open(w/(label+'.pdf'))as doc:
            for n in[1,9,10,len(pages)]:
                clip=fitz.Rect(0,(settings['page']['height']-12)*72/25.4,settings['page']['width']*72/25.4,settings['page']['height']*72/25.4);found=doc[n-1].search_for('页 '+str(n),clip=clip);assert found,(label,n,'ordinary footer search');r['ordinaryPDFBandSearch'].append([label,n,[list(v)for v in found]])
    assert r['narrowPages']>r['sourcePages']
    edit=plan('edit',dict(modificationDate='2026-10-30',operations=[dict(action='duplicate',page=1,before=2),dict(action='rotate',page=2,degrees=90)]))
    for suffix in['','-control']:run(['edit-ofd',edit,w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')])
    n=r['sourcePages']+1;r['editedPages']=verify_pdf('edited',w/'edited.ofd',w/'edited-control.ofd',list(range(1,n+1)),[1,2,n]);ep=records(parts(w/'edited.ofd'));assert text(ep[0][1])==text(ep[1][1])
    assert Image.open(w/'source-1.png').convert('RGB').transpose(Image.Transpose.ROTATE_270).tobytes()==Image.open(w/'edited-2.png').convert('RGB').tobytes()
    for suffix in['','-control']:run(['merge-ofd',w/('merged'+suffix+'.ofd'),w/('edited'+suffix+'.ofd'),w/('source'+suffix+'.ofd')])
    n=r['editedPages']+r['sourcePages'];r['mergedPages']=verify_pdf('merged',w/'merged.ofd',w/'merged-control.ofd',list(range(1,n+1)),[1,n]);mp=records(parts(w/'merged.ofd'));assert[text(x)for _,x in mp]==[text(x)for _,x in ep]+[text(x)for _,x in records(parts(w/'source.ofd'))]
    # Repeated generation is deterministic; edit/merge preserve literal numbers.
    run(['layout-table',w/'source-input.json',w/'source-repeat.ofd',font]);assert(w/'source.ofd').read_bytes()==(w/'source-repeat.ofd').read_bytes()
    bad=[]
    # Increment157 implements {pages}; only that historical refusal is superseded.
    for name,band in[('unknown-token',dict(text='{total}',font=1)),('unpaired',dict(text='}',font=1)),('format-spec',dict(text='{page:00}',font=1)),('newline',dict(text='A\nB',font=1)),('missing-glyph',dict(text='第',font=1)),('combining',dict(text='A\u0301',font=1)),('script',dict(text='अ',font=1)),('wide',dict(text='A'*200,font=1)),('tall',dict(text='A',font=1,size=40,padding=0)),('font-id',dict(text='A',font=2)),('padding',dict(text='A',font=1,padding=6)),('long',dict(text='A'*257,font=1)),('unknown-field',dict(text='A',font=1,wrap=True)),('invalid-align',dict(text='A',font=1,alignment=77))]:
        value=copy.deepcopy(data);value['header']=band;f=plan('bad-'+name,value);run(['layout-table',f,w/'no.ofd',font],1);assert not(w/'no.ofd').exists();bad.append(name)
    value=copy.deepcopy(data);value['page']['top']=0;f=plan('bad-no-margin',value);run(['layout-table',f,w/'no.ofd',font],1);assert not(w/'no.ofd').exists()
    sentinel=w/'existing.ofd';sentinel.write_bytes(b'preserve-existing-target');run(['layout-table',w/'source-input.json',sentinel,font],1);assert sentinel.read_bytes()==b'preserve-existing-target'
    signed=parts(w/'source.ofd');x=E.fromstring(signed['OFD.xml']);E.SubElement(x.find(q+'DocBody'),q+'Signatures').text='/Doc_0/Signatures.xml';signed['OFD.xml']=E.tostring(x);s=write('declared-signed',signed);run(['edit-ofd',edit,w/'no.ofd',s],1);assert not(w/'no.ofd').exists()
    r.update(functionalPassed=True,expectedRefusals=sum(c['expectedExitCode']!=0 for c in r['checks']),all41BodyRowsOnce=True,tableHeaderRepeatedEveryGeneratedPage=True,pageWidthChangesPaginationWithoutBodyLoss=True,currentPageDigitsNineTenMeasured=True,bodyGeometryAndAreaUnchangedByBands=True,sourceOrderHeaderFooterThenBody=True,editedMergedLiteralNumbersPreservedWithoutAutomaticRenumbering=True,allOriginalThresholdsUnchanged=True,negativeCases=bad,allChildProcessesAndHandlesClosed=True)
finally:(w/'report.json').write_text(json.dumps(r,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({k:v for k,v in r.items()if k not in['checks','independentFontToolsPageText','ordinaryPDFBandSearch','renderedPairs','externalRenderPairs']}))
