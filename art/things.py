"""Builds vehicles, cars and terminal furniture as .glb files in game/models/things/.

    pip install bpy && python art/things.py [name ...]

Each is one mesh with one material, so the game can draw hundreds in one go.
Vehicles face -Z with their middle at the origin. Furniture starts at its north-west corner, with the public side toward +Z.
UV.x says what a surface is: 0 plain, 1 painted in the owner's color, 2 lit (screens and lamps), 3 glass, 4 lamp that is only bright at night,
5 leaves and cloth that move in the wind (UV.y says how far), 6 a window with someone home at night,
7 grass, which moves too and is lit like the ground it stands on.
"""
import math
import sys
from pathlib import Path

import bpy
import numpy as np

sys.path.insert(0, str(Path(__file__).parent))
from planekit import *

OUT = Path(__file__).parent.parent / 'game' / 'models' / 'things'
PLAIN, PAINT, LIT, WINDOW, LAMP, LEAF, HOME, GRASS = range(8)
C = dict(white='#e9ebea', cream='#efe9dc', grey='#9aa4ab', steel='#b4bcc2', dark='#2b3036', navy='#1d3a52', blue='#2f6690', yellow='#e2ad2c', red='#b83226', wood='#b98a5a', oak='#8a6040', glass='#101a22',
         screen='#ffcf6b', green='#6fe39a', stop='#ff6350', warm='#ffd9a0', seat='#2d4a5e', orange='#d2603a', rubber='#1b1d20', sky='#9fd0ff', tile='#dbe5e8', teal='#5f8792')
C = {k: lin(v) for k, v in C.items()}


class Thing(Mesh):
    kind = PLAIN

    def piece(self, verts, faces, mat, color=WHITE, uv=None, uv2=(0, 0.6), outward=None, invert=False):
        super().piece(verts, faces, 'thing', color, [(self.kind, 0)] * len(verts), uv2, outward, invert)

    def box(self, x, y, z, w, h, d, color='white', kind=PLAIN, r=0.04, metal=0.0, rough=0.55, top=None):
        """A box with softened edges. x and z are its middle, y its underside. top = (width share, depth share) tapers it."""
        self.kind = kind
        r = min(r, w * 0.3, h * 0.3, d * 0.3)
        tw, td = top or (1, 1)
        def ring(yy, inset, a, b):
            hw, hd = w * a / 2 - inset, d * b / 2 - inset
            c = max(r - inset, r * 0.3)
            return [(x + sx * (hw - (c if k == q else 0)), yy, z + sz * (hd - (0 if k == q else c)))
                    for sx, sz, q in ((1, 1, 1), (-1, 1, 0), (-1, -1, 1), (1, -1, 0)) for k in (0, 1)]
        self.loft([ring(y, r * 0.5, 1, 1), ring(y + r * 0.5, 0, 1, 1), ring(y + h - r * 0.6, 0, tw, td), ring(y + h, r * 0.6, tw, td)], '', C[color], uv2=(metal, rough))
        self.kind = PLAIN

    def slab(self, profile, x, w, color='white', kind=PLAIN, metal=0.0, rough=0.5, inset=0.0):
        """A side outline, given as (z, y) points, pulled across the width. Good for cabs and cars. inset narrows the sides near the top."""
        self.kind = kind
        ys = [p[1] for p in profile]
        k = lambda y: inset * (y - min(ys)) / (max(ys) - min(ys))
        e = min(0.05, w * 0.1)
        mid = (sum(p[0] for p in profile) / len(profile), sum(ys) / len(profile))
        def side(dx, shrink):
            return [(x + dx * (w / 2 - k(y)) - math.copysign(0, dx), mid[1] + (y - mid[1]) * shrink, mid[0] + (z - mid[0]) * shrink) for z, y in profile]
        self.loft([side(-1, 0.97), [(p[0] + e, *p[1:]) for p in side(-1, 1)], [(p[0] - e, *p[1:]) for p in side(1, 1)], side(1, 0.97)], '', C[color], uv2=(metal, rough))
        self.kind = PLAIN

    def panel(self, pts, color='glass', kind=WINDOW, rough=0.08, away=(0, 0, 0)):
        """One flat face, for windows and signs."""
        self.kind = kind
        self.piece(pts, [tuple(range(len(pts)))], '', C[color], uv2=(0.1, rough), outward=np.array(away, float))
        self.kind = PLAIN

    def rod(self, a, b, r=0.03, color='steel', sides=6, metal=0.5):
        self.tube(a, b, r, None, sides, C[color], (metal, 0.4))

    def wheels(self, x, zs, r=0.45, w=0.3):
        for z in zs:
            for s in (-1, 1):
                self.wheel(s * x, r, z, r, w)

    def lamps(self, x, y, z, back, size=0.16):
        for s in (-1, 1):
            self.box(s * x, y, z, size * 1.6, size, 0.05, 'warm', LAMP, 0.01)
            self.box(s * x, y, back, size * 1.6, size, 0.05, 'stop', LAMP, 0.01)


