#!/usr/bin/env python3
"""Offline actual body deletion, independent XML/PDF/pixels; no redaction claim."""
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

def run(published,output,publication_accepted=True):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');ns='{http://www.ofdspec.org/2016}'
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    def call(label,args,expected=0):
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr);calls.append(dict(label=label,args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr;return r
    def zipedit(source,dest,transform):
        with zipfile.ZipFile(source)as src,zipfile.ZipFile(dest,'w',zipfile.ZIP_DEFLATED)as dst:
            for i in src.infolist():dst.writestr(i.filename,transform(i.filename,src.read(i)))
    call('create',['create-container-sample',font,output/'base.ofd','--baseline'])
    with zipfile.ZipFile(output/'base.ofd')as z:
        document='Doc_0/Document.xml';doc=E.fromstring(z.read(document));pagepath='Doc_0/'+doc.find(ns+'Pages')[0].get('BaseLoc')
    selected={}
    def grouped(name,data):
        if name==document:
            x=E.fromstring(data);x.find(ns+'CommonData').find(ns+'MaxUnitID').text='9002';return E.tostring(x,encoding='utf-8')
        if name!=pagepath:return data
        x=E.fromstring(data);layer=x.find(ns+'Content').find(ns+'Layer');body=list(layer);selected.update(text=next(e.get('ID')for e in body if e.tag==ns+'TextObject'),image=next(e.get('ID')for e in body if e.tag==ns+'ImageObject'),path='9001')
        for item in body:layer.remove(item)
        group=E.SubElement(layer,ns+'PageBlock',ID='9002')
        for item in body:group.append(item)
        p=E.SubElement(group,ns+'PathObject',ID='9001',Boundary='90 40 10 10',Stroke='false',Fill='true');E.SubElement(p,ns+'FillColor',Value='255 0 0');E.SubElement(p,ns+'AbbreviatedData').text='M 0 0 L 10 0 L 10 10 L 0 10 C'
        return E.tostring(x,encoding='utf-8')
    zipedit(output/'base.ofd',output/'source.ofd',grouped);sourcehash=hashlib.sha256((output/'source.ofd').read_bytes()).hexdigest()
    def plan(name,ops):
        p=output/(name+'.json');p.write_text(json.dumps(dict(operations=ops,modificationDate='2026-11-02')));return p
    allids=[int(selected[k])for k in['text','image','path']]
    ops=[dict(action='remove-object',page=1,object=i)for i in allids];call('remove',['edit-ofd',plan('remove',ops),output/'removed.ofd',output/'source.ofd'])
    # Independent expected input: remove the selected nodes by QName/ID only.
    def expected(name,data):
        if name!=pagepath:return data
        x=E.fromstring(data)
        for parent in x.iter():
            for child in list(parent):
                if child.tag in[ns+'TextObject',ns+'PathObject',ns+'ImageObject']and child.get('ID')in selected.values():parent.remove(child)
        return E.tostring(x,encoding='utf-8')
    zipedit(output/'source.ofd',output/'expected.ofd',expected)
    with zipfile.ZipFile(output/'removed.ofd')as z:
        doc=E.fromstring(z.read(document));newpage='Doc_0/'+doc.find(ns+'Pages')[0].get('BaseLoc');x=E.fromstring(z.read(newpage));assert not any(e.tag in[ns+'TextObject',ns+'PathObject',ns+'ImageObject',ns+'CompositeObject']for e in x.iter());assert len(list(x.iter(ns+'PageBlock')))==1
        # Retention is deliberate proof that object removal is not secure erasure.
        resources=[z.read(n)for n in z.namelist()if n.endswith('.png')];assert resources
        with zipfile.ZipFile(output/'source.ofd')as source:assert any(source.read(n)in resources for n in source.namelist()if n.endswith('.png'))
    for label in['source','removed','expected']:
        call(label+'-pdf',['convert-pdf',output/(label+'.ofd'),output/(label+'.pdf')]);call(label+'-native',['render',output/(label+'.ofd'),1,240,160,output/(label+'.png')])
    pixels=Image.open(output/'removed.png').convert('RGB');reference=Image.open(output/'expected.png').convert('RGB');assert pixels.size==reference.size==(240,160)and pixels.tobytes()==reference.tobytes()and set(pixels.tobytes())=={255}
    assert Image.open(output/'source.png').convert('RGB').getpixel((60,100))==(255,0,0)
    texts={}
    for label in['source','removed','expected']:
        with PdfReader(output/(label+'.pdf'))as pdf:texts[label]=[(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages];assert len(pdf.pages)==2
    assert texts['source']==['中文测试','中文']and texts['removed']==texts['expected']==['','中文']
    # Partial deletion preserves siblings and source order, then survives page/merge edits.
    partial=[dict(action='remove-object',page=1,object=int(selected['image']))];call('partial',['edit-ofd',plan('partial',partial),output/'partial.ofd',output/'source.ofd'])
    call('partial-native',['render',output/'partial.ofd',1,240,160,output/'partial.png']);partialpng=Image.open(output/'partial.png').convert('RGB');assert partialpng.getpixel((60,100))==(255,255,255)and partialpng.getpixel((190,90))==(255,0,0)
    call('rotate-copy',['edit-ofd',plan('rotate-copy',[dict(action='rotate',page=1,degrees=90),dict(action='duplicate',page=1,before=3)]),output/'edited.ofd',output/'partial.ofd'])
    call('merge',['merge-ofd',output/'merged.ofd',output/'edited.ofd',output/'removed.ofd']);call('merged-pdf',['convert-pdf',output/'merged.ofd',output/'merged.pdf'])
    with PdfReader(output/'merged.pdf')as pdf:assert len(pdf.pages)==5 and[(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages]==['中文测试','中文','中文测试','','中文']
    original=hashlib.sha256((output/'removed.ofd').read_bytes()).hexdigest();call('overwrite',['edit-ofd',output/'remove.json',output/'removed.ofd',output/'source.ofd'],1);assert hashlib.sha256((output/'removed.ofd').read_bytes()).hexdigest()==original
    for label,operations in [('repeat',[ops[0],ops[0]]),('unknown',[dict(action='remove-object',page=1,object=999999)]),('after-delete',[ops[0],dict(action='transform-object',page=1,object=allids[0],matrix=[1,0,0,1,1,0])])]:
        dest=output/(label+'.ofd');call(label,['edit-ofd',plan(label,operations),dest,output/'source.ofd'],1);assert not dest.exists()
    def signed(name,data):
        if name!='OFD.xml':return data
        x=E.fromstring(data);E.SubElement(x.find(ns+'DocBody'),ns+'Signatures').text='must-not-follow.xml';return E.tostring(x,encoding='utf-8')
    zipedit(output/'source.ofd',output/'signed.ofd',signed);call('signed',['edit-ofd',output/'remove.json',output/'signed-out.ofd',output/'signed.ofd'],1);assert not(output/'signed-out.ofd').exists()
    assert hashlib.sha256((output/'source.ofd').read_bytes()).hexdigest()==sourcehash and not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    report=dict(passed=True,actualPublishedCLI=publication_accepted,diagnosticBuildOutput=not publication_accepted,actualChinesePages=2,mergedPages=5,independentXMLRemovalControl=True,nativeFullFrameExact=True,independentPDFTextExact=True,partialImageAndPathPixelPositionsExact=True,retainedUnusedImageBytesProveNotRedaction=True,emptyPageBlockPreserved=True,sourceBytesUnchanged=True,repeatUnknownAfterDeleteSignedAndOverwriteRefused=True,HTMLProbeCalls=0,browserCalls=0,oldVisualGatesChanged=False,fullVisualAcceptancePassed=False,calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--diagnostic-build-output',action='store_true');a=p.parse_args();run(a.published.resolve(),a.output.resolve(),not a.diagnostic_build_output)
