"""Builds everything that stands on and around the small airfield, as .glb files in game/models/things/.

    pip install bpy && python art/field.py [name ...]

Uses the same kit as things.py. Buildings have their middle at the origin and their open side toward -Z.
Everything here is drawn by game/scripts/FieldView.cs. The names that FieldModels.cs hands out are the file names.
"""
import random

from things import *

C.update({k: lin(v) for k, v in dict(
    plank='#b08d62', plank2='#9c7a52', fresh='#d3a566', post='#8d7d69', rust='#8a4f30', zinc='#aeb6b4', concrete='#a19d92', slabgrey='#8b887f', brick='#8c4a3a', roof='#6e3d33', slate='#50555a', cream2='#dcd2ba',
    trim='#f0ebdd', door='#35586a', barrel='#2f5f78', safety='#e8862a', olive='#5b6d3f', bark='#54402e', leaf='#466331', pine='#2f4c31', poplar='#5a7634', bush='#4c6330', grass='#839a4a', straw='#c9ad62', barnred='#8d3429',
    rope='#d8c38c', pump='#c23c2b', tarp='#4f7d92').items()})


def mix(a, b, k):
    return tuple(np.asarray(a) * (1 - k) + np.asarray(b) * k)


def roof(t, x, w, eave, ridge, rows, color, thick=.09, over=.02, rnd=None):
    """One side of a roof, in overlapping rows. eave and ridge are (z, y)."""
    (z0, y0), (z1, y1) = eave, ridge
    for i in range(rows):
        a, b = i / rows, (i + 1) / rows + (.04 if i < rows - 1 else 0)
        za, ya, zb, yb = z0 + (z1 - z0) * a, y0 + (y1 - y0) * a, z0 + (z1 - z0) * b, y0 + (y1 - y0) * b
        C['_row'] = mix(C[color], (0, 0, 0), (rnd.random() * .22 if rnd else (i % 2) * .1))
        t.slab([(za, ya), (za, ya + thick), (zb, yb + thick * .35 + over), (zb, yb)], x, w, '_row', rough=.85)


def tyre(t, x, z, r=.36, y=0, h=.2, color='rubber'):
    """Lies flat on the ground."""
    ring = lambda q, yy: [(x + math.cos(a) * q, y + yy, z + math.sin(a) * q) for a in np.linspace(0, math.tau, 12, endpoint=False)]
    t.loft([ring(r * .86, 0), ring(r, h * .3), ring(r, h * .7), ring(r * .86, h)], '', C[color], uv2=(0, .9))
    t.piece(ring(r * .5, h + .004), [tuple(range(12))], '', C['dark'], uv2=(0, .9), outward=(x, y, z))


def barrel(t, x, z, color='barrel', y=0, r=.3, h=.88):
    ring = lambda q, yy: [(x + math.cos(a) * q, y + yy, z + math.sin(a) * q) for a in np.linspace(0, math.tau, 12, endpoint=False)]
    t.loft([ring(r, 0), ring(r, h * .32), ring(r * 1.05, h * .335), ring(r, h * .35), ring(r, h * .65), ring(r * 1.05, h * .665), ring(r, h * .68), ring(r, h), ring(r * .92, h), ring(r * .92, h - .03)], '', C[color], uv2=(.2, .5))


def window(t, x, y, z, w, h, face=-1, frame='trim', bars=True, side=False):
    """A framed window that glows when someone is in. face is the way it looks along z, or along x with side."""
    P = (lambda a, b, c: (x + face * c, y + b, z + a)) if side else (lambda a, b, c: (x + a, y + b, z + face * c))
    B = (lambda a, b, ww, hh, d: t.box(x + face * d / 2, y + b, z + a, d, hh, ww, frame, r=.01)) if side else (lambda a, b, ww, hh, d: t.box(x + a, y + b, z + face * d / 2, ww, hh, d, frame, r=.01))
    t.panel([P(-w / 2, 0, .03), P(w / 2, 0, .03), P(w / 2, h, .03), P(-w / 2, h, .03)], 'glass', HOME, away=P(0, h / 2, -2))
    B(0, -.12, w + .3, .12, .16); B(0, h, w + .2, .1, .09)
    for s in (-1, 1): B(s * (w / 2 + .04), 0, .08, h, .08)
    if bars: B(0, 0, .05, h, .05); B(0, h * .5, w, .04, .05)


# ---- Hangars ----

R, RISE, WALL, E, FRONT, BACK = 8.55, 5.2, 1.0, 2.7, -8.45, 8.35


def arch(k=1.0, n=22):
    """The outline of a hangar: a half circle with its shoulders pushed out, so a wing fits under it."""
    a = np.linspace(0, math.pi, n)
    f = lambda v: np.sign(v) * np.abs(v) ** (2 / E)
    return [(-x * R * k, WALL + max(0, y) * RISE * k) for x, y in zip(f(np.cos(a)), f(np.sin(a)))]


def height(x):
    return WALL + RISE * (1 - min(1, abs(x / R)) ** E) ** (1 / E)