# ---- Vehicles ----

def cab(t, z, w, h, d, y, color, slope=0.35, kind=PLAIN):
    """A truck cab with its windows. z is the front face."""
    t.slab([(z, y), (z, y + h * .45), (z + slope, y + h * .96), (z + slope + .1, y + h), (z + d, y + h), (z + d, y)], 0, w, color, kind)
    a, b, i = (z - .015 + slope * .08, y + h * .5), (z - .015 + slope * .86, y + h * .9), w / 2 - .14
    t.panel([(-i, a[1], a[0]), (i, a[1], a[0]), (i, b[1], b[0]), (-i, b[1], b[0])], away=(0, y, z + d))
    for s in (-1, 1):
        x = s * (w / 2 + .012)
        t.panel([(x, y + h * .5, z + slope * .45 + .08), (x, y + h * .5, z + d - .25), (x, y + h * .9, z + d - .25), (x, y + h * .9, z + slope + .12)], away=(0, y, z + d / 2))
        t.box(s * (w / 2 + .14), y + h * .5, z + slope * .4, .1, .35, .16, 'dark', r=.02)


def fuel_truck():
    t = Thing('fuel_truck')
    t.box(0, .5, .15, 1.0, .25, 7.4, 'dark'); t.wheels(.98, (-2.75, 1.5, 2.65), .48, .32)
    cab(t, -3.95, 2.3, 1.9, 1.65, .55, 'white')
    t.box(0, .45, -3.98, 2.3, .28, .2, 'dark')
    ring = lambda z, k: [(math.cos(a) * 1.16 * k, 1.75 + math.sin(a) * .86 * k, z) for a in np.linspace(0, math.tau, 20, endpoint=False)]
    t.loft([ring(-2.1, .86), ring(-1.98, 1), ring(3.6, 1), ring(3.72, .86)], '', C['yellow'], uv2=(.1, .35))
    for z in (-1.4, .85, 3.1):
        t.loft([ring(z, 1.012), ring(z + .12, 1.012)], '', C['steel'], uv2=(.7, .35))
    t.box(0, 2.56, .8, .7, .06, 5.2, 'dark', r=.01)                      # walkway on the tank
    for z in (-.8, .8, 2.4): t.box(0, 2.6, z, .5, .1, .5, 'steel', metal=.6)
    for s in (-1, 1):
        t.box(s * 1.02, .62, .1, .3, .62, 1.6, 'red', r=.05)               # hose cabinets
        t.rod((s * .36, 2.62, -1.7), (s * .36, 3.0, -1.7)); t.rod((s * .36, 3.0, -1.7), (s * .36, 3.0, 3.3)); t.rod((s * .36, 2.62, 3.3), (s * .36, 3.0, 3.3))
    t.revolve([(-.2, .34), (.2, .34)], (0, .98), '', C['rubber'], 14, cap0=True, cap1=True)
    t.box(0, .5, 3.78, 2.3, .5, .16, 'white')                              # rear bumper
    t.box(0, 2.44, -3.05, .5, .13, .22, 'orange', LAMP); t.lamps(.85, .8, -4.0, 3.88)
    return t


