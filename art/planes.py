"""Builds every plane in the game as a .glb file, plus planes.json with the facts the game needs to use them.

    pip install bpy && python art/planes.py [name ...]

Outside sizes follow the published length, span and height of real aircraft of each class.
Smaller proportions (where the wing starts, window positions) are judged by eye from drawings and are approximate.
"""
import json
import math
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
from planekit import *

OUT = Path(__file__).parent.parent / 'game' / 'models' / 'planes'
UP = 90


def gear(m, L, x, z, r, w, top, twin=0.0, leg=0.09, side=1):
    """One landing gear leg, with one wheel or two side by side."""
    g = z - L / 2
    m.tube((x, top, g), (x, r, g), leg, leg * 0.75, 8, STRUT, (0.5, 0.35))
    if twin:
        m.tube((x - twin / 2, r, g), (x + twin / 2, r, g), leg * 0.7, None, 6, STRUT)
        for s in (-1, 1):
            m.wheel(x + s * twin / 2, r, g, r, w)
    else:
        m.wheel(x, r, g, r, w)


def flaps(w, inner, outer, aileron, hinge=0.73, ail=0.76):
    """Gaps between moving parts of a wing, and the bare-metal leading edge."""
    for a, b in inner:
        w.gap(a, b, hinge)
        for t in (a, b):
            w.panel(t - 0.004, t + 0.004, hinge, 0.985, LINE, off=0.01, div=(1, 2))
    if aileron:
        w.gap(*aileron, ail)
        for t in aileron:
            w.panel(t - 0.006, t + 0.006, ail, 0.985, LINE, off=0.01, div=(1, 2))
    for a, b in outer:
        w.gap(a, b, 0.13)
        w.panel(a, b, 0.004, 0.05, METAL, True, (0.8, 0.28), 0.014, (4, 2))


def tail(m, L, fin, stab, thick=0.1, tee=False):
    """Fin and tailplane. fin: stations going up as (height, leading edge, chord). stab: (x, y, leading edge, chord)."""
    f = Wing(m, L, [(0, y, z, c, thick) for y, z, c in fin], 1, True, 0)
    f.skin('paint', WHITE, fin_uv(L, fin), (FIN, 0))
    n = len(fin)
    for top in (True, False):
        f.gap(n - 2 + 0.04, n - 1 - 0.06, 0.7, 0.007, top, lin('#5a6066'))
    for s in (1, -1):
        w = Wing(m, L, [(x, y, z, c, 0.09) for x, y, z, c in stab], s, camber=0)
        w.skin('paint' if tee else 'detail', WHITE if tee else WING, uv=(lambda p: (0.5, 0.97)) if tee else None, uv2=(FIN, 0) if tee else (0.15, 0.42))
        k = len(stab) - 1
        w.gap(k - 1 + 0.12, k - 0.05, 0.7, 0.01)
        w.panel(k - 1 + 0.05, k - 0.03, 0.004, 0.05, METAL, True, (0.8, 0.28), 0.012, (2, 1))


