#!/usr/bin/env python3
"""Independent XML/source-baseline control; no Java, .NET, fonts or rendering."""
import hashlib,json,pathlib,zipfile,xml.etree.ElementTree as ET
ROOT=pathlib.Path('/workspace/ofdrw-upstream-reference')
NS={'o':'http://www.ofdspec.org/2016'}
def offsets(text,key):
    assert key and not any(0xD800<=ord(c)<=0xDFFF for c in key)
    out=[]; i=0
    while True:
        i=text.find(key,i)
        if i<0:return out
        out.append((i,len(text[:i].encode('utf-16-le'))//2))
        i+=len(key)
def delta(raw,count):
    tokens=(raw or '').split(); out=[]; i=0
    while i<len(tokens):
        if tokens[i]=='g':out.extend([float(tokens[i+2])]*int(tokens[i+1]));i+=3
        else:out.append(float(tokens[i]));i+=1
    return (out+[out[-1]]*max(0,count-len(out))) if out else [0.0]*count
p=ROOT/'ofdrw-reader/src/test/resources/multiKeywordInTextCode.ofd'
hits=[]
with zipfile.ZipFile(p) as z:
    # This fixture has exactly one direct page/TextObject/TextCode; no template/CTM.
    name='Doc_0/Pages/Page_0/Content.xml';root=ET.fromstring(z.read(name))
    for obj in root.findall('.//o:TextObject',NS):
        bx,by,_,_=map(float,obj.attrib['Boundary'].split())
        for ci,code in enumerate(obj.findall('o:TextCode',NS)):
            text=code.text or ''; dx=delta(code.get('DeltaX'),len(text));dy=delta(code.get('DeltaY'),len(text))
            x=float(code.attrib['X']);y=float(code.attrib['Y'])
            for si,ui in offsets(text,'打发'):
                hits.append({'path':name,'object_id':obj.attrib['ID'],'code_index':ci,'utf16_start':ui,'utf16_length':2,'baselines':[[bx+x+sum(dx[:j]),by+y+sum(dy[:j])] for j in (si,si+1)]})
assert len(hits)==7
assert [x['utf16_start'] for x in hits]==[0,2,4,6,8,12,23]
controls=[('aaaaa','aa',[(0,0),(2,2)]),('A😀B😀','😀',[(1,1),(3,4)]),('e\u0301é','é',[(2,2)]),('ABCabc','abc',[(3,3)]),('abab','ba',[(1,1)])]
for text,key,expected in controls:assert offsets(text,key)==expected
files=['LICENSE','ofdrw-reader/src/main/java/org/ofdrw/reader/keyword/KeywordExtractor.java','ofdrw-reader/src/main/java/org/ofdrw/reader/keyword/KeywordPosition.java','ofdrw-reader/src/main/java/org/ofdrw/reader/keyword/KeywordResource.java','ofdrw-reader/src/main/java/org/ofdrw/reader/DeltaTool.java','ofdrw-reader/src/test/resources/multiKeywordInTextCode.ofd']
out={'upstream_commit':'cfff87a210109080fbdf2bdf4025da5c3a70d3a3','executed':'Python stdlib XML traversal and independent Unicode matching; no original Java calls executed','source_sha256':{f:hashlib.sha256((ROOT/f).read_bytes()).hexdigest() for f in files},'fixture_keyword':'打发','fixture_hits':hits,'synthetic_controls':len(controls),'limitation':'No Java KeywordExtractor/KeywordPosition/KeywordResource/DeltaTool/OFDReader, FontLoader, AWT or render calls executed. XML fixture geometry only; not upstream bounding-box equivalence.'}
print(json.dumps(out,ensure_ascii=False,indent=2))
