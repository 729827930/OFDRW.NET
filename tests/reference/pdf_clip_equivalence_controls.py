"""Small real PDF counterexamples for the independent semantic comparator."""
from io import BytesIO
from pypdf import PdfReader
from pdf_redundant_clip_raw_control import PDF
from pdf_clip_equivalence import normalized_redundant_masks

def controls():
    rows=[]
    cases=[
        ('integer-contained','1','0 0 1 10 re f\n','[0 0 10 10]','1','1 0 0 1 0 0',True),
        ('fractional-paint','1.0000000001','0 0 1 10 re f\n','[0 0 10 10]','1','1 0 0 1 0 0',False),
        ('rounded-mask-bound','1','0 0 1 10 re f\n','[0 0 0.9999999999 10]','1','1 0 0 1 0 0',False),
        ('fractional-alpha','1','0 0 1 10 re f\n','[0 0 10 10]','0.99999999999999','1 0 0 1 0 0',False),
        ('fractional-matrix','1','0 0 1 10 re f\n','[0 0 10 10]','1','1.0000000001 0 0 1 0 0',False),
        ('mask-internal-clip','10','q 0 0 1 1 re W n 0 0 10 10 re f Q\n','[0 0 10 10]','1','1 0 0 1 0 0',False),
        ('mask-union-gap','10','0 0 4 10 re f\n6 0 4 10 re f\n','[0 0 10 10]','1','1 0 0 1 0 0',False),
        ('mask-curve-sibling','10','0 0 10 10 re f\n0 0 m 1 1 2 2 3 3 c h f\n','[0 0 10 10]','1','1 0 0 1 0 0',False),
    ]
    for name,width,body,bbox,alpha,matrix,expected in cases:
        p=PDF();group=p.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox '+bbox+' /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << >>','1 g 1 G\n'+body)
        mask=p.add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {group} 0 R >> >>');state=p.add(f'<< /Type /ExtGState /ca {alpha} >>')
        content='q 0 0 10 10 re W n\n/Mask gs\n'+matrix+' cm\n/Alpha gs\n0 g 0 0 '+width+' 10 re f\nQ\n'
        stream=p.stream('',content);page=p.add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << /ExtGState << /Mask {mask} 0 R /Alpha {state} 0 R >> >> /Contents {stream} 0 R >>')
        p.objects[0]=b'<< /Type /Catalog /Pages 2 0 R >>';p.objects[1]=f'<< /Type /Pages /Count 1 /Kids [{page} 0 R] >>'.encode()
        raw=p.finish()
        with PdfReader(BytesIO(raw))as reader:
            normalized,proofs=normalized_redundant_masks(reader.pages[0],reader)
            dropped='/Mask gs\n'not in normalized
            assert dropped==expected,(name,proofs)
            if not expected:assert normalized==content and not proofs
        rows.append(dict(case=name,omissionExpected=expected,actualOmitted=dropped,passed=True,actualOriginalLexicalPDFUsed=True))
    # Nine actual Form objects can encode an exponentially expanded shared DAG.
    # Refuse its repeated references with one shared work budget, not branch copies.
    from pdf_clip_equivalence import mask_groups,Unproved
    p=PDF();group=p.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 10 10] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << >>','1 g 0 0 10 10 re f\n')
    for level in range(8):
        state=p.add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {group} 0 R >> >>')
        group=p.stream('/Type /XObject /Subtype /Form /FormType 1 /BBox [0 0 10 10] /Group << /S /Transparency /CS /DeviceGray /I true /K false >> /Resources << /ExtGState << /Next '+str(state)+' 0 R >> /XObject << /Previous '+str(group)+' 0 R >> >>','/Next gs /Previous Do\n')
    content=p.stream('','q 0 0 10 10 re W n\n/Mask gs\n0 g 0 0 10 10 re f\nQ\n');state=p.add(f'<< /Type /ExtGState /SMask << /S /Alpha /G {group} 0 R >> >>');page=p.add(f'<< /Type /Page /Parent 2 0 R /MediaBox [0 0 10 10] /Resources << /ExtGState << /Mask {state} 0 R >> >> /Contents {content} 0 R >>')
    p.objects[0]=b'<< /Type /Catalog /Pages 2 0 R >>';p.objects[1]=f'<< /Type /Pages /Count 1 /Kids [{page} 0 R] >>'.encode()
    with PdfReader(BytesIO(p.finish()))as reader:
        original=reader.pages[0].get_contents().get_data().decode();normalized,proofs=normalized_redundant_masks(reader.pages[0],reader)
        assert normalized==original and not proofs
        budget=dict(seen=set(),nodes=0,groups=0,operations=0,areas=0)
        root=reader.pages[0]['/Resources']['/ExtGState']['/Mask'].get_object()['/SMask']['/G']
        try:mask_groups(root,reader,(0,0,10,10),budget)
        except Unproved as e:assert str(e)=='Repeated/shared/cyclic mask reference'
        else:raise AssertionError('Shared DAG proof admitted')
        assert 9<=budget['nodes']<=10 and budget['groups']==1 and budget['operations']<128
        rows.append(dict(case='shared-nine-Form-DAG',passed=True,actualNodesVisited=budget['nodes'],actualGroupsReturnedBeforeRefusal=budget['groups'],actualOperationsCharged=budget['operations'],noExponentialExpansion=True))
    return rows

if __name__=='__main__':
    import json
    print(json.dumps(controls()))