def airliner(name, L, span, height, width, tall, cy, nose, tail_z, cockpit, wing, winglet, engine, stab, fin, gears, doors, cabin, nose_drop, tail_rise, exits=()):
    """The shared recipe for low-wing jets with engines under the wing. Differences are all in the numbers."""
    m = Mesh(name)
    w, up, dn = width / 2, tall * 0.49, tall * 0.51
    n0, n1 = nose
    f = Fuselage(m, L, [
        (0.0, cy - nose_drop, 0.02, 0.02, 0.02), (n0 * 0.05, cy - nose_drop * 0.98, w * 0.24, up * 0.2, dn * 0.22), (n0 * 0.2, cy - nose_drop * 0.86, w * 0.5, up * 0.45, dn * 0.46),
        (n0 * 0.45, cy - nose_drop * 0.56, w * 0.73, up * 0.68, dn * 0.7), (n0 * 0.75, cy - nose_drop * 0.2, w * 0.9, up * 0.9, dn * 0.89), (n1, cy, w, up, dn),
        (tail_z, cy, w, up, dn), (tail_z + (L - tail_z) * 0.3, cy + tail_rise * 0.2, w * 0.9, up * 0.93, dn * 0.86), (tail_z + (L - tail_z) * 0.62, cy + tail_rise * 0.6, w * 0.58, up * 0.62, dn * 0.6),
        (L * 0.985 - 0.35, cy + tail_rise * 0.96, w * 0.17, up * 0.2, dn * 0.2), (L * 0.985, cy + tail_rise, w * 0.09, up * 0.1, dn * 0.1)], sides=30, rows=38)
    f.skin()
    m.revolve([(L * 0.985 - L / 2 - .02, w * 0.095), (L * 0.985 - L / 2 + 0.12, w * 0.07)], (0, cy + tail_rise), 'detail', DARK, 10, cap1=True)
    for s in (1, -1):
        for pane in cockpit:
            f.pane(pane, s)
    z0, z1, pitch, wy, ww, wh = cabin
    skip = [(d - 0.75, d + 0.75) for d, _, _ in doors] + [(e - 0.05, e + 0.05) for e in ()]
    f.windows(z0, z1, pitch, wy, ww, wh, skip)
    for z, wd, sill in doors:
        f.door(z, wd, sill, 1.85, -1); f.door(z, wd * 0.95, sill, 1.75, 1)
    for z in exits:
        for s in (1, -1):
            f.outline(z - 0.27, z + 0.27, wy - 0.5, wy + 0.45, s, 0.025)
    for z in (z0 + 3.2, z1 - 5.5):       # cargo doors, right side only
        f.outline(z - 0.7, z + 0.7, cy - dn * 0.86, cy - dn * 0.3, 1)

    # belly fairing where the wing passes through
    a, b = wing[0][2] - 1.6, wing[0][2] + wing[0][3] + 1.8
    rings = []
    for t in np.linspace(0, 1, 9):
        k = math.sin(math.pi * t) ** 0.6
        rings.append([(math.cos(q) * (w * (0.75 + 0.35 * k)), cy - dn * 0.62 - max(0, -math.sin(q)) * dn * (0.36 + 0.13 * k) + max(0, math.sin(q)) * 0.3, a + (b - a) * t - L / 2) for q in np.linspace(0, math.tau, 20, endpoint=False)])
    m.loft(rings, 'paint', WHITE, [((p[2] + L / 2) / L, 0.02) for r in rings for p in r], (BELLY, 0))

    ends = {}
    for s in (1, -1):
        k = len(wing)
        g = Wing(m, L, wing + winglet, s)
        g.skin(upto=k, caps=(True, False))
        g.skin('paint', WHITE, uv=lambda p: (0.5, (p[1] - wing[-1][1]) / max(0.5, winglet[-1][1] - wing[-1][1])), uv2=(WINGLET, 0), start=k - 1, caps=(False, True))
        flaps(g, [(1.03, 1.95), (2.05, 2.62)], [(1.25, 1.97), (2.03, 2.95)], (2.66, 2.95))
        for a, b in ((1.15, 1.9), (2.08, 2.55)):     # spoilers
            g.gap(a, b, 0.62, 0.004); g.panel(a, b, 0.625, 0.722, lin('#aab1b6'), off=0.013)
        for t in (1.5, 2.2, 2.52):                   # flap track fairings
            p = g.on(t, 0.7, False, 0)
            m.revolve([(p[2] - 1.3, 0.02), (p[2] - 0.6, 0.15), (p[2] + 0.5, 0.17), (p[2] + 1.6, 0.02)], (p[0], p[1] - 0.1), 'detail', WING, 8, (0.15, 0.42))
        ex, ey, ez, el, er, sq = engine
        jet_engine(m, L, s * ex, ey, ez, el, er, sq)
        # pylon
        u = g.on(1 + (ex - wing[1][0]) / (wing[2][0] - wing[1][0]), 0.02, False, 0)
        rings = [[(s * ex + dx, y, z - L / 2) for dx, y, z in ((-.16, ey + er * .8, z0p), (0, ey + er * .8, z0p - .35), (.16, ey + er * .8, z0p), (.16, ey + er * .8, z1p), (0, ey + er * .8, z1p + .3), (-.16, ey + er * .8, z1p))]
                 for z0p, z1p in ((ez + el * 0.3, ez + el * 0.98),)]
        rings.append([(p[0], u[1] + 0.12, p[2] + (el * 0.42 if i in (0, 1, 2) else el * 0.5)) for i, p in enumerate(rings[0])])
        m.loft(rings, 'paint', WHITE, [(0.5, 0.95)] * 12, (NACELLE, 0))
        ends['wing'] = g.on(len(wing) - 1, 0.1, True, 0.05)
    tail(m, L, fin, stab)

    g = Mesh(name + '_gear')
    (nz, nr), (mx, mz, mr) = gears
    gear(g, L, 0, nz, nr, 0.2, cy - dn * 0.9, 0.42)
    for s in (1, -1):
        gear(g, L, s * mx, mz, mr, 0.36, wing[1][1], 0.82, 0.13)
        g.tube((s * (mx - 0.1), 1.3, mz - L / 2), (s * (mx - 1.6), wing[1][1] - 0.1, mz - L / 2), 0.06)
    e = ends['wing']
    return dict(parts=[m, g], fuselage=f, door=doors[0], lights=dict(wing=[abs(e[0]), e[1], e[2]], tail=[0, cy + tail_rise, L / 2 - 0.1], top=[0, cy + up + 0.1, 0], bottom=[0, cy - dn * 1.15, 1.0]),
                engines=[[engine[0], engine[1], engine[2] - L / 2]])


def panes(z, kind='airliner'):
    """Windscreen and side windows, as (metres behind nose, angle) corners. The front pane meets its twin at the top."""
    a, b, c, d = z
    return [[(a, 89), (a + 0.12, 50), (b + 0.12, 46), (b, 89)],
            [(a + 0.2, 48), (a + 0.55, 23), (b + 0.32, 25), (b + 0.2, 45)],
            [(a + 0.63, 22), (c, 13), (d - 0.05, 22), (b + 0.4, 25)]]


