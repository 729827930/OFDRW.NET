#!/usr/bin/env python3
"""Self-generated packed PNG pixels through real CJK layout/OFD/PDF/edit/merge.
The expected source samples are constructed independently of the .NET decoder.
No downloads, Java service, external actions or font substitution.
"""
import argparse,copy,hashlib,json,os,posixpath,re,struct,subprocess,zipfile,zlib
import xml.etree.ElementTree as E
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream


def pdf_page_signature(reader,page):
    """Decode every image paint occurrence, including repeated shared Forms.
    Object numbers and encoded-resource dedup are not drawing semantics.
    """
    paints=[];texts=[];ordinal=[0];active=set();maps={};seen_fonts={}
    for name,ref in page['/Resources'].get('/Font',{}).items():
        font=ref.get_object();mapping={}
        for section in re.findall(r'beginbfchar(.*?)endbfchar',font['/ToUnicode'].get_object().get_data().decode('ascii'),re.S):
            for key,value in re.findall(r'<([0-9a-fA-F]+)>\s*<([0-9a-fA-F]+)>',section):mapping[bytes.fromhex(key)]=bytes.fromhex(value).decode('utf-16-be')
        maps[str(name)]=mapping
    def matrix(m,n):
        return(m[0]*n[0]+m[2]*n[1],m[1]*n[0]+m[3]*n[1],m[0]*n[2]+m[2]*n[3],m[1]*n[2]+m[3]*n[3],m[0]*n[4]+m[2]*n[5]+m[4],m[1]*n[4]+m[3]*n[5]+m[5])
    def walk(stream,resources,state,groups,depth=0):
        assert depth<32;stack=[];path=[];pending=False;font_name=None;size=None;tm=None;tz=100
        for args,op in ContentStream(stream,reader).operations:
            if op==b'q':stack.append(state.copy())
            elif op==b'Q':state=stack.pop()
            elif op==b'cm':state['ctm']=matrix(state['ctm'],tuple(map(float,args)))
            elif op==b'gs':
                g=resources['/ExtGState'][args[0]].get_object()
                if '/ca' in g:state['alpha']=float(g['/ca'])
                assert '/SMask' not in g,'Selected fixture must not hide an unexamined graphics-state soft mask'
            elif op in[b'm',b'l',b'c',b'v',b'y',b'h',b're']:path.append((op.decode(),tuple(map(float,args))))
            elif op in[b'W',b'W*']:state['clips']=state['clips']+((op.decode(),tuple(path),state['ctm']),);pending=True
            elif op in[b'f',b'f*',b'F',b'S',b's',b'B',b'B*',b'b',b'b*']:ordinal[0]+=1;path=[]
            elif op==b'n':path=[];pending=False
            elif op==b'Tf':font_name=str(args[0]);size=float(args[1])
            elif op==b'Tm':tm=tuple(map(float,args))
            elif op==b'Tz':tz=float(args[0])
            elif op in[b'Tj',b'TJ']:
                tokens=args[0] if op==b'TJ' else[args[0]];decoded=[]
                for token in tokens:
                    if isinstance(token,(str,bytes)):
                        raw=token.original_bytes if isinstance(token,str) else token
                        decoded.append(''.join(maps[font_name][bytes([v])] for v in raw))
                    else:decoded.append(float(token))
                texts.append((tuple(decoded),tm,size,tz,state['ctm']))
            elif op==b'Do':
                ref=resources['/XObject'][args[0]];obj=ref.get_object();key=getattr(ref,'idnum',id(obj));assert key not in active;active.add(key)
                if obj['/Subtype']=='/Form':
                    local=state.copy();local['ctm']=matrix(state['ctm'],tuple(map(float,obj.get('/Matrix',[1,0,0,1,0,0]))));g=obj.get('/Group',{});group=(tuple(map(float,obj['/BBox'])),str(g.get('/CS')),bool(g.get('/I',False)),bool(g.get('/K',False)))
                    walk(obj,obj.get('/Resources',resources),local,groups+(group,),depth+1)
                else:
                    assert obj['/Subtype']=='/Image' and str(obj['/ColorSpace'])=='/DeviceRGB' and obj['/BitsPerComponent']==8
                    width=int(obj['/Width']);height=int(obj['/Height']);rgb=obj.get_data();alpha=obj['/SMask'].get_object().get_data() if '/SMask'in obj else bytes([255])*(width*height)
                    assert len(rgb)==width*height*3 and len(alpha)==width*height
                    ordinal[0]+=1;paints.append((ordinal[0],width,height,hashlib.sha256(rgb).hexdigest(),hashlib.sha256(alpha).hexdigest(),state['ctm'],state['alpha'],state['clips'],groups))
                active.remove(key)
    walk(page.get_contents(),page['/Resources'],{'ctm':(1,0,0,1,0,0),'alpha':1,'clips':()},())
    return{'box':list(map(float,page.mediabox)),'crop':list(map(float,page.cropbox)),'rotation':page.get('/Rotate',0),'imagePaintOccurrences':paints,'rawOrderedUnicodeAndGeometry':texts}