def bag_cart():
    t = Thing('bag_cart')
    # tractor
    t.slab([(-3.45, .3), (-3.45, .85), (-3.3, .98), (-2.35, 1.02), (-2.3, .55), (-1.5, .55), (-1.5, .3)], 0, 1.35, 'white')
    t.box(0, .55, -1.62, 1.3, .55, .22, 'white'); t.box(0, .56, -1.95, .55, .18, .45, 'dark'); t.box(0, .7, -1.76, .55, .5, .12, 'dark')
    t.rod((0, .95, -2.4), (0, 1.22, -2.25), .025, 'dark'); t.box(0, 1.2, -2.24, .36, .03, .36, 'dark', r=.01)
    for s in (-1, 1): t.rod((s * .58, 1.0, -1.62), (s * .58, 1.95, -1.68), .03, 'dark')
    t.box(0, 1.93, -2.0, 1.3, .06, 1.0, 'blue'); t.box(0, 1.98, -1.9, .16, .13, .16, 'orange', LAMP)
    t.wheels(.62, (-3.05, -1.85), .28, .2); t.lamps(.45, .62, -3.47, -1.48, .1)
    t.rod((0, .36, -1.5), (0, .36, -.85), .04, 'dark')
    # open trailer, so the load shows from above
    t.box(0, .42, .4, 1.5, .1, 2.6, 'steel', metal=.4); t.box(0, .3, .4, .7, .14, 2.3, 'dark'); t.wheels(.66, (-.45, 1.25), .22, .16)
    for z in (-.88, 1.68):
        t.box(0, .52, z, 1.5, .75, .05, 'blue', r=.01)
        for s in (-1, 1): t.rod((s * .72, .5, z), (s * .72, 1.4, z), .03)
    for s in (-1, 1): t.box(s * .73, .52, .4, .04, .16, 2.5, 'blue', r=.01)
    return t


def tug():
    t = Thing('tug')
    t.slab([(-2.4, .32), (-2.4, .85), (-2.2, 1.02), (.1, 1.05), (.1, .8), (1.5, .8), (1.5, 1.05), (2.3, 1.0), (2.4, .85), (2.4, .32)], 0, 2.5, 'yellow')
    t.box(0, .3, 0, 2.54, .26, 4.0, 'dark'); t.wheels(1.12, (-1.45, 1.45), .46, .34)
    for x in (-.9, -.3, .3, .9): t.panel([(x - .22, .42, -2.415), (x + .02, .42, -2.415), (x + .22, .78, -2.415), (x - .02, .78, -2.415)], 'dark', PLAIN, .6)   # warning stripes
    t.box(0, .85, .85, 2.0, .98, 1.25, 'white', top=(.9, .85)); 
    for s in (-1, 1): t.panel([(s * 1.012, 1.2, .32), (s * 1.012, 1.2, 1.38), (s * .93, 1.72, 1.3), (s * .93, 1.72, .42)], away=(0, 1, .8))
    for q, e in ((.21, .3), (1.49, 1.4)): t.panel([(-.85, 1.2, q), (.85, 1.2, q), (.78, 1.72, e), (-.78, 1.72, e)], away=(0, 1, .85))
    t.box(0, 1.83, .85, .5, .13, .2, 'orange', LAMP); t.rod((0, .5, -2.4), (0, .45, -3.1), .07, 'steel'); t.lamps(.85, .62, -2.42, 2.42)
    return t


def stairs():
    t = Thing('stairs')
    # top at 3.2 m; the game scales it to each plane's door
    n, z0, z1 = 14, 3.7, -.05
    for i in range(n):
        q = i / (n - 1)
        t.box(0, .28 + q * 2.72, z0 + (z1 - z0) * q, 1.3, .06, .34, 'steel', r=.01, metal=.5)
        t.box(0, .1 + q * 2.72, z0 + (z1 - z0) * q - .15, 1.3, .2, .03, 'grey', r=.005)
    t.box(0, 3.0, -.7, 1.7, .12, 1.3, 'steel', metal=.4); t.box(0, 3.02, -1.36, 1.7, .14, .1, 'rubber')
    for s in (-1, 1):
        x = s * .72
        t.slab([(z0 + .2, .08), (z0 + .2, .34), (z1 - .05, 3.1), (z1 - .05, 2.76)], x, .07, 'white')
        t.slab([(z0, .75), (z0, 1.05), (z1, 4.0), (z1, 3.2)], x, .035, 'white', rough=.4)
        t.rod((x, 1.18, z0 + .05), (x, 4.12, z1), .035, 'yellow'); t.rod((x, .3, z0 + .05), (x, 1.18, z0 + .05), .03)
        t.box(s * .8, 3.1, -.68, .04, .95, 1.25, 'white', r=.01); t.rod((s * .8, 4.1, -.05), (s * .8, 4.1, -1.3), .035, 'yellow')
        for z in (.9, -.9): t.rod((s * .62, .4, z), (s * .62, 2.95 if z < 0 else 2.3, z * .6), .05, 'grey')
    t.box(0, .32, .9, 1.35, .16, 4.4, 'dark'); t.wheels(.68, (-.9, 2.6), .26, .18)
    return t