def tylero_939():
    flat = lambda t, r: r * (1 - 0.09 * max(0, -math.sin(t)) ** 3)
    return airliner('tylero_939', 39.47, 35.79, 12.55, 3.76, 4.01, 3.35, (4.6, 6.2), 26.0, panes((1.55, 2.5, 2.75, 3.3)),
        [(0, 2.3, 12.2, 8.6, .13), (1.8, 2.35, 13.1, 7.5, .13), (5.8, 2.72, 15.2, 4.75, .115), (16.7, 3.8, 20.9, 1.65, .1)],
        [(17.25, 4.0, 21.25, 1.45, .09), (17.62, 4.5, 21.75, 1.2, .08), (17.9, 6.2, 22.95, 0.6, .08)],
        (4.83, 1.62, 11.9, 4.5, 1.06, flat), [(0.25, 4.35, 33.0, 4.6), (7.17, 5.15, 37.3, 1.45)],
        [(4.7, 26.6, 10.6), (5.25, 29.7, 8.0), (6.1, 32.0, 6.0), (12.55, 37.0, 2.4)], ((4.0, 0.34), (2.86, 19.6, 0.56)),
        [(5.0, 0.86, 2.62), (32.2, 0.76, 2.75)], (6.3, 31.1, 0.508, 3.85, 0.25, 0.35), 0.75, 1.15, (17.6, 18.6))


def dodidious_d520():
    r = airliner('dodidious_d520', 37.57, 35.8, 11.76, 3.95, 4.14, 3.75, (4.3, 5.8), 25.0, panes((1.55, 2.35, 2.75, 3.3)),
        [(0, 2.6, 10.9, 8.2, .14), (1.95, 2.65, 11.8, 7.1, .14), (6.4, 3.05, 14.1, 4.3, .12), (16.95, 3.95, 19.4, 1.6, .1)],
        [(17.4, 4.12, 19.7, 1.4, .09), (17.68, 4.6, 20.15, 1.15, .08), (17.9, 6.35, 21.4, 0.55, .08)],
        (5.75, 1.75, 10.5, 4.6, 1.18, None), [(0.25, 4.75, 31.0, 4.3), (6.22, 5.35, 34.7, 1.4)],
        [(5.2, 27.4, 8.6), (5.7, 28.7, 7.2), (6.2, 29.5, 6.2), (11.76, 34.2, 2.1)], ((5.07, 0.38), (3.8, 17.7, 0.58)),
        [(5.0, 0.81, 3.05), (30.0, 0.81, 3.1)], (6.3, 29.0, 0.533, 4.25, 0.26, 0.36), 0.62, 1.05, (15.7, 16.6))
    return r


def dodidious_d420():
    return airliner('dodidious_d420', 35.0, 35.1, 11.5, 3.5, 3.7, 3.3, (4.3, 5.8), 22.6, panes((1.6, 2.55, 2.9, 3.6)),
        [(0, 2.25, 11.2, 7.4, .13), (1.7, 2.3, 12.0, 6.3, .13), (5.6, 2.75, 14.0, 3.9, .115), (16.6, 4.0, 19.3, 1.45, .1)],
        [(17.05, 4.2, 19.6, 1.25, .09), (17.35, 4.7, 20.0, 1.0, .08), (17.55, 6.0, 20.9, 0.5, .08)],
        (5.1, 1.6, 10.6, 4.2, 1.1, None), [(0.25, 4.3, 28.9, 3.9), (6.1, 4.9, 32.6, 1.3)],
        [(4.6, 25.0, 8.2), (5.1, 26.4, 6.8), (5.7, 27.3, 5.8), (11.5, 32.2, 2.1)], ((4.0, 0.34), (3.35, 17.2, 0.54)),
        [(4.9, 0.81, 2.65), (28.0, 0.76, 2.75)], (6.2, 27.0, 0.55, 3.8, 0.28, 0.42), 0.68, 1.0, (16.4,))


def cleaver_c157():
    return airliner('cleaver_c157', 31.68, 28.65, 9.86, 3.01, 3.35, 2.95, (4.4, 5.8), 20.4, panes((1.45, 2.45, 2.85, 3.5)),
        [(0, 2.05, 10.3, 6.3, .13), (1.5, 2.1, 11.0, 5.4, .13), (4.7, 2.5, 12.7, 3.5, .115), (12.9, 3.45, 16.9, 1.35, .1)],
        [(13.4, 3.6, 17.25, 1.15, .09), (13.85, 4.0, 17.7, 0.95, .08), (14.32, 5.3, 18.9, 0.4, .08)],
        (4.15, 1.45, 9.5, 3.7, 0.86, None), [(0.2, 3.75, 25.7, 3.4), (5.0, 4.45, 28.9, 1.2)],
        [(4.1, 22.4, 7.4), (4.55, 23.7, 6.1), (5.1, 24.5, 5.2), (9.86, 28.7, 1.9)], ((3.5, 0.3), (2.6, 14.9, 0.48)),
        [(4.75, 0.76, 2.35), (24.6, 0.72, 2.5)], (6.0, 23.7, 0.787, 3.4, 0.28, 0.39), 0.62, 0.95)


