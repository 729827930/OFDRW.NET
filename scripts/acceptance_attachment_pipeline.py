#!/usr/bin/env python3
"""Actual OFD merge/edit → explicit PDF embedding → independent pypdf/Poppler byte extraction.
No attachment is executed. Existing visual failures/tolerances are not changed by these preservation checks.
"""
import argparse,hashlib,io,json,os,pathlib,posixpath,shutil,struct,subprocess,zipfile,zlib,xml.etree.ElementTree as ET
from pypdf import PdfReader
from PIL import Image
p=argparse.ArgumentParser();p.add_argument('--published',type=pathlib.Path,required=True);p.add_argument('--dotnet-root',type=pathlib.Path,required=True);p.add_argument('--work-dir',type=pathlib.Path,required=True);a=p.parse_args();root=pathlib.Path(__file__).resolve().parent.parent;work=a.work_dir.resolve();work.mkdir(parents=True,exist_ok=False);clean=work/'clean';clean.mkdir();empty=work/'empty-path';empty.mkdir();env={'PATH':str(empty),'DOTNET_ROOT':str(a.dotnet_root.resolve()),'LANG':'C.UTF-8'};exe=a.published.resolve()/'Ofdrw.Cli';q='{http://www.ofdspec.org/2016}';report={'passed':False,'checks':[],'fullLibraryVisualAcceptancePassed':False,'windowsTested':False,'macosTested':False}
sha=lambda data:hashlib.sha256(data).hexdigest()
def run(args,expected=0,native=True,cwd=clean):
    cmd=[str(exe),*map(str,args)]if native else list(map(str,args));r=subprocess.run(cmd,cwd=cwd,env=env if native else os.environ,capture_output=True,text=True,timeout=120);report['checks'].append({'command':cmd,'exitCode':r.returncode,'expectedExitCode':expected,'stderr':r.stderr});assert r.returncode==expected and'Unhandled exception'not in r.stderr,(cmd,r.stdout,r.stderr);return r
def plan(name,operations,attachment=False):
    path=work/(name+'.json');value={'Operations':operations}if attachment else{'modificationDate':'2026-10-28','operations':operations};path.write_text(json.dumps(value,ensure_ascii=False,indent=2)+'\n');return path
def info(file):return json.loads(run(['inspect-attachments',file]).stdout)
def payloads(file):
    rows=info(file)
    with zipfile.ZipFile(file)as z:
        assert z.testzip()is None
        return [(row,None if row['PartPath']is None else z.read(row['PartPath']))for row in rows]
def rewrite(source,target,fn):
    with zipfile.ZipFile(source)as z,zipfile.ZipFile(target,'w',zipfile.ZIP_DEFLATED)as out:
        for name in z.namelist():out.writestr(name,fn(name,z.read(name)))
def verify_pdf(path,source,expected_pages):
    expected=payloads(source);pdf=PdfReader(path,strict=True);assert len(pdf.pages)==expected_pages
    pairs=pdf.trailer['/Root']['/Names']['/EmbeddedFiles']['/Names'];assert len(pairs)==2*len(expected);keys=[str(k)for k in pairs[::2]];assert len(set(keys))==len(keys);assert [k.encode('utf-16-be')for k in keys]==sorted(k.encode('utf-16-be')for k in keys)
    assert list(pdf.attachments)==keys # UF equals its name-tree key: no duplicate extraction aliases.
    detach=work/('detached-'+path.stem);detach.mkdir();run(['pdfdetach','-saveall','-o',detach,path],native=False)
    references=[];verified=[]
    for i,((row,data),reference)in enumerate(zip(expected,pairs[1::2]),1):
        fs=reference.get_object();name=str(fs['/UF']);assert name==keys[i-1]and name.startswith(f'{i:04}-')and'/'not in name and'\\'not in name and':'not in name and'..'not in name
        assert str(fs['/Desc'])==row['Metadata']['Name'];xml=ET.fromstring(str(fs['/OfdAttachment']['/XML']));meta=row['Metadata'];assert xml.attrib['ID']==meta['Id']and xml.attrib['Name']==meta['Name']and xml.attrib['Usage']==meta['Usage'];assert(xml.attrib['Visible']=='true')==meta['Visible']
        for attr,field in [('Format','Format'),('CreationDate','CreationDate'),('ModDate','ModificationDate')]:assert xml.attrib.get(attr)==meta[field]
        if meta['SizeKiB']is None:assert'Size'not in xml.attrib
        else:assert float(xml.attrib['Size'])==meta['SizeKiB']
        assert xml.find(q+'FileLoc').text==meta['FileLocation'];assert int(fs['/OfdAttachment']['/Order'])==i
        stream=fs['/EF']['/F'];assert stream.get_data()==data and fs['/EF']['/UF'].get_data()==data;assert stream['/Params']['/Size']==len(data);assert'/Subtype'not in stream
        assert pdf.attachments[name]==[data];assert(detach/name).read_bytes()==data
        if data:assert zlib.decompress(stream._data)==data
        else:assert'/Filter'not in stream and stream._data==b''
        references.append(fs['/EF'].raw_get('/F').idnum);verified.append({'key':name,'id':meta['Id'],'bytes':len(data),'sha256':sha(data)})
    assert len(set(references))==len(set(sha(data)for _,data in expected));assert len(list(detach.iterdir()))==len(expected);assert not any(key in pdf.trailer['/Root']for key in ['/OpenAction','/AA','/AF'])
    return {'pages':len(pdf.pages),'attachments':verified,'distinctStreams':len(set(references)),'popplerAndPypdfBytesExact':True}
