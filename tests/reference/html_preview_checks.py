"""Independent static output oracle; it never starts a browser or resolves a URI.
Document metadata is checked against the actual OFD, not another export alone.
"""
if not __debug__:raise RuntimeError('Assertions required')
import base64,json,re,xml.etree.ElementTree as E
SVG='{http://www.w3.org/2000/svg}';OFD='{http://www.ofdspec.org/2016}';XLINK='{http://www.w3.org/1999/xlink}'
def parse_xml(raw):
 if isinstance(raw,str):raw=raw.encode('utf-8')
 assert isinstance(raw,bytes)and len(raw)<=16*1024*1024 and b'<!doctype'not in raw.lower()and b'<!entity'not in raw.lower(),'Bounded XML without DTD/entities required'
 return E.fromstring(raw)
def _doc_tree(n):
 def text(v):return ''if v is None or not v.strip()else v
 value=(n.text or'')if not len(n)else text(n.text)
 return(n.tag,tuple(sorted(n.attrib.items())),value,tuple((_doc_tree(c),text(c.tail))for c in n))
def document_info_from_ofd(parts,document_index=0):
 root=parse_xml(parts['OFD.xml']);bodies=root.findall(OFD+'DocBody');assert 0<=document_index<len(bodies);info=bodies[document_index].find(OFD+'DocInfo');assert info is not None;return info

def validate_svg(raw):
 root=parse_xml(raw);assert root.tag==SVG+'svg';ids={}
 for n in root.iter():
  assert n.tag.startswith(SVG)and n.tag[len(SVG):]not in ['script','foreignObject','animate','animateTransform','set','a','iframe']
  if'id'in n.attrib:
   name=n.attrib['id'];assert name and name not in ids,'Duplicate SVG id';ids[name]=n
  assert not any(a.split('}')[-1].lower().startswith('on')for a in n.attrib),'Event handler output'
 for n in root.iter():
  for a,value in n.attrib.items():
   local=a.split('}')[-1]
   if a in ['href',XLINK+'href']:
    if value.startswith('#'):assert value[1:]in ids,'Unresolved SVG href'
    else:
     assert n.tag==SVG+'image'and value.startswith(('data:image/png;base64,','data:image/jpeg;base64,')),'External SVG reference'
     base64.b64decode(value.split(',',1)[1],validate=True)
   if local in ['clip-path','mask','fill','stroke','filter','marker-start','marker-mid','marker-end']:
    for ref in re.findall(r'url\(([^)]*)\)',value):
     ref=ref.strip().strip('"\'');assert ref.startswith('#')and ref[1:]in ids,'External/unresolved SVG paint reference'
 return root

def checked_document_metadata(root,page,expected_doc_info):
 assert expected_doc_info.tag==OFD+'DocInfo';titles=root.findall(SVG+'title');metas=[m for m in root.findall(SVG+'metadata')if'id'not in m.attrib];assert len(titles)==len(metas)==1,'Exactly one title/document metadata required'
 def pairs(items):
  out={}
  for k,v in items:assert k not in out,'Duplicate SVG metadata key';out[k]=v
  return out
 metadata=json.loads(metas[0].text,object_pairs_hook=pairs);assert metadata['PageNumber']==page and type(metadata['PageNumber'])is int
 actual_info=parse_xml(metadata['DocInfoXML']);assert _doc_tree(actual_info)==_doc_tree(expected_doc_info),'DocInfo differs from source OFD'
 title=expected_doc_info.find(OFD+'Title');expected_title=('OFD page '+str(page))if title is None else(title.text or'');assert(titles[0].text or'')==expected_title,'SVG title differs from source title/page fallback'
 return metadata,titles[0],metas[0]

def assert_reordered_svg(actual_raw,before_raw,after_page,before_page,after_doc_info,before_doc_info):
 actual=validate_svg(actual_raw);before=validate_svg(before_raw);am,at,ad=checked_document_metadata(actual,after_page,after_doc_info);bm,bt,bd=checked_document_metadata(before,before_page,before_doc_info)
 assert{k:v for k,v in am.items()if k not in ['PageNumber','DocInfoXML']}=={k:v for k,v in bm.items()if k not in ['PageNumber','DocInfoXML']},'Other SVG metadata changed'
 # Only these independently verified non-paint nodes may differ. Font notices,
 # all other metadata, descriptions, drawing order, attributes and ID/ref survive.
 actual.remove(at);actual.remove(ad);before.remove(bt);before.remove(bd)
 assert E.tostring(actual)==E.tostring(before),'SVG drawing/notice/structure changed'