def rear_jet(name, L, span, height, width, tall, cy, nose, tail_z, cockpit, wing, winglet, engine, stab, fin, gears, door, win, drop, rise, oval):
    """Private jets: low wing, engines on the rear body, tailplane on top of the fin."""
    m = Mesh(name)
    w, up, dn = width / 2, tall / 2, tall / 2
    n0, n1 = nose
    f = Fuselage(m, L, [
        (0, cy - drop, 0.02, 0.02, 0.02), (n0 * .03, cy - drop, w * .2, up * .17, dn * .18), (n0 * .12, cy - drop * .95, w * .38, up * .32, dn * .36), (n0 * .32, cy - drop * .78, w * .6, up * .5, dn * .58), (n0 * .62, cy - drop * .42, w * .81, up * .69, dn * .8),
        (n0 * .85, cy - drop * .14, w * .94, up * .91, dn * .94), (n1, cy, w, up, dn), (tail_z, cy, w, up, dn), (tail_z + (L - tail_z) * .4, cy + rise * .4, w * .78, up * .8, dn * .72),
        (tail_z + (L - tail_z) * .75, cy + rise * .85, w * .38, up * .4, dn * .36), (L * .955, cy + rise, w * .07, up * .1, dn * .1)], sides=26, rows=32)
    f.skin()
    for s in (1, -1):
        for pane in cockpit:
            f.pane(pane, s)
    z0, count, pitch, wy, ww, wh = win
    for i in range(count):
        z = z0 + i * pitch
        if oval:
            f.oval(z, wy, ww, wh, i)
        else:
            f.window(z, wy, ww, wh, i)
    f.door(door[0], door[1], door[2], door[3], -1, False)
    ends = None
    for s in (1, -1):
        g = Wing(m, L, wing + winglet, s)
        k = len(wing)
        g.skin(upto=k, caps=(True, not winglet))
        if winglet:
            g.skin('paint', WHITE, uv=lambda p: (0.5, (p[1] - wing[-1][1]) / (winglet[-1][1] - wing[-1][1])), uv2=(WINGLET, 0), start=k - 1, caps=(False, True))
        flaps(g, [(1.05, 1.6)], [(1.02, 1.97)], (1.63, 1.96))
        ex, ey, ez, el, er = engine
        jet_engine(m, L, s * ex, ey, ez, el, er, None, 0.78, 18)
        rings = [[(s * x, ey + 0.05 + dy, z - L / 2) for dy, z in ((0, ez + el * .22), (.09, ez + el * .4), (.09, ez + el * .7), (0, ez + el * .85), (-.09, ez + el * .7), (-.09, ez + el * .4))] for x in (0.1, ex - er * 0.85)]
        m.loft(rings, 'paint', WHITE, [(0.5, 0.95)] * 12, (NACELLE, 0))
        ends = g.on(k - 1, 0.1, True, 0.04)
    tail(m, L, fin, stab, 0.1, True)
    g = Mesh(name + '_gear')
    (nz, nr), (mx, mz, mr, twin) = gears
    gear(g, L, 0, nz, nr, 0.13, cy - dn * .85, twin * 0.6, 0.05)
    for s in (1, -1):
        gear(g, L, s * mx, mz, mr, 0.2, wing[1][1] + 0.05, twin, 0.07)
    return dict(parts=[m, g], fuselage=f, door=door[:3], lights=dict(wing=[abs(ends[0]), ends[1], ends[2]], tail=[0, cy + rise, L * .455], top=[0, fin[-1][0] + .12, fin[-1][1] + .4 - L / 2], bottom=[0, cy - dn - .05, 0]),
                engines=[[engine[0], engine[1], engine[2] - L / 2]])


def guzzy_violation():
    return rear_jet('guzzy_violation', 15.59, 16.26, 4.62, 1.6, 1.68, 1.68, (3.4, 4.3), 8.6, [[(2.35, 89), (2.45, 52), (3.1, 50), (3.05, 89)], [(2.5, 50), (2.8, 24), (3.5, 28), (3.15, 48)]],
        [(0, 1.02, 7.0, 2.7, .13), (.75, 1.05, 7.15, 2.45, .13), (8.05, 1.62, 8.35, 1.05, .11)], [],
        (1.42, 2.2, 9.2, 2.5, .46), [(0.05, 4.5, 13.5, 1.35), (3.15, 4.55, 14.35, 0.72)],
        [(2.3, 9.9, 4.6), (2.7, 11.3, 3.2), (3.0, 11.8, 2.75), (4.55, 13.4, 1.5)], ((1.9, .21), (2.3, 8.35, .28, 0)), (4.35, .62, 1.12, 1.2), (5.35, 6, .82, 1.98, .32, .42), .3, .62, True)