try:
    samples=root/'samples/documents/attachments';base=root/'samples/documents/text-annotations/edited.ofd';sourceA=samples/'edited.ofd';sourceB=work/'source-b.ofd';(work/'empty.bin').write_bytes(b'')
    add=plan('source-b-plan',[{'Action':'add','Id':'second-report','Name':'updated.txt','Format':'not a MIME','Payload':0,'CreationDate':'2026-10-28','Visible':False,'Usage':'report'}, {'Action':'add','Id':'second-pdf','Name':'参考改名.pdf','Format':'PDF','Payload':1}, {'Action':'add','Id':'zero','Name':'../empty.bin','Payload':2}],attachment=True)
    run(['edit-attachments',add,sourceB,base,samples/'replacement.txt',samples/'reference.pdf',work/'empty.bin']);merged=work/'merged.ofd';run(['merge-ofd',merged,sourceA,sourceB]);run(['merge-ofd',work/'merged-repeat.ofd',sourceA,sourceB]);assert merged.read_bytes()==(work/'merged-repeat.ofd').read_bytes()
    inputs=payloads(sourceA)+payloads(sourceB);merged_entries=payloads(merged);assert [r['Metadata']['Id']for r,_ in inputs]==[r['Metadata']['Id']for r,_ in merged_entries]
    for(old,oldbytes),(new,newbytes)in zip(inputs,merged_entries):assert {k:v for k,v in old['Metadata'].items()if k!='FileLocation'}=={k:v for k,v in new['Metadata'].items()if k!='FileLocation'}and oldbytes==newbytes
    assert len(set(r['PartPath']for r,_ in merged_entries))==3
    edit=plan('page-plan',[{'action':'duplicate','page':1,'before':2},{'action':'move','page':7,'to':1},{'action':'remove','pages':[3]},{'action':'rotate','page':2,'degrees':90}]);edited=work/'edited.ofd';run(['edit-ofd',edit,edited,merged]);assert[(r['Metadata']['Id'],data)for r,data in payloads(edited)]==[(r['Metadata']['Id'],data)for r,data in merged_entries]
    overlay=plan('overlay-plan',[{'action':'overlay','page':1,'source':2,'sourcePage':1,'dx':2,'dy':1,'annotationLayers':True}]);over=work/'overlay.ofd';run(['edit-ofd',overlay,over,sourceA,sourceB]);assert [r['Metadata']['Id']for r,_ in payloads(over)]==[r['Metadata']['Id']for r,_ in merged_entries]
    registry=plan('registry-plan',[{'action':'insert','source':2,'pages':[1],'before':4},{'action':'remove','pages':[1,2,3]},{'action':'rotate','page':1,'degrees':90}]);retained=work/'registry.ofd';run(['edit-ofd',registry,retained,sourceA,sourceB]);assert [r['Metadata']['Id']for r,_ in payloads(retained)]==[r['Metadata']['Id']for r,_ in merged_entries]
    report['pdfs']={}
    for source,name,pages in [(sourceA,'source-a',3),(merged,'merged',6),(edited,'edited',6),(over,'overlay',3),(retained,'registry',1)]:
        pdf=work/(name+'.pdf');run(['convert-pdf',source,pdf,'--flatten-annotations','--embed-attachments']);report['pdfs'][name]=verify_pdf(pdf,source,pages)
    before=PdfReader(samples/'reference.pdf',strict=True);after=PdfReader(work/'source-a.pdf',strict=True);assert[page.extract_text()for page in before.pages]==[page.extract_text()for page in after.pages]
    # Embedding changes catalog resources, never the body. Independent same-backend whole buffers remain exact.
    for tool in ['pdftoppm','pdftocairo']:
        for file,label in [(samples/'reference.pdf','before'),(work/'source-a.pdf','after')]:run([tool,'-f','1','-singlefile','-scale-to-x','400','-scale-to-y','320','-png',file,work/(tool+'-'+label)],native=False)
        assert Image.open(work/(tool+'-before.png')).convert('RGB').tobytes()==Image.open(work/(tool+'-after.png')).convert('RGB').tobytes()
    run(['render',sourceA,1,400,320,work/'source-a.png']);run(['render',merged,1,400,320,work/'merged-first.png']);assert(work/'source-a.png').read_bytes()==(work/'merged-first.png').read_bytes()
    for opts in [[],['--flatten-annotations'],['--embed-attachments']]:run(['convert-pdf',merged,work/'no-consent.pdf',*opts],expected=1);assert not(work/'no-consent.pdf').exists()
    run(['merge-ofd',work/'collision.ofd',sourceA,sourceA],expected=1);assert not(work/'collision.ofd').exists()
    run(['edit-ofd',overlay,work/'collision-edit.ofd',sourceA,sourceA],expected=1);assert not(work/'collision-edit.ofd').exists()
    before_bytes=(work/'edited.pdf').read_bytes();run(['convert-pdf',merged,work/'edited.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert(work/'edited.pdf').read_bytes()==before_bytes
    # Metadata-only is not a zero-byte payload; hiding does not permit omission.
    meta=work/'metadata-only.ofd'
    def metadata_only(name,data):
        if name.endswith('Attachments.xml')and'/Attachments/'in name:
            x=ET.fromstring(data);x[0].remove(x[0].find(q+'FileLoc'));x[0].set('Visible','false');return ET.tostring(x)
        return data
    rewrite(merged,meta,metadata_only);run(['convert-pdf',meta,work/'meta.pdf','--flatten-annotations','--embed-attachments'],expected=1);assert not(work/'meta.pdf').exists()
    # Portable owned corrupt controls: valid payload streams with deliberately stale CRC in both headers.
    # This gate cannot pass merely because a prior local recovery directory is absent.
    for method,compression in [('stored',zipfile.ZIP_STORED),('deflated',zipfile.ZIP_DEFLATED)]:
        buffer=io.BytesIO()
        with zipfile.ZipFile(sourceB)as source,zipfile.ZipFile(buffer,'w',compression=compression)as out:
            for name in source.namelist():out.writestr(name,source.read(name))
        data=bytearray(buffer.getvalue());path=inputs[2][0]['PartPath']
        with zipfile.ZipFile(io.BytesIO(data))as archive:
            offset=archive.start_dir;payload=archive.getinfo(path);newcrc=payload.CRC^0x80
            for _ in archive.infolist():
                assert data[offset:offset+4]==b'PK\x01\x02';n,e,c=struct.unpack_from('<HHH',data,offset+28);name=bytes(data[offset+46:offset+46+n]).decode('utf-8')
                if name==path:struct.pack_into('<I',data,offset+16,newcrc);break
                offset+=46+n+e+c
            else:raise AssertionError('Payload central directory missing')
            struct.pack_into('<I',data,payload.header_offset+14,newcrc)
        bad=work/(method+'-owned-stale-crc.ofd');bad.write_bytes(data)
        with zipfile.ZipFile(bad)as archive:assert archive.testzip()==path
        for action,target in [('merge-ofd',work/(method+'-owned-bad.ofd')),('convert-pdf',work/(method+'-owned-bad.pdf'))]:
            args=[action,target,bad]if action=='merge-ofd'else[action,bad,target,'--flatten-annotations','--embed-attachments'];result=run(args,expected=1);assert'CRC-32 mismatch'in result.stderr and not target.exists()
    # Existing original24 byte-mutated streams are extra retained regressions when the recovery assets exist.
    report['original24CorruptionFixturesChecked']=[]
    for method in ['stored','deflated']:
        bad=root/'artifacts/local-increment-24/independent/crc-before'/(method+'-stale-crc.ofd')
        if not bad.is_file():continue
        for action,target in [('merge-ofd',work/(method+'-bad.ofd')),('convert-pdf',work/(method+'-bad.pdf'))]:
            args=[action,target,bad]if action=='merge-ofd'else[action,bad,target,'--embed-attachments'];result=run(args,expected=1);assert'CRC-32 mismatch'in result.stderr and not target.exists()
        report['original24CorruptionFixturesChecked'].append(method)
    assert not list(clean.iterdir());report.update(passed=True,functionalAcceptancePassed=True,sourcePayloadAndMetadataPreserved=True,bodyTextAndSameBackendPixelsUnchanged=True,duplicateNamesSafeAndPayloadsShared=True,oldVisualFailuresUnchanged=True)
finally:(work/'acceptance.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
print(json.dumps({'passed':report['passed'],'commands':len(report['checks']),'pdfs':len(report.get('pdfs',{}))}))