def bus():
    t = Thing('bus')
    t.slab([(-6.0, .34), (-6.0, 1.3), (-5.85, 2.75), (-5.7, 2.95), (5.85, 2.95), (6.0, 2.8), (6.0, .34)], 0, 2.9, 'white')
    t.box(0, .3, 0, 2.93, .3, 11.8, 'blue', r=.02); t.wheels(1.28, (-4.2, 3.4), .48, .3)
    t.panel([(-1.3, 1.25, -6.015), (1.3, 1.25, -6.015), (1.25, 2.6, -5.885), (-1.25, 2.6, -5.885)], away=(0, 1, 0)); t.box(0, 2.66, -5.9, 1.5, .2, .06, 'screen', LIT, .01)
    t.panel([(-1.25, 1.4, 6.015), (1.25, 1.4, 6.015), (1.25, 2.5, 6.015), (-1.25, 2.5, 6.015)], away=(0, 1, 0))
    for s in (-1, 1):
        x = s * 1.462
        for a, b, y in ((-5.6, -5.0, 1.2), (-4.9, -3.4, 1.3), (-1.7, .1, 1.3), (1.9, 3.3, 1.3), (3.45, 5.7, 1.3)): t.panel([(x, y, a), (x, y, b), (x, 2.55, b), (x, 2.55, a)], away=(0, 1, (a + b) / 2))
        for a in (-3.3, -2.5, .25, 1.05): t.panel([(x + s * .004, .5, a), (x + s * .004, .5, a + .74), (x + s * .004, 2.6, a + .74), (x + s * .004, 2.6, a)], away=(0, 1, a))
    for z in (-3.0, 2.2): t.box(0, 2.93, z, 1.7, .22, 2.2, 'grey', r=.08)
    t.lamps(1.05, .72, -6.02, 6.02)
    return t


def fire_truck():
    t = Thing('fire_truck')
    t.box(0, .75, .2, 1.1, .3, 9.6, 'dark'); t.wheels(1.18, (-3.1, 1.7, 3.3), .68, .45)
    t.slab([(-5.0, .85), (-5.05, 1.5), (-4.6, 2.9), (-4.4, 3.05), (-2.5, 3.05), (-2.5, .85)], 0, 2.85, 'red')
    t.panel([(-1.28, 1.6, -5.04), (1.28, 1.6, -5.04), (1.2, 2.82, -4.66), (-1.2, 2.82, -4.66)], away=(0, 1.5, 0))
    for s in (-1, 1):
        x = s * 1.437
        t.panel([(x, 1.65, -4.85), (x, 1.65, -3.75), (x, 2.75, -3.75), (x, 2.75, -4.5)], away=(0, 2, -4)); t.panel([(x, 1.75, -3.6), (x, 1.75, -2.75), (x, 2.75, -2.75), (x, 2.75, -3.6)], away=(0, 2, -3))
        for z in (-1.6, -.45, .7, 1.85, 3.0): t.box(s * 1.42, 1.62, z, .06, 1.05, 1.02, 'steel', r=.02, metal=.6)    # roller shutters
        t.box(s * 1.435, 1.36, .75, .03, .16, 8.3, 'white', r=.005)
        t.box(s * .95, 3.05, -3.0, .5, .16, .25, 'stop', LAMP)
        t.rod((s * 1.25, 2.95, -1.9), (s * 1.25, 3.3, -1.9)); t.rod((s * 1.25, 3.3, -1.9), (s * 1.25, 3.3, 4.6)); t.rod((s * 1.25, 2.95, 4.6), (s * 1.25, 3.3, 4.6))
    t.slab([(-2.45, 1.0), (-2.45, 2.95), (4.9, 2.95), (5.05, 2.7), (5.05, 1.0)], 0, 2.8, 'red'); t.box(0, 2.94, 1.2, 2.0, .05, 6.4, 'grey', r=.01)
    t.box(0, 3.05, -4.0, 1.9, .16, .3, 'sky', LAMP)
    t.box(0, 3.05, -3.5, .7, .28, .7, 'steel', metal=.5); t.rod((0, 3.42, -3.4), (0, 3.62, -5.2), .11, 'steel', 8); t.rod((0, 3.6, -5.1), (0, 3.65, -5.5), .15, 'dark', 8)      # roof cannon
    t.box(0, .7, -5.1, 2.7, .42, .35, 'white'); t.rod((0, .75, -5.2), (0, .7, -5.6), .09, 'steel', 8); t.lamps(1.05, 1.18, -5.08, 5.08, .2)
    return t


