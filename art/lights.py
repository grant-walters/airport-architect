"""Builds airfield lights, street lamps, the beacon and the windsock as .glb files in game/models/things/.

    pip install bpy && python art/lights.py [name ...]

Uses the same kit as things.py. The glow itself is drawn by the game (AirfieldLights.cs), so these are what you see by day.
"""
from field import *

SOCK = 8      # UV.x for cloth that hangs from the ring of a windsock. The shader turns and lifts it with the wind.


def edge_lamp():
    """A knee-high lamp beside a runway or taxiway. The cap takes the color of its light."""
    t = Thing('edge_lamp')
    t.box(0, 0, 0, .42, .05, .42, 'concrete', r=.02, rough=.9); t.rod((0, .04, 0), (0, .24, 0), .035, 'safety', 6, 0); t.box(0, .22, 0, .17, .05, .17, 'dark', r=.02)
    t.box(0, .27, 0, .15, .15, .15, 'white', PAINT, r=.05, rough=.2, top=(.7, .7))
    return t


def approach_lamp():
    """A short bar of lamps on two poles, for the rows in front of a runway."""
    t = Thing('approach_lamp')
    for x in (-1.9, 1.9): t.box(x, 0, 0, .4, .06, .4, 'concrete', r=.02, rough=.9); t.rod((x, 0, 0), (x, .5, 0), .045, 'safety', 6, 0)
    t.box(0, .48, 0, 5.2, .08, .12, 'safety', r=.02)
    for i in range(-2, 3): t.box(i * 1.2, .55, 0, .26, .22, .22, 'dark', r=.05); t.box(i * 1.2, .58, -.12, .2, .16, .03, 'white', r=.01, rough=.2)
    return t


def papi():
    """One box of the four that show pilots whether they come in too high or too low. Faces -Z, toward the approach."""
    t = Thing('papi')
    for x in (-.45, .45): t.box(x, 0, 0, .3, .06, .7, 'concrete', r=.02, rough=.9); t.rod((x, 0, -.2), (x, .45, -.2), .03); t.rod((x, 0, .2), (x, .42, .2), .03)
    t.box(0, .4, 0, 1.25, .34, .8, 'safety', r=.05); t.box(0, .46, -.4, 1.05, .2, .04, 'glass', WINDOW, .01, .1, .1)
    return t


def beacon():
    """The tower with the turning light that tells pilots, from far away, that an airfield is here. The game turns the light."""
    t = Thing('beacon'); H = 12.0
    t.box(0, 0, 0, 3.0, .2, 3.0, 'concrete', r=.04, rough=.9)
    def leg(sx, sz, y): k = 1.15 - .75 * y / H; return (sx * k, .2 + y, sz * k)
    corners = ((-1, -1), (1, -1), (1, 1), (-1, 1))
    for sx, sz in corners: t.tube(leg(sx, sz, 0), leg(sx, sz, H), .06, .045, 6, C['white'], (.2, .5))
    n = 6
    for i in range(n):
        y0, y1 = H * i / n, H * (i + 1) / n
        for k in range(4):
            a, b = corners[k], corners[(k + 1) % 4]; col = C['safety'] if i % 2 == 0 else C['white']
            t.tube(leg(*a, y1), leg(*b, y1), .03, None, 4, col, (.2, .5)); t.tube(leg(*a, y0), leg(*b, y1), .022, None, 4, col, (.2, .5)); t.tube(leg(*b, y0), leg(*a, y1), .022, None, 4, col, (.2, .5))
    t.box(0, H + .2, 0, 1.5, .1, 1.5, 'steel', r=.02, metal=.4)
    for sx, sz in corners: t.rod((sx * .7, H + .3, sz * .7), (sx * .7, H + 1.15, sz * .7), .02)
    for k in range(4): a, b = corners[k], corners[(k + 1) % 4]; t.rod((a[0] * .7, H + 1.12, a[1] * .7), (b[0] * .7, H + 1.12, b[1] * .7), .02)
    t.rod((0, H + .3, 0), (0, H + .75, 0), .12, 'dark', 8); t.box(0, H + 2.0, 0, .12, .12, .12, 'stop', LAMP, .03); t.rod((0, H + 1.5, 0), (0, H + 2.0, 0), .02)
    return t