def walterstream_w560():
    return rear_jet('walterstream_w560', 30.41, 30.36, 7.82, 2.74, 2.8, 2.5, (4.7, 6.0), 18.0, [[(2.75, 89), (2.9, 50), (3.75, 48), (3.65, 89)], [(2.95, 48), (3.35, 23), (4.2, 25), (3.8, 46)], [(3.42, 22), (4.0, 14), (4.7, 21), (4.28, 25)]],
        [(0, 1.45, 12.6, 6.9, .12), (1.3, 1.5, 13.5, 5.9, .12), (13.9, 2.45, 21.8, 1.75, .09)], [(14.5, 2.65, 22.35, 1.45, .08), (14.85, 3.1, 22.9, 1.1, .08), (15.18, 4.3, 24.2, .5, .08)],
        (2.35, 3.15, 18.6, 5.0, .86), [(0.08, 7.55, 27.2, 2.5), (5.4, 7.6, 30.0, 1.0)],
        [(3.6, 19.2, 8.6), (4.2, 22.3, 5.6), (4.7, 23.0, 4.9), (7.7, 26.6, 2.9)], ((3.2, .3), (2.2, 16.6, .44, .55)), (6.0, .92, 1.75, 1.75), (7.6, 8, 1.35, 2.85, .66, .5), .5, .9, True)


def turboprop(name, L, sections, box, cockpit, win, doors, wing, winglet, nacelle, prop, fin, stab, tee, gears, high=False, sides=26, extra=None):
    """Two propeller engines on the wing."""
    m = Mesh(name)
    f = Fuselage(m, L, sections, box, sides, 34)
    f.skin()
    for s in (1, -1):
        for pane in cockpit:
            f.pane(pane, s)
    z0, count, pitch, wy, ww, wh, oval = win
    for i in range(count):
        z = z0 + i * pitch
        if oval:
            f.oval(z, wy, ww, wh, i)
        else:
            f.window(z, wy, ww, wh, i)
    for z, wd, sill, h in doors:
        f.door(z, wd, sill, h, -1, not oval)
    props, ends = [], None
    nx, ny, nz0, nz1, nr, drop = nacelle
    pr, blades, chord = prop
    for s in (1, -1):
        g = Wing(m, L, wing + winglet, s)
        k = len(wing)
        g.skin(upto=k, caps=(True, not winglet))
        if winglet:
            g.skin('paint', WHITE, uv=lambda p: (0.5, (p[1] - wing[-1][1]) / (winglet[-1][1] - wing[-1][1])), uv2=(WINGLET, 0), start=k - 1, caps=(False, True))
        flaps(g, [(k - 2 + .06, k - 2 + .55)], [(k - 2 + .04, k - 1.04)], (k - 2 + .58, k - 1.05))
        n = nz1 - nz0
        rings, uv = [], []
        for q, r, d, sq in ((0, .42, 0, 1), (.06, .62, -.02, 1.05), (.2, .86, -.1, 1.15), (.42, 1, -.12, 1.15), (.7, .85, 0, 1), (.9, .45, drop * .7, .8), (1, .08, drop, .7)):
            z = nz0 + q * n
            ring = [(s * nx + math.cos(a) * nr * r, ny + d * nr + math.sin(a) * nr * r * sq, z - L / 2) for a in np.linspace(0, math.tau, 18, endpoint=False)]
            rings.append(ring); uv += [(q, .5 + .5 * math.sin(a)) for a in np.linspace(0, math.tau, 18, endpoint=False)]
        m.loft(rings, 'paint', WHITE, uv, (NACELLE, 0))
        # chin intake and exhaust stubs
        m.revolve([(nz0 + n * .03 - L / 2, nr * .3), (nz0 + n * .035 - L / 2, nr * .02)], (s * nx, ny - nr * .72), 'detail', BLACK, 10, (0, .9), lambda t, r: r * (1 if abs(math.cos(t)) > .6 else .7))
        for e in ((-1, 1) if not high else (1,)):
            m.tube((s * nx + e * nr * .7, ny - nr * .1, nz0 + n * .2 - L / 2), (s * nx + e * nr * 1.12, ny + .02, nz0 + n * .27 - L / 2), nr * .2, nr * .17, 8, lin('#6b6258'), (.7, .4))
        c = (s * nx, ny, nz0 - .02)
        tag = 'R' if s > 0 else 'L'
        props += [propeller(f'prop_{tag}', c, pr, blades, L, chord), disc(f'blur_{tag}', c, pr, L)]
        ends = g.on(k - 1, .1, True, .04)
    tail(m, L, fin, stab, .1, tee)
    g = Mesh(name + '_gear')
    (nz, nr2, nt, ntop), (mx, mz, mr, twin, mtop) = gears
    gear(g, L, 0, nz, nr2, .15, ntop, nt, .05)
    for s in (1, -1):
        gear(g, L, s * mx, mz, mr, .22, mtop, twin, .08)
    if extra:
        extra(m, g, f)
    tz = sections[-1]
    return dict(parts=[m, g] + props, fuselage=f, door=doors[0][:3], lights=dict(wing=[abs(ends[0]), ends[1], ends[2]], tail=[0, tz[1], tz[0] - L / 2], top=[0, fin[-1][0] + .15, fin[-1][1] + .5 - L / 2], bottom=[0, f.y0 - .05, 0]),
                engines=[[nx, ny, nz0 - L / 2]])