def car(name, body, roof, glass, w, r, axles):
    t = Thing(name)
    t.slab(body, 0, w, 'white', PAINT, .25, .3); t.slab(glass, 0, w - .14, 'glass', WINDOW, .2, .08, .16); t.slab(roof, 0, w - .4, 'white', PAINT, .25, .3)
    for z in axles:
        for s in (-1, 1): t.wheel(s * (w / 2 - .1), r, z, r, .22)
    a, b = min(p[0] for p in body), max(p[0] for p in body)
    t.lamps(w / 2 - .28, .62, a - .005, b + .005, .13); t.box(0, .28, a - .01, w * .9, .16, .08, 'dark'); t.box(0, .28, b + .01, w * .9, .16, .08, 'dark')
    return t


def car_sedan():
    return car('car_sedan', [(-2.2, .28), (-2.22, .6), (-2.05, .76), (-1.0, .9), (1.4, .94), (2.15, .86), (2.22, .6), (2.2, .28)], [(-.28, 1.38), (-.2, 1.42), (.75, 1.42), (.9, 1.37)], [(-1.0, .88), (-.28, 1.38), (.85, 1.38), (1.55, .92)], 1.8, .33, (-1.35, 1.35))


def car_suv():
    return car('car_suv', [(-2.25, .34), (-2.28, .75), (-2.1, .95), (-1.05, 1.06), (2.1, 1.08), (2.25, .9), (2.25, .34)], [(-.4, 1.62), (-.3, 1.68), (1.75, 1.66), (1.85, 1.6)], [(-1.05, 1.04), (-.4, 1.62), (1.8, 1.61), (2.1, 1.06)], 1.9, .38, (-1.4, 1.4))


def car_van():
    return car('car_van', [(-2.5, .34), (-2.52, .8), (-2.3, 1.02), (-1.75, 1.15), (2.5, 1.15), (2.52, .34)], [(-1.05, 1.9), (-.9, 1.98), (2.35, 1.98), (2.42, 1.9)], [(-1.75, 1.13), (-1.05, 1.9), (2.42, 1.9), (2.5, 1.13)], 1.95, .36, (-1.6, 1.55))


# ---- Furniture ----

def lines(t, x, y, z, w, h, rows, color='dark', face=1):
    """Dark bars across a lit screen, so it reads as text from a distance."""
    for i in range(rows):
        yy = y + h * (i + .5) / rows
        for a, b in ((-.46, -.24), (-.2, .16), (.24, .46)):
            t.panel([(x + a * w, yy - h * .2 / rows, z), (x + b * w, yy - h * .2 / rows, z), (x + b * w, yy + h * .2 / rows, z), (x + a * w, yy + h * .2 / rows, z)], color, PLAIN, .9, (x, yy, z - face))


def board(t, x, y, z, w, h, rows=3, color='screen', both=False):
    """A hanging sign with a lit face."""
    t.box(x, y, z, w, h, .14, 'navy', r=.03)
    for s in (1, -1) if both else (1,):
        t.box(x, y + h * .14, z + s * .075, w * .92, h * .72, .012, color, LIT, .002); lines(t, x, y + h * .16, z + s * .084, w * .88, h * .68, rows, face=s)


def check_in():
    t = Thing('check_in')
    t.box(1.0, 0, 1.55, 1.72, 1.04, .58, 'cream', r=.05); t.box(1.0, .1, 1.85, 1.5, .5, .03, 'blue', r=.01); t.box(1.0, 1.04, 1.55, 1.82, .06, .74, 'navy', r=.02)
    t.box(1.5, 1.1, 1.42, .06, .16, .06, 'dark'); t.box(1.5, 1.22, 1.42, .44, .3, .04, 'dark', r=.01); t.panel([(1.31, 1.25, 1.395), (1.69, 1.25, 1.395), (1.69, 1.49, 1.395), (1.31, 1.49, 1.395)], 'sky', LIT, away=(1.5, 1.35, 2))
    t.box(.32, 0, .95, .66, .34, 1.8, 'grey', metal=.4); t.box(.32, .34, .95, .54, .04, 1.78, 'rubber', r=.01)         # bag scale and belt
    for z in (.2, 1.7): t.box(.32, .1, z, .7, .3, .08, 'steel', metal=.5)
    t.rod((1.0, 1.0, 1.0), (1.0, 2.6, 1.0), .035, 'grey'); board(t, 1.0, 2.35, 1.1, 1.75, .55, 2)
    return t


