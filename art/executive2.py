"""Builds the rest of the executive airport, as .glb files in game/models/things/.

    pip install bpy && python art/executive2.py [name ...]

Uses the same kit as executive.py. A jet hangar covers 54 x 36 m and a depot 27 x 18 m, both open toward -Z.
"""
from executive import *

C.update({k: lin(v) for k, v in dict(sheet='#d9dcd8', sheet2='#c9cecb', band='#26465e', floor='#c2c0b8', line='#e0ab25').items()})


def cladding(t, x0, x1, z, h, face, y=0, color='sheet', step=1.5):
    """Tall flat panels along x, with a dark band near the top. face is the way the outside looks along z."""
    n = max(1, round((x1 - x0) / step)); w = (x1 - x0) / n
    for i in range(n): t.box(x0 + (i + .5) * w, y, z, w - .04, h, .22, color if i % 2 else 'sheet2', r=.02, metal=.15, rough=.5)
    t.box((x0 + x1) / 2, y + h - 1.5, z + face * .06, x1 - x0, .7, .22, 'band', r=.02)


def jet_hangar():
    t = Thing('jet_hangar'); W, F, B, H = 53.0, -17.4, 17.4, 9.4
    t.box(0, 0, 0, W + .4, .1, B - F + .4, 'floor', r=.02, rough=.35)
    for x in (-9, 9): t.box(x, .1, 0, .16, .006, 33, 'line', r=.001)
    for x in (-18, 0, 18): t.box(x, .1, 0, .22, .006, 26, 'band', r=.001)
    cladding(t, -W / 2, W / 2, B, H, 1)
    for s in (-1, 1):
        for i in range(23): t.box(s * W / 2, 0, F + (i + .5) * 34.8 / 23, .22, H, 34.8 / 23 - .04, 'sheet' if i % 2 else 'sheet2', r=.02, metal=.15, rough=.5)
        t.box(s * (W / 2 + .06), H - 1.5, 0, .22, .7, B - F, 'band', r=.02)
        # sliding doors, stacked at the sides
        for k in range(3): t.box(s * (W / 2 - 2.1), .1, F - .15 - k * .28, 4.0, H - 2.2, .16, 'sheet' if k % 2 else 'sheet2', r=.02, metal=.2); t.box(s * (W / 2 - 2.1), 4.2, F - .24 - k * .28, 3.2, 1.1, .04, 'sky', PLAIN, .01, .3, .1)
        t.box(s * (W / 2 - 4.3), 0, F + .3, .5, H - 1.8, .5, 'dark', r=.03)
    t.box(0, H - 2.1, F, W, 2.1, .5, 'white', r=.04); t.box(0, H - 2.15, F - .1, W, .22, .7, 'dark', r=.03); t.box(0, H - 1.3, F - .2, W, .5, .2, 'band', r=.02)
    # trusses, a low roof in two halves with skylights
    for z in (-14, -7, 0, 7, 14):
        t.box(0, H - 1.0, z, W - .5, .22, .3, 'steel', r=.02, metal=.4); t.box(0, H - .1, z, W - .5, .18, .25, 'steel', r=.02, metal=.4)
        for i in range(26): x = -25 + i * 2; t.rod((x, H - .9, z), (x + 1, H - .05, z), .05, 'steel', 4, .4); t.rod((x + 1, H - .05, z), (x + 2, H - .9, z), .05, 'steel', 4, .4)
        for x in (-18, 0, 18): t.box(x, H - 1.35, z, 1.6, .16, .5, 'dark', r=.03); t.box(x, H - 1.39, z, 1.4, .05, .36, 'warm', LAMP, .01)
    rows = 24
    for i in range(rows):
        z = F + (i + .5) * (B - F) / rows
        for s in (-1, 1):
            a, b = (0, H + 1.5), (s * (W / 2 + .4), H + .1); d = (B - F) / rows / 2 - .02; C['_r'] = mix(C['sheet2'], C['zinc'], .5 if i % 2 else .7)
            t.piece([(a[0], a[1], z - d), (b[0], b[1], z - d), (b[0], b[1], z + d), (a[0], a[1], z + d)], [(0, 1, 2, 3)], '', C['_r'], uv2=(.3, .5), outward=(s * 5, -99, z))
            t.piece([(a[0], a[1] - .12, z - d), (b[0], b[1] - .12, z - d), (b[0], b[1] - .12, z + d), (a[0], a[1] - .12, z + d)], [(0, 1, 2, 3)], '', C['white'], uv2=(.1, .8), outward=(s * 5, 99, z))
    for s in (-1, 1):
        for z in (-10.5, -3.5, 3.5, 10.5): y = lambda x: H + 1.55 - 1.4 * abs(x) / (W / 2 + .4); t.piece([(s * 7, y(7) + .02, z - 1), (s * 17, y(17) + .02, z - 1), (s * 17, y(17) + .02, z + 1), (s * 7, y(7) + .02, z + 1)], [(0, 1, 2, 3)], '', C['sky'], uv2=(.1, .2), outward=(s * 9, -99, z))
    t.piece([(-W / 2, H, B + .1), (W / 2, H, B + .1), (0, H + 1.5, B + .1)], [(0, 1, 2)], '', C['sheet2'], uv2=(.2, .5), outward=(0, H, -99)); t.piece([(-W / 2, H, F - .25), (W / 2, H, F - .25), (0, H + 1.5, F - .25)], [(0, 1, 2)], '', C['white'], uv2=(.2, .5), outward=(0, H, 99))
    # what stands at the back
    for x in (-22, -10, 4, 12): t.box(x, .1, B - .8, 2.4, 1.0, .7, 'band', r=.03); t.box(x, 1.1, B - .8, 2.5, .06, .8, 'steel', r=.01, metal=.6); t.box(x, 1.6, B - .2, 2.2, 1.0, .06, 'sheet2', r=.01)
    for x in (-15, 17): t.box(x, .1, B - .9, 1.2, 1.5, .7, 'red', r=.04); [t.box(x, .3 + i * .25, B - 1.27, 1.05, .03, .03, 'steel', r=.005, metal=.6) for i in range(5)]
    t.box(22, .1, B - 2.2, 1.6, .7, 2.8, 'yellow', r=.08); t.box(22, .8, B - 1.4, 1.3, .8, .9, 'dark', r=.06)
    t.box(-6, .02, B + .15, 1.1, 2.2, .1, 'band', r=.02); t.box(-6, 2.6, B + .25, .3, .18, .25, 'dark', r=.03); t.box(-6, 2.55, B + .25, .2, .05, .18, 'warm', LAMP, .01)
    return t


