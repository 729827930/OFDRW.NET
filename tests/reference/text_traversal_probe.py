#!/usr/bin/env python3
"""Progressive source receiver, real NDJSON/partial failure and pinned Java traversal."""
import argparse,base64,copy,hashlib,json,os,posixpath,subprocess,zipfile
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
E.register_namespace('ofd','http://www.ofdspec.org/2016')
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    source=root/'samples/documents/source-search/source.ofd';original=source.read_bytes();env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr);return p.stdout
    def traverse(label,plan={},path=source,expected=0):
        p=out/(label+'.json');p.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n');raw=call(label,['traverse-text',path,p],expected);return [json.loads(x)for x in raw.splitlines()]
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    def write(path,values):
        with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    def host_rows(path):
        values=parts(path);docpath=E.fromstring(values['OFD.xml']).find('.//'+N+'DocRoot').text;doc=E.fromstring(values[docpath]);result=[]
        for page,ref in enumerate(doc.find(N+'Pages'),1):
            name=ref.attrib['BaseLoc'];name=name[1:]if name.startswith('/')else posixpath.normpath(posixpath.join(posixpath.dirname(docpath),name));xml=E.fromstring(values[name]);items=[(c.text or'')for t in xml.find(N+'Content').iter(N+'TextObject')for c in t.findall(N+'TextCode')]
            if items:result.append(dict(kind='page',PageNumber=page,DocumentIndex=0,Items=items))
        return result
    before=parts(source);paths=[f'Doc_0/Pages/Page_{i}/Content.xml'for i in range(3)]
    def text(page,values=before):
        xml=E.fromstring(values[paths[page-1]]);return[(code.text or'')for graphic in xml.find(N+'Content').iter(N+'TextObject')for code in graphic.findall(N+'TextCode')]
    expected=[dict(kind='page',PageNumber=p,DocumentIndex=0,Items=text(p))for p in range(1,4)]
    normal=traverse('normal');assert normal[:-1]==expected and normal[-1]['kind']=='summary';s=normal[-1]['Result'];assert s['PageCount']==3 and s['DeliveredPages']==s['NonemptyPages']==3 and s['VisitedObjects']==s['VisitedCodes']==6
    assert normal[-1]['SignatureState']=='NOT_VERIFIED'and normal[-1]['Usage']['Deliveries']==3
    traverse('repeat');assert(out/'normal.stdout').read_bytes()==(out/'repeat.stdout').read_bytes()
    # All data lines independently reconstruct the old literal text exporter bytes.
    call('legacy',['export-text',source,out/'legacy.txt']);assert(out/'legacy.txt').read_bytes()==''.join(v+'\n'for row in expected for v in row['Items']).encode()
    empty=dict(before);x=E.fromstring(empty[paths[1]]);x.find(N+'Content').clear();empty[paths[1]]=E.tostring(x);write(out/'empty-page.ofd',empty)
    skipped=traverse('empty-page',path=out/'empty-page.ofd');assert[p['PageNumber']for p in skipped[:-1]]==[1,3]and skipped[-1]['Result']['PageCount']==3 and skipped[-1]['Result']['NonemptyPages']==2
    one=dict(before);x=E.fromstring(one[paths[1]]);layer=x.find(N+'Content').find(N+'Layer');keep=copy.deepcopy(layer.find(N+'TextObject'));layer.clear();layer.set('ID','15');keep.find(N+'TextCode').text='';layer.append(keep);one[paths[1]]=E.tostring(x);write(out/'empty-code.ofd',one)
    blank=traverse('empty-code',path=out/'empty-code.ofd');assert[p['PageNumber']for p in blank[:-1]]==[1,2,3]and blank[1]['Items']==['']
    alternate=dict(one);alternate[paths[1]]=one[paths[1]].replace(b'ofd:',b'alt:').replace(b'xmlns:ofd=',b'xmlns:alt=')
    assert E.canonicalize(one[paths[1]],rewrite_prefixes=True)==E.canonicalize(alternate[paths[1]],rewrite_prefixes=True)
    write(out/'alternate-prefix.ofd',alternate);alt=traverse('alternate-prefix',path=out/'alternate-prefix.ofd');assert alt==blank
    # The receiver delivers no part of the malformed current page, but cannot retract older pages.
    broken=dict(before);x=E.fromstring(broken[paths[2]]);x.find('.//'+N+'TextObject').set('CharDirection','45');broken[paths[2]]=E.tostring(x);write(out/'late.ofd',broken)
    late=traverse('late',path=out/'late.ofd',expected=1);assert late==expected[:2]and all(r['kind']=='page'for r in late)
    capped=traverse('source-code-cap',dict(limits=dict(extraction=dict(maxCodes=3))),expected=1);assert capped==expected[:1]
    first_len=len((out/'normal.stdout').read_bytes().splitlines(keepends=True)[0]);output=traverse('json-cap',dict(maxJsonBytes=first_len),expected=1);assert output==expected[:1]
    for label,plan in [('page-cap',dict(limits=dict(maxPages=2))),('byte-cap',dict(limits=dict(extraction=dict(maxOutputBytes=1)))),('invalid-work',dict(limits=dict(extraction=dict(maxWork=0)))),('negative-doc',dict(document=-1)),('unknown',dict(includeTemplates=True)),('json-zero',dict(maxJsonBytes=0))]:
        assert traverse(label,plan,expected=1)==[]
    dup=out/'dup.json';dup.write_text('{"document":0,"document":1}');assert not call('duplicate-field',['traverse-text',source,dup],1)
    bad=out/'bad.json';bad.write_text('{"limits":{"maxPages":0}}');assert not call('before-open',['traverse-text',out/'missing.ofd',bad],1);assert b'missing.ofd'not in(out/'before-open.stderr').read_bytes()
    signed=dict(before);x=E.fromstring(signed['OFD.xml']);body=x.find(N+'DocBody');E.SubElement(body,N+'Signatures').text='must-not-follow';alias=copy.deepcopy(body);alias.find(N+'DocInfo').find(N+'DocID').text='alias143';x.append(alias);signed['OFD.xml']=E.tostring(x);write(out/'signed-multi.ofd',signed)
    aliased=traverse('signed-multi',dict(document=1),out/'signed-multi.ofd');assert all(p['DocumentIndex']==1 for p in aliased[:-1])and[ p['Items']for p in aliased[:-1]]==[p['Items']for p in expected]and aliased[-1]['SignatureState']=='NOT_VERIFIED'
    restricted=dict(before);x=E.fromstring(restricted['Doc_0/Document.xml']);perm=E.Element(N+'Permissions');E.SubElement(perm,N+'Export').text='false';x.insert(1,perm);restricted['Doc_0/Document.xml']=E.tostring(x);write(out/'restricted.ofd',restricted);assert traverse('restricted',path=out/'restricted.ofd',expected=1)==[]
    assert b'restrictive Permissions'in(out/'restricted.stderr').read_bytes()
    # Real Chinese source/PDF/native and materialized edit/merge retain source delivery order.
    call('pdf',['convert-pdf',source,out/'source.pdf']);pdf=PdfReader(out/'source.pdf');assert len(pdf.pages)==3 and all('测试'in p.extract_text()for p in pdf.pages);pdf.close()
    call('native',['render',source,1,400,320,out/'source.png']);im=Image.open(out/'source.png').convert('RGB');rgb=im.tobytes();assert im.size==(400,320)and len({rgb[n:n+3]for n in range(0,len(rgb),3)})>1
    call('empty-pdf',['convert-pdf',out/'empty-page.ofd',out/'empty.pdf']);pdf=PdfReader(out/'empty.pdf');assert '中文'in pdf.pages[1].extract_text()and '测试'not in pdf.pages[1].extract_text();pdf.close()
    call('edit',['edit-ofd',source.parent/'edit.json',out/'edited.ofd',source]);edited=traverse('edited',path=out/'edited.ofd');assert len(edited)==5 and edited[:-1]==host_rows(out/'edited.ofd')
    call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);assert len(PdfReader(out/'edited.pdf').pages)==4
    call('merge',['merge-ofd',out/'merged.ofd',source,out/'edited.ofd']);merged=traverse('merged',path=out/'merged.ofd');assert len(merged)==8 and merged[:-1]==host_rows(out/'merged.ofd');assert merged[-1]['Result']['VisitedCodes']==sum(len(p['Items'])for p in host_rows(out/'merged.ofd'))
    call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==7
    assert source.read_bytes()==original
    sample=root/'samples/documents/text-traversal';replay=json.loads((sample/'replay.json').read_text())
    for row in replay['inputs']:
        b=(root/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    for row in replay['outputs']:
        b=(sample/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    raw=call('sample-normal',['traverse-text',source,sample/'plan.json']);assert raw==(sample/'source.ndjson').read_bytes()
    raw=call('sample-limited',['traverse-text',source,sample/'limited-plan.json'],1);assert raw==(sample/'limited.ndjson').read_bytes()and(out/'sample-limited.stderr').read_bytes()==(sample/'limited.stderr').read_bytes()
    java=None
    if not smoke:
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/p/'src/main/java')for p in ['ofdrw-reader','ofdrw-core','ofdrw-pkg']);extractor=upstream/'ofdrw-reader/src/main/java/org/ofdrw/reader/ContentExtractor.java'
        q=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(extractor),str(upstream/'ofdrw-core/src/main/java/org/ofdrw/core/basicStructure/pageObj/layer/PageBlockType.java'),str(Path(__file__).with_name('TextTraversalOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        q=subprocess.run(['/usr/bin/java','-Djava.io.tmpdir='+str(temp),'-cp',str(classes)+os.pathsep+cp,'TextTraversalOracle',str(source),str(out/'empty-page.ofd'),str(out/'empty-code.ofd'),str(out/'alternate-prefix.ofd')],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(q.stdout);(out/'java.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        rows={k:[]for k in ['normal','filtered','emptyPage','emptyCode','alternatePrefix']}
        for line in q.stdout.decode().splitlines():
            label,page,count,values=line.split(' ',3);items=[base64.b64decode(v).decode()for v in values.split(',')];assert len(items)==int(count);rows[label].append((int(page),items))
        assert rows['normal']==[(p['PageNumber'],p['Items'])for p in expected]
        assert rows['emptyPage']==[(p['PageNumber'],p['Items'])for p in skipped[:-1]]and rows['emptyCode']==[(p['PageNumber'],p['Items'])for p in blank[:-1]]
        assert rows['filtered']==[(p,['中文'])for p in [1,2,3]]
        assert rows['alternatePrefix']==[(p['PageNumber'],p['Items'])for p in blank[:-1]if p['PageNumber']!=2]
        assert b'prefix=alt:TextObject supported=false'in q.stderr
        java=dict(originalPinnedContentExtractorActuallyCompiled=True,originalPinnedPageBlockTypeActuallyCompiled=True,originalAlternatePrefixEquivalenceGatePassed=False,managedURIBasedPrefixEquivalencePassed=True,originalPrefixFactoryLimitation='Only ofd: and unprefixed names are recognized in the compiled pinned PageBlockType switch; alternate prefix page text is omitted',actualDefaultAndFilterAndEmptyPageAndEmptyCodeRows=rows,successfulCallbackContentAndOrderMatch=True,fullAPIParityClaimed=False);(out/'java-comparison.json').write_text(json.dumps(java,ensure_ascii=False,indent=2)+'\n')
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,progressiveNDJSONWholeRecordsAndSummaryActuallyVerified=True,laterPageFailureKeepsTwoRecordsAndNoSummary=True,laterCodeAndJSONBudgetFailureKeepsOneRecordAndNoSummary=True,preflightFailuresHaveEmptyStdout=True,independentDirectXMLAndLegacyTextBytesVerified=True,emptyPageSkippedButEmptyStringDelivered=True,signedDocumentAliasIdentityAndPermissionRefusalVerified=True,actualChineseThreePagePDFNativeAndFourPageEditSevenPageMerge=True,visibleTemplateOnSkippedBodyEmptyPageVerified=True,sourceUnchanged=True,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,scope='Host/PageBlock source lists, trusted receiver, progressive side effects, no visible ink/OCR/redaction or constant memory',fullVisualAcceptancePassed=False,olderVisualFailuresInheritedNotRerun=True,signatureState='NOT_VERIFIED',browserCalls=0,pushAttempted=False);(out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
