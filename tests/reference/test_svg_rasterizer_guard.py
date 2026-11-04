"""Pure parsing controls; these tests never load librsvg or access a URL."""
import unittest
from svg_rasterizer import validate

class Guard(unittest.TestCase):
 def test_local_gradient(self):
  validate(b'<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><defs><linearGradient id="g" gradientUnits="userSpaceOnUse" spreadMethod="pad"><stop offset="0" stop-color="rgb(1,2,3)" /></linearGradient></defs><path d="M0 0L1 1" fill="url(#g)" /></svg>')
 def test_local_radial(self):
  validate(b'<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><defs><radialGradient id="g" gradientUnits="userSpaceOnUse" spreadMethod="pad" cx="1" cy="1" fx="1" fy="1" r="1"><stop offset=".25" stop-color="rgb(1,2,3)" /><stop offset="1" stop-color="rgb(3,2,1)" /></radialGradient></defs><path d="M0 0L1 1" fill="url(#g)" /></svg>')
 def test_local_circle_extent(self):
  validate(b'<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><defs><clipPath id="c" clipPathUnits="userSpaceOnUse"><circle cx="1" cy="1" r=".5" /></clipPath></defs><path d="M0 0L1 1" clip-path="url(#c)" /></svg>')
 def test_circle_no_external_content(self):
  for attr in ['href="https://example.invalid/x"','style="fill:red"','onload="x()"','fill="url(https://example.invalid/x)"']:
   with self.subTest(attr=attr),self.assertRaises(AssertionError):validate(('<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><circle '+attr+' /></svg>').encode())
 def test_rejections(self):
  attributes=['fill="URL(https://example.invalid/x.svg#g)"','fill="url (https://example.invalid/x.svg#g)"','fill="u\\72l(https://example.invalid/x.svg#g)"','xml:base="https://example.invalid/"','z:base="https://example.invalid/" xmlns:z="urn:foreign"','filter="url(#g)"','style="fill:red"','href="https://example.invalid/x"','x:href="data:image/svg+xml;base64,PHN2Zy8+" xmlns:x="http://www.w3.org/1999/xlink"','fill="url(#missing)"','fill="var(--paint)"','x:href="data:image/png;base64,PHN2Zy8+" xmlns:x="http://www.w3.org/1999/xlink"']
  for attribute in attributes:
   with self.subTest(attribute=attribute),self.assertRaises(AssertionError):validate(('<svg xmlns="http://www.w3.org/2000/svg" width="2" height="2"><path '+attribute+' /></svg>').encode())

if __name__=='__main__':unittest.main()