def fuel_depot():
    t = Thing('fuel_depot'); t.box(0, 0, 0, 26.4, .1, 17.4, 'concrete', r=.03, rough=.9)
    # two tanks in a walled basin, a small office, a canopy for the trucks
    for x, w, z, d in ((-8.3, 9.4, -7.6, .3), (-8.3, 9.4, 7.6, .3)): t.box(x, .1, z, w, .8, d, 'slabgrey', r=.03, rough=.9)
    for x in (-13, -3.6): t.box(x, .1, 0, .3, .8, 15.5, 'slabgrey', r=.03, rough=.9)
    for x in (-10.5, -6.1):
        ring = lambda q, z: [(x + math.cos(a) * q, 2.1 + math.sin(a) * q, z) for a in np.linspace(0, math.tau, 24, endpoint=False)]
        t.loft([ring(.7, -6.6), ring(1.35, -6.3), ring(1.6, -5.7), ring(1.6, 5.7), ring(1.35, 6.3), ring(.7, 6.6)], '', C['white'], uv2=(.2, .35))
        for z in (-3.8, 3.8): t.box(x, .1, z, 2.6, 1.0, .5, 'slabgrey', r=.03)
        t.loft([ring(1.615, -.35), ring(1.615, .35)], '', C['red'], uv2=(.1, .4), cap0=False, cap1=False); t.box(x, 3.65, 0, .7, .25, .7, 'steel', r=.04, metal=.5); t.rod((x, 3.8, -2), (x, 4.6, -2), .05, 'steel', 6, .5)
        t.rod((x, .6, -6.4), (x, .6, -8.0), .09, 'steel', 6, .5)
    t.rod((-10.5, .6, -8.0), (-2.2, .6, -8.0), .09, 'steel', 6, .5); t.box(-2.2, .1, -7.9, .9, 1.5, .7, 'red', r=.05); t.box(-2.2, 1.1, -8.27, .5, .3, .03, 'screen', LIT, .003)
    for x in (-1.2, 12.4):
        for z in (-7.4, 1.4): t.box(x, .1, z, .3, 4.6, .3, 'steel', r=.03, metal=.4)
    t.box(5.6, 4.7, -3, 14.8, .35, 10.2, 'white', r=.04); t.box(5.6, 4.66, -3, 14.4, .05, 9.8, 'sheet2', r=.01); t.box(5.6, 4.75, -8.13, 14.9, .28, .08, 'red', r=.01)
    for x in (.5, 5.6, 10.7): t.box(x, 4.6, -3, 1.4, .06, .4, 'warm', LAMP, .01)
    for i in range(4): t.box(-1.2 + i * 4.53, .1, -3, .14, .006, 9, 'line', r=.001)
    t.box(8.6, .1, 5.6, 7.6, 3.0, 4.6, 'sheet', r=.04); t.box(8.6, 3.1, 5.6, 8.0, .22, 5.0, 'band', r=.03)
    window(t, 7.0, 1.1, 3.28, 1.8, 1.1, -1, 'dark'); t.box(10.6, .15, 3.27, 1.0, 2.15, .08, 'band', r=.02); t.box(10.6, 2.5, 3.2, .3, .16, .2, 'warm', LAMP, .01)
    for x in (.8, 1.7): barrel(t, x, 6.6, 'barrel', .1)
    t.box(3.0, .1, 6.8, 1.1, 1.3, .6, 'red', r=.04)
    return t


ALL = [jet_hangar, fuel_depot]

if __name__ == '__main__':
    main(ALL)