def ofd_image_occurrences(path,pixel_by_encoded_hash):
    q='{http://www.ofdspec.org/2016}'
    def resolve(directory,name):return posixpath.normpath(name.lstrip('/') if name.startswith('/') else posixpath.join(directory,name))
    with zipfile.ZipFile(path) as z:
        root=E.fromstring(z.read('OFD.xml'));docpath=root.find(q+'DocBody/'+q+'DocRoot').text;doc=E.fromstring(z.read(docpath));directory=posixpath.dirname(docpath);common=doc.find(q+'CommonData');catalog={}
        def resources(parent,basis,catalog):
            result=dict(catalog)
            for tag in ['PublicRes','DocumentRes','PageRes']:
                for entry in parent.findall(q+tag):
                    part=resolve(basis,entry.text);res=E.fromstring(z.read(part));base=resolve(posixpath.dirname(part),res.attrib.get('BaseLoc','.'))
                    for media in res.findall(q+'MultiMedias/'+q+'MultiMedia'):result[media.attrib['ID']]=resolve(base,media.find(q+'MediaFile').text)
            return result
        catalog=resources(common,directory,catalog);pages=[];page_ids=[]
        def canonical(node):return(node.tag.split('}')[-1],tuple(sorted((k,v) for k,v in node.attrib.items() if k not in ['ID','ResourceID'])),(node.text or'').strip(),tuple(canonical(c) for c in node))
        for page in doc.find(q+'Pages'):
            page_ids.append(page.attrib['ID']);part=resolve(directory,page.attrib['BaseLoc']);xml=E.fromstring(z.read(part));scope=resources(xml,posixpath.dirname(part),catalog);records=[];ordinal=[0]
            def walk(node,parents,kind):
                tag=node.tag.split('}')[-1]
                if tag in['TextObject','PathObject','ImageObject']:ordinal[0]+=1
                if tag=='ImageObject':
                    payload=z.read(scope[node.attrib['ResourceID']]);h=hashlib.sha256(payload).hexdigest();assert h in pixel_by_encoded_hash
                    records.append((kind,ordinal[0],parents,canonical(node),pixel_by_encoded_hash[h]))
                else:
                    context=parents+((tag,tuple(sorted((k,v) for k,v in node.attrib.items() if k not in ['ID','PageID']))),)
                    for child in node:walk(child,context,kind)
            walk(xml.find(q+'Content'),(),'body');pages.append(records)
        annotation=doc.find(q+'Annotations')
        if annotation is not None:
            indexpart=resolve(directory,annotation.text);index=E.fromstring(z.read(indexpart))
            for page in index:
                target=page_ids.index(page.attrib['PageID']);part=resolve(posixpath.dirname(indexpart),page.find(q+'FileLoc').text);xml=E.fromstring(z.read(part));records=pages[target];scope=resources(xml,posixpath.dirname(part),catalog);ordinal=[0]
                for annot in xml:
                    def walk_ann(node,parents):
                        tag=node.tag.split('}')[-1]
                        if tag=='ImageObject':
                            ordinal[0]+=1;payload=z.read(scope[node.attrib['ResourceID']]);h=hashlib.sha256(payload).hexdigest();assert h in pixel_by_encoded_hash;records.append(('annotation',ordinal[0],parents,canonical(node),pixel_by_encoded_hash[h]))
                        else:
                            for child in node:walk_ann(child,parents+((tag,tuple(sorted((k,v) for k,v in node.attrib.items() if k!='ID'))),))
                    walk_ann(annot,())
        return pages


