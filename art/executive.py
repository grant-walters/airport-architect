"""Builds the folding steps of a private plane, as a .glb file in game/models/things/, and holds parts that executive2.py and hall.py share.

    pip install bpy && python art/executive.py [name ...]

Uses the same kit as things.py and field.py.
"""
import random

from field import *

C.update({k: lin(v) for k, v in dict(stone='#cfc3ae', stone2='#c4b7a1', carpet='#5d666b', rug='#a9b7b5', rug2='#26465e', leather='#8f5b38', sand='#d5c7ae', walnut='#6b4a33', plaster='#ece5d6', gravel='#8f8c84', marble='#e4e0d8', fern='#4d7340').items()})
W, D, H = 24.0, 12.0, 3.7


def turned(t, x, z, turn, make):
    """Builds something at the origin facing -Z, then turns it (in degrees) and puts it in its place."""
    n = len(t.v); make(); a = math.radians(turn); c, s = math.cos(a), math.sin(a)
    for i in range(n, len(t.v)): vx, vy, vz = t.v[i]; t.v[i] = (x + vx * c - vz * s, vy, z + vx * s + vz * c)


def sofa(t, w, color='leather'):
    """Seats face -Z. A width under 1.2 m makes an armchair."""
    t.box(0, .3, 0, w, .22, .86, color, r=.06); t.box(0, .48, .34, w, .5, .22, color, r=.08); n = max(1, round((w - .3) / .75))
    for s in (-1, 1): t.box(s * (w / 2 - .09), .3, 0, .2, .46, .88, color, r=.07); [t.box(s * (w / 2 - .12), .18, z, .06, .14, .06, 'walnut', r=.01) for z in (-.33, .33)]
    for i in range(n): x = (i - (n - 1) / 2) * (w - .4) / n; t.box(x, .5, -.06, (w - .4) / n - .03, .13, .68, color, r=.05); t.box(x, .6, .2, (w - .4) / n - .05, .38, .16, color, r=.06)


def plant(t, x, z, h=1.3, seed=1):
    rnd = random.Random(seed); t.box(x, .2, z, .5, .5, .5, 'white', r=.05, top=(1.12, 1.12)); t.box(x, .68, z, .46, .03, .46, 'bark', r=.01)
    for i in range(9):
        a = i * 2.4; r = .3 + rnd.random() * .25; y = .7 + h * (.5 + rnd.random() * .5)
        side = np.array([-math.sin(a), 0, math.cos(a)]) * .1; mid = np.array([x + math.cos(a) * r * .5, y, z + math.sin(a) * r * .5]); tip = np.array([x + math.cos(a) * r * 1.5, y - .25, z + math.sin(a) * r * 1.5]); foot = np.array([x, .68, z])
        for up in (1, -1): t.piece([tuple(foot), tuple(mid - side), tuple(tip), tuple(mid + side)], [(0, 1, 2, 3)], '', mix(C['fern'], C['leaf'], rnd.random()), uv2=(0, .7), outward=(x, -90 * up, z))


def pendant(t, x, z, y=2.7):
    t.rod((x, y + .3, z), (x, H + .2, z), .012, 'dark', 4); t.box(x, y, z, .5, .3, .5, 'dark', r=.08, top=(.4, .4)); t.box(x, y - .03, z, .42, .04, .42, 'warm', LAMP, .01)


def airstairs():
    """A private plane's own steps, folded down from its door. The door sill is at the origin, one metre up, and the steps go toward +X. The game scales the height."""
    t = Thing('airstairs')
    for i in range(5):
        q = (i + .5) / 5; t.box(.12 + q * 1.15, 1 - q * .9, 0, .28, .035, .62, 'steel', r=.008, metal=.4); t.box(.12 + q * 1.15, 1.03 - q * .9, 0, .24, .012, .54, 'carpet', r=.003, rough=.95)
    for s in (-1, 1):
        z = s * .33; t.piece([(0, 1.02, z), (0, .84, z), (1.36, .0, z), (1.42, .14, z)], [(0, 1, 2, 3)], '', C['white'], uv2=(0, .3), outward=(.6, .5, -9 * s)); t.piece([(0, 1.02, z), (0, .84, z), (1.36, .0, z), (1.42, .14, z)], [(0, 1, 2, 3)], '', C['white'], uv2=(0, .3), outward=(.6, .5, 9 * s))
        t.rod((.02, 1.75, z), (1.25, .95, z), .018, 'steel', 5, .8); t.rod((1.25, .95, z), (1.3, .15, z), .018, 'steel', 5, .8); t.rod((.65, .6, z), (.65, 1.34, z), .014, 'steel', 5, .8)
    return t


ALL = [airstairs]

if __name__ == '__main__':
    main(ALL)
