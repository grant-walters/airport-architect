"""Builds the private terminal and what belongs to it, as .glb files in game/models/things/.

    pip install bpy && python art/executive.py [name ...]

Uses the same kit as things.py and field.py. The building has its middle at the origin and its glass front, toward the planes, at -Z.
It covers 24 x 12 m. The roof is a model of its own, so the game can lift it off to look inside.
Glass is left out between the frames: the material has no see-through surfaces, and from above an empty frame looks the same.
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


def terminal():
    t, rnd = Thing('terminal'), random.Random(4)
    t.box(0, 0, 0, W + .5, .18, D + .5, 'concrete', r=.03, rough=.9); t.box(0, 0, -D / 2 - 2.1, 9, .14, 3.8, 'stone2', r=.03, rough=.8)
    # floors: stone at the desk, carpet and a rug in the lounge, wood for the crew
    for i in range(7):
        for k in range(8): C['_f'] = mix(C['stone'], C['stone2'], rnd.random()); t.box(-2.0 + i * 1.0, .18, -5.25 + k * 1.5, .985, .03, 1.485, '_f', r=.006, rough=.35)
    t.box(-7.1, .18, 0, 9.2, .035, 11.7, 'carpet', r=.01, rough=.95); t.box(-7.0, .2, -1.6, 6.6, .04, 5.0, 'rug2', r=.01, rough=.95); t.box(-7.0, .21, -1.6, 6.1, .045, 4.5, 'rug', r=.01, rough=.95)
    for i in range(19): t.box(8.4, .18, -5.55 + i * .617, 6.8, .035, .6, 'oak' if i % 3 else 'walnut', r=.006, rough=.6)
    # walls at the back and the sides
    y = .18
    def wall(x0, x1, z, holes=()):      # holes are (from, to, bottom, top)
        at = x0
        for a, b, lo, hi in list(holes) + [(x1, x1, 0, H)]:
            if a > at: t.box((at + a) / 2, y, z, a - at, H, .24, 'plaster', r=.01, rough=.9)
            if b > a:
                if lo > 0: t.box((a + b) / 2, y, z, b - a, lo, .24, 'plaster', r=.01, rough=.9)
                t.box((a + b) / 2, y + hi, z, b - a, H - hi, .24, 'plaster', r=.01, rough=.9)
                for q in (a, b): t.box(q, y + lo, z, .09, hi - lo, .3, 'dark', r=.01)
                t.box((a + b) / 2, y + lo - .03, z, b - a, .07, .3, 'dark', r=.01); t.box((a + b) / 2, y + hi - .04, z, b - a, .08, .3, 'dark', r=.01)
            at = b
    wall(-W / 2, W / 2, D / 2 - .12, [(-10.6, -8.6, 1.0, 2.7), (-7.4, -5.4, 1.0, 2.7), (-.6, 1.6, 0, 2.6), (6.2, 7.4, 1.5, 2.5), (9.4, 10.6, 1.5, 2.5)])
    for i in range(48): t.box(W / 2 - .02, y, -5.85 + i * .249, .1, H, .2, 'oak' if (i * 7) % 5 else 'walnut', r=.02, rough=.75)      # boards outside
    t.box(W / 2 - .16, y, 0, .2, H, D - .1, 'plaster', r=.01, rough=.9); t.box(-W / 2 + .12, y, 0, .24, H, D - .1, 'navy', r=.01, rough=.8)
    # the glass front, and a door on the way to the planes
    for i in range(13):
        x = -W / 2 + .1 + i * (W - .2) / 12; t.box(x, y, -D / 2 + .1, .1, H, .2, 'dark', r=.015, metal=.4)
    for yy, h in ((.18, .12), (2.72, .1), (H + .06, .14)): t.box(0, yy, -D / 2 + .1, W, h, .16, 'dark', r=.015, metal=.4)
    for x in (-.95, .95): t.box(x, .3, -D / 2 + .02, .07, 2.42, .1, 'steel', r=.01, metal=.6)
    t.box(-.12, 1.15, -D / 2 - .02, .04, .5, .05, 'steel', r=.01, metal=.7); t.box(.12, 1.15, -D / 2 - .02, .04, .5, .05, 'steel', r=.01, metal=.7); t.box(0, .3, -D / 2 + .02, .06, 2.42, .1, 'steel', r=.01, metal=.6)
    t.box(-.5, .2, -D / 2 + 1.0, 2.4, .02, 1.2, 'dark', r=.01, rough=.95)
    # the desk
    t.box(1.0, y, 1.3, 4.4, 1.05, .7, 'walnut', r=.03); t.box(1.0, 1.23, 1.25, 4.7, .07, .9, 'marble', r=.02, rough=.2); t.box(1.0, .5, .93, 3.9, .5, .03, 'warm', LAMP, .01); t.box(1.0, .42, .925, 4.1, .06, .04, 'steel', r=.01, metal=.7)
    for x in (.1, 1.9): t.box(x, 1.3, 1.35, .55, .36, .04, 'dark', r=.01); t.box(x, 1.33, 1.375, .5, .3, .01, 'sky', LIT, .003); t.box(x, .65, 2.2, .5, .1, .5, 'seat', r=.04); t.box(x, .75, 2.42, .48, .55, .08, 'seat', r=.03); t.rod((x, .2, 2.2), (x, .65, 2.2), .04)
    t.box(3.0, 1.3, 1.2, .26, .3, .26, 'white', r=.05); blob(t, (3.0, 1.74, 1.2), .24, 'fern', rnd, .9, 7, 4)
    # wood slats close off the crew's room, with a doorway near the glass
    t.box(4.95, y, 1.3, .12, H, 9.1, 'plaster', r=.01, rough=.9)
    for i in range(30): t.box(4.85, y, -3.15 + i * .305, .1, H - .1, .13, 'oak', r=.015, rough=.7)
    # two rooms with doors behind it
    t.box(8.4, y, 2.2, 6.8, H, .12, 'plaster', r=.01, rough=.9); t.box(8.4, y, 4.0, .12, H, 3.6, 'plaster', r=.01, rough=.9)
    for x in (6.6, 10.2):
        t.box(x, .2, 2.12, .95, 2.15, .08, 'walnut', r=.02); t.box(x, 1.7, 2.06, .22, .22, .03, 'navy', r=.01); t.rod((x + .34, 1.15, 2.04), (x + .34, 1.35, 2.04), .02)
        t.box(x, .2, 5.3, .45, .45, .62, 'white', r=.1); t.box(x, .6, 5.6, .45, .4, .18, 'white', r=.05); t.box(x + 1.1, 1.0, 5.3, .8, .12, .55, 'marble', r=.03); t.box(x + 1.1, 1.5, 5.7, .7, 1.0, .03, 'sky', PLAIN, .01, .3, .1); t.box(x, .19, 4.0, 3.2, .03, 3.4, 'tile', r=.01, rough=.3)
    # the crew's room: a planning table with weather and maps, and somewhere to lie down
    t.box(10.6, .95, -1.6, 1.0, .06, 4.2, 'oak', r=.02); [t.box(10.6, .2, z, .9, .76, .06, 'dark', r=.01) for z in (-3.6, .4)]
    for z, c in ((-2.9, 'green'), (-1.6, 'sky'), (-.3, 'screen')):
        t.box(10.95, 1.05, z, .04, .55, .95, 'dark', r=.01); t.box(10.925, 1.09, z, .01, .47, .87, c, LIT, .003); t.box(10.55, 1.01, z, .3, .02, .6, 'white', r=.004)
        t.box(9.7, .62, z, .5, .1, .5, 'seat', r=.04); t.box(9.48, .72, z, .08, .5, .48, 'seat', r=.03); t.rod((9.7, .2, z), (9.7, .62, z), .04)
    turned(t, 6.6, .9, 0, lambda: sofa(t, 2.4, 'seat')); t.box(6.4, .2, -.7, 1.1, .32, .6, 'oak', r=.03); t.box(6.3, .52, -.7, .3, .03, .4, 'cream', r=.005)
    t.box(8.2, y, 1.9, .9, 2.0, .5, 'steel', r=.03, metal=.4)      # lockers
    # the lounge
    for x, z, turn, w in ((-7.0, .5, 0, 3.0), (-7.0, -3.7, 180, 3.0), (-9.5, -1.0, 90, 1.05), (-9.5, -2.3, 90, 1.05), (-4.5, -1.0, -90, 1.05), (-4.5, -2.3, -90, 1.05)):
        turned(t, x, z, turn, lambda: sofa(t, w, 'leather' if w > 2 else 'sand'))
    for x in (-7.7, -6.3): t.box(x, .55, -1.6, 1.25, .06, 1.0, 'marble', r=.03, rough=.2); t.box(x, .25, -1.6, .7, .3, .5, 'walnut', r=.02)
    t.box(-7.8, .61, -1.7, .4, .04, .3, 'rug2', r=.005); t.box(-7.75, .65, -1.65, .34, .03, .26, 'red', r=.005); t.box(-6.2, .61, -1.5, .2, .22, .2, 'teal', r=.06); blob(t, (-6.2, .95, -1.5), .16, 'flower' if 'flower' in C else 'sand', rnd, .9, 6, 4)
    for x, z in ((-9.6, .4), (-4.4, .4)): t.box(x, .2, z, .5, .5, .5, 'walnut', r=.03); t.rod((x, .7, z), (x, 1.15, z), .02); t.box(x, 1.1, z, .38, .32, .38, 'warm', LAMP, .04, 0, .6, (.65, .65))
    # coffee and something to eat along the back
    t.box(-8.0, y, 4.75, 6.0, .92, .7, 'navy', r=.02); t.box(-8.0, 1.1, 4.7, 6.2, .06, .85, 'marble', r=.02, rough=.2)
    for i in range(6): t.box(-10.5 + i * 1.0, .28, 4.38, .92, .72, .03, 'rug2', r=.01); t.box(-10.2 + i * 1.0, .85, 4.35, .3, .03, .03, 'steel', r=.005, metal=.7)
    t.box(-10.2, 1.16, 4.8, .62, .55, .5, 'steel', r=.04, metal=.6); t.box(-10.2, 1.45, 4.54, .4, .14, .02, 'screen', LIT, .003); [t.box(-9.6 + i * .13, 1.16, 4.7, .09, .1, .09, 'white', r=.03) for i in range(4)]
    t.box(-8.0, 1.16, 4.75, .8, .05, .45, 'oak', r=.01); [t.box(-8.25 + i * .17, 1.21, 4.75, .13, .09, .3, 'plank' if i % 2 else 'rope', r=.04) for i in range(4)]
    t.box(-6.6, 1.16, 4.75, .46, .14, .46, 'white', r=.06, top=(1.2, 1.2)); [t.box(-6.72 + (i % 2) * .22, 1.25, 4.66 + i // 2 * .2, .17, .15, .17, c, r=.07) for i, c in enumerate(('red', 'safety', 'green', 'safety'))]
    t.box(-5.5, .2, 4.75, .7, 1.95, .65, 'dark', r=.03); t.box(-5.5, .35, 4.41, .58, 1.7, .02, 'sky', LIT, .003)
    for i in range(4): x = -10 + i * 1.1; t.rod((x, .2, 3.6), (x, .82, 3.6), .035); t.box(x, .8, 3.6, .42, .08, .42, 'leather', r=.04); t.box(x, .2, 3.6, .4, .03, .4, 'steel', r=.01, metal=.6)
    # a big screen with today's flights on the navy wall, and a model of a propeller
    t.box(-11.7, 1.5, -1.6, .06, 1.3, 2.3, 'dark', r=.02); t.box(-11.66, 1.55, -1.6, .02, 1.2, 2.2, 'sky', LIT, .003)
    for i in range(5): t.box(-11.64, 1.7 + i * .2, -1.75 + (i % 2) * .1, .012, .09, 1.6, 'navy', r=.002)
    for a in (0, 120, 240): q = math.radians(a + 90); t.rod((-11.74, 2.3, 2.4), (-11.74, 2.3 + math.sin(q) * 1.05, 2.4 + math.cos(q) * 1.05), .09, 'walnut', 6, 0)
    t.box(-11.72, 2.16, 2.26, .2, .28, .28, 'steel', r=.08, metal=.8)
    for i, (x, z) in enumerate(((-11.2, -5.2), (-2.9, -5.2), (3.9, -5.2), (-2.9, 5.2), (4.2, 5.2), (11.2, -5.2))): plant(t, x, z, 1.2 + (i % 3) * .25, i + 1)
    for x, z in ((-8.6, -1.6), (-5.4, -1.6), (-9.5, 3.9), (-6.5, 3.9), (-.2, .9), (2.2, .9), (7.0, -3.0), (9.6, -1.6)): pendant(t, x, z)
    # outside: the posts of the canopy, planters, a bench and lamps beside the door
    for x in (-4.2, 4.2): t.box(x, .1, -D / 2 - 3.5, .26, H + .3, .26, 'walnut', r=.02); t.box(x, .1, -D / 2 - 3.5, .42, .14, .42, 'dark', r=.02)
    for x in (-3.4, 3.4):
        t.box(x, .12, -D / 2 - .7, 2.2, .5, .7, 'plaster', r=.03); t.box(x, .6, -D / 2 - .7, 2.0, .04, .52, 'bark', r=.01)
        for i in range(5): blob(t, (x - .8 + i * .4, .82, -D / 2 - .7), .27, 'bush' if i % 2 else 'fern', rnd, .9, 7, 4)
    for x in (-9, 8.4):
        for i in range(8): blob(t, (x - 2.1 + i * .6, .3, -D / 2 - .75), .34 + rnd.random() * .1, 'bush' if i % 3 else 'fern', rnd, .85, 7, 4)
    for x in (-1.35, 1.35): t.box(x, 2.0, -D / 2 - .06, .14, .4, .12, 'dark', r=.02); t.box(x, 2.05, -D / 2 - .13, .1, .3, .03, 'warm', LAMP, .01)
    # the street side
    t.box(.5, .02, D / 2 + .9, 3.4, .14, 1.6, 'stone2', r=.03); t.box(.5, .2, D / 2 - .1, .06, 2.55, .1, 'steel', r=.01, metal=.6)
    for s in (-1, 1): t.box(.5 + s * 2.2, .02, D / 2 + .5, .7, .55, .7, 'plaster', r=.04); blob(t, (.5 + s * 2.2, .85, D / 2 + .5), .42, 'fern', rnd, 1, 8, 5)
    return t


def terminal_roof():
    """Sits on the walls. The navy board over the door is for the airport's name."""
    t, rnd = Thing('terminal_roof'), random.Random(8); y = H + .18
    t.box(0, y, -.5, W + 1.4, .32, D + 2.2, 'white', r=.03, rough=.6); t.box(0, y - .04, -.5, W + 1.2, .05, D + 2.0, 'oak', r=.01, rough=.7)      # wood under the eaves
    t.box(0, y + .3, -.5, W + 1.0, .05, D + 1.8, 'gravel', r=.01, rough=1)
    for x, z, w, d in ((0, -7.55, W + 1.4, .16), (0, 6.55, W + 1.4, .16), (-12.62, -.5, .16, D + 2.2), (12.62, -.5, .16, D + 2.2)): t.box(x, y + .28, z, w, .2, d, 'dark', r=.02, metal=.4)
    t.box(0, y + .12, -D / 2 - 2.4, 9.6, .24, 3.4, 'white', r=.03); t.box(0, y + .08, -D / 2 - 2.4, 9.4, .05, 3.2, 'oak', r=.01); t.box(0, y + .3, -D / 2 - 4.12, 9.6, .16, .1, 'dark', r=.02, metal=.4)
    for x in (-2.6, 0, 2.6): t.box(x, y + .05, -D / 2 - 2.4, .3, .04, .3, 'warm', LAMP, .01)
    t.box(0, y + .46, -D / 2 - 3.6, 7.2, .95, .16, 'navy', r=.03); [t.rod((x, y + .3, -D / 2 - 3.45), (x, y + 1.2, -D / 2 - 3.5), .04, 'dark') for x in (-2.8, 0, 2.8)]
    # what stands on top
    for x in (-7.4, -4.6): t.box(x, y + .34, -1.6, 2.0, .32, 2.6, 'dark', r=.03); t.panel([(x - .85, y + .68, -2.75), (x + .85, y + .68, -2.75), (x + .85, y + .68, -.45), (x - .85, y + .68, -.45)], 'glass', HOME, away=(x, -9, 0))
    for x in (6.2, 9.4):
        t.box(x, y + .42, 2.6, 2.1, 1.05, 1.5, 'zinc', r=.04, metal=.3); t.box(x, y + .34, 2.6, 2.2, .1, 1.6, 'dark', r=.02)
        for i in range(6): t.box(x, y + .6 + i * .13, 1.84, 1.7, .05, .03, 'dark', r=.005)
        ring = lambda q, yy: [(x + math.cos(a) * q, yy, 2.6 + math.sin(a) * q) for a in np.linspace(0, math.tau, 16, endpoint=False)]
        t.loft([ring(.6, y + 1.46), ring(.6, y + 1.56), ring(.5, y + 1.56), ring(.5, y + 1.5)], '', C['dark'], uv2=(.3, .6))
    t.box(7.8, y + .4, 2.6, 1.2, .3, .35, 'zinc', r=.03, metal=.3); [t.rod((x, y + .3, 4.6), (x, y + 1.0, 4.6), .09, 'zinc') for x in (2.0, 2.7)]
    t.rod((11.4, y + .3, 5.4), (11.4, y + 3.2, 5.4), .035); t.rod((10.9, y + 2.9, 5.4), (11.9, y + 2.9, 5.4), .02); t.box(11.4, y + 3.2, 5.4, .12, .14, .12, 'stop', LAMP, .03)
    return t