def beacon_head():
    """The part of the beacon that turns, with a lens at each end of X."""
    t = Thing('beacon_head'); ring = lambda x, r: [(x, math.cos(a) * r, math.sin(a) * r) for a in np.linspace(0, math.tau, 14, endpoint=False)]
    t.loft([ring(-.5, .3), ring(-.42, .36), ring(.42, .36), ring(.5, .3)], '', C['safety'], uv2=(.1, .4))
    t.kind = LAMP; t.loft([ring(.5, .28), ring(.54, .2)], '', C['white'], uv2=(0, .1)); t.loft([ring(-.54, .2), ring(-.5, .28)], '', C['green'], uv2=(0, .1)); t.kind = PLAIN
    return t


def street_lamp():
    """A lamp over a road or a car park. The arm reaches toward -Z."""
    t = Thing('street_lamp')
    t.box(0, 0, 0, .5, .12, .5, 'concrete', r=.03, rough=.9); t.tube((0, .1, 0), (0, 6.6, 0), .09, .055, 8, C['dark'], (.4, .5))
    t.tube((0, 6.5, 0), (0, 7.0, -.7), .045, None, 6, C['dark'], (.4, .5)); t.tube((0, 7.0, -.7), (0, 7.1, -1.9), .045, .04, 6, C['dark'], (.4, .5))
    t.box(0, 6.99, -2.0, .34, .13, .8, 'dark', r=.05); t.box(0, 6.96, -2.05, .24, .04, .56, 'warm', LAMP, .01)
    return t


def sock():
    """The windsock. Its ring and cloth turn with the wind, and it hangs down when the air is still."""
    t = Thing('sock')
    t.box(0, 0, 0, .9, .16, .9, 'concrete', r=.04); t.rod((0, .1, 0), (0, 3.2, 0), .085, 'trim', 10); t.rod((0, 3.2, 0), (0, 6.1, 0), .06, 'trim', 10)
    ring = lambda x, r, y: [(x, y + math.cos(a) * r, math.sin(a) * r) for a in np.linspace(0, math.tau, 14, endpoint=False)]
    k = len(t.uv)
    for a in (0, math.pi / 2, math.pi, -math.pi / 2): t.rod((.02, 5.85, 0), (.3, 5.85 + math.cos(a) * .44, math.sin(a) * .44), .012, 'dark', 4)
    t.uv[k:] = [(SOCK, 0)] * (len(t.uv) - k)
    x, r = .3, .46
    for i in range(5):
        x1, r1 = x + .72, r - .055
        for inv in (False, True):
            k = len(t.uv); cuts = [ring(x + (x1 - x) * j / 3, r + (r1 - r) * j / 3, 5.85) for j in range(4)]
            t.loft(cuts, '', C['safety'] if i % 2 == 0 else C['trim'], uv2=(0, .9), cap0=False, cap1=False, invert=inv)
            t.uv[k:] = [(SOCK, v[0] - .3) for v in t.v[k:]]      # metres along the cloth
        x, r = x1, r1
    t.box(0, 6.1, 0, .16, .14, .16, 'stop', LAMP, .04)
    # a circle of white stones, as small fields have
    for i in range(18):
        a = i / 18 * math.tau; t.box(math.cos(a) * 3.2, -.03, math.sin(a) * 3.2, .42, .2, .34, 'trim', r=.1, rough=.9)
    return t


ALL = [edge_lamp, approach_lamp, papi, beacon, beacon_head, street_lamp, sock]

if __name__ == '__main__':
    main(ALL)