def ribs(t, z0, z1, n, skin, rnd, wear=1.0):
    """Corrugated sheet from z0 to z1, with a few newer and a few rusty panels."""
    out = arch()
    m, w = len(out), (z1 - z0) / n
    verts, cols, mids = [], [], []
    tone = {}
    for i in range(n):
        for dz, up in ((0, 0), (.16, .075), (.5, .075), (.66, 0)):
            for j, (x, y) in enumerate(out):
                k = 1 + up / 7
                verts.append((x * k, WALL + (y - WALL) * k, z0 + (i + dz) * w)); mids.append((0, WALL, z0 + (i + dz) * w))
                sheet = tone.setdefault((i // 3, j // 5), (rnd.uniform(.88, 1.08), rnd.random()))
                c = np.asarray(skin) * sheet[0] * (1 if up else .74)
                low = max(0, 1 - (y - WALL) / 1.6)
                rusty = (.55 if sheet[1] > .93 else .0) + low * .35 * rnd.random() + (.18 if rnd.random() > .95 else 0)
                cols.append(mix(c, C['rust'], min(.8, rusty * wear)))
    rows = len(verts) // m
    t.piece(verts, [(i * m + j, i * m + j + 1, (i + 1) * m + j + 1, (i + 1) * m + j) for i in range(rows - 1) for j in range(m - 1)], '', cols, uv2=(.25, .5), outward=mids)


def inside(t, z0, z1, color):
    o = arch(.975)
    m = len(o)
    t.piece([(x, y, z) for z in (z0, z1) for x, y in o], [(j, j + 1, m + j + 1, m + j) for j in range(m - 1)], '', color, uv2=(.1, .8), outward=[(0, WALL, z) for z in (z0, z1) for _ in o], invert=True)


def rib(t, z, d=.16, k=1.0, thick=.12, color='steel', metal=.4):
    """A steel arch, standing on the ground."""
    pts = [(-R * k, 0)] + arch(k) + [(R * k, 0)]
    cx, cy = 0, WALL
    t.loft([[(x + (cx - x) / 9 * q, y + (cy - y) / 9 * q if y > WALL else y, z + dz) for q, dz in ((0, 0), (0, d), (thick * 9 / 8, d), (thick * 9 / 8, 0))] for x, y in pts], '', C[color], uv2=(metal, .5))


def endwall(t, z, color, rnd, gaps=()):
    """Upright corrugated sheets under the arch."""
    n = 46
    xs = np.linspace(-R * .985, R * .985, n + 1)
    for i in range(n):
        a, b = xs[i], xs[i + 1]
        q = z + (.05 if i % 2 else 0)
        c = mix(np.asarray(color) * (.95 if i % 2 else .8) * (1 + .07 * math.sin(i // 6 * 2.4)), C['rust'], .12 * rnd.random())
        low = mix(c, C['rust'], .35)
        for away, zz in ((-1, q), (1, q - .06)):
            t.piece([(a, 0, zz), (b, 0, zz), (b, .5, zz), (a, .5, zz), (b, height(b) * .985, zz), (a, height(a) * .985, zz)], [(0, 1, 2, 3), (3, 2, 4, 5)], '', [low, low, c, c, c, c], uv2=(.25, .5), outward=(0, 2, z + away))


def hangar_kit(name, skin, trim, seed):
    t, rnd = Thing(name), random.Random(seed)
    skin = lin(skin)
    C['_trim'] = lin(trim)
    ribs(t, FRONT, BACK, 22, skin, rnd); inside(t, FRONT, BACK, mix(skin, (0, 0, 0), .45))
    for s in (-1, 1): t.box(s * R, 0, (FRONT + BACK) / 2, .34, WALL + .02, BACK - FRONT, 'concrete', r=.03, rough=.9)
    t.box(0, 0, 0, 2 * R - .2, .07, BACK - FRONT - .1, 'slabgrey', r=.02, rough=.9)
    for x in (-4.2, 0, 4.2): t.box(x, .072, 0, .05, .004, 16, 'dark', r=.001, rough=.9)
    rib(t, FRONT - .22, .3, 1.02, .5, '_trim', .1)
    for z in (-4.2, 0, 4.2): rib(t, z, .12, .97, .14, 'zinc')
    endwall(t, BACK - .05, skin, rnd)
    # Skylights
    o = arch(1.013)
    for z in (-5.4, -1.55, 2.3, 6.15):
        for j in (8, 12): t.piece([(o[j][0], o[j][1] + .03, z - .7), (o[j + 1][0], o[j + 1][1] + .03, z - .7), (o[j + 1][0], o[j + 1][1] + .03, z + .7), (o[j][0], o[j][1] + .03, z + .7)], [(0, 1, 2, 3)], '', C['sky'], uv2=(.1, .2), outward=(0, 0, z))
    for z in (-3.5, 4.3):      # roof vents
        t.box(0, WALL + RISE + .02, z, .5, .3, .5, 'zinc', metal=.4); t.box(0, WALL + RISE + .32, z, .74, .1, .74, 'zinc', metal=.4)
    # Lamps over the opening and inside
    t.rod((0, WALL + RISE + .1, FRONT - .2), (0, WALL + RISE - .15, FRONT - .75), .035, 'dark'); t.box(0, WALL + RISE - .35, FRONT - .8, .5, .16, .34, 'dark', r=.05); t.box(0, WALL + RISE - .38, FRONT - .8, .36, .04, .24, 'warm', LAMP, .01)
    for z in (-3.6, 3.4): t.rod((0, 6.0, z), (0, 5.2, z), .015, 'dark'); t.box(0, 5.1, z, .8, .12, .3, 'zinc', r=.04); t.box(0, 5.07, z, .7, .035, .2, 'warm', LAMP, .01)
    # The back: a door, two windows, and what gathers there
    z = BACK + .02
    d = rnd.choice((-1, 1))
    t.box(d * 4.6, .02, z + .03, 1.05, 2.1, .07, '_trim', r=.02); t.box(d * 4.6, 2.12, z + .05, 1.25, .1, .12, 'trim', r=.02); t.box(d * 4.6 + .38, 1.0, z + .09, .06, .12, .06, 'steel', metal=.7); t.box(d * 4.6, 0, z + .28, 1.3, .08, .4, 'concrete')
    for x in (-1.5, 1.5): window(t, x, 2.6, z + .02, 1.7, .9, 1)
    t.box(d * 4.6, 2.55, z + .12, .22, .18, .22, 'dark', r=.03); t.box(d * 4.6, 2.5, z + .12, .16, .05, .16, 'warm', LAMP, .01)
    if seed % 3 != 1:
        for i, x in enumerate((-d * 5.2, -d * 5.85, -d * 5.5)): barrel(t, x, z + (.32 if i < 2 else .32), ('barrel', 'pump', 'olive')[i], y=0 if i < 2 else .88)
    else:
        for i in range(4): tyre(t, -d * 5.3, z + .33, .32, i * .21)
        t.box(-d * 6.3, 0, z + .3, .7, .6, .5, 'plank')
    # Inside, along the back wall
    b = BACK - .75
    t.box(-4.2, .85, b, 3.2, .08, .75, 'plank', r=.01)
    for x in (-5.7, -4.2, -2.7): t.box(x, .07, b, .1, .8, .65, 'plank2', r=.01)
    t.box(-4.2, 1.5, BACK - .22, 3.0, 1.0, .06, 'plank2', r=.01)
    for i in range(8): t.box(-5.4 + i * .34, 1.7 + (i * 7 % 5) * .06, BACK - .28, .07, .5, .03, ('steel', 'pump', 'dark')[i % 3], r=.005)
    t.box(-4.9, .93, b, .5, .28, .32, 'pump', r=.03); t.box(-3.5, .93, b, .35, .22, .3, 'zinc', r=.03, metal=.5)
    t.box(4.3, .07, b, 1.1, 1.25, .6, ('pump', 'barrel', 'olive')[seed % 3], r=.03)
    for i in range(5): t.box(4.3, .2 + i * .22, b - .31, .95, .03, .03, 'steel', r=.005, metal=.6)
    barrel(t, 6.0, b + .1, 'barrel', .07); barrel(t, 6.7, b, 'safety', .07); t.box(2.4, .07, b + .1, 1.0, 1.9, .5, 'zinc', r=.02, metal=.3)
    for y in (.5, 1.0, 1.5): t.box(2.4, y, b - .17, .86, .26, .06, ('plank', 'tarp', 'pump')[int(y * 2) % 3], r=.02)
    return t


def hangar(): return hangar_kit('hangar', '#b4bcbb', '#9c3a2c', 3)
def hangar2(): return hangar_kit('hangar2', '#97a88f', '#3f5d6b', 7)
def hangar3(): return hangar_kit('hangar3', '#c2b496', '#5b6d3f', 11)


def frame1():
    """A hangar going up: the slab and the first arches."""
    t = Thing('frame1')
    for s in (-1, 1): t.box(s * R, 0, 0, .34, .55, 16.4, 'concrete', r=.03, rough=.9)
    t.box(0, 0, 0, 16.8, .07, 16.6, 'concrete', r=.02, rough=.9)
    for i in range(9): t.box(-8 + i * 2, .07, 0, .03, .03, 16.4, 'rust', r=.005); t.box(0, .1, -8 + i * 2, 16.6, .03, .03, 'rust', r=.005)
    for z in (8.1, 5.4): rib(t, z, .14, 1, .16, 'zinc')
    lumber(t, -4, -5, 0); return t


def frame2(name='frame2'):
    """All the arches and the bars between them."""
    t = Thing(name)
    for s in (-1, 1): t.box(s * R, 0, 0, .34, WALL, 16.6, 'concrete', r=.03, rough=.9)
    t.box(0, 0, 0, 16.8, .07, 16.6, 'slabgrey', r=.02, rough=.9)
    for z in (-8.3, -5.6, -2.8, 0, 2.7, 5.4, 8.1): rib(t, z, .14, 1, .16, 'zinc')
    o = arch(.99)
    for j in (3, 6, 9, 12, 15, 18): t.rod((*o[j], -8.2), (*o[j], 8.2), .05, 'zinc')
    scaffold(t, 6.4, -4)
    return t


def frame3():
    """Half of it covered."""
    t = frame2('frame3')
    rnd = random.Random(3)
    ribs(t, -.4, BACK, 11, lin('#b4bcbb'), rnd, .2); inside(t, -.4, BACK, mix(lin('#b4bcbb'), (0, 0, 0), .45)); endwall(t, BACK - .05, lin('#b4bcbb'), rnd)
    return t


def scaffold(t, x, z, h=4.0):
    for a in (-.6, .6):
        for b in (-1.3, 1.3): t.rod((x + a, .07, z + b), (x + a, h + .9, z + b), .035, 'safety')
        for y in (1.9, h): t.rod((x + a, y, z - 1.3), (x + a, y, z + 1.3), .025, 'safety')
        t.rod((x + a, .2, z - 1.3), (x + a, h, z + 1.3), .025, 'safety'); t.rod((x + a, h + .85, z - 1.3), (x + a, h + .85, z + 1.3), .025, 'safety')
    for y in (1.95, h): t.box(x, y, z, 1.3, .06, 2.8, 'fresh', r=.01)


def lumber(t, x, z, turn=0, rows=4):
    for i in (-1, 0, 1): t.box(x + i * 1.1, .07, z, .12, .12, 1.3, 'plank2', r=.01)
    for y in range(rows):
        for i in range(5):
            C['_w'] = mix(C['fresh'], C['plank2'], ((i * 7 + y * 5) % 6) / 10)
            t.box(x + ((i + y) % 3) * .08, .19 + y * .11, z - .5 + i * .25, 3.1, .095, .22, '_w', r=.008, rough=.8)


def supplies():
    """What builders leave beside a job."""
    t = Thing('supplies')
    lumber(t, 0, 0)
    t.box(2.6, 0, .1, 1.1, .12, 1.1, 'plank2', r=.01)
    for i in range(6): t.box(2.35 + (i % 2) * .5, .12 + i // 2 * .17, .1 + (i % 2) * .02, .46, .16, .9, 'cream', r=.05, rough=.9)       # bags of cement
    # sawhorse with a plank on it
    for x in (-2.9, -1.9):
        for s in (-1, 1): t.rod((x, .75, 1.6), (x, 0, 1.6 + s * .35), .035, 'fresh', 4)
    t.box(-2.4, .75, 1.6, 1.9, .07, .24, 'fresh', r=.01); barrel(t, 1.2, 1.5, 'safety', r=.28, h=.8)
    for x, z in ((-3.4, -1.2), (3.5, 1.5)): cone_at(t, x, z)
    return t


def cone_at(t, x, z, up=0):
    ring = lambda q, y: [(x + math.cos(a) * q, up + y, z + math.sin(a) * q) for a in np.linspace(0, math.tau, 10, endpoint=False)]
    t.box(x, up, z, .42, .05, .42, 'dark', r=.01)
    for a, b, c in ((0, .35, 'safety'), (.35, .6, 'white'), (.6, 1, 'safety')): t.loft([ring(.16 - .12 * a, .05 + a * .65), ring(.16 - .12 * b, .05 + b * .65)], '', C[c], uv2=(0, .7))


def rubble():
    """A pit, a heap of earth and a mixer, for small jobs."""
    t = Thing('rubble')
    rnd = random.Random(4)
    ring = lambda q, y: [(-1.5 + math.cos(a) * q * rnd.uniform(.85, 1.15), y, math.sin(a) * q * .8 * rnd.uniform(.85, 1.15)) for a in np.linspace(0, math.tau, 12, endpoint=False)]
    t.sharp = 80
    t.loft([ring(1.9, 0), ring(1.4, .45), ring(.8, .85), ring(.2, 1.05)], '', lin('#7d5f42'), uv2=(0, 1))
    t.box(1.4, .35, .2, .9, .1, 1.3, 'safety'); 
    for s in (-1, 1): t.wheel(1.4 + s * .5, .24, .6, .24, .12); t.rod((1.4 + s * .35, .4, -.3), (1.4 + s * .35, 0, -.4), .03, 'dark')
    drum = lambda q, d: [(1.4 + math.cos(a) * q, .95 + d * .8 + math.sin(a) * q * .6, .2 - d * .6 + math.sin(a) * q * .8) for a in np.linspace(0, math.tau, 12, endpoint=False)]
    t.loft([drum(.3, -.45), drum(.48, -.2), drum(.48, .15), drum(.26, .55)], '', C['pump'], uv2=(.2, .5)); t.rod((1.0, .4, .2), (1.0, 1.0, .2), .05, 'dark'); t.rod((1.8, .4, .2), (1.8, 1.0, .2), .05, 'dark')
    # shovel
    t.rod((-1.2, .7, .1), (-.4, 1.7, .5), .025, 'plank'); return t


def barrier():
    """A length of orange site fence, 4.4 m, along x."""
    t = Thing('barrier')
    for x in (-2.15, 2.15): t.rod((x, 0, 0), (x, 1.15, 0), .035, 'dark'); t.box(x, 0, 0, .4, .06, .4, 'rubber', r=.02)
    for y, h in ((.32, .1), (.55, .1), (.8, .22)): t.box(0, y, 0, 4.3, h, .03, 'safety', r=.01)
    for i in range(6): t.panel([(-1.95 + i * .7, .8, -.02), (-1.7 + i * .7, .8, -.02), (-1.5 + i * .7, 1.02, -.02), (-1.75 + i * .7, 1.02, -.02)], 'white', PLAIN, .6, (0, .9, 1)); t.panel([(-1.95 + i * .7, .8, .02), (-1.7 + i * .7, .8, .02), (-1.5 + i * .7, 1.02, .02), (-1.75 + i * .7, 1.02, .02)], 'white', PLAIN, .6, (0, .9, -1))
    for i in range(14): t.box(-1.95 + i * .3, .36, 0, .025, .5, .015, 'safety', r=.003)
    return t


def stake():
    """A wooden peg with a ribbon, where something is going to be."""
    t = Thing('stake')
    t.box(0, 0, 0, .07, .8, .05, 'fresh', r=.01); t.box(0, .66, 0, .09, .1, .07, 'pump', r=.01)
    for face in (-1, 1):
        t.kind = LEAF
        t.piece([(.03, .74, 0), (.03, .62, 0), (.42, .56, .06), (.44, .66, .06)], [(0, 1, 2, 3)], '', C['pump'], uv2=(0, .8), outward=(0, .6, face))
        t.uv[-4:] = [(LEAF, 0), (LEAF, 0), (LEAF, .5), (LEAF, .5)]
    t.kind = PLAIN
    return t


# ---- The rest of the field ----

def tie():
    """Two half-buried tyres for the wings and one for the tail, with ropes. Planes park with their nose toward +Z."""
    t = Thing('tie')
    for x, z in ((-4.3, .9), (4.3, .9), (0, -6.0)):
        tyre(t, x, z, .4, -.06, .2, 'trim'); t.box(x, .1, z, .14, .16, .05, 'steel', r=.02, metal=.7)
        for k in range(3):      # coil of rope
            a = [(x + .75 + math.cos(q) * (.17 + k * .05), .03 + k * .02, z + math.sin(q) * (.17 + k * .05)) for q in np.linspace(0, math.tau, 9)]
            for p, q in zip(a, a[1:]): t.rod(p, q, .022, 'rope', 4, 0)
        t.rod((x + .06, .18, z), (x + .55, .04, z), .02, 'rope', 4, 0)
    for s in (-1, 1): t.slab([(1.7, 0), (1.76, .15), (1.94, .15), (2.0, 0)], s * 1.25, .35, 'yellow')           # wheel chocks
    t.box(-7.4, 0, -7.2, .1, .85, .1, 'post', r=.02); t.box(-7.4, .6, -7.2, .5, .32, .05, 'yellow', r=.02)          # number post
    return t


def cone():
    """The white boards along a dirt runway."""
    t = Thing('cone')
    t.slab([(-.42, .06), (-.02, .5), (.02, .5), (.42, .06), (.36, .06), (0, .44), (-.36, .06)], 0, 2.3, 'trim', rough=.6)
    for s in (-1, 1):
        for x in (-1.0, 1.0): t.box(x, 0, s * .34, .09, .12, .09, 'post', r=.01)
        t.panel([(-.3, .14, s * .375), (.3, .14, s * .375), (.3, .38, s * .155), (-.3, .38, s * .155)], 'safety', PLAIN, .6, (0, 0, 0))
    return t


def bench():
    t = Thing('bench')
    for i in range(5): t.box(0, .74, -.36 + i * .18, 1.9, .05, .165, 'plank' if i % 2 else 'plank2', r=.01, rough=.8)
    for s in (-1, 1):
        for i in (0, 1): t.box(0, .44, s * (.68 + i * .17), 1.9, .05, .155, 'plank' if i else 'plank2', r=.01, rough=.8)
    for x in (-.65, .65):
        for s in (-1, 1): t.rod((x, .74, s * .25), (x, 0, s * .62), .045, 'plank2', 4, 0)
        t.box(x, .37, 0, .07, .08, 1.7, 'plank2', r=.01)
    t.rod((0, 0, 0), (0, 2.75, 0), .03, 'trim', 8); t.box(0, 0, 0, .5, .1, .5, 'concrete', r=.04)
    n = 16
    for i in range(n):     # parasol, a scalloped cloth in two colors
        a, b = i / n * math.tau, (i + 1) / n * math.tau
        P = lambda q, r, y: (math.cos(q) * r, y, math.sin(q) * r)
        c = C['pump'] if i // 2 % 2 == 0 else C['trim']
        for inv in (False, True):
            t.piece([P(a, .02, 2.74), P(a, .85, 2.5), P(b, .85, 2.5), P(b, .02, 2.74), P(a, 1.5, 2.16), P(b, 1.5, 2.16), P((a + b) / 2, 1.5, 1.98)], [(0, 1, 2, 3), (1, 4, 5, 2), (4, 6, 5)], '', mix(c, (0, 0, 0), .3) if inv else c, uv2=(0, .9), outward=(0, 1, 0), invert=inv)
    t.box(.4, .79, -.1, .3, .16, .2, 'tarp', r=.03); t.rod((-.35, .79, .15), (-.35, .92, .15), .035, 'trim', 8); t.rod((-.55, .79, -.1), (-.55, .92, -.1), .035, 'pump', 8)
    return t


def sock():
    t = Thing('sock')
    t.box(0, 0, 0, .9, .16, .9, 'concrete', r=.04); t.rod((0, .1, 0), (0, 3.2, 0), .085, 'trim', 10); t.rod((0, 3.2, 0), (0, 6.1, 0), .06, 'trim', 10)
    ring = lambda x, r, y: [(x, y + math.cos(a) * r, math.sin(a) * r) for a in np.linspace(0, math.tau, 12, endpoint=False)]
    for a in (0, math.pi / 2, math.pi, -math.pi / 2): t.rod((.02, 5.85, 0), (.3, 5.85 + math.cos(a) * .44, math.sin(a) * .44), .012, 'dark', 4)
    x, y, r = .3, 5.85, .46
    for i in range(5):
        x1, y1, r1 = x + .72, y - .02 - i * .045, r - .055
        for inv in (False, True):
            k = len(t.uv)
            t.loft([ring(x, r, y), ring((x + x1) / 2, (r + r1) / 2, (y + y1) / 2), ring(x1, r1, y1)], '', C['safety'] if i % 2 == 0 else C['trim'], uv2=(0, .9), cap0=False, cap1=False, invert=inv)
            t.uv[k:] = [(LEAF, max(0, (v[0] - .3)) * .28) for v in t.v[k:]]
        x, y, r = x1, y1, r1
    t.box(0, 6.1, 0, .16, .14, .16, 'stop', LAMP, .04)
    # a circle of white stones, as small fields have
    for i in range(18):
        a = i / 18 * math.tau; t.box(math.cos(a) * 3.2, -.03, math.sin(a) * 3.2, .42, .2, .34, 'trim', r=.1, rough=.9)
    return t


def pump():
    """A tank on its cradle, a dispenser and a small roof. Planes stop in the middle of the footprint."""
    t = Thing('pump')
    t.box(6.55, 0, 3.0, 3.5, .16, 8.6, 'concrete', r=.04, rough=.9)
    ring = lambda q, z: [(6.7 + math.cos(a) * 1.2 * q, 1.95 + math.sin(a) * 1.2 * q, z) for a in np.linspace(0, math.tau, 22, endpoint=False)]
    t.loft([ring(.35, 1.75), ring(.8, 1.86), ring(1, 2.2), ring(1, 6.4), ring(.8, 6.74), ring(.35, 6.85)], '', C['trim'], uv2=(.15, .35))
    for z in (3.2, 5.4): t.loft([ring(1.012, z), ring(1.012, z + .1)], '', C['steel'], uv2=(.6, .4))
    t.loft([ring(1.008, 3.75), ring(1.008, 4.9)], '', C['pump'], uv2=(.1, .4))
    for z in (2.7, 5.9): t.slab([(z - .16, .14), (z - .16, 1.35), (z + .16, 1.35), (z + .16, .14)], 6.7, 1.9, 'grey', metal=.3)
    t.rod((6.7, 3.1, 4.3), (6.7, 3.45, 4.3), .14, 'steel', 10); t.box(6.7, 3.42, 4.3, .4, .08, .4, 'steel', metal=.6)
    for s in (-.22, .22): t.rod((7.75, .1, 4.8 + s), (7.4, 3.25, 4.8 + s), .025, 'steel')
    for i in range(8): y = .5 + i * .36; t.rod((7.75 - .35 * (y - .1) / 3.15, y, 4.58), (7.75 - .35 * (y - .1) / 3.15, y, 5.02), .02, 'steel')
    t.rod((6.7, .75, 1.9), (6.7, .75, .7), .05, 'steel', 8); t.rod((6.7, .75, .7), (6.2, .75, .7), .05, 'steel', 8)
    # dispenser
    t.box(6.2, .16, .3, .8, 1.5, .62, 'pump', r=.08); t.box(6.2, 1.66, .3, .88, .34, .7, 'trim', r=.08); t.box(5.785, .95, .3, .02, .5, .46, 'white', r=.005); t.box(5.77, 1.18, .3, .02, .17, .36, 'screen', LIT, .004)
    t.box(5.78, .35, .3, .02, .4, .46, 'dark', r=.005); t.box(5.74, 1.0, -.08, .14, .34, .08, 'dark', r=.02)
    for a, b in (((5.76, 1.3, -.1), (5.55, .5, -.2)), ((5.55, .5, -.2), (5.5, .22, .1)), ((5.5, .22, .1), (5.6, .5, .5)), ((5.6, .5, .5), (5.8, .8, .5))): t.rod(a, b, .035, 'rubber', 6, 0)
    # roof over the dispenser
    for z in (-.75, 1.25): t.box(7.6, .16, z, .12, 2.75, .12, 'trim', r=.02); t.box(5.35, .16, z, .12, 2.55, .12, 'trim', r=.02)
    t.slab([(-1.2, 2.72), (-1.2, 2.86), (1.7, 2.86), (1.7, 2.72)], 6.45, 3.0, 'trim'); t.slab([(-1.22, 2.84), (-1.22, 2.92), (1.72, 2.92), (1.72, 2.84)], 6.45, 3.04, 'pump'); t.box(6.2, 2.68, .3, .7, .04, .2, 'warm', LAMP, .01)
    for z in (-1.25, 7.2): t.rod((4.75, 0, z), (4.75, .95, z), .1, 'yellow', 10); t.rod((4.75, .55, z), (4.75, .72, z), .104, 'dark', 10)
    t.box(8.0, .16, .2, .3, .55, .2, 'pump', r=.05); t.box(5.2, .16, 6.3, .5, .55, .5, 'zinc', r=.04)
    return t


def shed():
    """The office: a boarded cabin with a porch. The board with the airfield's name hangs over the porch, 4 m in front of the middle."""
    t, rnd = Thing('shed'), random.Random(5)
    t.box(0, 0, 0, 12.2, .28, 7.7, 'concrete', r=.03, rough=.9)
    for i in range(16): t.box(-5.72 + i * .762, .28, -2.85, .74, .035, 1.95, 'plank' if i % 3 else 'plank2', r=.006, rough=.8)     # porch floor
    t.slab([(-1.8, .28), (-1.8, 3.0), (.8, 4.45), (3.4, 3.0), (3.4, .28)], 0, 11, 'cream2', rough=.8)
    for i in range(11):      # boards
        y = .42 + i * .24
        for z in (-1.8, 3.4): t.box(0, y, z, 11.03, .2, .05, 'cream2', r=.02, rough=.8)
        for s in (-1, 1): t.box(s * 5.5, y, .8, .05, .2, 5.2, 'cream2', r=.02, rough=.8)
    for i in range(6):
        for s in (-1, 1): t.box(s * 5.5, 3.06 + i * .23, .8, .05, .19, max(.3, 4.9 - i * .83), 'cream2', r=.02, rough=.8)
    for x in (-5.5, 5.5):
        for z in (-1.8, 3.4): t.box(x, .28, z, .2, 2.75, .2, 'trim', r=.02)
    roof(t, 0, 12.4, (-4.0, 2.78), (.8, 4.6), 9, 'roof', rnd=rnd); roof(t, 0, 12.4, (4.05, 2.72), (.8, 4.6), 7, 'roof', rnd=rnd); t.box(0, 4.6, .8, 12.42, .1, .34, 'roof', r=.03)
    for s in (-1, 1): t.slab([(-4.0, 2.62), (-4.0, 2.8), (.8, 4.62), (4.05, 2.74), (4.05, 2.56), (.8, 4.42)], s * 6.2, .07, 'trim')
    t.box(0, 2.6, -3.75, 12.0, .18, .12, 'trim', r=.02)
    for x in (-5.7, -2.0, 2.0, 5.7):
        t.box(x, .3, -3.7, .16, 2.36, .16, 'trim', r=.02); t.box(x, .3, -3.7, .26, .16, .26, 'trim', r=.02)
        for s in (-1, 1):
            if abs(x + s * .3) < 5.8: t.rod((x, 2.25, -3.7), (x + s * .36, 2.6, -3.7), .035, 'trim', 4, 0)
    for a, b in ((-5.7, -2.0), (2.0, 5.7)):
        t.box((a + b) / 2, 1.12, -3.7, b - a, .07, .1, 'trim', r=.015); t.box((a + b) / 2, .42, -3.7, b - a, .06, .07, 'trim', r=.015)
        for i in range(12): t.box(a + (b - a) * (i + .7) / 12.5, .45, -3.7, .05, .7, .04, 'trim', r=.008)
    # door and windows
    t.box(0, .3, -1.84, 1.08, 2.12, .07, 'door', r=.02); window(t, 0, 1.45, -1.875, .62, .72, -1, 'door'); t.box(-.4, 1.15, -1.9, .06, .1, .07, 'steel', metal=.7); t.box(0, 2.42, -1.86, 1.35, .12, .1, 'trim', r=.02)
    for s in (-1, 1): t.box(s * .62, .3, -1.86, .12, 2.14, .08, 'trim', r=.02)
    for x in (-3.4, 3.4): window(t, x, 1.2, -1.84, 1.9, 1.2, -1); window(t, x, 1.35, 3.43, 1.5, 1.0, 1)
    for s in (-1, 1): window(t, s * 5.53, 1.35, .8, 1.5, 1.0, s, side=True)
    t.box(0, 2.62, -2.1, .24, .1, .24, 'dark', r=.03); t.box(0, 2.56, -2.1, .16, .07, .16, 'warm', LAMP, .02)
    t.box(0, .05, -4.1, 1.7, .12, .55, 'concrete', r=.03)
    # what people leave on a porch
    t.box(-3.5, .72, -2.4, 1.7, .06, .42, 'plank', r=.01); t.box(-3.5, .95, -2.14, 1.7, .32, .05, 'plank', r=.01)
    for x in (-4.2, -2.8): t.box(x, .3, -2.4, .08, .42, .4, 'plank2', r=.01)
    t.box(4.9, .3, -2.2, .62, .95, .5, 'pump', r=.05); t.box(4.9, .62, -2.46, .5, .42, .02, 'sky', LIT, .004)            # drinks fridge
    for x, c in ((1.2, 'leaf'), (-1.2, 'leaf')):
        t.box(x, .31, -2.2, .42, .36, .42, 'brick', r=.04, top=(1.15, 1.15)); blob(t, (x, .85, -2.2), .32, c, random.Random(int(x * 9)), .9, 7, 4)
    t.box(2.0, .3, -2.05, .7, .9, .06, 'plank2', r=.01); t.panel([(1.72, .42, -2.09), (2.28, .42, -2.09), (2.28, 1.1, -2.09), (1.72, 1.1, -2.09)], 'dark', PLAIN, .9, (2, 1, 0))     # chalkboard
    # chimney, aerial, water butt, gas bottle, air conditioner
    t.box(-3, 3.5, 2.0, .7, 2.0, .7, 'brick', r=.03, rough=.9); t.box(-3, 5.5, 2.0, .86, .12, .86, 'concrete', r=.03)
    t.rod((5.0, 3.5, 2.4), (5.0, 7.4, 2.4), .035, 'steel'); t.rod((4.2, 7.0, 2.4), (5.8, 7.0, 2.4), .02, 'steel'); t.rod((4.5, 6.6, 2.4), (5.5, 6.6, 2.4), .02, 'steel'); t.rod((5.0, 7.2, 2.4), (3.6, 4.2, .9), .008, 'steel', 3)
    barrel(t, -5.0, 3.68, 'olive', .1, .3, 1.0); t.box(1.0, .5, 3.65, .9, .7, .35, 'white', r=.04); t.box(1.0, .56, 3.83, .7, .56, .02, 'grey', r=.01)
    for s in (0, .5): t.box(4.4 + s, .28, 3.62, .36, 1.0, .34, 'zinc', r=.12, metal=.3)
    return t


def truck():
    """The builders' pickup, with planks on its rack and tools in the back."""
    t = Thing('truck')
    t.box(0, .42, .05, 1.5, .22, 5.2, 'dark'); t.wheels(.92, (-1.75, 1.75), .42, .28)
    t.slab([(-2.85, .5), (-2.88, .95), (-2.72, 1.12), (-1.45, 1.22), (.55, 1.24), (.55, .5)], 0, 1.98, 'safety', metal=.1, rough=.35)
    t.slab([(-1.5, 1.2), (-.95, 1.82), (.4, 1.84), (.52, 1.22)], 0, 1.82, 'glass', WINDOW, .2, .08, .14); t.slab([(-.98, 1.8), (-.9, 1.9), (.36, 1.91), (.44, 1.82)], 0, 1.62, 'trim', rough=.4)
    for s in (-1, 1):
        t.rod((s * .78, 1.84, -.12), (s * .9, 1.22, -.1), .045, 'safety', 4, .1); t.box(s * 1.09, 1.25, -1.15, .2, .2, .1, 'dark', r=.03); t.box(s * 1.0, .78, -.45, .015, .02, 1.7, 'dark', r=.003); t.box(s * 1.0, .98, -.1, .03, .05, .22, 'dark', r=.01)
        for z in (-1.75, 1.75):      # wheel arches
            o = [(z + math.cos(a) * .56, .42 + math.sin(a) * .56) for a in np.linspace(0, math.pi, 9)]; i = [(z + math.cos(a) * .46, .42 + math.sin(a) * .46) for a in np.linspace(math.pi, 0, 9)]
            for k in range(8): t.slab([o[k], o[k + 1], i[7 - k], i[8 - k]], s * .99, .09, 'dark', rough=.8)
        t.box(s * .95, .66, 1.68, .1, .62, 2.25, 'safety', r=.03, rough=.35); t.box(s * .945, 1.27, 1.68, .13, .05, 2.25, 'dark', r=.01)
        for z in (.68, 2.7): t.rod((s * .92, 1.25, z), (s * .92, 2.12, z), .035, 'dark', 6)
        t.rod((s * .92, 2.12, -1.2), (s * .92, 2.12, 2.85), .035, 'dark', 6); t.rod((s * .92, 1.95, -1.0), (s * .92, 2.12, -1.0), .03, 'dark', 6)
    for z in (-1.0, .68, 2.7): t.rod((-.92, 2.12, z), (.92, 2.12, z), .03, 'dark', 6)
    t.box(0, .66, 1.68, 1.8, .06, 2.25, 'dark'); t.box(0, .66, 2.78, 1.96, .6, .08, 'safety', r=.03); t.box(0, .48, 2.86, 1.9, .16, .14, 'steel', r=.03, metal=.6)
    t.box(0, .52, -2.9, 1.95, .22, .14, 'steel', r=.04, metal=.6); t.box(0, .78, -2.885, 1.1, .2, .04, 'dark', r=.02); t.lamps(.76, .8, -2.88, 2.83, .15)
    for i in range(6): C['_w'] = mix(C['fresh'], C['plank2'], (i * 5 % 6) / 9); t.box(-.62 + i % 4 * .23, 2.16 + i // 4 * .09, .8 + (i * 3 % 4) * .12, .21, .08, 4.3, '_w', r=.008, rough=.8)
    t.box(.55, 2.16, .7, .34, .07, 3.6, 'steel', r=.01, metal=.5)       # ladder
    t.box(0, .72, .85, 1.7, .5, .45, 'zinc', r=.03, metal=.5); t.box(-.4, .72, 1.75, .7, .42, .8, 'plank', r=.02); barrel(t, .45, 1.65, 'barrel', .72, .24, .6); cone_at(t, .45, 2.35, .72)
    t.box(0, 1.91, -.35, .9, .12, .2, 'orange', LAMP, .03)
    return t


# ---- The countryside ----

def blob(t, at, r, color, rnd, squash=.8, sides=9, rows=5, sway=0.0, dark=.45):
    """A lump of leaves, darker underneath."""
    x, y, z = at
    turn, base = rnd.random() * 6, np.asarray(C[color]) * rnd.uniform(.88, 1.12)
    rings, cols = [], []
    for i in range(rows + 1):
        q = -math.pi / 2 + math.pi * (i + .35) / (rows + .7)
        k = (math.sin(q) + 1) / 2
        rings.append([(x + math.cos(turn + j / sides * math.tau + i * .35) * math.cos(q) * r * rnd.uniform(.84, 1.12), y + math.sin(q) * r * squash * rnd.uniform(.92, 1.06), z + math.sin(turn + j / sides * math.tau + i * .35) * math.cos(q) * r * rnd.uniform(.84, 1.12)) for j in range(sides)])
        cols += [mix(base * dark, base * 1.15, k)] * sides
    k = len(t.uv)
    t.loft(rings, '', cols, uv2=(0, 1))
    t.uv[k:] = [(LEAF, sway * v[1] / 10) for v in t.v[k:]]


def trunk(t, h, r=.2, lean=.15):
    t.tube((0, -.1, 0), (lean, h, 0), r * 1.3, r * .7, 7, C['bark'], (0, 1))


def tree1():
    """A broad tree, about 8 m. The game makes each one a little taller or shorter."""
    t, rnd = Thing('tree1'), random.Random(2)
    t.sharp = 180; trunk(t, 3.6, .22)
    for a, b in (((.1, 2.4, 0), (1.3, 4.0, .5)), ((.1, 2.6, 0), (-1.2, 4.1, -.5))): t.tube(a, b, .1, .06, 5, C['bark'], (0, 1))
    for at, r in (((0, 6.1, 0), 2.1), ((1.6, 4.7, .6), 1.75), ((-1.5, 4.8, -.7), 1.8), ((.2, 4.5, -1.7), 1.5), ((-.4, 4.6, 1.6), 1.55)): blob(t, at, r, 'leaf', rnd, .82, sway=1)
    return t


def tree2():
    """A tall, narrow one."""
    t, rnd = Thing('tree2'), random.Random(8)
    t.sharp = 180; trunk(t, 3, .16, 0)
    for at, r, s in (((0, 3.4, 0), 1.15, 1.3), ((.12, 5.6, .1), 1.2, 1.35), ((-.05, 7.7, 0), .85, 1.5)): blob(t, at, r, 'poplar', rnd, s, 9, 5, 1)
    return t


def tree3():
    """A pine in tiers."""
    t, rnd = Thing('tree3'), random.Random(5)
    t.sharp = 180; trunk(t, 2, .2, 0)
    for y, r, h in ((1.3, 2.0, 2.7), (2.9, 1.65, 2.5), (4.5, 1.25, 2.3), (6.0, .85, 2.2)):
        ring = lambda q, yy, w=0: [(math.cos(a) * q * (1 + w * (.16 if j % 2 else -.1)), yy - (w * .22 if j % 2 else 0), math.sin(a) * q * (1 + w * (.16 if j % 2 else -.1))) for j, a in enumerate(np.linspace(y, y + math.tau, 12, endpoint=False))]
        k, c = len(t.uv), np.asarray(C['pine'])
        t.loft([ring(r * .3, y + .15), ring(r, y, 1), ring(r * .5, y + h * .5, .4), ring(.04, y + h)], '', [tuple(c * f) for f in (.35, .8, 1.05, 1.3) for _ in range(12)], uv2=(0, 1), cap0=False)
        t.uv[k:] = [(LEAF, .7 * v[1] / 10) for v in t.v[k:]]
    return t


def bush():
    t, rnd = Thing('bush'), random.Random(6)
    t.sharp = 180
    for at, r in (((0, .55, 0), .85), ((.8, .4, .3), .6), ((-.7, .42, -.2), .65)): blob(t, at, r, 'bush', rnd, .8, 8, 4, .6)
    return t


def blades(t, n, h, spread, color, rnd):
    for i in range(n):
        a, r = rnd.random() * math.tau, rnd.random() ** .5 * spread
        x, z, tall, w = math.cos(a) * r, math.sin(a) * r, h * rnd.uniform(.6, 1.15), .035 + h * .05
        dx, dz = math.cos(a * 3) * w, math.sin(a * 3) * w
        lx, lz = math.cos(a) * tall * .3, math.sin(a) * tall * .3
        c = np.asarray(C[color]) * rnd.uniform(.8, 1.15)
        k = len(t.uv)
        t.piece([(x - dx, 0, z - dz), (x + dx, 0, z + dz), (x + lx, tall, z + lz)], [(0, 1, 2)], '', [c * .62, c * .62, mix(c, C['straw'], .15)], uv2=(0, 1), outward=(x, 9, z))
        t.piece([(x - dx, 0, z - dz), (x + dx, 0, z + dz), (x + lx, tall, z + lz)], [(0, 1, 2)], '', [c * .62, c * .62, mix(c, C['straw'], .15)], uv2=(0, 1), outward=(x, 9, z), invert=True)
        t.uv[k:] = [(GRASS, v[1] * .9) for v in t.v[k:]]


def tuft():
    t = Thing('tuft'); t.sharp = 180
    blades(t, 13, .5, .45, 'grass', random.Random(1)); return t


def flowers():
    t, rnd = Thing('flowers'), random.Random(9)
    t.sharp = 180; blades(t, 6, .3, .5, 'grass', rnd)
    for i in range(9):
        x, z, y = rnd.uniform(-.7, .7), rnd.uniform(-.7, .7), rnd.uniform(.22, .42)
        t.piece([(x + math.cos(a) * .065, y, z + math.sin(a) * .065) for a in np.linspace(0, math.tau, 6, endpoint=False)], [tuple(range(6))], '', C['white'], uv2=(0, .9), outward=(x, 0, z))
        t.uv[-6:] = [(PAINT, 0)] * 6
        t.piece([(x + math.cos(a) * .025, y + .012, z + math.sin(a) * .025) for a in np.linspace(0, math.tau, 4, endpoint=False)], [(0, 1, 2, 3)], '', C['yellow'], uv2=(0, .9), outward=(x, 0, z))
    return t


def fence():
    """Nine metres of post and rail, along x."""
    t, rnd = Thing('fence'), random.Random(3)
    def bar(x0, x1, y0, y1, z0, z1, c):      # plain boxes: there are hundreds of these
        t.loft([[(x, y, z) for y, z in ((y0, z0), (y1, z0), (y1, z1), (y0, z1))] for x in (x0, x1)], '', c, uv2=(0, .95))
    for x in (-4.5, -1.5, 1.5): bar(x - .08, x + .08, -.1, 1.25, -.08, .08, C['post'])
    for i in range(3):
        for y in (.42, .92): q = y + rnd.uniform(-.03, .03); bar(-4.52 + i * 3, -1.48 + i * 3, q, q + .13, -.12, -.07, mix(C['post'], (0, 0, 0), rnd.random() * .2))
    return t


def pole():
    t = Thing('pole')
    t.tube((0, -.2, 0), (0, 9, 0), .17, .11, 8, C['bark'], (0, .95)); t.box(0, 8.1, 0, .12, .14, 2.4, 'post', r=.02)
    for z in (-1.05, 0, 1.05): y = 9.05 if z == 0 else 8.36; t.rod((0, y - .16, z), (0, y, z), .05, 'zinc', 6)
    t.box(.3, 6.6, 0, .5, .9, .5, 'zinc', r=.1); return t


def wires():
    """From one pole to the next, 45 m further along x. A model of its own, because it is too thin to draw from far away."""
    t = Thing('wires')
    for z in (-1.05, 0, 1.05):
        y = 9.05 if z == 0 else 8.36
        p = [(x, y - 1.1 * (1 - (x / 22.5 - 1) ** 2), z) for x in np.linspace(0, 45, 9)]
        for a, b in zip(p, p[1:]): t.rod(a, b, .035, 'dark', 3, 0)
    return t


def bale():
    t = Thing('bale')
    t.revolve([(-.62, .5), (-.6, .72), (.6, .72), (.62, .5)], (0, .7), '', C['straw'], 16, (0, 1), cap0=True, cap1=True)
    for z in (-.3, .3): t.revolve([(z - .02, .728), (z + .02, .728)], (0, .7), '', C['plank2'], 16, (0, 1))
    return t


def gable(t, w, d, h, top, color='white', kind=PAINT, x=0, z=0):
    t.slab([(z - d / 2, 0), (z - d / 2, h), (z, top), (z + d / 2, h), (z + d / 2, 0)], x, w, color, kind, rough=.8)


def house1():
    """A one-storey house, front toward -Z. The game paints the walls."""
    t, rnd = Thing('house1'), random.Random(1)
    t.box(0, -.2, 0, 12.2, .45, 8.2, 'concrete', r=.03); gable(t, 12, 8, 3.1, 5.3)
    roof(t, 0, 13, (-4.7, 2.78), (0, 5.36), 9, 'slate', rnd=rnd); roof(t, 0, 13, (4.7, 2.78), (0, 5.36), 9, 'slate', rnd=rnd); t.box(0, 5.36, 0, 13, .12, .4, 'slate', r=.03)
    for s in (-1, 1): t.slab([(-4.7, 2.62), (-4.7, 2.8), (0, 5.4), (4.7, 2.8), (4.7, 2.62), (0, 5.2)], s * 6.5, .08, 'trim')
    # porch
    t.box(1.2, 0, -5.0, 4.4, .3, 2.2, 'plank2', r=.02); t.slab([(-6.3, 2.5), (-6.3, 2.62), (-3.9, 3.3), (-3.9, 3.15)], 1.2, 4.8, 'slate')
    for x in (-.8, 3.2): t.box(x, .3, -5.95, .15, 2.25, .15, 'trim', r=.02)
    t.box(1.2, .3, -4.04, 1.1, 2.15, .08, 'door', r=.02)
    for x in (-3.6, 4.4): window(t, x, 1.15, -4.02, 1.7, 1.25)
    for x in (-3.8, 0, 3.8): window(t, x, 1.15, 4.02, 1.4, 1.2, 1)
    for s in (-1, 1): window(t, s * 6.02, 1.15, .4, 1.4, 1.2, s, side=True)
    t.box(-3.2, 3.6, 1.6, .8, 2.6, .8, 'brick', r=.03); t.box(-3.2, 6.2, 1.6, .95, .14, .95, 'concrete')
    for x in (-5.4, -4.6, -2.6): blob(t, (x, .5, -4.6), .62, 'bush', rnd, .8, 7, 4)
    return t


def house2():
    """A taller farmhouse with a wing."""
    t, rnd = Thing('house2'), random.Random(4)
    gable(t, 8.5, 7.5, 5.6, 8.0, x=-2); gable(t, 5.5, 6, 3.0, 4.9, x=4.8, z=.4)
    for z in (-1, 1): roof(t, -2, 9.4, (z * 4.3, 5.28), (0, 8.06), 9, 'roof', rnd=rnd); roof(t, 5.0, 5.8, (.4 + z * 3.6, 2.72), (.4, 4.96), 7, 'roof', rnd=rnd)
    t.box(-2, 8.06, 0, 9.4, .12, .4, 'roof', r=.03)
    t.box(-2, 0, -4.7, 8.5, .3, 2.0, 'plank2', r=.02); t.slab([(-5.9, 2.75), (-5.9, 2.87), (-3.7, 3.4), (-3.7, 3.25)], -2, 9, 'roof')
    for x in (-6, -3.4, -.6, 2): t.box(x, .3, -5.6, .15, 2.5, .15, 'trim', r=.02)
    t.box(-2, .3, -3.79, 1.1, 2.15, .08, 'door', r=.02)
    for x in (-4.8, .8): window(t, x, 1.1, -3.77, 1.2, 1.4)
    for x in (-4.8, -2, .8):
        window(t, x, 4.0, -3.77, 1.1, 1.3); window(t, x, 4.0, 3.77, 1.1, 1.3, 1); window(t, x, 1.1, 3.77, 1.1, 1.3, 1)
    window(t, 4.9, 1.1, -2.62, 1.6, 1.2); window(t, 4.9, 1.1, 3.42, 1.6, 1.2, 1); window(t, -6.27, 4.0, 0, 1.1, 1.3, -1, side=True); window(t, 7.57, 1.1, .4, 1.3, 1.2, 1, side=True)
    t.box(-5.0, 6.2, .9, .85, 3.0, .85, 'brick', r=.03); t.box(-5.0, 9.2, .9, 1, .14, 1, 'concrete')
    return t


def barn():
    """A red barn with a silo."""
    t, rnd = Thing('barn'), random.Random(7)
    o = [(-6, 0), (-6, 4.2), (-4.1, 7.0), (0, 9.0), (4.1, 7.0), (6, 4.2), (6, 0)]
    t.slab(o, 0, 16, 'barnred', rough=.9)
    for i in range(21):
        for s in (-1, 1): t.box(-8 + i * .8, 0, s * 6.01, .05, 4.1, .04, 'rust', r=.005)
    for s in (-1, 1):
        for a, b, n in (((-6.4, 3.95), (-4.1, 7.05), 5), ((-4.2, 6.98), (0, 9.08), 5)): roof(t, 0, 17, (s * -a[0], a[1]), (s * -b[0], b[1]), n, 'slate', rnd=rnd)
        x = s * 8.03
        t.box(x, 0, 0, .06, 3.9, 4.2, 'barnred', r=.01)
        for z in (-2.1, 0, 2.1): t.box(x + s * .04, 0, z, .06, 3.9, .16, 'trim', r=.01)
        for y in (0, 1.9, 3.8): t.box(x + s * .04, y, 0, .06, .16, 4.3, 'trim', r=.01)
        for z in (-1.05, 1.05): t.rod((x + s * .05, .1, z - .95), (x + s * .05, 1.9, z + .95), .06, 'trim', 4, 0); t.rod((x + s * .05, 1.95, z + .95), (x + s * .05, 3.8, z - .95), .06, 'trim', 4, 0)
        t.box(x, 5.6, 0, .08, 1.3, 1.3, 'dark', r=.01); t.box(x + s * .02, 5.45, 0, .08, .14, 1.6, 'trim', r=.01); t.box(x + s * .02, 6.9, 0, .08, .14, 1.6, 'trim', r=.01)
    ring = lambda q, y: [(12 + math.cos(a) * q, y, -1 + math.sin(a) * q) for a in np.linspace(0, math.tau, 20, endpoint=False)]
    t.loft([ring(2.2, 0), ring(2.2, 10.5)], '', C['zinc'], uv2=(.3, .5)); t.loft([ring(2.3, 10.5), ring(1.9, 11.5), ring(1.1, 12.2), ring(.15, 12.5)], '', C['steel'], uv2=(.4, .4))
    for y in range(1, 11): t.loft([ring(2.24, y), ring(2.24, y + .08)], '', C['steel'], uv2=(.4, .5), cap0=False, cap1=False)
    return t


def welcome():
    """The sign where the lane meets the road. The game writes the name on it. Read from both sides along the road."""
    t = Thing('welcome')
    for x in (-1.9, 1.9): t.box(x, 0, 0, .2, 2.7, .2, 'post', r=.03); t.box(x, 2.7, 0, .28, .08, .28, 'trim', r=.02)
    t.box(0, 1.1, 0, 3.7, 1.3, .1, 'door', r=.03); 
    for y in (1.08, 2.36): t.box(0, y, 0, 3.8, .07, .14, 'trim', r=.02)
    rnd = random.Random(2)
    for x in (-1.6, -.8, .1, .9, 1.7): blob(t, (x, .22, .1), .34, 'bush', rnd, .8, 7, 4)
    return t


ALL = [hangar, hangar2, hangar3, frame1, frame2, frame3, supplies, rubble, barrier, stake, tie, cone, bench, sock, pump, shed, truck, tree1, tree2, tree3, bush, tuft, flowers, fence, pole, wires, bale, house1, house2, barn, welcome]

if __name__ == '__main__':
    main(ALL)