def security():
    t = Thing('security')
    # rollers, X-ray machine with curtains, then more rollers
    t.box(.42, .1, 2.5, .62, .6, 4.8, 'steel', metal=.4); t.box(.42, .7, 2.5, .72, .06, 4.9, 'grey', metal=.5)
    for i in range(24):
        z = .2 + i * .2
        if not 1.7 < z < 3.5: t.rod((.12, .78, z), (.72, .78, z), .035, 'steel')
    t.box(.42, .35, 2.6, .98, 1.3, 1.7, 'white', r=.12); t.box(.42, .82, 2.6, 1.0, .16, 1.72, 'blue', r=.02)
    for z in (1.745, 3.455): t.box(.42, .8, z, .6, .48, .02, 'rubber', r=.005)
    t.box(.42, 1.65, 2.3, .5, .34, .05, 'dark'); t.panel([(.2, 1.69, 2.27), (.64, 1.69, 2.27), (.64, 1.95, 2.27), (.2, 1.95, 2.27)], 'green', LIT, away=(.4, 1.8, 3))
    for z in (3.8, 4.25, 4.7): t.box(.42, .8, z, .46, .12, .34, 'teal', r=.02)                                            # trays
    # walk-through detector
    for x in (1.02, 2.04): t.box(x, 0, 2.5, .17, 2.25, .72, 'white', r=.05); t.box(x + (.09 if x < 1.5 else -.09), .3, 2.5, .01, 1.7, .5, 'sky', LAMP, .002)
    t.box(1.53, 2.2, 2.5, 1.19, .2, .72, 'white', r=.05); t.box(1.53, 2.25, 2.87, .6, .1, .02, 'green', LIT, .005)
    t.box(2.62, 0, 3.2, .58, 1.05, 1.2, 'cream'); t.box(2.62, 1.05, 3.2, .66, .05, 1.28, 'navy'); t.box(2.5, 1.12, 3.2, .05, .36, .5, 'dark')
    t.box(2.6, 0, 1.2, .72, 3.0, .12, 'tile', r=.02); t.box(.42, 2.2, 1.2, 1.1, .8, .12, 'tile', r=.02)
    return t


def exit_lane():
    t = Thing('exit_lane')
    for x in (.09, 1.91):
        t.box(x, 0, 1.5, .1, .9, 2.8, 'tile', r=.02); t.kind = WINDOW
        t.box(x, .9, 1.5, .04, 1.45, 2.7, 'teal', WINDOW, .01); t.box(x, 2.3, 1.5, .1, .1, 2.8, 'grey', r=.02)
    t.box(1, 2.4, 1.5, 2.0, .3, 2.8, 'white'); t.box(1, 2.45, .09, 1.4, .2, .02, 'green', LIT, .004); t.box(1, 2.45, 2.91, 1.4, .2, .02, 'stop', LIT, .004)
    for z in (.8, 2.2):
        for s, x in ((1, .2), (-1, 1.8)): t.box(x + s * .16, .3, z, .5, 1.5, .03, 'sky', WINDOW, .005)
    return t


def toilet():
    t = Thing('toilet')
    for a in ((2.5, .1, 5, .16), (.1, 2, .16, 4), (4.9, 2, .16, 4), (1.1, 3.9, 2.2, .16), (4.4, 3.9, 1.2, .16)): t.box(a[0], 0, a[1], a[2], 2.6, a[3], 'tile', r=.02); t.box(a[0], 2.6, a[1], a[2] + .02, .08, a[3] + .02, 'grey', r=.02)
    for i in range(4):
        x = .7 + i * 1.2
        t.box(x, 0, .62, .38, .4, .5, 'white', r=.1); t.box(x, .4, .3, .42, .38, .18, 'white', r=.04); t.box(x, .4, .64, .4, .05, .48, 'white', r=.02)
        t.box(x + .55, .15, .85, .04, 1.8, 1.35, 'teal', r=.01)
        t.box(x - .28, .15, 1.52, .5, 1.8, .04, 'teal', r=.01)
    t.box(4.62, .75, 2.6, .4, .1, 1.9, 'white')
    for z in (2.0, 2.6, 3.2): t.box(4.62, .82, z, .3, .05, .38, 'steel', metal=.6); t.rod((4.76, .85, z), (4.76, 1.05, z), .02)
    t.box(4.8, 1.2, 2.6, .02, .7, 1.8, 'sky', WINDOW, .005)
    t.box(1.1, 1.85, 4.0, .95, .62, .05, 'blue')
    for x, skirt in ((.88, True), (1.32, False)):      # two figures
        t.box(x, 2.28, 4.03, .1, .1, .015, 'white', LIT, .004); t.box(x, 2.05, 4.03, .17 if skirt else .12, .2, .015, 'white', LIT, .004); t.box(x, 1.92, 4.03, .1, .13, .015, 'white', LIT, .004)
    return t