def encode(chunks):
    return b'\x89PNG\r\n\x1a\n'+b''.join(struct.pack('>I',len(data))+name+data+struct.pack('>I',zlib.crc32(name+data)) for name,data in chunks)


def fixture(kind,depth,width=17,height=5,high=False):
    maximum=(1<<depth)-1;count=2 if depth==1 else 3
    palette=[(20,40,60),(200,150,100),(50,170,230)][:count]
    pixels=[];rows=[]
    for y in range(height):
        samples=[(x+y)%(count if kind==3 else maximum+1) for x in range(width)]
        row=bytearray((width*depth+7)//8)
        for x,s in enumerate(samples):
            row[x*depth//8]|=s<<(8-depth-(x*depth%8))
            if kind==3:pixels.append((*palette[s],0 if s==0 else 117 if s==1 else 255))
            else:pixels.append((s*255//maximum,)*3+(0 if s==1 else 255,))
        if width*depth%8:row[-1]|=(1<<(8-width*depth%8))-1
        rows.append(row)
    raw=bytearray()
    for y,row in enumerate(rows):
        raw.append(y%5)
        for x,value in enumerate(row):
            left=row[x-1] if x else 0;up=rows[y-1][x] if y else 0;corner=rows[y-1][x-1] if y and x else 0
            p=left+up-corner;dist=[abs(p-v) for v in [left,up,corner]];paeth=[left,up,corner][dist.index(min(dist))]
            predictor=[0,left,up,(left+up)//2,paeth][y%5];raw.append((value-predictor)&255)
    chunks=[(b'IHDR',struct.pack('>IIBBBBB',width,height,depth,kind,0,0,0))]
    if kind==3:chunks +=[(b'PLTE',bytes(v for p in palette for v in p)),(b'tRNS',bytes([0,117]))]
    else:chunks +=[(b'tRNS',struct.pack('>H',(0xab00 if high else 0)|1))]
    compressed=zlib.compress(bytes(raw));middle=len(compressed)//2;chunks +=[(b'IDAT',compressed[:middle]),(b'IDAT',compressed[middle:]),(b'IEND',b'')]
    return encode(chunks),bytes(v for pixel in pixels for v in pixel),(width,height),chunks


def main():
    p=argparse.ArgumentParser()
    for name in ['published','dotnet-root','work-dir']:p.add_argument('--'+name,required=True,type=Path)
    a=p.parse_args();root=Path(__file__).resolve().parent.parent;w=a.work_dir.absolute();w.mkdir(parents=True,exist_ok=False);inputs=w/'inputs';inputs.mkdir();clean=w/'clean';clean.mkdir();empty=w/'empty-path';empty.mkdir()
    exe=a.published.resolve()/'Ofdrw.Cli';font=root/'tests/Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'
    env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8','DOTNET_CLI_HOME':'/tmp/ofdrw-dotnet-home','DOTNET_GENERATE_ASPNET_CERTIFICATE':'false'}
    report={'functionalPassed':False,'fullLibraryVisualAcceptancePassed':False,'checks':[],'environment':env,'windowsTested':False,'macosTested':False,'guiTested':False,'sampleLicense':'Self-generated pixels/MIT; embedded licensed fixture font/OFL'}
    def run(args,expected=0,external=False):
        command=list(map(str,args)) if external else[str(exe),*map(str,args)]
        v=subprocess.run(command,cwd=clean,env=os.environ if external else env,capture_output=True,text=True,timeout=240);report['checks'].append({'command':command,'exitCode':v.returncode,'expectedExitCode':expected,'stderr':v.stderr})
        assert v.returncode==expected and 'Unhandled exception' not in v.stderr,(command,v.stdout,v.stderr)
        if expected:assert not v.stdout
        return v.stdout
    def save(name,value):
        path=w/name;path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
    def rgba(path):
        im=Image.open(path).convert('RGBA');return im.size,im.tobytes()
    def pdf_images(path):
        pdf=PdfReader(path);seen=set();values=set()
        def visit(resources):
            for ref in resources.get('/XObject',{}).values():
                key=(getattr(ref,'idnum',None),getattr(ref,'generation',None))
                if key in seen:continue
                seen.add(key);obj=ref.get_object()
                if obj['/Subtype']=='/Form':visit(obj.get('/Resources',{}))
                elif obj['/Subtype']=='/Image' and str(obj.get('/ColorSpace'))=='/DeviceRGB':
                    width=int(obj['/Width']);height=int(obj['/Height']);assert obj['/BitsPerComponent']==8;rgb=obj.get_data();assert len(rgb)==width*height*3
                    alpha=obj['/SMask'].get_object().get_data() if '/SMask' in obj else bytes([255])*(width*height);assert len(alpha)==width*height
                    data=bytes(c for i in range(width*height) for c in (*rgb[i*3:i*3+3],alpha[i]));values.add((width,height,hashlib.sha256(data).hexdigest()))
        for page in pdf.pages:visit(page['/Resources'])
        return values
    def compare_product(label,reference):
        pixel_map={hashlib.sha256(p.read_bytes()).hexdigest():(size[0],size[1],hashlib.sha256(data).hexdigest()) for _,original,control,size,data in assets for p in[original,control]}
        left_occ=ofd_image_occurrences(w/(label+'.ofd'),pixel_map);right_occ=ofd_image_occurrences(w/(reference+'.ofd'),pixel_map);assert left_occ==right_occ
        left=PdfReader(w/(label+'.pdf'));right=PdfReader(w/(reference+'.pdf'));assert len(left.pages)==len(right.pages)==len(left_occ)
        for i,(page,other) in enumerate(zip(left.pages,right.pages)):
            one=pdf_page_signature(left,page);two=pdf_page_signature(right,other);assert one==two,(label,i+1,'PDF image occurrence, geometry or text mismatch')
            assert len(one['imagePaintOccurrences'])==len(left_occ[i]),(label,i+1,'OFD/PDF image occurrence count')
        pixel_rows=[]
        for page in range(1,len(left.pages)+1):
            for name in[label,reference]:run(['render',w/(name+'.ofd'),page,240,200,w/(name+'-comparison-native'+str(page)+'.png')])
            actual=rgba(w/(label+'-comparison-native'+str(page)+'.png'));expected=rgba(w/(reference+'-comparison-native'+str(page)+'.png'));assert actual==expected
            pixel_rows.append({'renderer':'native','page':page,'tolerance':0,'differentChannels':0})
        for tool in['pdftocairo','pdftoppm']:
            for name in[label,reference]:run(['/usr/bin/'+tool,'-png','-r','50.8',w/(name+'.pdf'),w/(tool+'-comparison-'+name)],external=True)
            for page in range(1,len(left.pages)+1):
                actual=rgba(w/(tool+'-comparison-'+label+'-'+str(page)+'.png'));expected=rgba(w/(tool+'-comparison-'+reference+'-'+str(page)+'.png'));assert actual==expected
                pixel_rows.append({'renderer':tool,'page':page,'tolerance':0,'differentChannels':0})
        report.setdefault('editedSemanticAndPixelControls',[]).append({'product':label,'pages':len(left.pages),'perPageImageOccurrences':[len(x) for x in left_occ],'perOccurrenceOFDGeometryAndDecodedRGBAEqual':True,'perOccurrencePDFMatrixOpacityClipAndDecodedRGBAlphaEqual':True,'rawOrderedUnicodeAndTextGeometryEqual':True,'pixelControls':pixel_rows,'wholePDFByteIdentityRequired':False})
    try:
        assets=[];pillow_controls=[]
        for kind in [0,3]:
            for depth in [1,2,4]:
                name=('g' if kind==0 else 'p')+str(depth);data,expected,size,chunks=fixture(kind,depth);path=inputs/(name+'.png');path.write_bytes(data)
                pillow_matches=rgba(path)==(size,expected)
                if not pillow_matches:
                    # Pillow12.3 leaves raw low-depth tRNS=1 unscaled while
                    # expanding gray pixels to8 bits. Keep this exact observed
                    # reference defect separate from the unchanged sample oracle.
                    assert kind==0 and depth in(2,4)
                    actual=rgba(path)[1]
                    assert all(v==expected[i] or i%4==3 and expected[i]==0 and v==255 for i,v in enumerate(actual))
                control=inputs/(name+'-rgba.png');Image.frombytes('RGBA',size,expected).save(control)
                decoded=w/(name+'-decoded.png');run(['decode-png',path,decoded]);assert rgba(decoded)==(size,expected);assets.append((name,path,control,size,expected));pillow_controls.append({'name':name,'sourcePillowRGBAExact':pillow_matches,'publishedDecodeRGBAExact':True,'width':size[0],'height':size[1]})
        high=[]
        for depth in [1,2,4,8]:
            data,expected,size,_=fixture(0,depth,high=True);path=inputs/('high'+str(depth)+'.png');path.write_bytes(data);decoded=w/('high'+str(depth)+'-decoded.png');run(['decode-png',path,decoded]);assert rgba(decoded)==(size,expected);high.append({'depth':depth,'specMaskedRGBAExact':True,'PillowSourceMatchesSpec':rgba(path)==(size,expected)})
        sentinel=w/'existing.png';sentinel.write_bytes(b'keep-original');run(['decode-png',assets[0][1],sentinel],1);assert sentinel.read_bytes()==b'keep-original'
        bads={};_,_,_,base=fixture(3,2)
        bads['crc']=encode(base)[:-1]+bytes([encode(base)[-1]^1]);bads['truncated']=encode(base)[:-1]
        swapped=base.copy();swapped[1],swapped[2]=swapped[2],swapped[1];bads['order']=encode(swapped)
        bads['missing-palette']=encode([e for e in base if e[0]!=b'PLTE']);bads['too-many-alpha']=encode([(n,b'\x00'*4 if n==b'tRNS' else v) for n,v in base])
        bads['palette-over-depth']=encode([(n,struct.pack('>IIBBBBB',17,5,1,3,0,0,0) if n==b'IHDR' else v) for n,v in base])
        bads['bad-deflate']=encode([(n,b'bad-zlib' if n==b'IDAT' else v) for n,v in base])
        for label,at,value in [('interlace',12,1),('depth16',8,16)]:
            changed=base.copy();header=bytearray(changed[0][1]);header[at]=value;changed[0]=(b'IHDR',bytes(header));bads[label]=encode(changed)
        changed=base.copy();header=bytearray(changed[0][1]);header[:8]=struct.pack('>II',4*1024*1024,2);changed[0]=(b'IHDR',bytes(header));bads['pixel-budget']=encode(changed)
        for name,data in bads.items():
            path=inputs/('bad-'+name+'.png');path.write_bytes(data);out=w/('bad-'+name+'-output.png');run(['decode-png',path,out],1);assert not out.exists()
        header=[{'text':'编号'},{'text':'中文图片'}];rows=[header]
        for i,(name,*_) in enumerate(assets,1):rows.append([{'text':str(i)+' '+name},{'text':'','content':[{'text':'中文表格自动分页，内容不能丢失。'},{'image':{'resource':i,'width':48,'height':16,'alignment':'center'}}]}])
        plan={'rows':rows,'columnWeights':[1,3],'style':{'font':1,'size':4},'page':{'width':120,'height':100,'left':8,'top':8,'right':8,'bottom':8},'padding':1.5,'repeatHeader':True,'info':{'docId':'owned-packed64','title':'中文表格'}}
        wide=save('input.json',plan);narrow=copy.deepcopy(plan);narrow['page'].update(width=95,height=82);narrow_path=save('narrow-input.json',narrow)
        for name,input_path,control in [('source',wide,False),('control',wide,True),('narrow',narrow_path,False),('repeat',wide,False)]:
            images=[p[2 if control else 1] for p in assets];args=['layout-table',input_path,w/(name+'.ofd'),font]
            for image in images:args +=['--image',image]
            run(args)
            if name!='repeat':run(['convert-pdf',w/(name+'.ofd'),w/(name+'.pdf')])
        assert(w/'source.ofd').read_bytes()==(w/'repeat.ofd').read_bytes();assert(w/'source.pdf').read_bytes()==(w/'control.pdf').read_bytes()
        pages=len(PdfReader(w/'source.pdf').pages);narrow_pages=len(PdfReader(w/'narrow.pdf').pages);assert pages>1 and narrow_pages>=pages
        source_text=''.join(''.join(page.extract_text().split()) for page in PdfReader(w/'source.pdf').pages);assert source_text.count('中文表格自动分页，内容不能丢失。')==6 and source_text.count('编号')==pages
        expected_images={(size[0],size[1],hashlib.sha256(data).hexdigest()) for _,_,_,size,data in assets};assert pdf_images(w/'source.pdf')==expected_images
        for page in range(1,pages+1):
            for name in ['source','control']:run(['render',w/(name+'.ofd'),page,240,200,w/(name+str(page)+'.png')])
            assert rgba(w/('source'+str(page)+'.png'))==rgba(w/('control'+str(page)+'.png'))
        for tool in ['pdftocairo','pdftoppm']:
            for name in ['source','control']:run(['/usr/bin/'+tool,'-png','-r','50.8',w/(name+'.pdf'),w/(tool+'-'+name)],external=True)
            for page in range(1,pages+1):assert rgba(w/(tool+'-source-'+str(page)+'.png'))==rgba(w/(tool+'-control-'+str(page)+'.png'))
        edit=save('edit.json',{'modificationDate':'2026-10-30','operations':[{'action':'duplicate','page':1,'before':2},{'action':'rotate','page':2,'degrees':90}]})
        for name in ['source','control']:
            out='edited' if name=='source' else 'edited-control';run(['edit-ofd',edit,w/(out+'.ofd'),w/(name+'.ofd')]);run(['convert-pdf',w/(out+'.ofd'),w/(out+'.pdf')])
        compare_product('edited','edited-control')
        ann=save('add-annotation.json',{'ModificationDate':'2026-10-30','Operations':[{'Action':'add-image','Page':1,'Boundary':[90,8,16,6],'Creator':'Owned PNG sample','LastModDate':'2026-10-30','Image':1,'Alpha':191}]})
        for name in ['source','control']:
            out='annotated' if name=='source' else 'annotated-control';run(['edit-annots',ann,w/(out+'.ofd'),w/(name+'.ofd'),assets[-1][1 if name=='source' else 2]]);run(['inspect-annots',w/(out+'.ofd')]);run(['convert-pdf',w/(out+'.ofd'),w/(out+'.pdf'),'--flatten-annotations'])
        compare_product('annotated','annotated-control');run(['convert-pdf',w/'annotated.ofd',w/'no-implicit-flatten.pdf'],1);assert not(w/'no-implicit-flatten.pdf').exists()
        for name in ['source','control']:
            out='merged' if name=='source' else 'merged-control';annotated='annotated' if name=='source' else 'annotated-control';edited='edited' if name=='source' else 'edited-control';run(['merge-ofd',w/(out+'.ofd'),w/(annotated+'.ofd'),w/(edited+'.ofd')]);run(['convert-pdf',w/(out+'.ofd'),w/(out+'.pdf'),'--flatten-annotations'])
        compare_product('merged','merged-control');assert len(PdfReader(w/'merged.pdf').pages)==pages*2+1;assert pdf_images(w/'merged.pdf')==expected_images
        invalid=inputs/'bad-pixel-budget.png';args=['layout-table',wide,w/'bad-layout.ofd',font]
        for i,asset in enumerate(assets):args +=['--image',invalid if i==0 else asset[1]]
        run(args,1);assert not(w/'bad-layout.ofd').exists()
        with zipfile.ZipFile(w/'source.ofd') as z:
            assert z.testzip() is None;payloads=[z.read(n) for n in z.namelist() if n.endswith('.png')];assert set(payloads)=={p.read_bytes() for _,p,_,_,_ in assets}
        report.update(functionalPassed=True,pillowAndPublishedPixels=pillow_controls,highTransparencySpecControls=high,sourcePages=pages,narrowPages=narrow_pages,editedPages=pages+1,mergedPages=pages*2+1,sourceOrderedTextAndRepeatedHeaderVerified=True,sourcePayloadsRetainedExactly=True,PDFDecodedRGBAndAlphaEqualIndependentSixSources=True,uneditedPDFBytesEqualRGBAControl=True,editedProductsSemanticAndPixelsEqualRGBAControls=True,nativeAndCairoSplashPixelTolerance=0,expectedNegativeCLI=len(bads)+3)
    except BaseException as error:report['error']=type(error).__name__+': '+str(error);raise
    finally:(w/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')


if __name__=='__main__':main()
