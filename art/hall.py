"""Builds the furniture, doors and signs that players place in their own terminals, as .glb files in game/models/things/.

    pip install bpy && python art/hall.py [name ...]

Uses the same kit as things.py, field.py and executive.py. Each has its middle at the origin, on the floor, and its front at -Z. Everything stays
14 cm inside its squares, because the walls stand on the lines between them. Doors stand in a wall that runs along X.
"""
import random

from executive import *

C.update({k: lin(v) for k, v in dict(sage='#7d9483', clay='#c07a56', brass='#c79a4b', night='#22303d').items()})
WALL = 3.0


def hall_armchair():
    t = Thing('hall_armchair')
    t.box(0, .2, .02, .7, .16, .64, 'sage', r=.05); t.box(0, .34, -.03, .5, .13, .54, 'sage', r=.05); t.box(0, .34, .28, .68, .5, .15, 'sage', r=.06, top=(.94, .8))
    for s in (-1, 1): t.box(s * .3, .32, .0, .12, .25, .6, 'sage', r=.05); [t.box(s * .28, 0, z, .05, .2, .05, 'walnut', r=.01) for z in (-.24, .28)]
    return t


def hall_sofa():
    t = Thing('hall_sofa'); w = 1.68
    t.box(0, .2, .02, w, .16, .68, 'leather', r=.05); t.box(0, .34, .29, w, .48, .16, 'leather', r=.06, top=(.97, .8))
    for s in (-1, 1):
        t.box(s * (w / 2 - .07), .3, .0, .14, .27, .66, 'leather', r=.05); t.box(s * .36, .35, -.05, .68, .13, .56, 'leather', r=.05); t.box(s * .36, .46, .19, .66, .34, .13, 'leather', r=.05)
        [t.box(s * (w / 2 - .1), 0, z, .05, .2, .05, 'walnut', r=.01) for z in (-.24, .3)]
    t.box(-.56, .5, .06, .34, .3, .12, 'sand', r=.05)
    return t


def screen(t, x, y, z, w=.46, h=.3, turn=0, color='sky'):
    s = -1 if turn == 0 else 1
    t.box(x, y, z, w, h, .035, 'dark', r=.01); t.box(x, y + .025, z + s * .02, w - .05, h - .05, .008, color, LIT, .002); t.rod((x, y - .08, z), (x, y + .05, z), .02, 'steel')


def hall_desk():
    t, rnd = Thing('hall_desk'), random.Random(3)
    t.box(0, 0, -.13, 1.66, .98, .36, 'walnut', r=.03)
    for i in range(13): t.box(-.78 + i * .13, .08, -.32, .07, .84, .03, 'oak', r=.01, rough=.7)
    t.box(0, .98, -.15, 1.72, .06, .46, 'marble', r=.02, rough=.2); t.box(0, .02, -.33, 1.6, .05, .02, 'warm', LAMP, .005); t.box(0, .5, -.342, .5, .22, .02, 'night', r=.01); t.box(0, .57, -.356, .34, .08, .008, 'brass', r=.003, metal=.8)
    screen(t, .3, 1.1, -.02, turn=1); t.box(-.62, 1.04, -.18, .16, .2, .16, 'white', r=.04); blob(t, (-.62, 1.36, -.18), .17, 'fern', rnd, .9, 7, 4); t.box(-.1, 1.04, -.24, .26, .015, .2, 'cream', r=.003)
    return t


