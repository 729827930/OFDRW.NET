import unittest,sys,json,copy,xml.etree.ElementTree as E
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]/'reference'))
from html_preview_checks import *
def info(title=None,date=None):
 n=E.Element(OFD+'DocInfo');E.SubElement(n,OFD+'DocID').text='fixture'
 if title is not None:E.SubElement(n,OFD+'Title').text=title
 if date:E.SubElement(n,OFD+'ModDate').text=date
 return n
def svg(d,p):
 n=E.Element(SVG+'svg',width='240',height='240');t=d.find(OFD+'Title');E.SubElement(n,SVG+'title').text='OFD page '+str(p)if t is None else(t.text or'');E.SubElement(n,SVG+'desc').text='unchanged';E.SubElement(n,SVG+'metadata').text=json.dumps(dict(DocumentIndex=0,PageNumber=p,PhysicalBox='0 0 10 10',DocInfoXML=E.tostring(d,encoding='unicode')))
 defs=E.SubElement(n,SVG+'defs');E.SubElement(defs,SVG+'path',id='glyph',d='M 0 0 L 10 0 L 0 10 Z');E.SubElement(n,SVG+'use',href='#glyph',fill='red');E.SubElement(n,SVG+'metadata',id='ofd-font-notices').text='OFL Copyright fixture';return E.tostring(n)
class MetadataChecks(unittest.TestCase):
 def setUp(self):self.before=info();self.after=info(date='2026-11-02');self.b=svg(self.before,3);self.a=svg(self.after,1)
 def check(self,a=None,b=None):assert_reordered_svg(a or self.a,b or self.b,1,3,self.after,self.before)
 def mutate(self,change):n=E.fromstring(self.a);change(n);return E.tostring(n)
 def test_page_and_doc_date_change_are_valid(self):self.check()
 def test_source_title_change_is_checked(self):
  d=info('中文 <title> & value');assert_reordered_svg(svg(d,1),self.b,1,3,d,self.before)
 def test_empty_source_title_is_not_fallback(self):
  d=info('');assert_reordered_svg(svg(d,1),self.b,1,3,d,self.before)
 def test_bad_title_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:setattr(n.find(SVG+'title'),'text','OFD page 3')))
 def test_duplicate_json_key_refuses(self):
  def change(n):m=n.find(SVG+'metadata');m.text=m.text[:-1]+',\"PageNumber\":1}'
  with self.assertRaises(AssertionError):self.check(self.mutate(change))
 def test_bad_page_number_refuses(self):
  def change(n):m=n.find(SVG+'metadata');v=json.loads(m.text);v['PageNumber']=3;m.text=json.dumps(v)
  with self.assertRaises(AssertionError):self.check(self.mutate(change))
 def test_forged_embedded_docinfo_refuses(self):
  def change(n):m=n.find(SVG+'metadata');v=json.loads(m.text);v['DocInfoXML']=E.tostring(info('forged'),encoding='unicode');m.text=json.dumps(v);n.find(SVG+'title').text='forged'
  with self.assertRaises(AssertionError):self.check(self.mutate(change))
 def test_other_metadata_refuses(self):
  def change(n):m=n.find(SVG+'metadata');v=json.loads(m.text);v['PhysicalBox']='1 2 3 4';m.text=json.dumps(v)
  with self.assertRaises(AssertionError):self.check(self.mutate(change))
 def test_paint_geometry_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.find('.//'+SVG+'path').set('d','M 0 0 L 11 0 Z')))
 def test_paint_colour_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.find(SVG+'use').set('fill','blue')))
 def test_font_notice_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:setattr(n.findall(SVG+'metadata')[1],'text','changed')))
 def test_missing_font_notice_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.remove(n.findall(SVG+'metadata')[1])))
 def test_duplicate_id_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.find(SVG+'use').set('id','glyph')))
 def test_missing_reference_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.find(SVG+'use').set('href','#missing')))
 def test_external_reference_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.find(SVG+'use').set('href','https://invalid.example/not-fetched')))
 def test_duplicate_document_metadata_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:n.append(copy.deepcopy(n.find(SVG+'metadata')))))
 def test_active_output_refuses(self):
  with self.assertRaises(AssertionError):self.check(self.mutate(lambda n:E.SubElement(n,SVG+'script')))
 def test_dtd_refuses(self):
  with self.assertRaises(AssertionError):validate_svg(b'<!DOCTYPE svg [<!ENTITY x "y">]><svg/>')
if __name__=='__main__':unittest.main()
