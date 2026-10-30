"""Independent FontTools page-text geometry (MIT, OFDRW.NET contributors).

No .NET process, product parser, trace or emitted coordinate is read. All distances
are millimetres; hhea/hmtx and independent ControlBoundsPen/BoundsPen provide the
font measurements. Page dictionaries accept Width/Height/Left/Top/Right/Bottom.
"""
from pathlib import Path
import math
import xml.etree.ElementTree as ET
from fontTools.ttLib import TTFont
from fontTools.pens.boundsPen import BoundsPen, ControlBoundsPen

NS = 'http://www.ofdspec.org/2016'
DEFAULT_FONT = Path(__file__).resolve().parents[1] / 'Ofdrw.Tests/Fixtures/LayoutFont/OfdrwLayoutCJK-Regular.otf'

def _number(v):
    v = float(v)
    if not math.isfinite(v):
        raise ValueError('Nonfinite coordinate')
    return repr(v) if v != int(v) else str(int(v))

def _page(p):
    defaults = dict(Width=210, Height=297, Left=20, Top=20, Right=20, Bottom=20)
    result = {k: float(p.get(k, p.get(k.lower(), default))) for k, default in defaults.items()}
    if any(not math.isfinite(v) for v in result.values()):
        raise ValueError('Nonfinite page')
    if min(result['Width'], result['Height']) <= 0 or any(result[k] < 0 for k in ['Left', 'Top', 'Right', 'Bottom']):
        raise ValueError('Invalid page')
    if result['Width'] <= result['Left'] + result['Right'] or result['Height'] <= result['Top'] + result['Bottom']:
        raise ValueError('Empty body')
    return result

def expand(text, page_number):
    """Small explicit token grammar; no Python format mini-language/evaluation."""
    if not isinstance(page_number, int) or isinstance(page_number, bool) or page_number < 1:
        raise ValueError('Page number must be positive integer')
    result = []; i = 0
    while i < len(text):
        if text.startswith('{{', i): result.append('{'); i += 2
        elif text.startswith('}}', i): result.append('}'); i += 2
        elif text.startswith('{page}', i): result.append(str(page_number)); i += 6
        elif text[i] in '{}': raise ValueError('Unknown or unpaired brace')
        else: result.append(text[i]); i += 1
    return ''.join(result)

