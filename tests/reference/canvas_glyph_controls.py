#!/usr/bin/env python3
"""Fixed generated-PDF glyph/soft-mask controls. Preserve all non-content bytes.
This is an isolated diagnostic, not a generic PDF rewriter or a reference override.
"""
import argparse,hashlib,io,json,re,subprocess,zlib
from fractions import Fraction as F
from pathlib import Path
from PIL import Image
from pypdf import PdfReader
from pypdf.generic import ContentStream

def write_raw(source,reader,replacements):
    assert not reader.is_encrypted and set(reader.xref)=={0,65535}
    objects={i:o for i,o in reader.xref[0].items()if i!=0};assert len(objects)<10000
    xref=int(re.search(rb'startxref\s+(\d+)\s+%%EOF\s*$',source).group(1))
    entries=sorted(objects.items(),key=lambda p:p[1]);offsets={};raw_objects={}
    body=bytearray(source[:entries[0][1]])
    for pos,(oid,start)in enumerate(entries):
        end=entries[pos+1][1]if pos+1<len(entries)else xref;raw=source[start:end]
        assert raw.startswith(f'{oid} 0 obj'.encode())and raw.rstrip().endswith(b'endobj')
        if oid in replacements:
            split=raw.index(b'\nstream\n');endstream=raw.rindex(b'\nendstream');dictionary=raw[:split]
            assert b'/Filter /FlateDecode'in dictionary and b'/DecodeParms'not in dictionary and b'/F 'not in dictionary
            compressed=zlib.compress(replacements[oid]);dictionary,count=re.subn(rb'/Length\s+\d+',b'/Length '+str(len(compressed)).encode(),dictionary);assert count==1
            raw=dictionary+b'\nstream\n'+compressed+raw[endstream:]
        else:raw_objects[str(oid)]=hashlib.sha256(raw).hexdigest()
        offsets[oid]=len(body);body+=raw
    last=len(body);count=max(objects)+1;assert set(objects)==set(range(1,count))
    body+=f'xref\n0 {count}\n0000000000 65535 f \n'.encode()
    body+=b''.join(f'{offsets[i]:010} 00000 n \n'.encode()for i in range(1,count))
    trailer=re.search(rb'trailer\s*(<<.*?>>)\s*startxref',source[xref:],re.S).group(1)
    body+=b'trailer\n'+trailer+f'\nstartxref\n{last}\n%%EOF\n'.encode()
    return bytes(body),raw_objects

def run(source_path,out,empty_search=False):
    source=source_path.read_bytes();assert len(source)<1024**2;out.mkdir(mode=0o700)
    (out/'original.pdf').write_bytes(source);changes={};invariants=None
    variants=['baseline','inline-clipped','inline-all']+(['empty-search','empty-search-inline-clipped','empty-search-inline-all']if empty_search else[])
    for variant in variants:
        with PdfReader(io.BytesIO(source))as reader:
            assert len(reader.pages)==2;replacements={};count=points=0
            charprocs={}
            for page in reader.pages:
                for font in page['/Resources'].get('/Font',{}).values():
                    for proc in font.get_object().get('/CharProcs',{}).values():charprocs[proc.idnum]=proc.get_object()
            if variant.startswith('empty-search'):
                for oid,proc in charprocs.items():
                    first=proc.get_data().split(b'\n',1)[0];assert first.endswith(b' d0')or first.endswith(b' d1')
                    replacements[oid]=first+b'\n'
            for page in reader.pages:
                objects=page['/Resources']['/XObject'];original=page.get_contents().get_data().decode();assert len(original)<1024**2
                def block(match):
                    nonlocal count,points
                    chunk=match.group(0)
                    if variant in['baseline','empty-search']or variant.endswith('inline-clipped')and not re.search(r'/Clip[0-9]+ gs',chunk):return chunk
                    def glyph(m):
                        nonlocal count,points
                        form=objects['/'+m.group(1)].get_object()
                        assert set(form)<= {'/Type','/Subtype','/FormType','/BBox','/Resources','/Filter','/Length'}
                        assert form['/Subtype']=='/Form'and not form.get('/Resources')
                        bbox=[F(str(v))for v in form['/BBox']]
                        for args,op in ContentStream(form,reader).operations:
                            assert op in[b'm',b'l',b'c',b'h',b'f']
                            for i in range(0,len(args),2):
                                x,y=F(str(args[i])),F(str(args[i+1]));assert bbox[0]<=x<=bbox[2]and bbox[1]<=y<=bbox[3];points+=1
                        count+=1;return '\n'+form.get_data().decode()+'\n'
                    return re.sub(r'/(Glyph[0-9]+) Do',glyph,chunk)
                updated=re.sub(r'q [^\n]+ re W n\n.*?\nQ\n',block,original,flags=re.S)
                replacements[page.raw_get('/Contents').idnum]=updated.encode()
            raw,unchanged=write_raw(source,reader,replacements)
            unchanged={k:v for k,v in unchanged.items()if int(k)not in charprocs}
            if invariants is None:invariants=unchanged
            else:assert unchanged==invariants
            (out/(variant+'.pdf')).write_bytes(raw);changes[variant]=dict(inlined=count,controlPointsInsideBBox=points)
    metrics=[];images={}
    for variant in ['original',*variants]:
        for backend in ['pdftocairo','pdftoppm']:
            for page in [1,2]:
                target=out/f'{variant}-{backend}-{page}';p=subprocess.run([backend,'-f',str(page),'-l',str(page),'-singlefile','-png','-scale-to-x','400','-scale-to-y','360',str(out/(variant+'.pdf')),str(target)],capture_output=True,timeout=120);(out/(target.name+'.stderr')).write_bytes(p.stderr);assert p.returncode==0
                with Image.open(str(target)+'.png')as im:assert im.size==(400,360);images[variant,backend,page]=im.convert('RGB').tobytes()
            ds=[abs(x-y)for x,y in zip(images[variant,backend,1],images[variant,backend,2])];row=dict(variant=variant,backend=backend,channels=sum(x!=0 for x in ds),max=max(ds),zeroTolerancePassed=not any(ds));metrics.append(row)
    for tool in ['pdftocairo','pdftoppm']:
        for page in [1,2]:assert images['original',tool,page]==images['baseline',tool,page]
    assert source_path.read_bytes()==source
    report=dict(sourceSHA256=hashlib.sha256(source).hexdigest(),unmodifiedObjectRawSHA256=invariants,allOtherObjectsByteIdentical=True,emptySearchCharProcVariants=empty_search,originalRecompressedBaselinePixelsExact=True,
                actualOriginalAndVariantMetrics=metrics,changes=changes,allGlyphControlPointsWithinOriginalBBox=True,
                noVisibleGlyphMatrixPathFillRuleGSOrMaskNumericSpellingChanged=True,originalInputsAndZeroGatesRetained=True,uniqueBackendInternalCauseProven=False)
    (out/'report.json').write_text(json.dumps(report,indent=2)+'\n');print(json.dumps(metrics))

if __name__=='__main__':
    p=argparse.ArgumentParser();p.add_argument('--source-pdf',type=Path,required=True);p.add_argument('--output',type=Path,required=True);p.add_argument('--empty-search',action='store_true');a=p.parse_args();run(a.source_pdf.resolve(),a.output.resolve(),a.empty_search)
