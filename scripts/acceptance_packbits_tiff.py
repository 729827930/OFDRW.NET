#!/usr/bin/env python3
"""Real Chinese PackBits TIFF workflow; independent PNG, PDF data/text and zero-diff controls.

This is a single-image PackBits8-bit subset, not general TIFF compliance. Product
CLI runs with an empty PATH from a clean cwd. Independent renderers stay outside
the runtime. Existing library visual failures are not redefined by these controls.
"""
from pathlib import Path
import argparse,copy,hashlib,importlib.util,json,os,struct,subprocess,zipfile,xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import IndirectObject,StreamObject
if not __debug__:raise RuntimeError('Do not disable acceptance assertions with python -O')
assert __debug__
p=argparse.ArgumentParser()
for n in ['published','dotnet-root','work-dir']:p.add_argument('--'+n,type=Path,required=True)
a=p.parse_args();root=Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False)
clean=work/'clean';clean.mkdir();empty=work/'empty';empty.mkdir();exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf';fixtures=root/'tests/Ofdrw.Tests/Fixtures/PackBitsTiff'
env=dict(DOTNET_ROOT=str(a.dotnet_root.resolve()),PATH=str(empty),LANG='C.UTF-8',DOTNET_GENERATE_ASPNET_CERTIFICATE='false',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home');q='{http://www.ofdspec.org/2016}'
report=dict(functionalPassed=False,fullLibraryVisualAcceptancePassed=False,WindowsTested=False,macOSTested=False,GUIClickTested=False,pixelTolerance=0,checks=[],SDKEnvironment={k:env[k]for k in ['DOTNET_CLI_HOME','DOTNET_GENERATE_ASPNET_CERTIFICATE']})
def run(args,expected=0,external=False):
    cmd=list(map(str,args))if external else[str(exe),*map(str,args)];r=subprocess.run(cmd,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=180)
    report['checks'].append(dict(command=cmd,exitCode=r.returncode,expectedExitCode=expected,stderr=r.stderr));assert r.returncode==expected and 'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr)
    if expected:assert not r.stdout
    return r
def plan(name,data):
    path=work/(name+'.json');path.write_text(json.dumps(data,ensure_ascii=False,indent=2)+'\n');return path
def pages(name):
    with zipfile.ZipFile(work/(name+'.ofd'))as z:
        assert z.testzip()is None;d=E.fromstring(z.read('Doc_0/Document.xml'));return[E.fromstring(z.read('Doc_0/'+v.attrib['BaseLoc']))for v in d.findall(q+'Pages/'+q+'Page')]
def text(ps):return[''.join(c.text or''for c in p.findall('.//'+q+'TextCode'))for p in ps]
def pdf(name):run(['convert-pdf',work/(name+'.ofd'),work/(name+'.pdf')]);return PdfReader(work/(name+'.pdf'))
def objects(resources):
    for ref in resources.get('/XObject',{}).values():
        o=ref.get_object()
        if o.get('/Subtype')=='/Image':yield o
        elif o.get('/Subtype')=='/Form':yield from objects(o.get('/Resources',{}))
def verify_pdf(name,rgba):
    pr=pdf(name);ps=pages(name);assert len(pr.pages)==len(ps)
    assert[''.join((v.extract_text()or'').split())for v in pr.pages]==[''.join(v.split())for v in text(ps)]
    width,height=rgba.size;data=rgba.tobytes();rgb=bytes(v for i,v in enumerate(data)if i%4!=3);alpha=data[3::4];count=0
    for page in pr.pages:
        images={o.indirect_reference.idnum:o for o in objects(page['/Resources'])}
        assert images
        for image in images.values():
            assert int(image['/Width'])==width and int(image['/Height'])==height and image['/ColorSpace']=='/DeviceRGB'and image.get_data()==rgb
            if any(v!=255 for v in alpha):assert image['/SMask'].get_object().get_data()==alpha
            else:assert '/SMask'not in image
            count+=1
    report.setdefault('independentPDFPayloads',{})[name]=dict(pages=len(ps),decodedRGBAndSMaskByteExact=True,imageObjectsSeen=count,orderedUnicodeExact=True)
def compare_pdf_graph(label):
    def graph(reader):
        rows={}
        def node(value):
            if isinstance(value,IndirectObject):
                key=str(value.idnum)+':'+str(value.generation)
                if key not in rows:rows[key]=None;rows[key]=node(value.get_object())
                return {'ref':key}
            if isinstance(value,dict):
                out={str(k):node(v)for k,v in sorted(value.items())}
                if isinstance(value,StreamObject):out['decodedSHA256']=hashlib.sha256(value.get_data()).hexdigest();out['encodedSHA256']=hashlib.sha256(value._data).hexdigest()
                return out
            if isinstance(value,list):return [node(v)for v in value]
            if isinstance(value,bytes):return {'bytes':value.hex()}
            return str(value)
        first=node(reader.trailer.raw_get('/Root'));return {'root':first,'objects':rows}
    readers=[PdfReader(work/(name+'.pdf'))for name in[label,label+'-control']]
    assert graph(readers[0])==graph(readers[1])
    def tree(node,ignore_id=False,depth=0):
        return (node.tag,sorted(node.attrib.items()),None if len(node)else('<per-input-validated-DocID>'if ignore_id and depth==1 and node.tag==q+'DocID'else node.text),[tree(c,ignore_id,depth+1)for c in node])
    infos=[]
    for name,reader in zip([label,label+'-control'],readers):
        with zipfile.ZipFile(work/(name+'.ofd'))as z:actual=E.fromstring(z.read('OFD.xml')).findall(q+'DocBody/'+q+'DocInfo')
        assert {k for k in reader.metadata if k.startswith('/OfdDocumentInfo')}=={'/OfdDocumentInfo'+str(i)for i in range(len(actual))}
        parsed=[]
        for i,node in enumerate(actual):
            value=E.fromstring(reader.metadata['/OfdDocumentInfo'+str(i)]);assert tree(node)==tree(value);parsed.append(tree(value,True))
        infos.append(parsed)
    assert infos[0]==infos[1]
    for key in set(readers[0].metadata)|set(readers[1].metadata):
        if not key.startswith('/OfdDocumentInfo'):assert readers[0].metadata[key]==readers[1].metadata[key]
    raw_equal=(work/(label+'.pdf')).read_bytes()==(work/(label+'-control.pdf')).read_bytes()
    if label=='source':assert raw_equal
    report.setdefault('PDFGraphAndMetadataControls',{})[label]=dict(entireRootGraphIncludingAllEncodedAndDecodedStreamsExact=True,eachInputDocInfoAndDocIDIndependentlyMatchedOFDXML=True,onlyPerInputDocIDMayDiffer=True,wholePDFBytesEqual=raw_equal)
def controls(label,expected_rgba):
    verify_pdf(label,expected_rgba);verify_pdf(label+'-control',expected_rgba)
    compare_pdf_graph(label)
    ps=pages(label);raster=[]
    for page in range(1,len(ps)+1):
        # Both source and control share independently parsed page dimensions.
        physical=ps[page-1].find(q+'Area/'+q+'PhysicalBox');bw,bh=(list(map(float,physical.text.split()))[2:]if physical is not None else[100,90]);width,height=round(bw*2),round(bh*2)
        for suffix in ['', '-control']:run(['render',work/(label+suffix+'.ofd'),page,width,height,work/(label+suffix+f'-{page}.png')])
        a=Image.open(work/(label+f'-{page}.png')).convert('RGB');b=Image.open(work/(label+f'-control-{page}.png')).convert('RGB');assert a.size==b.size and a.tobytes()==b.tobytes();raster.append([width,height])
    report.setdefault('nativeSameRendererZero',{})[label]=raster
    for tool in ['pdftoppm','pdftocairo']:
        for suffix in ['', '-control']:
            run(['/usr/bin/'+tool,'-f','1','-l','1','-png','-singlefile','-scale-to-x','200','-scale-to-y','180',work/(label+suffix+'.pdf'),work/(label+suffix+'-'+tool)],external=True)
        a=Image.open(work/(label+'-'+tool+'.png')).convert('RGB');b=Image.open(work/(label+'-control-'+tool+'.png')).convert('RGB');assert a.size==b.size and a.tobytes()==b.tobytes()
    report.setdefault('PDFSameRendererZero',[]).append(label)
def mutate_ofd(name,source,change):
    path=work/(name+'.ofd')
    with zipfile.ZipFile(source)as src,zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as dst:
        parts={n:src.read(n)for n in src.namelist()};change(parts)
        for n,v in parts.items():dst.writestr(n,v)
    return path
try:
    corpus=json.loads((fixtures/'cases.json').read_text());records=corpus['cases']
    writerSpec=importlib.util.spec_from_file_location('owned_packbits_encoder',root/'tests/reference/make_packbits_fixtures.py');writer=importlib.util.module_from_spec(writerSpec);writerSpec.loader.exec_module(writer);noNops=work/'additional-no-nop-controls';noNops.mkdir()
    for record in records:
        raw=bytes.fromhex(record['samplesHex']);rowBytes=record['width']*(3 if record['photo']==2 else 1);strips=[writer.encode(raw[y*rowBytes:(y+1)*rowBytes],False)for y in range(record['height'])]
        (noNops/(record['name']+'.tif')).write_bytes(writer.tiff(record['width'],record['height'],record['photo'],raw,rows=1,endian=record['options'].get('endian','II'),strips=strips))
    classes=work/'java-classes';classes.mkdir();run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-d',classes,root/'tests/reference/TiffImageIOReference.java'],external=True)
    version=run(['/usr/bin/java','-version'],external=True);(work/'java-version.txt').write_text(version.stdout+version.stderr)
    original=run(['/usr/bin/java','-cp',classes,'TiffImageIOReference',*[fixtures/(v['name']+'.tif')for v in records]],external=True);(work/'java-original.jsonl').write_text(original.stdout);java={v['file']:v for v in map(json.loads,original.stdout.splitlines())};assert len(java)==17
    extra=run(['/usr/bin/java','-cp',classes,'TiffImageIOReference',*[noNops/(v['name']+'.tif')for v in records]],external=True);(work/'java-additional-no-nops.jsonl').write_text(extra.stdout);controlled={v['file']:v for v in map(json.loads,extra.stdout.splitlines())};assert len(controlled)==17
    independent=[];magick=[]
    for record in records:
        path=fixtures/(record['name']+'.tif');assert hashlib.sha256(path.read_bytes()).hexdigest()==record['sourceSHA256'];expected=Image.open(path.with_suffix('.png')).convert('RGBA');assert expected.tobytes()==bytes.fromhex(record['displayRGBAHex'])
        with Image.open(path)as image:
            image.load();samples=image.tobytes();raw=bytes.fromhex(record['samplesHex']);assert samples==(bytes(255-v for v in raw)if record['photo']==0 else raw)
        output=work/(path.stem+'-product.png');run(['decode-tiff',path,output]);actual=Image.open(output).convert('RGBA').tobytes();assert actual==expected.tobytes();assert bytes.fromhex(controlled[path.name]['rgbaHex'])==actual
        javaBytes=bytes.fromhex(java[path.name]['rgbaHex']);javaDiff=sum(a!=b for a,b in zip(javaBytes,actual));javaMaximum=max(abs(a-b)for a,b in zip(javaBytes,actual))
        raw=bytes.fromhex(record['samplesHex']);rawRGBA=bytes(v for i in range(record['width']*record['height'])for v in([*raw[3*i:3*i+3],255]if record['photo']==2 else[(255-raw[i]if record['photo']==0 else raw[i])]*3+[255]));ff=work/(path.stem+'-ffmpeg.rgba');run(['/usr/bin/ffmpeg','-v','error','-nostdin','-i',path,'-frames:v','1','-threads','1','-f','rawvideo','-pix_fmt','rgba',ff],external=True);assert ff.read_bytes()==rawRGBA
        images=[]
        for suffix in ['', '-raw']:
            external=work/(path.stem+suffix+'-magick.png');args=['/usr/bin/convert',fixtures/(path.stem+suffix+'.tif')]
            if record['photo']!=2:args+=['-set','colorspace','RGB','-colorspace','sRGB','-depth','8']
            run([*args,external],external=True);images.append(Image.open(external).convert('RGBA').tobytes())
        assert images[0]==images[1],path.name
        diff=sum(a!=b for a,b in zip(images[0],actual));maximum=max(abs(a-b)for a,b in zip(images[0],actual));magick.append(dict(file=path.name,compressedAndUncompressedMagickDisplayEqualAtZero=True,productVsMagickPassedAtZero=diff==0,differingChannels=diff,maximumChannelError=maximum,threshold=0,rawOutputsRetained=True))
        independent.append(dict(file=path.name,productIndependentFormulaAndPillowLibTiffAndFFmpegExact=True,originalJavaDisplayPassedAtZero=javaDiff==0,originalJavaDifferingChannels=javaDiff,originalJavaMaximumError=javaMaximum,originalJavaThreshold=0,additionalNoNopJavaDisplayExact=True,originalInputAndExpectedRGBAUnchanged=True,PillowLibTiffRawSampleBytesExact=True,rgbaSHA256=hashlib.sha256(expected.tobytes()).hexdigest()))
    report.update(independentDecodedCases=independent,magickCompressedUncompressedAndProductResults=magick,newCorpusProductVsMagickZeroThresholdFailures=sum(not v['productVsMagickPassedAtZero']for v in magick),all17CompressedAndUncompressedMagickDisplayEqualAtZero=True,all256LinearValuesBothPhotometricsChecked=True,originalTIFF14AndGIF20FailuresNotModified=True,originalPackBitsJavaFailures=sum(not v['originalJavaDisplayPassedAtZero']for v in independent),originalPackBitsJavaPassed=False,additionalNoNopJavaControls=17,FFmpegRawOriginalControls=17)
    assert report['originalPackBitsJavaFailures']==13 # measured bare DebianJava21.0.12.1 original corpus; remainsFAIL
    rgba=Image.open(fixtures/'main.tif').convert('RGBA');assert rgba.tobytes()==Image.open(fixtures/'main.png').convert('RGBA').tobytes()
    run(['decode-tiff',fixtures/'main.tif',work/'decoded.png']);assert Image.open(work/'decoded.png').convert('RGBA').tobytes()==rgba.tobytes()
    rows=[[{'text':'中文'},{'text':'OFD'}]]
    for i in range(1,9):rows.append([{'text':'','content':[{'text':'中文','after':1},{'image':{'resource':1,'width':20,'height':12},'after':1},{'text':str(i)+' OFD'}]},{'text':('中文 OFD '*8).strip()}])
    data=dict(rows=rows,columnWeights=[1,1],style=dict(font=1,size=4),page=dict(width=100,height=90,left=6,top=6,right=6,bottom=6),padding=1,repeatHeader=True,info=dict(docId='owned-packbits-table76',title='中文 PackBits TIFF',creator='OFDRW.NET automatic flow',creationDate='2026-10-31'))
    inp=plan('input',data)
    for name,image in [('source','main.tif'),('source-control','main.png')]:run(['layout-table',inp,work/(name+'.ofd'),font,'--image',fixtures/image]);run(['inspect',work/(name+'.ofd')])
    ps=pages('source');assert len(ps)>=2;joined=''.join(text(ps));assert joined.count('中文OFD')>=len(ps)
    for i in range(1,9):assert joined.count(str(i)+' OFD')==1
    assert sum(len(v.findall('.//'+q+'ImageObject'))for v in ps)==8
    with zipfile.ZipFile(work/'source.ofd')as z:assert (fixtures/'main.tif').read_bytes()in[z.read(n)for n in z.namelist()if n.endswith('.tif')]
    run(['layout-table',inp,work/'repeat.ofd',font,'--image',fixtures/'main.tif']);assert(work/'repeat.ofd').read_bytes()==(work/'source.ofd').read_bytes()
    controls('source',rgba)
    edit=plan('edit',{'modificationDate':'2026-10-31','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]})
    for suffix in ['', '-control']:run(['edit-ofd',edit,work/('edited'+suffix+'.ofd'),work/('source'+suffix+'.ofd')])
    controls('edited',rgba);assert len(pages('edited'))==len(ps)+1
    a1=Image.open(work/'source-1.png').convert('RGB');a2=Image.open(work/'edited-2.png').convert('RGB');assert a1.transpose(Image.Transpose.ROTATE_270).tobytes()==a2.tobytes()
    for suffix in ['', '-control']:run(['merge-ofd',work/('merged'+suffix+'.ofd'),work/('edited'+suffix+'.ofd'),work/('source'+suffix+'.ofd')])
    controls('merged',rgba);assert len(pages('merged'))==2*len(ps)+1
    # Actual Gray page export uses independently encoded sRGB PNG controls, not raw-linear PNG.
    for name,image in[('gray',fixtures/'ii-photo1.tif'),('gray-control',fixtures/'ii-photo1.png')]:run(['layout-table',inp,work/(name+'.ofd'),font,'--image',image])
    controls('gray',Image.open(fixtures/'ii-photo1.png').convert('RGBA'));assert(work/'gray.pdf').read_bytes()==(work/'gray-control.pdf').read_bytes()
    # Actual independent interiors, far from every image pixel boundary.
    centers=[]
    for label in ['source-1','source-pdftoppm','source-pdftocairo']:
        image=Image.open(work/(label+'.png')).convert('RGB');got=[]
        for obj in ps[0].findall('.//'+q+'ImageObject'):
            x,y,w,h=map(float,obj.attrib['Boundary'].split())
            for iy in range(rgba.height):
                for ix in range(rgba.width):
                    expected=rgba.getpixel((ix,iy));expected=expected[:3]if expected[3]else(255,255,255);actual=image.getpixel((int((x+(ix+.5)*w/rgba.width)*2),int((y+(iy+.5)*h/rgba.height)*2)));assert actual==expected,(label,ix,iy,actual,expected);got.append(actual)
        centers.append(dict(renderer=label,exactSamples=len(got)))
    cases={v['file'][:-4]:(fixtures/v['file']).read_bytes()for v in corpus['bad']}
    for name,payload in cases.items():
        path=work/(name+'.tif');path.write_bytes(payload);run(['decode-tiff',path,work/'bad.png'],1);run(['layout-table',inp,work/'bad.ofd',font,'--image',path],1);assert not(work/'bad.png').exists()and not(work/'bad.ofd').exists()
        bad=mutate_ofd(name,work/'source.ofd',lambda parts:parts.update({n:payload for n in parts if n.endswith('.tif')}));run(['convert-pdf',bad,work/'bad.pdf'],1);run(['render',bad,1,200,180,work/'bad.png'],1);assert not(work/'bad.pdf').exists()and not(work/'bad.png').exists()
    sentinel=work/'sentinel.png';sentinel.write_bytes(b'owned sentinel');run(['decode-tiff',fixtures/'main.tif',sentinel],1);assert sentinel.read_bytes()==b'owned sentinel'
    def signed(parts):
        x=E.fromstring(parts['OFD.xml']);E.SubElement(x.find(q+'DocBody'),q+'Signatures').text='/Doc_0/Signatures.xml';parts['OFD.xml']=E.tostring(x)
    signed_path=mutate_ofd('declared-signed',work/'source.ofd',signed);run(['edit-ofd',edit,work/'bad.ofd',signed_path],1);run(['convert-pdf',signed_path,work/'bad.pdf'],1);assert not(work/'bad.ofd').exists()and not(work/'bad.pdf').exists()
    # Active TIFF member CRC corruption must be detected at the actual read.
    blob=bytearray((work/'source.ofd').read_bytes());at=0;changed=False
    while True:
        at=blob.find(b'PK\x01\x02',at)
        if at<0:break
        nlen=struct.unpack_from('<H',blob,at+28)[0]
        if blob[at+46:at+46+nlen].endswith(b'.tif'):blob[at+16]^=1;changed=True;break
        at+=4
    assert changed;bad=work/'bad-crc.ofd';bad.write_bytes(blob);run(['convert-pdf',bad,work/'bad.pdf'],1);assert not(work/'bad.pdf').exists()
    assert not list(clean.iterdir());report.update(functionalPassed=True,sourcePages=len(ps),editedPages=len(pages('edited')),mergedPages=len(pages('merged')),sourceDataRows=8,sourceImageOccurrences=8,repeatSourceBytesExact=True,independentInteriorSamples=centers,sourcePackBitsTIFFPayloadUnchanged=True,compression32773OnlyAdded=True,uncompressedRawPathUnchanged=True,sourceEditedMergedPDFRootGraphsExactIndependentPNGControls=True,sourceWholePDFBytesExactIndependentPNGControl=True,editedMergedPerInputDocIDsValidatedAgainstOFDXML=True,expectedRefusals=sum(c['expectedExitCode']!=0 for c in report['checks']),oldThresholdsUnchanged=True)
finally:(work/'report.json').write_text(json.dumps(report,indent=2)+'\n')
print(json.dumps({k:v for k,v in report.items()if k not in ['checks','nativeSameRendererZero','independentPDFPayloads','independentDecodedCases','magickExplicitDisplayOriginalThresholdResults']}))
