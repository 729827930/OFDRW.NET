#!/usr/bin/env python3
"""Actual local published writer navigation; independent ZIP/XML, PDF and native controls."""
import argparse,hashlib,json,os,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader

def run(published,output,legacy_baseline=None):
    output.mkdir(mode=0o700);clean=output/'clean';clean.mkdir();calls=[]
    font=Path(__file__).resolve().parents[1]/'Ofdrw.Tests/Fixtures/LicensedFonts/OfdrwTestCJK-Regular.otf'
    env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false');ns='{http://www.ofdspec.org/2016}';k=72/25.4
    def call(label,args,expected=0):
        r=subprocess.run([str(published/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180)
        (output/(label+'.stdout')).write_bytes(r.stdout);(output/(label+'.stderr')).write_bytes(r.stderr);calls.append(dict(label=label,args=list(map(str,args)),exitCode=r.returncode,expected=expected));assert r.returncode==expected and b'Unhandled exception'not in r.stderr;return r
    call('source',['create-navigation-sample',font,output/'source.ofd']);call('body',['create-navigation-sample',font,output/'body.ofd','--body-only'])
    with zipfile.ZipFile(output/'source.ofd')as z,zipfile.ZipFile(output/'body.ofd')as plain:
        assert z.namelist()==plain.namelist()
        for name in z.namelist():
            if name!='Doc_0/Document.xml':assert z.read(name)==plain.read(name)
        doc=E.fromstring(z.read('Doc_0/Document.xml'));body=E.fromstring(plain.read('Doc_0/Document.xml'));pageids=[p.get('ID')for p in doc.find(ns+'Pages')]
        for child in list(doc):
            if child.tag in[ns+'Bookmarks',ns+'Outlines']:doc.remove(child)
        assert E.tostring(doc)==E.tostring(body)
        nav=E.fromstring(z.read('Doc_0/Document.xml'));books=nav.find(ns+'Bookmarks');assert [b.get('Name')for b in books]==['简介','章节']
        assert [b.find(ns+'Dest').get('PageID')for b in books]==pageids
        outlines=nav.find(ns+'Outlines');assert outlines[0].get('Expanded')=='false'and len(outlines[0].findall(ns+'OutlineElem'))==4
        assert all(a.get('Event')=='CLICK'and len(a)==1 and a[0].tag==ns+'Goto'for a in outlines.iter(ns+'Action'))
    for label in ['source','body']:
        call(label+'-pdf',['convert-pdf',output/(label+'.ofd'),output/(label+'.pdf')])
        for page in [1,2]:call(label+'-png'+str(page),['render',output/(label+'.ofd'),page,240,160,output/(label+str(page)+'.png')])
    for page in [1,2]:assert Image.open(output/('source'+str(page)+'.png')).tobytes()==Image.open(output/('body'+str(page)+'.png')).tobytes()
    def text(pdf):return [(p.extract_text()or'').replace(' ','').strip()for p in pdf.pages]
    def titles(items):
        result={}
        for item in items:
            if isinstance(item,list):result.update(titles(item))
            else:result[str(item.title)]=item
        return result
    with PdfReader(output/'source.pdf')as pdf:
        assert text(pdf)==['中文测试','中文'];dest=pdf.named_destinations['章节'];assert pdf.get_destination_page_number(dest)==1 and dest.typ=='/XYZ'and float(dest.left)==15*k and float(dest.top)==67*k and float(dest.zoom)==1.5
        assert pdf.get_destination_page_number(pdf.named_destinations['简介'])==0
        outline=titles(pdf.outline);assert set(outline)=={'目录','中文章节','水平','垂直','区域','开始'}
        assert outline['水平'].typ=='/FitH'and float(outline['水平'].top)==60*k and outline['垂直'].typ=='/FitV'and float(outline['垂直'].left)==10*k
        rect=outline['区域'];assert rect.typ=='/FitR'and list(map(float,[rect.left,rect.bottom,rect.right,rect.top]))==[10*k,47*k,45*k,77*k]
        assert pdf.trailer['/Root']['/Outlines']['/First']['/Count']==-4
    plan=output/'edit.json';plan.write_text(json.dumps(dict(operations=[dict(action='reorder',pages=[2,1]),dict(action='rotate',page=1,degrees=90)],modificationDate='2026-11-02')))
    call('edit',['edit-ofd',plan,output/'edited.ofd',output/'source.ofd']);call('edited-pdf',['convert-pdf',output/'edited.ofd',output/'edited.pdf'])
    with PdfReader(output/'edited.pdf')as pdf:
        assert text(pdf)==['中文','中文测试'];dest=pdf.named_destinations['章节'];assert pdf.get_destination_page_number(dest)==0 and float(dest.left)==67*k and float(dest.top)==65*k
        outline=titles(pdf.outline);assert outline['水平'].typ=='/FitH'and float(outline['水平'].top)==60*k and outline['垂直'].typ=='/FitH'and float(outline['垂直'].top)==70*k
        rect=outline['区域'];assert list(map(float,[rect.left,rect.bottom,rect.right,rect.top]))==[47*k,35*k,77*k,70*k]
    call('merge',['merge-ofd',output/'merged.ofd',output/'source.ofd',output/'body.ofd']);call('merged-pdf',['convert-pdf',output/'merged.ofd',output/'merged.pdf'])
    with PdfReader(output/'merged.pdf')as pdf:assert len(pdf.pages)==4 and text(pdf)==['中文测试','中文','中文测试','中文']and pdf.get_destination_page_number(pdf.named_destinations['章节'])==1
    remove=output/'remove.json';remove.write_text(json.dumps(dict(operations=[dict(action='remove',pages=[2])],modificationDate='2026-11-02')))
    call('dangling',['edit-ofd',remove,output/'dangling.ofd',output/'source.ofd'],1);assert not(output/'dangling.ofd').exists()
    call('collision',['merge-ofd',output/'collision.ofd',output/'source.ofd',output/'source.ofd'],1);assert not(output/'collision.ofd').exists()
    old=hashlib.sha256((output/'source.ofd').read_bytes()).hexdigest();call('overwrite',['create-navigation-sample',font,output/'source.ofd'],1);assert hashlib.sha256((output/'source.ofd').read_bytes()).hexdigest()==old
    if legacy_baseline is not None:
        call('legacy-baseline',['create-container-sample',font,output/'legacy-baseline.ofd','--baseline']);assert(output/'legacy-baseline.ofd').read_bytes()==legacy_baseline.read_bytes()
    assert not list(clean.iterdir())and not list(output.glob('.*.tmp'))
    report=dict(passed=True,actualPublishedCLI=True,actualChinesePages=2,mergedPages=4,independentXMLTargetScopeAndPayloadExact=True,independentPDFNamedAndOutlineCoordinatesExact=True,nativeNavigationDoesNotChangeBodyPixels=True,reorderedQuarterTurnTargetsExact=True,legacyBaselineRawOFDExact=legacy_baseline is not None,collisionDanglingAndOverwriteRefused=True,HTMLProbeCalls=0,browserCalls=0,GUIValidated=False,fullVisualAcceptancePassed=False,calls=calls)
    (output/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n');print(json.dumps({k:v for k,v in report.items()if k!='calls'}))
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--legacy-baseline',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.legacy_baseline.resolve()if a.legacy_baseline else None)
