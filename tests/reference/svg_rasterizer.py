"""MIT test-only SVG rasterization through installed librsvg/Cairo, not product code.

Only owned self-contained outputs are accepted. No base URI, external href,
script, CSS stylesheet, font text, DTD or foreignObject is loaded. LGPL librsvg
and LGPL/MPL Cairo remain external system test tools, never .NET dependencies.
API: https://gnome.pages.gitlab.gnome.org/librsvg/Rsvg-2.0/method.Handle.render_document.html
"""
from pathlib import Path
import base64,ctypes as C,ctypes.util,json,os,re,sys,xml.etree.ElementTree as E
NS='http://www.w3.org/2000/svg';XL='http://www.w3.org/1999/xlink'

def validate(raw):
 assert len(raw)<=16*1024**2 and b'<!'not in raw and b'<?xml-stylesheet'not in raw
 root=E.fromstring(raw);assert root.tag=='{'+NS+'}svg';allowed={'svg','defs','g','path','rect','circle','use','image','title','desc','metadata','clipPath','mask','linearGradient','radialGradient','stop'};ids={};references=[]
 attributes=set('width height viewBox version overflow color-interpolation id data-ofd-source-text x y x1 y1 x2 y2 cx cy fx fy r d transform fill fill-opacity fill-rule clip-rule stroke stroke-opacity stroke-width stroke-linecap stroke-linejoin stroke-miterlimit stroke-dasharray stroke-dashoffset clip-path clipPathUnits mask maskUnits maskContentUnits preserveAspectRatio opacity gradientUnits spreadMethod offset stop-color stop-opacity'.split())
 for node in root.iter():
  assert node.tag.startswith('{'+NS+'}')and node.tag.split('}')[-1]in allowed
  if'id'in node.attrib:assert node.attrib['id']not in ids;ids[node.attrib['id']]=node
  for name,value in node.attrib.items():
   assert name in attributes or name=='{'+XL+'}href',name
   local=name.split('}')[-1];assert '\\'not in value and not local.lower().startswith('on')and local not in['style','class']
   if local in {'fill','stroke','stop-color'}:assert re.fullmatch(r'(?:[a-zA-Z]+|#[0-9a-fA-F]{3,8}|rgb\([0-9.,% +\t-]+\)|url\(#[a-zA-Z0-9_-]+\))',value)
   if local=='href':
    assert node.tag in {'{'+NS+'}use','{'+NS+'}image'}
    if value.startswith('#'):references.append(value[1:])
    else:
     assert node.tag=='{'+NS+'}image' and value.startswith('data:image/png;base64,');data=base64.b64decode(value.split(',',1)[1],validate=True);assert len(data)<=16*1024**2 and data.startswith(b'\x89PNG\r\n\x1a\n')
   elif re.search(r'url\s*\(',value,re.IGNORECASE):assert re.fullmatch(r'url\(#[a-zA-Z0-9_-]+\)',value);references.append(value[5:-1])
 assert all(r in ids for r in references)
 return root

def render(source,target,width=None,height=None):
 source=Path(source);target=Path(target);raw=source.read_bytes();root=validate(raw)
 width=int(root.attrib['width'])if width is None else width;height=int(root.attrib['height'])if height is None else height;assert 0<width<=4096 and 0<height<=4096 and width*height<=1024**2;assert not target.exists()and not target.is_symlink()and target.parent.resolve(strict=True)==target.parent.absolute()
 rsvg=C.CDLL(ctypes.util.find_library('rsvg-2'));cairo=C.CDLL(ctypes.util.find_library('cairo'));gobject=C.CDLL(ctypes.util.find_library('gobject-2.0'));glib=C.CDLL(ctypes.util.find_library('glib-2.0'))
 class Rect(C.Structure):_fields_=[('x',C.c_double),('y',C.c_double),('width',C.c_double),('height',C.c_double)]
 class Error(C.Structure):_fields_=[('domain',C.c_uint),('code',C.c_int),('message',C.c_char_p)]
 rsvg.rsvg_handle_new_from_data.argtypes=[C.c_void_p,C.c_size_t,C.POINTER(C.POINTER(Error))];rsvg.rsvg_handle_new_from_data.restype=C.c_void_p
 rsvg.rsvg_handle_render_document.argtypes=[C.c_void_p,C.c_void_p,C.POINTER(Rect),C.POINTER(C.POINTER(Error))];rsvg.rsvg_handle_render_document.restype=C.c_int
 cairo.cairo_image_surface_create.argtypes=[C.c_int,C.c_int,C.c_int];cairo.cairo_image_surface_create.restype=C.c_void_p;cairo.cairo_surface_status.argtypes=[C.c_void_p];cairo.cairo_surface_status.restype=C.c_int
 cairo.cairo_create.argtypes=[C.c_void_p];cairo.cairo_create.restype=C.c_void_p;cairo.cairo_status.argtypes=[C.c_void_p];cairo.cairo_status.restype=C.c_int
 cairo.cairo_set_source_rgba.argtypes=[C.c_void_p,C.c_double,C.c_double,C.c_double,C.c_double];cairo.cairo_paint.argtypes=[C.c_void_p];cairo.cairo_surface_write_to_png.argtypes=[C.c_void_p,C.c_char_p];cairo.cairo_surface_write_to_png.restype=C.c_int
 cairo.cairo_destroy.argtypes=[C.c_void_p];cairo.cairo_surface_destroy.argtypes=[C.c_void_p];gobject.g_object_unref.argtypes=[C.c_void_p];glib.g_error_free.argtypes=[C.POINTER(Error)]
 handle=surface=context=None;err=C.POINTER(Error)();data=C.create_string_buffer(raw)
 def require(ok):
  if not ok:raise RuntimeError(err.contents.message.decode('utf-8','replace')if err else'External SVG render failed')
 try:
  handle=rsvg.rsvg_handle_new_from_data(data,len(raw),C.byref(err));require(handle);surface=cairo.cairo_image_surface_create(0,width,height);require(surface and cairo.cairo_surface_status(surface)==0);context=cairo.cairo_create(surface);require(context and cairo.cairo_status(context)==0);cairo.cairo_set_source_rgba(context,1,1,1,1);cairo.cairo_paint(context);require(rsvg.rsvg_handle_render_document(handle,context,C.byref(Rect(0,0,width,height)),C.byref(err)));require(cairo.cairo_surface_write_to_png(surface,os.fsencode(target))==0)
 finally:
  if context:cairo.cairo_destroy(context)
  if surface:cairo.cairo_surface_destroy(surface)
  if handle:gobject.g_object_unref(handle)
  if err:glib.g_error_free(err)
 return dict(passed=True,width=width,height=height,externalReferences=0,selectableTextNodes=0,allNativeHandlesClosed=True,productRuntimeDependency=False)

if __name__=='__main__':
 print(json.dumps(render(sys.argv[1],sys.argv[2])))