def hall_drinks():
    t = Thing('hall_drinks')
    t.box(0, 0, .1, 1.7, .9, .5, 'night', r=.02); t.box(0, .9, .08, 1.74, .05, .58, 'marble', r=.015, rough=.2)
    for i in range(3): t.box(-.56 + i * .56, .08, -.16, .52, .76, .02, 'rug2', r=.008); t.box(-.56 + i * .56, .76, -.18, .2, .025, .02, 'brass', r=.004, metal=.7)
    t.box(-.52, .95, .12, .46, .42, .38, 'steel', r=.04, metal=.6); t.box(-.52, 1.2, -.08, .3, .1, .015, 'screen', LIT, .003); t.box(-.52, .97, -.1, .34, .03, .1, 'dark', r=.005)
    for i in range(6): t.box(-.16 + (i % 3) * .11, .95 + i // 3 * .08, .16, .08, .075, .08, 'white', r=.03)
    t.box(.26, .95, .08, .36, .03, .3, 'oak', r=.01); [t.box(.16 + i * .1, .98, .08, .08, .07, .2, 'plank' if i % 2 else 'rope', r=.03) for i in range(3)]
    t.box(.66, .95, .1, .3, .1, .3, 'white', r=.05, top=(1.2, 1.2)); [t.box(.6 + (i % 2) * .13, 1.02, .04 + i // 2 * .12, .11, .1, .11, c, r=.05) for i, c in enumerate(('red', 'safety', 'green', 'safety'))]
    t.box(0, 1.5, .3, 1.66, .04, .2, 'oak', r=.01); [t.box(-.6 + i * .24, 1.54, .3, .12, .22 if i % 2 else .16, .12, c, r=.04) for i, c in enumerate(('clay', 'cream', 'teal', 'cream', 'clay', 'sage'))]
    [t.rod((x, .95, .33), (x, 1.5, .33), .012, 'brass', 5) for x in (-.8, .8)]
    return t


def hall_concierge():
    """The desk of a quiet lounge: marble with a gold edge, a lamp and flowers."""
    t, rnd = Thing('hall_concierge'), random.Random(8)
    t.box(0, 0, -.13, 1.66, .98, .38, 'marble', r=.05, rough=.25); t.box(0, .1, -.325, 1.5, .78, .02, 'teal', r=.01, rough=.6)
    for x in (-.5, 0, .5): t.box(x, .1, -.34, .02, .78, .015, 'brass', r=.003, metal=.8)
    t.box(0, .98, -.15, 1.72, .05, .48, 'night', r=.02, rough=.25); t.box(0, .96, -.15, 1.74, .02, .5, 'brass', r=.005, metal=.8); t.box(0, .03, -.33, 1.6, .05, .02, 'warm', LAMP, .005)
    screen(t, .18, 1.1, -.02, turn=1); t.rod((.66, 1.03, -.15), (.66, 1.32, -.15), .014, 'brass'); t.box(.66, 1.03, -.15, .14, .02, .14, 'brass', r=.008, metal=.8); t.box(.66, 1.28, -.15, .24, .2, .24, 'warm', LAMP, .03, top=(.7, .7))
    t.box(-.6, 1.03, -.15, .13, .26, .13, 'brass', r=.04, metal=.7); blob(t, (-.6, 1.42, -.15), .2, 'fern', rnd, .8, 7, 4); [blob(t, (-.6 + dx, 1.46 + dy, -.15 + dz), .07, c, rnd, .9, 5, 3) for dx, dy, dz, c in ((-.13, .06, -.08, 'cream'), (.12, .1, -.06, 'clay'), (0, .16, .05, 'cream'), (.02, .02, -.17, 'clay'))]
    return t


def hall_buffet():
    """Fresh food under glass, with coffee and glasses behind it."""
    t = Thing('hall_buffet')
    t.box(0, 0, .04, 1.7, .88, .62, 'walnut', r=.03); t.box(0, .88, .02, 1.74, .05, .7, 'marble', r=.015, rough=.2); t.box(0, .86, .02, 1.76, .02, .72, 'brass', r=.004, metal=.8)
    for i in range(3): t.box(-.56 + i * .56, .1, -.285, .48, .68, .02, 'oak', r=.01)
    for i, (dish, food) in enumerate((('white', ('red', 'safety', 'green')), ('steel', ('plank', 'rope', 'plank')), ('white', ('cream', 'clay', 'cream')))):
        x = -.56 + i * .44; t.box(x, .93, -.12, .36, .04, .28, dish, r=.03, rough=.2); [t.box(x - .11 + k * .11, .97, -.12 + (k % 2) * .05, .1, .08, .16, c, r=.035) for k, c in enumerate(food)]
    t.box(-.12, 1.28, -.14, 1.36, .025, .36, 'sky', PLAIN, .006, .15); [t.rod((x, .93, .03), (x, 1.28, .03), .014, 'brass', 5) for x in (-.78, .54)]
    t.box(.66, .93, .06, .3, .44, .32, 'steel', r=.04, metal=.6); t.box(.66, 1.22, -.11, .2, .08, .012, 'screen', LIT, .003)
    for i in range(6): t.box(-.7 + i * .2, .93, .25, .07, .14, .07, 'white' if i % 2 else 'sky', r=.025, rough=.15)
    return t


def hall_toilet():
    """Two rooms with doors. The roof is left off, so it reads from above."""
    t = Thing('hall_toilet'); w, d, h = 2.72, 1.72, 2.3
    t.box(0, 0, 0, w, .03, d, 'tile', r=.005, rough=.3); t.box(0, 0, d / 2 - .05, w, h, .1, 'cream', r=.01, rough=.8)
    for x in (-w / 2 + .05, 0, w / 2 - .05): t.box(x, 0, 0, .1, h, d, 'cream', r=.01, rough=.8)
    for s in (-1, 1):
        x = s * .68; t.box(x, 0, -d / 2 + .05, 1.26, h, .1, 'cream', r=.01, rough=.8); t.box(x - .1, .0, -d / 2 + .02, .78, 2.02, .1, 'walnut', r=.015); t.rod((x + .2, .95, -d / 2 - .05), (x + .2, 1.12, -d / 2 - .05), .015, 'brass')
        t.box(x - .1, 1.45, -d / 2 - .045, .26, .26, .02, 'night', r=.01); t.box(x - .1, 1.5, -d / 2 - .057, .07, .1, .006, 'white', LIT, .002); t.box(x - .1, 1.615, -d / 2 - .057, .05, .05, .006, 'white', LIT, .002)
        t.box(x + .2, .03, .42, .36, .38, .5, 'white', r=.1, rough=.2); t.box(x + .2, .38, .66, .38, .36, .16, 'white', r=.05, rough=.2); t.box(x - .36, .72, .5, .4, .12, .36, 'white', r=.04, rough=.2); t.rod((x - .36, .84, .62), (x - .36, 1.0, .56), .015)
        t.box(x - .36, 1.15, d / 2 - .11, .4, .6, .02, 'sky', PLAIN, .008, .4, .08)
    t.box(0, h, 0, w + .04, .06, .16, 'dark', r=.01)
    for z, q in ((d / 2 - .05, w), (-d / 2 + .05, w)): t.box(0, h, z, q + .04, .06, .15, 'dark', r=.01)
    for x in (-w / 2 + .05, w / 2 - .05): t.box(x, h, 0, .15, .06, d, 'dark', r=.01)
    return t


def hall_stove():
    t = Thing('hall_stove')
    t.box(0, 0, .1, 1.7, .88, .5, 'steel', r=.02, metal=.6); t.box(0, .88, .1, 1.72, .04, .54, 'steel', r=.01, metal=.75, rough=.3)
    t.box(-.4, .1, -.16, .78, .56, .02, 'dark', r=.01); t.box(-.4, .22, -.172, .6, .3, .008, 'orange', LIT, .003); t.rod((-.72, .72, -.19), (-.08, .72, -.19), .016)
    for i in range(5): t.box(-.68 + i * .14, .78, -.165, .05, .05, .02, 'dark', r=.01)
    for x in (-.6, -.2):
        for z in (.0, .24): t.box(x, .92, z, .26, .02, .2, 'dark', r=.008)
    t.box(-.6, .94, .0, .24, .18, .24, 'steel', r=.05, metal=.7); t.box(-.2, .94, .22, .28, .05, .24, 'dark', r=.03); t.rod((-.2, .98, .1), (-.2, 1.0, -.14), .013, 'dark')
    t.box(.42, .92, .1, .7, .02, .4, 'oak', r=.006); [t.box(.24 + i * .16, .94, .06, .11, .08, .11, c, r=.05) for i, c in enumerate(('red', 'green', 'safety'))]
    t.box(-.35, 1.9, .16, .95, .34, .42, 'steel', r=.03, metal=.6, top=(.55, .7)); t.box(-.35, 2.2, .2, .34, .7, .24, 'steel', r=.02, metal=.6); t.box(-.35, 1.88, .12, .5, .02, .1, 'warm', LAMP, .004)
    return t


def hall_counter():
    t = Thing('hall_counter')
    t.box(0, 0, .1, 1.7, .88, .5, 'cream', r=.02); t.box(0, .88, .08, 1.74, .05, .56, 'marble', r=.015, rough=.2)
    for i in range(3): t.box(-.56 + i * .56, .08, -.16, .52, .74, .02, 'sage', r=.008); t.box(-.56 + i * .56, .72, -.178, .2, .025, .02, 'brass', r=.004, metal=.7)
    t.box(-.45, .9, .08, .52, .035, .36, 'steel', r=.01, metal=.7); t.box(-.45, .925, .08, .42, .015, .26, 'dark', r=.004); t.rod((-.45, .93, .28), (-.45, 1.22, .28), .016, 'steel', 6, .8); t.rod((-.45, 1.22, .28), (-.45, 1.2, .1), .014, 'steel', 6, .8)
    for i in range(3): t.box(.1 + i * .26, .93, .06, .2, .02, .2, 'white', r=.01); t.box(.1 + i * .26, .95, .06, .12, .05, .12, ('green', 'clay', 'safety')[i], r=.03)
    t.box(0, 1.55, .27, 1.66, .5, .24, 'sage', r=.02); [t.box(-.55 + i * .55, 1.6, .14, .5, .4, .015, 'cream', r=.006) for i in range(3)]
    return t


def hall_catering():
    t = Thing('hall_catering')
    t.box(-.42, 0, .1, .82, 2.05, .56, 'steel', r=.03, metal=.55)
    for s in (-1, 1): t.box(-.42 + s * .2, .12, -.19, .38, 1.82, .02, 'white', r=.01, metal=.2, rough=.3); t.rod((-.42 + s * .05, .9, -.215), (-.42 + s * .05, 1.3, -.215), .014)
    t.box(-.42, 1.96, -.2, .2, .05, .01, 'green', LIT, .003); t.box(.44, 0, .1, .8, .88, .5, 'steel', r=.02, metal=.5); t.box(.44, .88, .08, .84, .04, .56, 'steel', r=.01, metal=.75, rough=.3)
    for i in range(3):
        for k in range(2): t.box(.18 + i * .26, .92 + k * .11, .06, .23, .1, .32, 'orange' if (i + k) % 3 else 'cream', r=.015); t.box(.18 + i * .26, .965 + k * .11, -.105, .1, .03, .006, 'white', r=.002)
    t.box(.44, 1.5, .28, .78, .03, .24, 'steel', r=.006, metal=.7); [t.box(.16 + i * .19, 1.53, .28, .15, .12, .18, c, r=.015) for i, c in enumerate(('white', 'orange', 'white', 'cream'))]
    return t


def hall_table():
    t = Thing('hall_table'); t.box(0, 0, 0, 2.6, .02, 2.6, 'rug2', r=.008, rough=.95); t.box(0, .015, 0, 2.4, .012, 2.4, 'rug', r=.004, rough=.95)
    t.box(0, .7, 0, 1.9, .06, .95, 'walnut', r=.025, rough=.35); t.box(0, .03, 0, 1.1, .67, .28, 'night', r=.03)
    for x in (-.5, .5):
        for s in (-1, 1): turned(t, x, s * .98, 0 if s > 0 else 180, lambda: chair(t))
        t.box(x, .76, .22, .3, .015, .21, 'cream', r=.003); t.box(x, .76, -.24, .32, .02, .22, 'dark', r=.006)
    t.box(0, .76, 0, .3, .06, .3, 'white', r=.03, top=(1.2, 1.2)); [t.box(-.06 + i * .11, .8, 0, .1, .09, .1, c, r=.045) for i, c in enumerate(('green', 'red'))]
    return t


def chair(t):
    t.box(0, .42, 0, .5, .09, .48, 'leather', r=.04); t.box(0, .5, .23, .48, .46, .07, 'leather', r=.03, top=(.94, 1)); t.rod((0, .06, 0), (0, .42, 0), .035)
    for a in (45, 135): q = math.radians(a); t.rod((-math.cos(q) * .24, .04, -math.sin(q) * .24), (math.cos(q) * .24, .04, math.sin(q) * .24), .02)


def hall_plant():
    t = Thing('hall_plant'); plant(t, 0, 0, 1.15, 5)
    v = np.array(t.v); k = np.array([.72, 1, .72]); lift = np.array([0, -.2, 0]); t.v = [tuple(p) for p in v * k + lift]
    return t


def frame(t, w=1.0, color='dark'):
    for s in (-1, 1): t.box(s * (w / 2 - .03), 0, 0, .07, 2.3, .3, color, r=.012)
    t.box(0, 2.24, 0, w, .08, .3, color, r=.012)


def hall_door():
    """An opening with a frame. Its glass leaf stands open against the frame, so the way through is easy to see from above."""
    t = Thing('hall_door'); frame(t); t.box(0, 0, 0, .86, .025, .34, 'steel', r=.006, metal=.5)
    t.box(-.44, .04, .46, .045, 2.16, .8, 'walnut', r=.012); t.rod((-.4, 1.0, .78), (-.4, 1.2, .78), .016, 'brass')
    return t


def hall_glass_door():
    """The way in from outside: two glass leaves that stand open, a mat on both sides, and a lamp."""
    t = Thing('hall_glass_door'); frame(t, 1.0, 'dark')
    for z in (-.72, .72): t.box(0, .0, z, .9, .02, .8, 'dark', r=.008, rough=.95)
    for s in (-1, 1): t.rod((s * .42, .06, -.12), (s * .42, 2.16, -.12), .022); t.rod((s * .42, .06, -.52), (s * .42, 2.16, -.52), .022); t.rod((s * .42, .06, -.12), (s * .42, .06, -.52), .022); t.rod((s * .42, 2.16, -.12), (s * .42, 2.16, -.52), .022); t.rod((s * .39, .9, -.44), (s * .39, 1.3, -.44), .014, 'brass')
    t.box(0, 2.36, -.16, .5, .1, .06, 'warm', LAMP, .01)
    return t


def hall_car_door():
    """The covered car door: the same way out with a canopy over a lay-by, outside at -Z."""
    t = Thing('hall_car_door'); frame(t, 1.0, 'brass'); t.box(0, .0, -1.5, 2.6, .02, 2.6, 'rug2', r=.008, rough=.95)
    for s in (-1, 1): t.box(s * 1.35, 0, -2.75, .14, 2.62, .14, 'walnut', r=.02); t.box(s * 1.35, 0, -2.75, .26, .12, .26, 'dark', r=.02); t.rod((s * .39, .9, -.2), (s * .39, 1.3, -.2), .014, 'brass')
    t.box(0, 2.62, -1.5, 3.1, .14, 2.9, 'night', r=.03); t.box(0, 2.6, -2.97, 3.12, .18, .06, 'brass', r=.01, metal=.7); t.box(0, 2.59, -1.5, .5, .03, 1.6, 'warm', LAMP, .01)
    for i in range(5): t.box(-1.2 + i * .6, 2.77, -1.5, .06, .03, 2.7, 'dark', r=.008)
    return t


ALL = [hall_armchair, hall_sofa, hall_desk, hall_drinks, hall_toilet, hall_stove, hall_counter, hall_catering, hall_table, hall_plant, hall_concierge, hall_buffet, hall_door, hall_glass_door, hall_car_door]

if __name__ == '__main__':
    main(ALL)