def dixair_27():
    L = 27.17
    def sponsons(m, g, f):
        for s in (1, -1):      # the wheels fold into these pods on the lower body
            rings = [[(s * (1.25 + math.cos(a) * .48 * k), 1.12 + math.sin(a) * .5 * k, z - L / 2) for a in np.linspace(0, math.tau, 14, endpoint=False)] for z, k in ((10.2, .05), (10.8, .6), (11.8, 1), (13.6, 1), (14.8, .6), (15.6, .05))]
            m.loft(rings, 'paint', WHITE, [((p[2] + L / 2) / L, .1) for r in rings for p in r], (BELLY, 0))
        rings = [[(math.cos(a) * 1.15 * k, 3.6 + math.sin(a) * .62 * k, z - L / 2) for a in np.linspace(0, math.tau, 16, endpoint=False)] for z, k in ((9.7, .1), (10.4, .75), (11.4, 1), (13.4, 1), (14.8, .7), (15.8, .1))]
        m.loft(rings, 'paint', WHITE, [((p[2] + L / 2) / L, .97) for r in rings for p in r], (BODY, 0))
        f.outline(3.6, 4.9, 1.35, 2.9, 1)
    cy = 2.25
    return turboprop('dixair_27', L, [(0, 1.75, .02, .02, .02), (.2, 1.77, .4, .34, .32), (.8, 1.85, .78, .7, .62), (1.7, 2.0, 1.1, 1.02, .9), (2.8, 2.18, 1.34, 1.3, 1.18), (4.2, cy, 1.43, 1.4, 1.3), (18.2, cy, 1.43, 1.4, 1.3), (22, 2.55, 1.12, 1.14, 1.0), (25, 2.95, .62, .66, .55), (27.17, 3.2, .1, .12, .1)], 2.1,
        [[(1.3, 89), (1.38, 52), (2.2, 50), (2.15, 89)], [(1.42, 50), (1.7, 22), (2.55, 25), (2.25, 48)], [(1.78, 21), (2.2, 12), (2.95, 20), (2.62, 25)]],
        (5.9, 19, .81, 2.62, .27, .38, False), [(4.3, .74, 1.3, 1.75), (20.6, .7, 1.45, 1.6)],
        [(0, 3.98, 11.1, 2.6, .17), (5.0, 3.98, 11.1, 2.57, .17), (13.5, 4.28, 11.55, 1.55, .13)], [],
        (4.05, 3.62, 9.0, 13.9, .55, .35), (1.965, 6, .085),
        [(3.55, 19.0, 6.6), (4.0, 21.2, 4.5), (4.4, 21.8, 4.0), (7.45, 24.1, 2.2)], [(.05, 7.48, 24.2, 2.1), (3.65, 7.5, 24.75, 1.2)], True,
        ((1.9, .23, .3, 1.2), (2.05, 12.67, .43, .42, 1.1)), high=True, extra=sponsons)


def bybelcraft_jack_air():
    L = 14.22
    def strakes(m, g, f):
        for s in (1, -1):
            m.tube((s * 2.62, 1.3, 7.1 - L / 2), (s * 2.62, .7, 7.0 - L / 2), .05)
    return turboprop('bybelcraft_jack_air', L, [(0, 1.42, .02, .02, .02), (.1, 1.43, .24, .2, .2), (.7, 1.48, .47, .4, .42), (1.7, 1.56, .6, .52, .54), (2.5, 1.68, .7, .7, .68), (3.3, 1.75, .74, .8, .76), (4.2, 1.76, .75, .81, .78), (8.9, 1.76, .75, .81, .78), (11, 1.95, .55, .62, .55), (13, 2.2, .24, .32, .26), (13.9, 2.3, .06, .1, .08)], 2.3,
        [[(1.95, 89), (2.05, 50), (2.85, 47), (2.8, 89)], [(2.1, 48), (2.4, 22), (3.2, 24), (2.9, 45)], [(2.5, 21), (2.75, 14), (3.45, 18), (3.28, 23)]],
        (4.0, 7, .72, 2.05, .4, .4, True), [(9.4, .68, 1.3, 1.25)],
        [(0, 1.18, 5.0, 2.6, .17), (2.62, 1.38, 5.05, 2.3, .16), (8.45, 1.98, 5.95, 1.05, .12)], [(8.68, 2.08, 6.1, .85, .1), (8.82, 2.6, 6.65, .4, .09)],
        (2.62, 1.62, 3.05, 7.9, .43, -.2), (1.335, 4, .1),
        [(2.35, 9.4, 4.3), (2.65, 10.6, 3.0), (2.95, 11.1, 2.5), (4.27, 12.05, 1.6)], [(.05, 4.28, 12.1, 1.5), (2.8, 4.3, 12.75, .85)], True,
        ((2.35, .26, 0, 1.2), (2.62, 7.05, .25, .3, 1.3)), extra=strakes)


