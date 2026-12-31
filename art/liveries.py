"""Draws airline paint schemes. Each airline gets three pictures in game/liveries/<id>/ and an entry in liveries.json.

    pip install resvg-py fonttools pillow && python art/liveries.py [folder with fonts] [name ...]

body.png   side view of the body, nose at the left, roof at the top. It is stretched to fit any plane.
tail.png   square, laid on the fin with the nose at the left. Mirrored on the other side.
title.png  the name, on a clear background. Never mirrored, so it always reads the right way.

The drawings are saved as .svg in art/liveries/ with all lettering turned into plain shapes. Without the fonts,
the script redraws the pictures from those files.
"""
import json
import math
import sys
from pathlib import Path

import resvg_py

HERE = Path(__file__).parent
SVG, OUT = HERE / 'liveries', HERE.parent / 'game' / 'liveries'
FONTS = Path(sys.argv[1]) if len(sys.argv) > 1 else None


def lettering(text, font, weight=None, spacing=0, slant=0):
    """Returns (path data, width, height) with the letters as shapes, top left at 0,0."""
    from fontTools.pens.boundsPen import BoundsPen
    from fontTools.pens.svgPathPen import SVGPathPen
    from fontTools.pens.transformPen import TransformPen
    from fontTools.ttLib import TTFont
    from fontTools.varLib.instancer import instantiateVariableFont
    f = TTFont(next(p for p in FONTS.iterdir() if p.name.startswith(font)))
    if weight and 'fvar' in f:
        f = instantiateVariableFont(f, {a.axisTag: weight if a.axisTag == 'wght' else a.defaultValue for a in f['fvar'].axes})
    glyphs, cmap = f.getGlyphSet(), f.getBestCmap()
    def draw(pen, dx, dy):
        x = 0
        for ch in text:
            g = glyphs[cmap[ord(ch)]]
            g.draw(TransformPen(pen, (1, 0, slant, -1, x + dx, dy)))
            x += g.width + spacing
    b = BoundsPen(glyphs); draw(b, 0, 0)
    x0, y0, x1, y1 = b.bounds
    p = SVGPathPen(glyphs, lambda v: f'{v:.1f}'.rstrip('0').rstrip('.')); draw(p, -x0, -y0)
    return p.getCommands(), x1 - x0, y1 - y0


def title(parts, pad=20):
    """parts: (text, font, color, height, x, y, options). Sizes are free units; the picture is cropped to fit."""
    body, w, h = [], 0, 0
    for text, font, color, height, x, y, opt in parts:
        bold = opt.pop('bold', 0)      # thickens thin letters so they survive at a distance
        d, tw, th = lettering(text, font, **opt)
        k = height / th
        body.append(f'<path transform="translate({x + pad} {y + pad}) scale({k:.5f})" fill="{color}" stroke="{color}" stroke-width="{bold / k:.1f}" stroke-linejoin="round" d="{d}"/>')
        w, h = max(w, x + tw * k), max(h, y + height)
    return svg(''.join(body), w + 2 * pad, h + 2 * pad)


def svg(inner, w, h):
    return f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w:.0f} {h:.0f}" preserveAspectRatio="none">{inner}</svg>'


rect = lambda x, y, w, h, c: f'<rect x="{x}" y="{y}" width="{w}" height="{h}" fill="{c}"/>'
path = lambda d, c, extra='': f'<path d="{d}" fill="{c}" {extra}/>'
circle = lambda x, y, r, c, extra='': f'<circle cx="{x}" cy="{y}" r="{r}" fill="{c}" {extra}/>'
body = lambda s: svg(s, 1000, 100)
fin = lambda s: svg(s, 512, 512)


def pluto():
    ink, white, gold = '#14171f', '#f2f1ec', '#c9a44c'
    b = rect(0, 0, 1000, 100, white)
    # a dark coat over a white shirt front, with one gold line between them
    b += path('M0 42 C40 46 60 60 130 64 L620 64 C720 64 760 82 800 104 L1000 104 L1000 -4 L0 -4Z', gold)
    b += path('M0 38 C40 42 60 56 130 59.5 L622 59.5 C728 59.5 772 78 818 104 L1000 104 L1000 -4 L0 -4Z', ink)
    t = rect(0, 0, 512, 512, ink)
    t += '<g transform="rotate(-24 262 235)">' + f'<ellipse cx="262" cy="235" rx="205" ry="52" fill="none" stroke="{gold}" stroke-width="17"/>' + circle(262, 235, 104, white)
    t += path('M196 235 A66 66 0 0 0 262 301 A104 104 0 0 1 172 287 A104 104 0 0 1 172 183 A80 80 0 0 0 196 235Z', '#cfcfca')
    t += f'<path d="M57 235 A205 52 0 0 0 467 235" fill="none" stroke="{gold}" stroke-width="17"/></g>'
    n = title([('PLUTO', 'Josefin', white, 100, 0, 0, dict(weight=700, spacing=130, bold=3))])
    return dict(body=b and body(b), tail=fin(t), title=n, nacelle=ink, winglet=ink, belly=white, wing=white, at=[0.30, 0.855, 0.21])


