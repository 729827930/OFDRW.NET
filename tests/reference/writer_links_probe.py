#!/usr/bin/env python3
"""Published writer links: independent XML, PDF annotations, unchanged body pixels and composition."""
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

def run(published,output,legacy_baseline=None,grouped=False):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[];ns='{http://www.ofdspec.org/2016}';k=72/25.4
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        if grouped and args[0]=='create-writer-links':args=[*args,'--grouped']
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr);calls.append(dict(label=label,args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr;return r
    sourceReceipt=json.loads(call('source',['create-writer-links',font,output/'source.ofd']).stdout);assert sourceReceipt['links']==4 and not sourceReceipt['GUIValidated']
    bodyReceipt=json.loads(call('body',['create-writer-links',font,output/'body.ofd','--body-only']).stdout);assert bodyReceipt['links']==0
    with zipfile.ZipFile(output/'source.ofd')as z,zipfile.ZipFile(output/'body.ofd')as plain:
        assert z.testzip()is None and plain.testzip()is None and z.namelist()==plain.namelist();doc=E.fromstring(z.read('Doc_0/Document.xml'));ids=[p.get('ID')for p in doc.find(ns+'Pages')];owners=[];groupDepths=[]
        for name in z.namelist():
            raw=z.read(name);rawBody=plain.read(name)
            if not name.endswith('.xml'):assert raw==rawBody;continue
            xml=E.fromstring(raw);body=E.fromstring(rawBody);parents={child:parent for parent in xml.iter()for child in parent}
            for owner in xml.iter():
                action=owner.find(ns+'Actions')
                if action is None:continue
                assert owner.tag in[ns+'TextObject',ns+'PathObject',ns+'ImageObject']and len(action)==1 and action[0].get('Event')=='CLICK'and len(action[0])==1 and action[0][0].tag==ns+'Goto'and action.find('.//'+ns+'Region')is None
                depth=0;ancestor=parents.get(owner)
                while ancestor is not None:
                    depth+=ancestor.tag==ns+'PageBlock';ancestor=parents.get(ancestor)
                groupDepths.append(depth);owners.append((owner.tag,owner.get('ID'),action));owner.remove(action)
            if name=='Doc_0/Document.xml':
                for child in list(xml):
                    if child.tag==ns+'Bookmarks':xml.remove(child)
            assert E.tostring(xml)==E.tostring(body)
        assert len(owners)==4 and len({v[1]for v in owners})==4
        if grouped:
            assert groupDepths==[1,2,2,1]
            assert sum(1 for name in z.namelist()if name.endswith('Content.xml') for e in E.fromstring(z.read(name)).iter(ns+'PageBlock'))==3
        assert owners[0][2].find('.//'+ns+'Bookmark').get('Name')=='章节'
        assert all(dest.get('PageID')in ids for _,_,action in owners for dest in action.iter(ns+'Dest'))
    for label in ['source','body']:
        call(label+'-pdf',['convert-pdf',output/(label+'.ofd'),output/(label+'.pdf')])
        for page in [1,2]:call(label+'-png'+str(page),['render',output/(label+'.ofd'),page,240,160,output/(label+str(page)+'.png')])
    for page in [1,2]:
        a=Image.open(output/('source'+str(page)+'.png')).convert('RGB');b=Image.open(output/('body'+str(page)+'.png')).convert('RGB');assert a.size==b.size==(240,160)and a.tobytes()==b.tobytes()
    def texts(pdf):return[(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages]
    def annots(pdf,page):return[a.get_object()for a in pdf.pages[page].get('/Annots',[])]
    def check(pdf,page,index,rect,destPage,kind,coordinates):
        a=annots(pdf,page)[index];assert a['/Subtype']=='/Link'and '/A'not in a and list(map(float,a['/Rect']))==[v*k for v in rect]
        d=a['/Dest'];assert d[0]==pdf.pages[destPage].indirect_reference and d[1]==kind
        actual=[None if v is None else float(v)for v in d[2:]];assert actual==coordinates,(actual,coordinates)
    with PdfReader(output/'source.pdf')as pdf:
        assert texts(pdf)==['中文测试','中文']and[len(annots(pdf,p))for p in range(2)]==[3,1]
        check(pdf,0,0,[10,52,110,72],1,'/XYZ',[15*k,67*k,1.5]);check(pdf,0,1,[10,35,40,45],1,'/FitH',[67*k]);check(pdf,0,2,[55,35,75,45],1,'/FitR',[10*k,47*k,45*k,77*k]);check(pdf,1,0,[10,57,60,77],0,'/Fit',[])
    with PdfReader(output/'body.pdf')as pdf:assert texts(pdf)==['中文测试','中文']and all(not annots(pdf,p)for p in range(2))and not pdf.named_destinations
    plan=output/'edit.json';plan.write_text(json.dumps(dict(operations=[dict(action='reorder',pages=[2,1]),dict(action='rotate',page=1,degrees=90)],modificationDate='2026-11-02')))
    call('edit',['edit-ofd',plan,output/'edited.ofd',output/'source.ofd']);call('edited-pdf',['convert-pdf',output/'edited.ofd',output/'edited.pdf'])
    with PdfReader(output/'edited.pdf')as pdf:
        assert texts(pdf)==['中文','中文测试']and[len(annots(pdf,p))for p in range(2)]==[1,3]
        check(pdf,0,0,[57,20,77,70],1,'/Fit',[]);check(pdf,1,0,[10,52,110,72],0,'/XYZ',[67*k,65*k,1.5]);check(pdf,1,1,[10,35,40,45],0,'/FitV',[67*k]);check(pdf,1,2,[55,35,75,45],0,'/FitR',[47*k,35*k,77*k,70*k])
    call('merge',['merge-ofd',output/'merged.ofd',output/'source.ofd',output/'body.ofd']);call('merged-pdf',['convert-pdf',output/'merged.ofd',output/'merged.pdf'])
    with PdfReader(output/'merged.pdf')as pdf:assert texts(pdf)==['中文测试','中文','中文测试','中文']and[len(annots(pdf,p))for p in range(4)]==[3,1,0,0];check(pdf,0,0,[10,52,110,72],1,'/XYZ',[15*k,67*k,1.5])
    remove=output/'remove.json';remove.write_text(json.dumps(dict(operations=[dict(action='remove',pages=[2])],modificationDate='2026-11-02')))
    call('dangling',['edit-ofd',remove,output/'dangling.ofd',output/'source.ofd'],1);assert not(output/'dangling.ofd').exists()
    old=(output/'source.ofd').read_bytes();call('overwrite',['create-writer-links',font,output/'source.ofd'],1);assert(output/'source.ofd').read_bytes()==old
    call('unknown-option',['create-writer-links',font,output/'invalid.ofd','--unknown'],1);assert not(output/'invalid.ofd').exists()
    if legacy_baseline is not None:
        call('legacy',['create-container-sample',font,output/'legacy.ofd','--baseline']);assert(output/'legacy.ofd').read_bytes()==legacy_baseline.read_bytes()
    assert not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    report=dict(passed=True,actualPublishedCLI=True,grouped=grouped,internalLinks=4,independentXMLActionsAndBodyResourcesExact=True,independentPDFLinkRectAndDestinationExact=True,bodyNativePixelsUnchanged=True,editedQuarterTurnAndReorderExact=True,mergedResourceAndTargetRebindingExact=True,danglingOverwriteAndInvalidFlagRefused=True,legacyRawBytesExact=legacy_baseline is not None,HTMLProbeCalls=0,browserCalls=0,GUIValidated=False,fullVisualAcceptancePassed=False,calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--legacy-baseline',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.legacy_baseline.resolve()if a.legacy_baseline else None)