def airstairs():
    """A private plane's own steps, folded down from its door. The door sill is at the origin, one metre up, and the steps go toward +X. The game scales the height."""
    t = Thing('airstairs')
    for i in range(5):
        q = (i + .5) / 5; t.box(.12 + q * 1.15, 1 - q * .9, 0, .28, .035, .62, 'steel', r=.008, metal=.4); t.box(.12 + q * 1.15, 1.03 - q * .9, 0, .24, .012, .54, 'carpet', r=.003, rough=.95)
    for s in (-1, 1):
        z = s * .33; t.piece([(0, 1.02, z), (0, .84, z), (1.36, .0, z), (1.42, .14, z)], [(0, 1, 2, 3)], '', C['white'], uv2=(0, .3), outward=(.6, .5, -9 * s)); t.piece([(0, 1.02, z), (0, .84, z), (1.36, .0, z), (1.42, .14, z)], [(0, 1, 2, 3)], '', C['white'], uv2=(0, .3), outward=(.6, .5, 9 * s))
        t.rod((.02, 1.75, z), (1.25, .95, z), .018, 'steel', 5, .8); t.rod((1.25, .95, z), (1.3, .15, z), .018, 'steel', 5, .8); t.rod((.65, .6, z), (.65, 1.34, z), .014, 'steel', 5, .8)
    return t


ALL = [terminal, terminal_roof, airstairs]

if __name__ == '__main__':
    main(ALL)