def calcifier():
    cream, wine, ember, amber = '#f1e9da', '#4a1022', '#d8481e', '#f3a02c'
    b = rect(0, 0, 1000, 100, cream)
    b += path('M560 104 C660 92 700 52 760 -4 L1000 -4 L1000 104Z', amber) + path('M585 104 C690 92 725 50 782 -4 L1000 -4 L1000 104Z', ember) + path('M620 104 C725 90 752 48 806 -4 L1000 -4 L1000 104Z', wine)
    b += rect(0, 88, 640, 1.6, wine)
    t = rect(0, 0, 512, 512, wine)
    t += path('M118 470 C70 340 170 290 200 200 C215 150 205 100 190 60 C290 110 320 190 312 250 C340 225 348 190 342 150 C420 230 440 350 380 470Z', ember)
    t += path('M170 470 C140 380 205 345 232 280 C244 250 244 220 240 195 C300 240 312 300 300 345 C322 330 330 310 330 288 C372 345 370 415 340 470Z', amber)
    t += path('M218 470 C206 420 238 398 252 356 C288 390 306 430 290 470Z', cream)
    n = title([('CALCIFIER', 'Cinzel', wine, 100, 0, 0, dict(weight=800, spacing=60, bold=2)), ('INTERNATIONAL', 'Cinzel', ember, 30, 4, 128, dict(weight=500, spacing=640))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=wine, winglet=ember, belly=cream, wing=cream, at=[0.30, 0.86, 0.27])


def spike():
    lime, dark, hot = '#c6e02a', '#24272b', '#ff4f8b'
    b = rect(0, 0, 1000, 100, lime)
    d, n = 'M-10 104 L-10 74', 26
    for i in range(n):           # a row of spikes that grows toward the tail
        x, h = i * 40 - 10, 4 + 60 * (i / n) ** 1.7
        d += f' L{x + 27} {74 - h:.1f} L{x + 40} 74'
    b += path(d + ' L1040 104Z', dark)
    b += rect(872, 6, 26, 40, '#e9ebec')      # a panel nobody paid to repaint
    t = rect(0, 0, 512, 512, dark)
    pts = []
    for i in range(18):
        a, r = i * math.tau / 18 - math.pi / 2, 200 if i % 2 == 0 else 104
        pts.append(f'{262 + math.cos(a) * r:.1f} {245 + math.sin(a) * r:.1f}')
    t += path('M' + ' L'.join(pts) + 'Z', lime) + circle(262, 245, 62, dark) + path('M262 205 L296 268 L228 268Z', hot)
    n = title([('spike', 'Bungee', dark, 100, 0, 0, dict(slant=0.18, spacing=10)), ('BAGS COST EXTRA', 'Bungee', dark, 17, 8, 116, dict(spacing=60))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=hot, winglet=hot, belly=dark, wing=lime, at=[0.30, 0.865, 0.29])


def bodie():
    sky, sun, coral, sand, sea = '#35b6c9', '#ffc83d', '#ff7a4d', '#fff4dc', '#0f7f95'
    b = rect(0, 0, 1000, 100, sand)
    for k, (c, up) in enumerate(((sun, 0), (coral, 13), (sky, 26), (sea, 39))):
        b += path(f'M{430 + k * 40} 104 C{600 + k * 28} 100 {640 + k * 34} {70 - up * .2} {720 + k * 36} -4 L1000 -4 L1000 104Z', c)
    b += path('M0 104 L0 90 Q25 82 50 90 T100 90 T150 90 T200 90 T250 90 T300 90 T350 90 T400 90 T450 90 T500 90 T550 90 L560 104Z', sky)
    t = rect(0, 0, 512, 512, sea)
    for i in range(16):
        a = i * math.tau / 16
        t += path(f'M{256 + math.cos(a - .1) * 128:.0f} {262 + math.sin(a - .1) * 128:.0f} L{256 + math.cos(a) * 200:.0f} {262 + math.sin(a) * 200:.0f} L{256 + math.cos(a + .1) * 128:.0f} {262 + math.sin(a + .1) * 128:.0f}Z', sun)
    t += circle(256, 262, 112, sun) + path('M-20 330 Q60 280 140 330 T300 330 T460 330 T620 330 L620 540 L-20 540Z', sky) + path('M-60 400 Q20 350 100 400 T260 400 T420 400 T580 400 L620 540 L-60 540Z', sand)
    n = title([('Bodie', 'Pacifico', sea, 120, 0, 0, dict(bold=4)), ('holidays', 'Pacifico', coral, 84, 318, 34, dict(bold=4))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=sun, winglet=coral, belly=sand, wing=sand, at=[0.30, 0.86, 0.27])


def scout():
    night, kraft, light = '#1d2b3a', '#c79a5b', '#f4e7cf'
    b = rect(0, 0, 1000, 100, light) + path('M0 104 L0 66 L560 66 L640 -4 L1000 -4 L1000 104Z', night) + path('M560 66 L640 -4 L672 -4 L592 66Z', kraft) + rect(0, 66, 592, 4, kraft)
    t = rect(0, 0, 512, 512, night) + circle(262, 250, 176, 'none', f'stroke="{kraft}" stroke-width="16"')
    t += path('M262 50 L300 212 L462 250 L300 288 L262 450 L224 288 L62 250 L224 212Z', light) + path('M262 50 L300 212 L262 250Z M462 250 L300 288 L262 250Z M262 450 L224 288 L262 250Z M62 250 L224 212 L262 250Z', kraft)
    n = title([('SCOUT', 'Saira', night, 100, 0, 0, dict(spacing=60)), ('CARGO', 'Saira', kraft, 100, 500, 0, dict(spacing=60))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=night, winglet=kraft, belly=night, wing=light, at=[0.30, 0.86, 0.2])


def buddy():
    blue, red, white = '#2f7fb8', '#e0533d', '#f6f5f0'
    b = rect(0, 0, 1000, 100, white) + path('M0 104 L0 74 C200 74 560 78 700 40 C760 22 800 4 830 -4 L1000 -4 L1000 104Z', red) + path('M0 104 L0 82 C200 82 580 86 720 50 C785 32 830 8 862 -4 L1000 -4 L1000 104Z', blue)
    t = rect(0, 0, 512, 512, blue)
    dart = lambda x, y, k, c, shade: f'<g transform="translate({x} {y}) scale({k}) rotate(-24)">' + path('M-150 0 L120 -92 L20 0Z', c) + path('M-150 0 L120 92 L20 0Z', shade) + '</g>'
    t += dart(228, 196, 1.12, white, '#cfdbe4') + dart(318, 336, 0.86, red, '#b53c2a')      # two paper planes flying together
    n = title([('buddy', 'Fredoka', blue, 128, 0, 0, dict(weight=650)), ('air', 'Fredoka', red, 98, 440, 0, dict(weight=650))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=blue, winglet=red, belly=blue, wing=white, at=[0.30, 0.85, 0.29])


def maggie():
    plum, pink, white, leaf = '#7c2247', '#f0a6b8', '#fbf6f2', '#4f7d5b'
    b = rect(0, 0, 1000, 100, white) + path('M0 104 L0 76 L600 76 C700 76 740 40 790 -4 L1000 -4 L1000 104Z', pink) + path('M0 104 L0 82 L620 82 C725 82 768 42 822 -4 L1000 -4 L1000 104Z', plum)
    t = rect(0, 0, 512, 512, plum)
    for a in (150, 215):
        t += f'<g transform="translate(262 262) rotate({a})">' + path('M0 -60 C46 -110 40 -190 0 -226 C-40 -190 -46 -110 0 -60Z', leaf) + '</g>'
    for ring, r, c in ((0, 1.0, pink), (36, .74, white)):
        for i in range(5):
            t += f'<g transform="translate(262 250) rotate({ring + i * 72}) scale({r})">' + path('M0 0 C80 -60 74 -170 0 -198 C-74 -170 -80 -60 0 0Z', c, f'stroke="{plum}" stroke-width="9"') + '</g>'
    t += circle(262, 250, 30, '#f3c14b')
    n = title([('Maggie Air', 'Marck', plum, 120, 0, 0, dict(spacing=20, bold=7))])
    return dict(body=body(b), tail=fin(t), title=n, nacelle=plum, winglet=pink, belly=plum, wing=white, at=[0.30, 0.86, 0.32])


def private(main, second, base='#f5f5f1'):
    """No airline: stripes a private owner might pick. Registration letters come later, if the game wants them."""
    b = rect(0, 0, 1000, 100, base) + path('M0 58 C120 66 300 72 520 68 C700 64 840 40 1000 30 L1000 52 C840 58 700 76 520 80 C300 84 120 78 0 66Z', main) + path('M0 70 C120 82 300 87 520 84 C700 80 840 62 1000 56 L1000 62 C840 68 700 84 520 88 C300 91 120 86 0 74Z', second)
    t = rect(0, 0, 512, 512, base) + path('M-20 520 L240 -20 L400 -20 L140 520Z', main) + path('M180 520 L440 -20 L490 -20 L230 520Z', second)
    return dict(body=body(b), tail=fin(t), title=None, nacelle=base, winglet=main, belly=base, wing=base, at=[0, 0, 0])


def painted(main, line, base):
    """No airline: an older plane painted all over, with a single sweep along the side and tips in the second color."""
    b = rect(0, 0, 1000, 100, base) + path('M0 52 L60 50 C240 60 420 63 560 60 C760 55 880 44 1000 38 L1000 100 L0 100Z', main) + path('M0 48 L60 46 C240 56 420 59 560 56 C760 51 880 40 1000 34 L1000 38 C880 44 760 55 560 60 C420 63 240 60 60 50 L0 52Z', line)
    t = rect(0, 0, 512, 512, main) + path('M-20 330 C160 330 330 250 532 120 L532 190 C340 310 170 392 -20 392Z', base) + path('M-20 408 C170 408 350 326 532 208 L532 228 C350 346 170 428 -20 428Z', line)
    return dict(body=body(b), tail=fin(t), title=None, nacelle=main, winglet=main, belly=main, wing=base, at=[0, 0, 0])


ALL = {'pluto-airways': pluto, 'calcifier-international': calcifier, 'spike-air': spike, 'bodie-holidays': bodie, 'scout-cargo': scout, 'buddy-air': buddy, 'maggie-air': maggie,
       'local-pilots': lambda: private('#1f4e8c', '#c9a44c'), 'local-pilots-2': lambda: private('#a32a26', '#3a3f45'), 'local-pilots-3': lambda: private('#1f6b55', '#d98f2b', '#f3efe2'),
       'local-pilots-4': lambda: painted('#e3a81f', '#23282d', '#f4ead0'), 'local-pilots-5': lambda: painted('#6fa3c0', '#8d2f2b', '#f3f3ee'), 'local-pilots-6': lambda: painted('#7a2f35', '#c9a44c', '#efe4cb')}
SIZES = {'body': (2048, 256), 'tail': (512, 512), 'title': None}


def main():
    SVG.mkdir(exist_ok=True)
    facts_file = OUT / 'liveries.json'
    facts = json.loads(facts_file.read_text()) if facts_file.exists() else {}
    for name, make in ALL.items():
        if len(sys.argv) > 2 and name not in sys.argv[2:]:
            continue
        folder = OUT / name
        folder.mkdir(parents=True, exist_ok=True)
        if FONTS:
            r = make()
            for k in SIZES:
                if r[k]:
                    (SVG / f'{name}-{k}.svg').write_text(r[k] + '\n')
            facts[name] = {k: r[k] for k in ('nacelle', 'winglet', 'belly', 'wing')}
            if r['title']:
                facts[name]['title'] = r['at']
        for k, size in SIZES.items():
            src = SVG / f'{name}-{k}.svg'
            if not src.exists():
                continue
            text = src.read_text()
            if size is None:
                w, h = map(float, text.split('viewBox="0 0 ')[1].split('"')[0].split())
                size = (1024, round(1024 * h / w))
                facts[name]['aspect'] = round(w / h, 3)
            text = text.replace('<svg ', f'<svg width="{size[0]}" height="{size[1]}" ', 1)
            (folder / f'{k}.png').write_bytes(bytes(resvg_py.svg_to_bytes(svg_string=text)))
        print(name, {p.name: p.stat().st_size // 1024 for p in folder.glob('*.png')})
    facts_file.write_text('{\n' + ',\n'.join(f'  "{k}": {json.dumps(v)}' for k, v in facts.items()) + '\n}\n')


main()