def single(name, L, sections, box, glass, wing, prop, fin, stab, gears, strut, cowl_vents, door, extra=None):
    """High-wing planes with one propeller and fixed wheels."""
    m = Mesh(name)
    f = Fuselage(m, L, sections, box, 24, 34)
    f.skin()
    for s in (1, -1):
        for pane in glass:
            f.pane(pane, s)
        if s < 0:
            f.outline(*door, s, .02)
    z0 = sections[0][0]
    cy = sections[0][1]
    for s in (1, -1):
        m.revolve([(z0 + .012 - L / 2, cowl_vents[1]), (z0 + .013 - L / 2, .001)], (s * cowl_vents[0], cy + cowl_vents[2]), 'detail', BLACK, 10, (0, .9), lambda t, r: r * (1 - .35 * abs(math.sin(t))))
    ends = None
    for s in (1, -1):
        g = Wing(m, L, wing, s, camber=.02)
        g.skin('paint', WHITE, uv=lambda p: (abs(p[0]) / wing[-1][0], .5), uv2=(WINGLET, .5))
        k = len(wing)
        for a, b in ((0.25, .97), (1.05, 1.95)):
            g.gap(a, b, .74, .008)
        ends = g.on(k - 1, .15, True, .03)
        a = g.on(*strut[1], False, -.02)
        z = strut[0]
        m.tube((s * f.at(z[0])[1] * .95, z[1], z[0] - L / 2), a, .035 * strut[2], None, 8, WHITE, flat=2.0)
    pr, blades, chord = prop
    c = (0, cy + .02, z0 - .03)
    tail(m, L, fin, stab, .09)
    g = Mesh(name + '_gear')
    (nz, nr, nw), (mx, mz, mr, mw, legy, legx) = gears
    gear(g, L, 0, nz, nr, nw, f.at(nz)[0] - f.at(nz)[3] * .8, 0, .035 * strut[2])
    for s in (1, -1):
        g.wheel(s * mx, mr, mz - L / 2, mr, mw)
        g.tube((s * legx, legy, mz - .1 - L / 2), (s * (mx - mw * .5), mr, mz - L / 2), .05 * strut[2], .035 * strut[2], 8, WHITE, flat=1.6)
    if extra:
        extra(m, g, f)
    tz = sections[-1]
    return dict(parts=[m, g, propeller('prop_C', c, pr, blades, L, chord), disc('blur_C', c, pr, L)], fuselage=f, door=[(door[0] + door[1]) / 2, door[1] - door[0], door[2]],
                lights=dict(wing=[abs(ends[0]), ends[1], ends[2]], tail=[0, tz[1], tz[0] - L / 2], top=[0, fin[-1][0] + .06, fin[-1][1] + .3 - L / 2], bottom=[0, f.y0 - .03, 0]), engines=[[0, cy, z0 - L / 2]])


def guzzy_127():
    L = 8.28
    box = lambda z: float(np.interp(z, [0, 1, 2, 5, 8], [2.6, 3.2, 4.2, 3.2, 2.2]))
    return single('guzzy_127', L, [(.28, 1.2, .3, .24, .3), (.36, 1.2, .4, .3, .38), (.8, 1.2, .46, .34, .44), (1.5, 1.22, .5, .38, .48), (1.75, 1.25, .52, .42, .5), (2.45, 1.32, .54, .72, .56), (3.9, 1.34, .54, .72, .56), (4.6, 1.36, .44, .54, .5), (6, 1.42, .26, .3, .32), (7.6, 1.5, .1, .14, .16), (7.95, 1.52, .04, .08, .08)], box,
        [[(1.78, 89), (1.72, 36), (2.4, 40), (2.4, 89)], [(1.95, 32), (2.0, 8), (2.62, 8), (2.52, 38)], [(2.68, 38), (2.7, 6), (3.45, 6), (3.38, 38)], [(3.52, 37), (3.55, 8), (4.15, 14), (4.05, 34)], [(4.15, 89), (4.12, 50), (4.75, 48), (4.8, 89)]],
        [(0, 2.08, 2.35, 1.63, .13), (2.6, 2.12, 2.35, 1.63, .13), (5.5, 2.21, 2.6, 1.12, .12)], (.95, 2, .1),
        [(1.55, 5.6, 2.3), (1.68, 6.45, 1.4), (1.8, 6.65, 1.2), (2.72, 7.35, .68)], [(.08, 1.5, 6.75, 1.0), (1.72, 1.52, 6.95, .7)],
        ((1.05, .19, .12), (1.27, 3.05, .21, .15, .9, .42)), ((2.6, .92), (1.0, .35), 1), (.2, .09, .04), (2.66, 3.5, .92, 1.9))