def food():
    t = Thing('food')
    t.box(2, 0, 2.6, 3.8, 1.04, .56, 'oak', r=.04)
    for i in range(12): t.box(.32 + i * .305, .08, 2.89, .22, .86, .03, 'wood', r=.01)
    t.box(2, 1.04, 2.6, 3.95, .07, .76, 'cream', r=.02)
    t.box(2, 0, .32, 3.8, 2.4, .5, 'dark'); t.box(2, .95, .75, 3.7, .06, .4, 'steel', metal=.6); t.box(2, 0, .75, 3.7, .95, .36, 'grey')
    for x in (.9, 2.0, 3.1):
        t.box(x, 1.65, .59, .98, .62, .03, 'warm', LIT, .005); lines(t, x, 1.68, .612, .86, .52, 4, 'oak')
    t.box(.9, 1.01, .75, .6, .45, .36, 'steel', metal=.7); t.box(1.7, 1.01, .75, .4, .5, .34, 'red')
    t.box(3.15, 1.11, 2.55, 1.1, .36, .46, 'glass', WINDOW, .03); t.box(3.15, 1.11, 2.5, 1.0, .1, .34, 'wood')
    t.box(.75, 1.11, 2.5, .3, .26, .28, 'dark')
    # striped awning
    for i in range(8):
        a = .02 + i * .495
        t.slab([(.05, 2.95), (.05, 3.02), (2.2, 2.8), (3.1, 2.5), (3.1, 2.28), (3.06, 2.28), (3.06, 2.46), (2.2, 2.73)], a + .2475, .495, 'orange' if i % 2 == 0 else 'cream', rough=.8)
    for x in (.12, 3.88): t.rod((x, 0, 2.85), (x, 2.55, 2.85), .045, 'dark'); t.rod((x, 0, .1), (x, 2.95, .1), .045, 'dark')
    for x in (1.0, 2.0, 3.0): t.rod((x, 2.7, 2.3), (x, 2.2, 2.3), .012, 'dark'); t.box(x, 2.06, 2.3, .22, .16, .22, 'warm', LIT, .06)
    return t


def seats():
    t = Thing('seats')
    t.box(2, .27, .45, 3.75, .07, .1, 'steel', metal=.6)
    for x in (.35, 2, 3.65): t.box(x, 0, .45, .07, .3, .07, 'steel', metal=.6); t.box(x, 0, .45, .1, .04, .62, 'steel', metal=.6)
    for i in range(4):
        x = .5 + i
        t.box(x, .38, .5, .78, .1, .56, 'seat', r=.045); t.slab([(.22, .5), (.13, 1.08), (.2, 1.12), (.31, .5)], x, .78, 'seat', rough=.7)
    for i in range(5):
        x = .03 + i * .985
        t.box(x, .62, .48, .06, .035, .42, 'dark', r=.01); t.rod((x, .3, .45), (x, .62, .45), .02)
    return t


def gate():
    t = Thing('gate')
    t.box(1.1, 0, 1.5, 1.6, 1.08, .56, 'cream', r=.05); t.box(1.1, .12, 1.79, 1.4, .6, .02, 'navy', r=.01); t.box(1.1, 1.08, 1.5, 1.72, .06, .74, 'navy', r=.02)
    for x in (.75, 1.45): t.box(x, 1.2, 1.4, .42, .28, .04, 'dark', r=.01); t.box(x, 1.12, 1.4, .05, .1, .05, 'dark'); t.panel([(x - .18, 1.23, 1.375), (x + .18, 1.23, 1.375), (x + .18, 1.45, 1.375), (x - .18, 1.45, 1.375)], 'sky', LIT, away=(x, 1.3, 2))
    for x, w in ((.2, .36), (3.55, .22), (4.9, .18)): t.box(x, 0, .15, w, 3.1, .28, 'white', r=.03)
    t.box(2.5, 2.55, .2, 5, .62, .32, 'navy', r=.04); t.box(1.75, 2.65, .37, 2.7, .42, .02, 'screen', LIT, .004); lines(t, 1.75, 2.67, .383, 2.55, .38, 2)
    t.box(4.2, 2.68, .37, .85, .34, .02, 'green', LIT, .004)
    for x in (3.4, 5.0 - .3): t.box(x, 0, 1.2, .16, 1.0, .3, 'steel', metal=.5); t.box(x, 1.0, 1.2, .17, .04, .3, 'green', LIT, .01)      # boarding pass readers
    return t