def expected(text, size, pageDict, padding=1, alignment='center', *, header=True, font_path=None):
    """Measure already-expanded text, returning independent line and true ink.

    Header/footer vertical band is chosen by ``header`` (default True). Padding
    is vertical only. Horizontal alignment uses existing body Left..Width-Right.
    ``boundary`` is TextObject box; ``origin`` is local X/Y; ``trace`` is global
    baseline origin plus measured width/line height. No line wrapping occurs.
    """
    p = _page(pageDict); size = float(size); padding = float(padding)
    if not math.isfinite(size) or size <= 0 or not math.isfinite(padding) or padding < 0:
        raise ValueError('Invalid size/padding')
    alignment = alignment.lower()
    if alignment not in ['left', 'center', 'right'] or not text:
        raise ValueError('Invalid alignment/empty text')
    margin = p['Top'] if header else p['Bottom']
    if padding * 2 >= margin:
        raise ValueError('No band area')
    with TTFont(font_path or DEFAULT_FONT, lazy=False) as f:
        upem = f['head'].unitsPerEm; scale = size / upem
        glyphset = f.getGlyphSet(); cmap = f.getBestCmap(); metrics = f['hmtx'].metrics
        asc = max(0, f['hhea'].ascent) * scale
        desc = max(0, -f['hhea'].descent) * scale
        gap = max(0, f['hhea'].lineGap) * scale
        advances = []; controls = []; ink = []; names = []
        for ch in text:
            if ord(ch) not in cmap:
                raise ValueError(f'Missing glyph U+{ord(ch):04X}')
            name = cmap[ord(ch)]
            if name == '.notdef': raise ValueError('Undefined glyph')
            names.append(name); advances.append(metrics[name][0] * scale)
            cp = ControlBoundsPen(glyphset); glyphset[name].draw(cp)
            bp = BoundsPen(glyphset); glyphset[name].draw(bp)
            controls.append(None if cp.bounds is None else tuple(v * scale for v in cp.bounds))
            ink.append(None if bp.bounds is None else tuple(v * scale for v in bp.bounds))
    cursor = 0.0; left = 0.0; right = 0.0; up = asc; down = desc
    for adv, bounds in zip(advances, controls):
        if bounds is not None:
            xmin, ymin, xmax, ymax = bounds
            left = min(left, cursor + xmin); right = max(right, cursor + xmax)
            up = max(up, ymax); down = max(down, -ymin)
        cursor += adv
    measured = max(right, cursor) - left
    height = max(size * 1.2, up + down + gap)
    available = p['Width'] - p['Left'] - p['Right']
    if measured > available + 1e-9 or height > margin - 2 * padding + 1e-9:
        raise ValueError('Single measured line does not fit existing band')
    offset = 0 if alignment == 'left' else (available - measured) / (2 if alignment == 'center' else 1)
    band_top = 0 if header else p['Height'] - p['Bottom']
    top = band_top + (margin - height) / 2
    local_x = offset - left
    local_baseline = up + (height - up - down) / 2
    baseline = top + local_baseline
    glyph_anchors = []; ink_rects = []; cursor = 0.0
    for adv, bounds in zip(advances, ink):
        x = p['Left'] + local_x + cursor; glyph_anchors.append([x, baseline])
        if bounds is not None:
            xmin, ymin, xmax, ymax = bounds
            ink_rects.append([x + xmin, baseline - ymax, x + xmax, baseline - ymin])
        cursor += adv
    true_ink = None if not ink_rects else [min(v[0] for v in ink_rects), min(v[1] for v in ink_rects), max(v[2] for v in ink_rects), max(v[3] for v in ink_rects)]
    if true_ink is not None and not (true_ink[0] >= p['Left'] - 1e-9 and true_ink[2] <= p['Width'] - p['Right'] + 1e-9 and true_ink[1] >= band_top + padding - 1e-9 and true_ink[3] <= band_top + margin - padding + 1e-9):
        raise ValueError('True ink exceeds selected band')
    return dict(text=text, size=size, header=header, alignment=alignment, page=p,
                boundary=[p['Left'], top, available, height], origin=[local_x, local_baseline],
                deltas=advances[:-1], advances=advances, glyphNames=names,
                trace=dict(X=p['Left'] + local_x, Y=top, Width=measured, Height=height, Baseline=baseline),
                measuredControlBounds=dict(minX=left, maxX=right, advance=cursor, up=up, down=down),
                trueInkBounds=true_ink, glyphAnchors=glyph_anchors, trueGlyphInkBounds=ink_rects,
                fontUnitsPerEm=upem, fontScale=scale)

def control_element(text, size, pageDict, fontID, objectID, color=None, padding=1, alignment='center', *, header=True, font_path=None):
    """Return independently located OFD TextObject Element, suitable as prefix.

    Color is None (default black) or RGB/RGBA sequence, channels0..255. Caller
    supplies real retained document Font and fresh object IDs. Does not modify OFD.
    """
    g = expected(text, size, pageDict, padding, alignment, header=header, font_path=font_path)
    tag = lambda n: '{' + NS + '}' + n
    e = ET.Element(tag('TextObject'), dict(ID=str(objectID), Font=str(fontID), Size=_number(size), Boundary=' '.join(map(_number, g['boundary']))))
    attrs = dict(X=_number(g['origin'][0]), Y=_number(g['origin'][1]))
    if g['deltas']: attrs['DeltaX'] = ' '.join(map(_number, g['deltas']))
    ET.SubElement(e, tag('TextCode'), attrs).text = text
    if color is not None:
        if len(color) not in [3, 4] or any(type(v) is not int or v < 0 or v > 255 for v in color):
            raise ValueError('Expected RGB/RGBA byte channels')
        ET.SubElement(e, tag('FillColor'), dict(Value=' '.join(map(str, color[:3])), Alpha=str(color[3] if len(color) == 4 else 255)))
    return e