def guzzy_tacoma():
    L = 11.46
    box = lambda z: float(np.interp(z, [0, 1.5, 3, 7, 11], [2.4, 3.0, 4.6, 4.0, 2.4]))
    def extras(m, g, f):
        for s in (1, -1):
            for i in range(4):
                z = 4.25 + i * .68
                f.patch([(z - .2, f.deg_at(z, 2.42)), (z - .2, f.deg_at(z, 2.0)), (z + .2, f.deg_at(z, 2.0)), (z + .2, f.deg_at(z, 2.42))], 'glass', BLACK, .01, (2, 2), uv=(i + (0 if s > 0 else 500), 0), uv2=(1, 0), side=s)
        f.outline(5.6, 6.85, 1.32, 2.6, -1, .025)
        m.tube((.42, 1.5, 1.35 - L / 2), (.62, 1.38, 1.9 - L / 2), .11, .1, 10, lin('#6b6258'), (.7, .4))      # exhaust
        rings = [[(math.cos(a) * .52 * k, .98 + math.sin(a) * .3 * k, z - L / 2) for a in np.linspace(0, math.tau, 16, endpoint=False)] for z, k in ((2.3, .1), (2.8, .8), (3.6, 1), (6.2, 1), (7.2, .7), (7.9, .1))]
        m.loft(rings, 'paint', WHITE, [((p[2] + L / 2) / L, .05) for r in rings for p in r], (BELLY, 0))       # cargo pod
    return single('guzzy_tacoma', L, [(.35, 1.72, .22, .22, .26), (.5, 1.72, .36, .32, .4), (1.2, 1.74, .5, .44, .54), (2.1, 1.82, .62, .56, .66), (2.4, 1.86, .68, .62, .7), (3.15, 1.92, .79, .92, .8), (4, 1.92, .81, .94, .8), (6.9, 1.92, .81, .94, .8), (8.2, 2.05, .62, .74, .68), (10, 2.25, .32, .42, .42), (11.2, 2.4, .08, .14, .16)], box,
        [[(2.42, 89), (2.35, 40), (3.05, 44), (3.05, 89)], [(2.5, 36), (2.6, 9), (3.15, 9), (3.12, 42)], [(3.22, 41), (3.24, 6), (3.85, 6), (3.8, 40)]],
        [(0, 2.92, 3.5, 2.0, .16), (2.6, 3.03, 3.5, 1.98, .16), (7.93, 3.28, 3.85, 1.25, .12)], (1.35, 3, .085),
        [(2.45, 7.9, 3.3), (2.65, 9.0, 2.3), (2.85, 9.25, 2.1), (4.53, 10.3, 1.15)], [(.1, 2.5, 9.3, 1.55), (3.12, 2.52, 9.75, 1.0)],
        ((1.6, .27, .2), (1.78, 5.0, .33, .26, 1.3, .6)), ((4.0, 1.25), (1.12, .35), 1.5), (.24, .11, .0), (3.2, 3.9, 1.25, 2.55), extras)


PLANES = [guzzy_127, guzzy_tacoma, bybelcraft_jack_air, guzzy_violation, walterstream_w560, dixair_27, cleaver_c157, dodidious_d420, dodidious_d520, tylero_939]


def main():
    OUT.mkdir(parents=True, exist_ok=True)
    wanted = sys.argv[1:]
    facts_file = OUT / 'planes.json'
    facts = json.loads(facts_file.read_text()) if facts_file.exists() else {}
    for make in PLANES:
        if wanted and make.__name__ not in wanted:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        materials = {k: bpy.data.materials.new(k) for k in ('paint', 'detail', 'glass', 'blur')}
        for mat in materials.values():
            mat.use_nodes = True
        r = make()
        f, total, boxes = r['fuselage'], 0, []
        for part in r['parts']:
            ob, tris = part.build(materials)
            if hasattr(part, 'center'):
                x, y, z = part.center
                ob.location = (x, -z, y)
            total += tris
            if not hasattr(part, 'center'):
                boxes += part.v
        path = OUT / f'{make.__name__}.glb'
        bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_yup=True, export_apply=False, export_normals=True, export_tangents=False,
                                  export_materials='EXPORT', export_vertex_color='ACTIVE', export_all_vertex_colors=True, export_animations=False, export_skins=False, export_morph=False)
        v = np.array(boxes)
        size = np.ptp(v, axis=0)
        z, w, sill = r['door']
        near = lambda a: [round(float(q), 3) for q in a]
        facts[make.__name__] = dict(length=round(f.L, 2), span=round(float(size[0]), 2), height=round(float(v[:, 1].max()), 2), body=near([f.w, f.y0, f.y1]),
                                    door=near([-f.at(z)[1], sill, z - f.L / 2]), lights={k: near(p) for k, p in r['lights'].items()}, engines=[near(e) for e in r['engines']])
        print(f"{make.__name__:22} {total:6} triangles {path.stat().st_size // 1024:5} KB   length {size[2]:.2f}  span {size[0]:.2f}  height {v[:, 1].max():.2f}  lowest {v[:, 1].min():.2f}")
    facts_file.write_text('{\n' + ',\n'.join(f'  "{k}": {json.dumps(v)}' for k, v in sorted(facts.items())) + '\n}\n')


main()