def sort_room():
    t = Thing('sort_room')
    ring = lambda rx, rz, y: [(3 + math.copysign(abs(math.cos(a)) ** .5, math.cos(a)) * rx, y, 2.5 + math.copysign(abs(math.sin(a)) ** .5, math.sin(a)) * rz) for a in np.linspace(0, math.tau, 32, endpoint=False)]
    t.loft([ring(2.25, 1.35, 0), ring(2.25, 1.35, .42)], '', C['grey'], uv2=(.4, .5)); t.loft([ring(2.2, 1.3, .42), ring(2.2, 1.3, .5)], '', C['rubber'], uv2=(0, .8)); t.loft([ring(1.45, .65, .5), ring(1.4, .6, .62)], '', C['steel'], uv2=(.5, .4))
    t.box(5.4, 0, .8, .85, 1.0, .8, 'yellow'); t.box(5.4, 1.0, .7, .7, .4, .1, 'dark'); t.panel([(5.12, 1.05, .755), (5.68, 1.05, .755), (5.68, 1.35, .755), (5.12, 1.35, .755)], 'sky', LIT, away=(5.4, 1.2, .5))
    return t


def claim():
    t = Thing('claim')
    def ring(rx, rz, y):
        half = rx - rz; out = []
        for a in np.linspace(0, math.tau, 40, endpoint=False): out.append((4 + math.copysign(half, math.cos(a)) + math.cos(a) * rz, y, 2.5 + math.sin(a) * rz))
        return out
    t.loft([ring(3.35, 1.85, 0), ring(3.35, 1.85, .38), ring(3.3, 1.8, .44)], '', C['steel'], uv2=(.7, .35))
    t.loft([ring(3.22, 1.72, .4), ring(3.22, 1.72, .5), ring(2.3, .8, .58)], '', C['rubber'], uv2=(0, .7))
    t.loft([ring(2.3, .8, .5), ring(2.28, .78, .8), ring(2.2, .7, .86)], '', C['steel'], uv2=(.6, .35))
    t.rod((4, .8, 2.5), (4, 1.9, 2.5), .07, 'grey', 8); board(t, 4, 1.75, 2.5, 2.0, .85, 3, both=True)
    return t


def sign():
    t = Thing('sign')
    t.rod((.5, 0, .5), (.5, 2.5, .5), .04, 'grey', 8); t.box(.5, 0, .5, .34, .05, .34, 'grey')
    t.box(.5, 2.48, .5, 1.95, .46, .12, 'navy', r=.03)
    for s in (1, -1):
        t.box(.5, 2.53, .5 + s * .065, 1.8, .36, .012, 'screen', LIT, .002); z = .5 + s * .076
        t.panel([(1.2, 2.64, z), (1.38, 2.71, z), (1.2, 2.78, z)], 'dark', PLAIN, .9, (1.2, 2.7, .5)); t.panel([(1.0, 2.69, z), (1.2, 2.69, z), (1.2, 2.73, z), (1.0, 2.73, z)], 'dark', PLAIN, .9, (1.1, 2.7, .5))
        lines(t, .2, 2.55, z, 1.0, .32, 2, face=s)
    return t


ALL = [fuel_truck, bag_cart, tug, stairs, bus, fire_truck, car_sedan, car_suv, car_van, check_in, security, exit_lane, toilet, food, seats, gate, sort_room, claim, sign]


def main(ALL):
    OUT.mkdir(parents=True, exist_ok=True)
    for make in ALL:
        if len(sys.argv) > 1 and make.__name__ not in sys.argv[1:]:
            continue
        bpy.ops.wm.read_factory_settings(use_empty=True)
        t = make()
        _, tris = t.build({'thing': bpy.data.materials.new('thing')})
        path = OUT / f'{make.__name__}.glb'
        bpy.ops.export_scene.gltf(filepath=str(path), export_format='GLB', export_yup=True, export_normals=True, export_materials='EXPORT', export_vertex_color='ACTIVE', export_all_vertex_colors=True, export_animations=False)
        v = np.array(t.v)
        print(f'{make.__name__:12} {tris:5} triangles {path.stat().st_size // 1024:4} KB   size {np.round(np.ptp(v, axis=0), 2)}  from {np.round(v.min(0), 2)}')


if __name__ == '__main__':
    main(ALL)
