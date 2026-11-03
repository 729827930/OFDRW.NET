#!/usr/bin/env python3
"""Real selected-page source search and independent wire/Java/Unicode/PDF checks."""
import argparse,copy,hashlib,json,os,subprocess,zipfile
from decimal import Decimal as D
from pathlib import Path
import xml.etree.ElementTree as E
from PIL import Image
from pypdf import PdfReader
N='{http://www.ofdspec.org/2016}'
def run(pub,out,smoke,java_root):
    assert not out.exists();out.mkdir(mode=0o700);clean=out/'clean';clean.mkdir();root=Path(__file__).resolve().parents[2];calls=[]
    source=root/'samples/documents/source-search/source.ofd';original=source.read_bytes();env=dict(os.environ,PATH='',DOTNET_ROOT='/workspace/.toolchains/dotnet',DOTNET_CLI_HOME='/tmp/ofdrw-dotnet-home',DOTNET_GENERATE_ASPNET_CERTIFICATE='false')
    def call(label,args,expected=0):
        p=subprocess.run([str(pub/'Ofdrw.Cli'),*map(str,args)],cwd=clean,env=env,capture_output=True,timeout=180);(out/(label+'.stdout')).write_bytes(p.stdout);(out/(label+'.stderr')).write_bytes(p.stderr);calls.append(dict(label=label,exitCode=p.returncode,expected=expected));assert p.returncode==expected and b'Unhandled exception'not in p.stderr,(label,p.stderr)
        if expected:assert not p.stdout
        return p.stdout
    def search(label,plan,path=source,expected=0):
        p=out/(label+'.json');p.write_text(json.dumps(plan,ensure_ascii=False,indent=2)+'\n');raw=call(label,['search-source-pages',path,p],expected);return json.loads(raw)if not expected else None
    def parts(path):
        with zipfile.ZipFile(path)as z:assert z.testzip()is None;return{n:z.read(n)for n in z.namelist()}
    def write(path,values):
        with zipfile.ZipFile(path,'x',zipfile.ZIP_DEFLATED)as z:
            for n,b in values.items():z.writestr(n,b)
    before=parts(source);paths=[f'Doc_0/Pages/Page_{n}/Content.xml'for n in range(3)]
    # Independent direct-XML ordinal matching and baseline-delta interpretation.
    def oracle(page,word,values=before):
        result=[];xml=E.fromstring(values[paths[page-1]])
        for ordinal,graphic in enumerate(list(xml.find(N+'Content').find(N+'Layer'))):
            if graphic.tag!=N+'TextObject':continue
            x,y,_,_=map(D,graphic.attrib['Boundary'].split());assert 'CTM'not in graphic.attrib
            for codeindex,code in enumerate(graphic.findall(N+'TextCode')):
                text=code.text or'';dx=list(map(D,code.attrib.get('DeltaX','').split()));xx=D(code.attrib['X']);yy=D(code.attrib['Y']);at=0
                while True:
                    found=text.find(word,at)
                    if found<0:break
                    chars=[]
                    for n in range(found,found+len(word)):
                        px=xx+sum(dx[i]if i<len(dx)else dx[-1]if dx else D(0)for i in range(n));chars.append((ord(text[n]),n,x+px,y+yy))
                    result.append((page,int(graphic.attrib['ID']),codeindex,found,tuple(chars)));at=found+len(word)
        return result
    def actual(r):
        return[(m['PageNumber'],m['ObjectId']['Value'],m['CodeIndex'],m['Utf16Start'],tuple((c['UnicodeScalar'],c['Utf16Start'],D(str(c['Baseline']['X'])),D(str(c['Baseline']['Y'])))for c in m['Characters']))for m in r['Matches']]
    allresult=search('all',dict(keyword='测试'));assert allresult['Pages']==[1,2,3]and actual(allresult)==sum([oracle(p,'测试')for p in [1,2,3]],[])
    empty=search('empty',dict(keyword='测试',pages=[]));assert empty==allresult
    selected=search('selected',dict(keyword='测试',pages=[3,1,3]));assert selected['Pages']==[1,3]and actual(selected)==oracle(1,'测试')+oracle(3,'测试')
    direct=search('direct-chinese',dict(keyword='中文'));assert len(direct['Matches'])==9
    expanded=search('expanded',dict(keyword='中文',includeTemplatesAndComposites=True));assert len(expanded['Matches'])==15 and any(m['IsTemplate']for m in expanded['Matches'])and any(m['CompositeOwnerId']is not None for m in expanded['Matches'])
    none=search('none',dict(keyword='不存在'));assert not none['Matches']
    legacy=call('legacy',['search-source',source,1,-1000,-1000,2000,2000,'中文']);assert hashlib.sha256(legacy).hexdigest()==json.loads((source.parent/'expected-outputs.json').read_text())['direct.json']
    # Source semantics deliberately retain hidden, clipped and physically off-page values.
    hidden=dict(before);x=E.fromstring(hidden[paths[1]]);g=x.find('.//'+N+'TextObject');g.set('Visible','false');g.set('Boundary','500 400 90 14');hidden[paths[1]]=E.tostring(x);write(out/'hidden.ofd',hidden)
    h=search('hidden',dict(keyword='测试',pages=[2]),out/'hidden.ofd');assert actual(h)==oracle(2,'测试',hidden)and h['Matches'][0]['Characters'][0]['Baseline']==dict(X=510,Y=407)
    local=json.loads(call('hidden-region',['search-source',out/'hidden.ofd',2,0,0,100,80,'测试']));assert not local['Matches']
    call('hidden-pdf',['convert-pdf',out/'hidden.ofd',out/'hidden.pdf']);hp=PdfReader(out/'hidden.pdf');assert '测试'not in ''.join(hp.pages[1].extract_text().split());hp.close()
    # Read-only signed declarations are not followed or authenticated.
    signed=dict(before);x=E.fromstring(signed['OFD.xml']);E.SubElement(x.find(N+'DocBody'),N+'Signatures').text='must-not-follow';signed['OFD.xml']=E.tostring(x);write(out/'signed.ofd',signed)
    s=search('signed',dict(keyword='测试'),out/'signed.ofd');assert s['SignatureState']=='NOT_VERIFIED'and s['Matches']==allresult['Matches']
    # Multi-document aliases retain the actual selected document identity.
    multi=dict(before);x=E.fromstring(multi['OFD.xml']);b=copy.deepcopy(x.find(N+'DocBody'));b.find(N+'DocInfo').find(N+'DocID').text='alias142';x.append(b);multi['OFD.xml']=E.tostring(x);write(out/'multi.ofd',multi)
    m=search('multi',dict(keyword='测试',document=1),out/'multi.ofd');assert len(m['Matches'])==6 and all(v['DocumentIndex']==1 for v in m['Matches'])
    bad=dict(before);x=E.fromstring(bad[paths[2]]);x.find('.//'+N+'TextCode').set('Unsupported','true');bad[paths[2]]=E.tostring(x);write(out/'late.ofd',bad)
    search('late',dict(keyword='测试'),out/'late.ofd',1);search('max-matches',dict(keyword='测试',limits=dict(maxMatches=3)),expected=1);search('output-budget',dict(keyword='测试',limits=dict(maxOutputReservationBytes=1)),expected=1);search('max-pages',dict(keyword='测试',limits=dict(maxPages=2)),expected=1)
    for label,plan in [('page-zero',dict(keyword='测试',pages=[0])),('page-outside',dict(keyword='测试',pages=[4])),('selection-cap',dict(keyword='测试',pages=[1]*129)),('bad-word',dict(keyword='')),('unknown',dict(keyword='测试',unexpected=True)),('negative-document',dict(keyword='测试',document=-1))]:search(label,plan,expected=1)
    malformed=out/'duplicate.json';malformed.write_text('{"keyword":"测试","keyword":"中文"}');call('duplicate-field',['search-source-pages',source,malformed],1)
    missing=out/'preflight.json';missing.write_text('{"keyword":""}');call('before-open',['search-source-pages',out/'missing.ofd',missing],1);assert b'missing.ofd'not in(out/'before-open.stderr').read_bytes()
    # Real source -> independent PDF/native -> materialized edit/merge -> search again.
    call('pdf',['convert-pdf',source,out/'source.pdf']);pdf=PdfReader(out/'source.pdf');assert len(pdf.pages)==3 and all('测试'in p.extract_text()for p in pdf.pages);pdf.close()
    call('native',['render',source,1,400,320,out/'source.png']);image=Image.open(out/'source.png').convert('RGB');assert image.size==(400,320)
    rgb=image.tobytes();assert sum(rgb[i:i+3]!=b'\xff\xff\xff'for i in range(0,len(rgb),3))>100
    plan=source.parent/'edit.json';call('edit',['edit-ofd',plan,out/'edited.ofd',source]);edited=search('edited',dict(keyword='测试'),out/'edited.ofd');assert edited['Pages']==[1,2,3,4]and [m['PageNumber']for m in edited['Matches']]==[1,1,2,2,3,3,4,4]
    p2=[m['Characters'][0]['Baseline']for m in edited['Matches']if m['PageNumber']==2];assert p2==[dict(X=58,Y=15),dict(X=58,Y=35)],p2
    call('edited-pdf',['convert-pdf',out/'edited.ofd',out/'edited.pdf']);assert len(PdfReader(out/'edited.pdf').pages)==4
    call('merge',['merge-ofd',out/'merged.ofd',source,out/'edited.ofd']);merged=search('merged',dict(keyword='测试'),out/'merged.ofd');assert len(merged['Matches'])==14 and merged['Pages']==list(range(1,8))
    call('merged-pdf',['convert-pdf',out/'merged.ofd',out/'merged.pdf']);assert len(PdfReader(out/'merged.pdf').pages)==7
    assert source.read_bytes()==original
    sample=root/'samples/documents/page-search';replay=json.loads((sample/'replay.json').read_text())
    for row in replay['inputs']:
        b=(root/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    for row in replay['outputs']:
        b=(sample/row['path']).read_bytes();assert len(b)==row['bytes']and hashlib.sha256(b).hexdigest()==row['sha256']
    for label in ['selected','expanded']:
        result=call('sample-'+label,['search-source-pages',source,sample/(label+'-plan.json')]);assert result==(sample/(label+'.json')).read_bytes()
    java=None
    if not smoke:
        upstream=Path('/workspace/ofdrw-upstream-reference');assert subprocess.check_output(['git','-C',str(upstream),'rev-parse','HEAD'],text=True).strip()=='cfff87a210109080fbdf2bdf4025da5c3a70d3a3';assert not subprocess.check_output(['git','-C',str(upstream),'status','--porcelain','--untracked-files=no'])
        classes=out/'java-classes';classes.mkdir();temp=out/'java-temp';temp.mkdir();cp=os.pathsep.join(map(str,[java_root/'classes',*sorted((java_root/'lib').glob('*.jar'))]));sources=os.pathsep.join(str(upstream/p/'src/main/java')for p in ['ofdrw-reader','ofdrw-core','ofdrw-pkg'])
        keyword=upstream/'ofdrw-reader/src/main/java/org/ofdrw/reader/keyword/KeywordExtractor.java'
        q=subprocess.run(['/usr/bin/java','-m','jdk.compiler/com.sun.tools.javac.Main','-encoding','UTF-8','-sourcepath',sources,'-cp',cp,'-d',str(classes),str(keyword),str(Path(__file__).with_name('SourcePageSearchOracle.java'))],capture_output=True,timeout=120);(out/'javac.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        q=subprocess.run(['/usr/bin/java','-Djava.awt.headless=true','-Djava.io.tmpdir='+str(temp),'-cp',str(classes)+os.pathsep+cp,'SourcePageSearchOracle',str(source)],capture_output=True,timeout=120);(out/'java.stdout').write_bytes(q.stdout);(out/'java.stderr').write_bytes(q.stderr);assert q.returncode==0,q.stderr
        rows={k:[]for k in ['all','empty','set']}
        for row in q.stdout.decode().splitlines():key,page,word=row.split();assert word=='测试';rows[key].append(int(page))
        assert rows==dict(all=[1,1,2,2,3,3],empty=[1,1,2,2,3,3],set=[1,1,3,3]),rows
        java=dict(originalPinnedKeywordExtractorActuallyCompiled=True,actualPageMembershipAndOrder=rows,containedMatchesOnly=True,AWTRectanglesNotCompared=True,crossCodeOriginalBehaviorNotClaimed=True)
        (out/'java-comparison.json').write_text(json.dumps(java,indent=2)+'\n')
    report=dict(passed=True,actualCleanPublishedCLI=True,smoke=smoke,calls=calls,independentDirectXMLBaselinesAndUTF16OffsetsVerified=True,allAndEmptyAndAscendingDistinctPageMembershipVerified=True,legacyRegionCLIOriginalSHAUnchanged=True,hiddenOffPageMatchesAndAbsenceFromVisiblePDFTextVerified=True,multiDocumentAliasIdentityVerified=True,expandedTemplateCompositeSourceIdentitiesVerified=True,latePageAndAggregateFailuresHaveNoPartialStdout=True,readonlySignedDeclarationNotFollowedAndNOT_VERIFIED=True,actualChineseThreePagePDFNativeAndFourPageEditSevenPageMerge=True,actualRotatedSourceBaselinesVerified=True,sourceUnchanged=True,javaReference=java,javaReferenceInheritedWhenSmoke=smoke,fullVisualAcceptancePassed=False,olderVisualFailuresInheritedNotRerun=True,scope='Same TextCode source, no glyph rectangles/OCR/redaction/cross-code or cross-page joins',browserCalls=0,pushAttempted=False)
    (out/'report.json').write_text(json.dumps(report,ensure_ascii=False,indent=2)+'\n')
if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--published',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--smoke',action='store_true');p.add_argument('--java-root',type=Path);a=p.parse_args();run(a.published.resolve(),a.output.resolve(),a.smoke,a.java_root)
