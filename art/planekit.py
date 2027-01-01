"""Small modelling kit used by planes.py. Needs Blender's Python module: pip install bpy

Everything is built in game space: metres, X right, Y up, nose toward -Z, ground at Y = 0.
Positions along a plane are given as metres behind the nose, which is how real drawings do it.
"""
import math
import bpy
import numpy as np

# Regions of the paint material, stored in the second UV channel so the shader knows what it is painting.
BODY, FIN, NACELLE, WINGLET, BELLY = 0, 1, 2, 3, 4


def lin(hexcolor):
    """'#rrggbb' to linear light, which is what glTF vertex colours use."""
    h = hexcolor.lstrip('#')
    c = [int(h[i:i + 2], 16) / 255 for i in (0, 2, 4)]
    return [x / 12.92 if x <= 0.04045 else ((x + 0.055) / 1.055) ** 2.4 for x in c]


WHITE, GREY, WING, DARK = lin('#e9ebec'), lin('#9aa2a8'), lin('#b9bfc4'), lin('#33383d')
TYRE, METAL, LINE, BLACK = lin('#17181a'), lin('#c9ced2'), lin('#6d757c'), lin('#0c0d0f')
FRAME = lin('#a9b0b5')
STRUT = lin('#d3d7da')


def pchip(xs, ys, x):
    """Smooth curve through points that never overshoots them."""
    xs, ys, x = np.asarray(xs, float), np.asarray(ys, float), np.asarray(x, float)
    h, d = np.diff(xs), np.diff(ys) / np.diff(xs)
    m = np.zeros_like(xs)
    for i in range(1, len(xs) - 1):
        if d[i - 1] * d[i] > 0:
            a, b = 2 * h[i] + h[i - 1], h[i] + 2 * h[i - 1]
            m[i] = (a + b) / (a / d[i - 1] + b / d[i])
    m[0], m[-1] = d[0], d[-1]
    k = np.clip(np.searchsorted(xs, x) - 1, 0, len(xs) - 2)
    t = (x - xs[k]) / h[k]
    return ((1 + 2 * t) * (1 - t) ** 2 * ys[k] + t * (1 - t) ** 2 * h[k] * m[k]
            + t * t * (3 - 2 * t) * ys[k + 1] + t * t * (t - 1) * h[k] * m[k + 1])


class Mesh:
    """Collects pieces. One Mesh becomes one object with up to three materials."""
    sharp = 38      # edges that bend more than this many degrees stay crisp

    def __init__(self, name):
        self.name, self.v, self.f, self.mat, self.uv, self.uv2, self.col = name, [], [], [], [], [], []

    def piece(self, verts, faces, mat, color=WHITE, uv=None, uv2=(0, 0.5), outward=None, invert=False):
        """outward: a point per vertex that the surface should face away from."""
        verts = np.asarray(verts, float)
        if outward is not None:
            out = np.asarray(outward, float)
            score = 0
            for f in faces:
                p = verts[list(f)]
                n = np.zeros(3)
                for i in range(len(f)):
                    n += np.cross(p[i], p[(i + 1) % len(f)])
                o = out[list(f)].mean(0) if out.ndim == 2 else out
                score += np.dot(n, p.mean(0) - o)
            if (score < 0) != invert:
                faces = [tuple(reversed(f)) for f in faces]
        base = len(self.v)
        self.v += [tuple(p) for p in verts]
        self.f += [tuple(base + i for i in f) for f in faces]
        self.mat += [mat] * len(faces)
        n = len(verts)
        self.uv += [tuple(u) for u in uv] if uv is not None else [(0, 0)] * n
        self.uv2 += [tuple(u) for u in uv2] if np.ndim(uv2) == 2 else [tuple(uv2)] * n
        self.col += [tuple(c) for c in color] if np.ndim(color) == 2 else [tuple(color)] * n

    # ---- basic shapes ----

    def loft(self, rings, mat, color=WHITE, uv=None, uv2=(0, 0.5), cap0=True, cap1=True, invert=False):
        """Skin over a list of closed rings with the same number of points."""
        rings = np.asarray(rings, float)
        r, n = rings.shape[:2]
        verts, center = rings.reshape(-1, 3), np.repeat(rings.mean(1), n, 0)
        faces = [(i * n + j, i * n + (j + 1) % n, (i + 1) * n + (j + 1) % n, (i + 1) * n + j) for i in range(r - 1) for j in range(n)]
        keep = lambda f: len({tuple(np.round(verts[i], 5)) for i in f}) > 2
        self.piece(verts, [f for f in faces if keep(f)], mat, color, uv, uv2, center, invert)
        mid = rings.reshape(-1, 3).mean(0)
        for end, on in ((0, cap0), (r - 1, cap1)):
            if on and np.ptp(rings[end], axis=0).max() > 0.02:
                pick = slice(end * n, end * n + n)
                self.piece(rings[end], [tuple(range(n))], mat, np.asarray(color)[pick] if np.ndim(color) == 2 else color,
                           np.asarray(uv)[pick] if uv is not None else None, np.asarray(uv2)[pick] if np.ndim(uv2) == 2 else uv2, mid, invert)

    def tube(self, a, b, ra, rb=None, sides=8, color=STRUT, finish=(0.2, 0.45), flat=1.0, mat='detail'):
        """A rod from a to b. flat squashes it front to back into a strut."""
        a, b = np.asarray(a, float), np.asarray(b, float)
        rb = ra if rb is None else rb
        d = (b - a) / np.linalg.norm(b - a)
        side = np.cross(d, [0, 0, 1.0]) if abs(d[2]) < 0.9 else np.array([1.0, 0, 0])
        side /= np.linalg.norm(side)
        up = np.cross(side, d)
        ang = [i * math.tau / sides for i in range(sides)]
        self.loft([[p + (side * math.cos(t) * flat + up * math.sin(t)) * r for t in ang] for p, r in ((a, ra), (b, rb))], mat, color, uv2=finish)

    def wheel(self, x, y, z, r, w):
        ang = [i * math.tau / 14 for i in range(14)]
        prof = [(-w / 2, r * 0.8), (-w / 2 * 0.8, r), (w / 2 * 0.8, r), (w / 2, r * 0.8)]
        self.loft([[(x + dx, y + math.sin(t) * q, z + math.cos(t) * q) for t in ang] for dx, q in prof], 'detail', TYRE, uv2=(0, 0.9))
        for s in (-1, 1):
            self.piece([(x + s * (w / 2 + 0.006), y + math.sin(t) * r * 0.5, z + math.cos(t) * r * 0.5) for t in ang], [tuple(range(14))],
                       'detail', METAL, uv2=(0.6, 0.4), outward=np.array([x, y, z]))

    def revolve(self, profile, center, mat, color=WHITE, sides=20, uv2=(0, 0.5), squash=None, cap0=False, cap1=False, invert=False, uv=None):
        """profile: (metres behind nose already in game z, radius). squash(angle, r) can flatten the outline."""
        cx, cy = center
        ang = [i * math.tau / sides for i in range(sides)]
        sq = squash or (lambda t, r: r)
        rings = [[(cx + math.cos(t) * sq(t, r), cy + math.sin(t) * sq(t, r), z) for t in ang] for z, r in profile]
        self.loft(rings, mat, color, uv, uv2, cap0, cap1, invert)

    # ---- output ----

    def build(self, materials):
        m = bpy.data.meshes.new(self.name)
        m.from_pydata([(x, -z, y) for x, y, z in self.v], [], self.f)
        names = [k for k in materials if k in set(self.mat)]
        for k in names:
            m.materials.append(materials[k])
        uv, uv2 = m.uv_layers.new(name='UVMap'), m.uv_layers.new(name='Kind')
        col = m.color_attributes.new('Color', 'FLOAT_COLOR', 'POINT')
        for i, c in enumerate(self.col):
            col.data[i].color = (*c, 1)
        for p, mat in zip(m.polygons, self.mat):
            p.material_index, p.use_smooth = names.index(mat), True
        for l in m.loops:
            u, w = self.uv[l.vertex_index], self.uv2[l.vertex_index]
            uv.data[l.index].uv = (u[0], 1 - u[1])      # glTF flips V back
            uv2.data[l.index].uv = (w[0], 1 - w[1])
        m.set_sharp_from_angle(angle=math.radians(self.sharp))
        ob = bpy.data.objects.new(self.name, m)
        bpy.context.scene.collection.objects.link(ob)
        m.calc_loop_triangles()
        return ob, len(m.loop_triangles)


class Fuselage:
    """A body described by sections: (metres behind nose, center height, half width, half height up, half height down)."""

    def __init__(self, mesh, length, sections, box=2.0, sides=28, rows=44):
        self.m, self.L = mesh, length
        self.s = np.array(sections, float)
        self.box = box if callable(box) else (lambda z: box)
        self.sides = sides
        big = self.s[np.argmax(self.s[:, 3] + self.s[:, 4])]
        self.cy, self.w, self.y0, self.y1 = big[1], big[2], big[1] - big[4], big[1] + big[3]
        # more rows where the shape changes quickly, at the nose and tail
        a, b = self.s[0, 0], self.s[-1, 0]
        t = np.linspace(0, 1, rows)
        z = a + (b - a) * (0.45 * t + 0.55 * (0.5 - 0.5 * np.cos(np.pi * t)))
        self.rows = np.unique(np.round(np.concatenate([z, self.s[:, 0]]), 4))

    def at(self, z):
        return [float(pchip(self.s[:, 0], self.s[:, k], z)) for k in range(1, 5)]

    def point(self, z, deg, off=0.0):
        """deg: 0 is the right side, 90 the crown, 180 the left side, 270 the belly."""
        cy, w, up, dn = self.at(z)
        e = 2 / self.box(z)
        c, s = math.cos(math.radians(deg)), math.sin(math.radians(deg))
        x = math.copysign(abs(c) ** e, c) * (w + off)
        y = math.copysign(abs(s) ** e, s) * ((up if s >= 0 else dn) + off)
        return np.array([x, cy + y, z - self.L / 2])

    def deg_at(self, z, y):
        """Angle on the right side at a given height."""
        cy, w, up, dn = self.at(z)
        q = (y - cy) / (up if y >= cy else dn)
        return math.degrees(math.asin(max(-1, min(1, math.copysign(abs(q) ** (self.box(z) / 2), q)))))

    def skin(self, colors=None):
        rings = [[self.point(z, i * 360 / self.sides) for i in range(self.sides)] for z in self.rows]
        uv = [(z / self.L, (p[1] - self.y0) / (self.y1 - self.y0)) for z, r in zip(self.rows, rings) for p in r]
        self.m.loft(rings, 'paint', WHITE, uv, (BODY, 0))

    def patch(self, corners, mat, color=BLACK, off=0.012, div=(3, 3), uv=(0, 0), uv2=(0.1, 0.2), side=1, tuck=0.0):
        """A panel lying on the skin. corners: four (z, degrees), going round."""
        nu, nv = div
        a, b, c, d = [np.array(p, float) for p in corners]
        verts = []
        for i in range(nu + 1):
            for j in range(nv + 1):
                s, t = i / nu, j / nv
                z, g = (a * (1 - s) + b * s) * (1 - t) + (d * (1 - s) + c * s) * t
                verts.append(self.point(z, g if side > 0 else 180 - g, off))
        faces = [(i * (nv + 1) + j, (i + 1) * (nv + 1) + j, (i + 1) * (nv + 1) + j + 1, i * (nv + 1) + j + 1) for i in range(nu) for j in range(nv)]
        out = [(0, self.at(v[2] + self.L / 2)[0], v[2]) for v in verts]
        self.m.piece(verts, faces, mat, color, [uv] * len(verts), uv2, out)

    def window(self, z, y, w, h, n, kind='cabin', off=0.012):
        """Rounded cabin windows on both sides. n numbers it, so the game can light some and not others."""
        shape = [(-.5, -.25), (-.25, -.5), (.25, -.5), (.5, -.25), (.5, .25), (.25, .5), (-.25, .5), (-.5, .25)]
        for s in (1, -1):
            for grow, mat, o in ((0.05, 'detail', off * 0.5), (0, 'glass', off)):     # a pale frame, then the glass
                pts = [(z + dx * (w + grow * 1.6), self.deg_at(z, y + dy * (h + grow * 1.6))) for dx, dy in shape]
                v = [self.point(pz, g if s > 0 else 180 - g, o) for pz, g in pts]
                if mat == 'detail':
                    self.m.piece(v, [tuple(range(8))], mat, FRAME, uv2=(0.3, 0.4), outward=np.array([0, y, z - self.L / 2]))
            self.m.piece(v, [tuple(range(8))], 'glass', BLACK, [(n + (0 if s > 0 else 500), 0)] * 8, (1 if kind == 'cabin' else 0, 0), np.array([0, y, z - self.L / 2]))

    def oval(self, z, y, w, h, n):
        ang = np.linspace(0, math.tau, 12, endpoint=False)
        for s in (1, -1):
            for grow, mat, o, col in ((0.035, 'detail', 0.006, FRAME), (0, 'glass', 0.012, BLACK)):
                g = [(z + math.cos(a) * (w / 2 + grow), self.deg_at(z, y + math.sin(a) * (h / 2 + grow))) for a in ang]
                v = [self.point(pz, d if s > 0 else 180 - d, o) for pz, d in g]
                self.m.piece(v, [tuple(range(12))], mat, col, [(n + (0 if s > 0 else 500), 0)] * 12, (1, 0) if mat == 'glass' else (0.3, 0.4), np.array([0, y, z - self.L / 2]))

    def windows(self, z0, z1, pitch, y, w, h, skip=()):
        n = int(round((z1 - z0) / pitch))
        for i in range(n + 1):
            z = z0 + i * pitch
            if not any(a < z < b for a, b in skip):
                self.window(z, y, w, h, i)

    def pane(self, corners, side, grow=0.05, frame=True):
        """One cockpit window with a frame. grow is the width of the frame in metres."""
        if frame:
            c = np.array(corners, float)
            _, w, up, _ = self.at(c[:, 0].mean())
            mid, k = c.mean(0), np.array([grow, math.degrees(grow / max(0.2, (w + up) / 2))])
            wide = c + np.sign(c - mid) * k
            wide[:, 1] = np.minimum(wide[:, 1], 90)
            self.patch(wide, 'detail', FRAME, 0.007, (3, 3), uv2=(0.3, 0.4), side=side)
        self.patch(corners, 'glass', BLACK, 0.015, (3, 3), uv2=(0, 0), side=side)

    def outline(self, z0, z1, y0, y1, side=1, t=0.035, color=LINE, off=0.008):
        """The thin gap around a door."""
        g = lambda z, y: (z, self.deg_at(z, y))
        for a, b, c, d in ((z0, z1, y0, y0 + t), (z0, z1, y1 - t, y1)):
            self.patch([g(a, c), g(b, c), g(b, d), g(a, d)], 'detail', color, off, (2, 1), uv2=(0, 0.6), side=side)
        for a, b in ((z0, z0 + t), (z1 - t, z1)):
            self.patch([g(a, y0), g(b, y0), g(b, y1), g(a, y1)], 'detail', color, off, (1, 6), uv2=(0, 0.6), side=side)

    def door(self, z, w, sill, h, side=-1, glass=True):
        self.outline(z - w / 2, z + w / 2, sill, sill + h, side)
        if glass:
            y = sill + h * 0.72
            g = lambda a, b: (a, self.deg_at(a, b))
            self.patch([g(z - .1, y - .13), g(z + .1, y - .13), g(z + .1, y + .13), g(z - .1, y + .13)], 'glass', BLACK, 0.013, (1, 1), uv2=(1, 0), side=side)


def foil(thick, camber=0.015, n=9):
    """Wing outline as (chord fraction, height), once round from the trailing edge over the top."""
    x = 0.5 - 0.5 * np.cos(np.linspace(0, np.pi, n))
    yt = 5 * thick * (0.2969 * np.sqrt(x) - 0.126 * x - 0.3516 * x ** 2 + 0.2843 * x ** 3 - 0.1036 * x ** 4)
    yc = 4 * camber * x * (1 - x)
    top = list(zip(x[::-1], (yc + yt)[::-1]))
    return top + list(zip(x[1:-1], (yc - yt)[1:-1]))


class Wing:
    """A flying surface. Stations: (x, y, metres behind nose of leading edge, chord, thickness)."""

    def __init__(self, mesh, length, stations, side=1, vertical=False, camber=0.015):
        self.m, self.L, self.side, self.vertical, self.camber = mesh, length, side, vertical, camber
        self.st = np.array(stations, float)
        # which way is "up" out of the surface at each station: follows the bend, so winglets curve properly
        d = np.gradient(self.st[:, :2], axis=0)
        d /= np.linalg.norm(d, axis=1)[:, None]
        self.up = np.stack([-d[:, 1], d[:, 0]], 1)

    def ring(self, k):
        x, y, z, c, t = self.st[k]
        ux, uy = self.up[k]
        return [(self.side * (x + ux * h * c), y + uy * h * c, z + q * c - self.L / 2) for q, h in foil(t, self.camber)]

    def skin(self, mat='detail', color=WING, uv=None, uv2=(0.15, 0.42), upto=None, start=0, caps=(True, True)):
        ks = range(start, len(self.st) if upto is None else upto)
        rings = [self.ring(k) for k in ks]
        uvs = [uv(p) for r in rings for p in r] if uv else None
        self.m.loft(rings, mat, color, uvs, uv2, *caps)

    def on(self, t, q, top=True, off=0.012):
        """A point on the surface. t runs along the stations, q from front to back."""
        k = min(int(t), len(self.st) - 2)
        a = t - k
        x, y, z, c, th = self.st[k] * (1 - a) + self.st[k + 1] * a
        ux, uy = self.up[k] * (1 - a) + self.up[k + 1] * a
        yt = 5 * th * (0.2969 * math.sqrt(max(q, 0)) - 0.126 * q - 0.3516 * q ** 2 + 0.2843 * q ** 3 - 0.1036 * q ** 4)
        h = (4 * self.camber * q * (1 - q) + (yt if top else -yt)) * c + (off if top else -off)
        return np.array([self.side * (x + ux * h), y + uy * h, z + q * c - self.L / 2])

    def panel(self, t0, t1, q0, q1, color=LINE, top=True, finish=(0.1, 0.5), off=0.012, div=(3, 2)):
        """A rectangle on the surface, for flaps, hinge gaps and metal leading edges. q0 and q1 may be (inner, outer)."""
        a0, a1 = q0 if np.ndim(q0) else (q0, q0)
        b0, b1 = q1 if np.ndim(q1) else (q1, q1)
        nu, nv = div
        v = []
        for i in range(nu + 1):
            for j in range(nv + 1):
                s, w = i / nu, j / nv
                lo, hi = a0 + (a1 - a0) * s, b0 + (b1 - b0) * s
                v.append(self.on(t0 + (t1 - t0) * s, lo + (hi - lo) * w, top, off))
        faces = [(i * (nv + 1) + j, (i + 1) * (nv + 1) + j, (i + 1) * (nv + 1) + j + 1, i * (nv + 1) + j + 1) for i in range(nu) for j in range(nv)]
        out = [p - np.array([0, 1 if top else -1, 0]) for p in v]
        self.m.piece(v, faces, 'detail', color, uv2=finish, outward=np.array(out))

    def gap(self, t0, t1, q, w=0.006, top=True, color=LINE):
        self.panel(t0, t1, q - w, q + w, color, top, (0, 0.7), 0.01, (4, 1))


def jet_engine(m, L, x, y, z0, length, r, squash=None, fan=0.8, sides=22, core=True):
    """An engine pod: painted cowl, metal lip, fan with a spinner, and the hot end at the back."""
    z = lambda q: z0 + q * length - L / 2
    cowl = [(z(0.05), r * 0.97), (z(0.16), r * 1.02), (z(0.34), r * 1.03), (z(0.55), r * 0.98), (z(0.76), r * 0.84)]
    uv = [((zz - z(0)) / length, 0.5 + 0.5 * math.sin(i * math.tau / sides)) for zz, _ in cowl for i in range(sides)]
    m.revolve(cowl, (x, y), 'paint', WHITE, sides, (NACELLE, 0), squash, uv=uv)
    m.revolve([(z(0.05), r * 0.97), (z(0.015), r * 0.93), (z(0), r * 0.87), (z(0.02), r * 0.82)], (x, y), 'detail', METAL, sides, (0.85, 0.22), squash)
    m.revolve([(z(0.02), r * 0.82), (z(0.1), r * fan), (z(0.2), r * fan)], (x, y), 'detail', GREY, sides, (0.2, 0.5), squash, invert=True)
    # fan blades: alternating light and dark wedges
    n = 36
    v, f, c = [(x, y, z(0.17))], [], [DARK]
    for i in range(n):
        for a in (i, i + 1):
            t = a * math.tau / n
            rr = squash(t, r * fan) if squash else r * fan
            v.append((x + math.cos(t) * rr, y + math.sin(t) * rr, z(0.17) + (0.05 if a > i else 0)))
            c.append(lin('#5b6268') if a == i else lin('#1b1e21'))
        f.append((0, 1 + i * 2, 2 + i * 2))
    m.piece(v, f, 'detail', c, uv2=(0.5, 0.4), outward=np.array([x, y, z(0.6)]))
    m.revolve([(z(0.07), 0.001), (z(0.1), r * 0.13), (z(0.17), r * 0.27)], (x, y), 'detail', DARK, 12, (0.3, 0.4))
    # inside of the bypass duct, then the core and its cone
    m.revolve([(z(0.76), r * 0.84), (z(0.72), r * 0.8), (z(0.6), r * 0.8)], (x, y), 'detail', DARK, sides, (0.3, 0.6), squash, invert=True)
    m.revolve([(z(0.6), r * 0.8), (z(0.601), r * 0.5)], (x, y), 'detail', BLACK, sides, (0, 0.9), invert=False)
    if core:
        m.revolve([(z(0.58), r * 0.62), (z(0.78), r * 0.58), (z(0.94), r * 0.42)], (x, y), 'detail', lin('#8b8f92'), 16, (0.75, 0.35))
        m.revolve([(z(0.9), r * 0.36), (z(1.0), r * 0.2), (z(1.08), 0.01)], (x, y), 'detail', lin('#55534f'), 12, (0.7, 0.45))
        m.revolve([(z(0.94), r * 0.42), (z(0.9), r * 0.36)], (x, y), 'detail', BLACK, 16, (0, 0.9), invert=True)


def propeller(name, center, r, blades, L, chord=0.09, color=lin('#2b2e31'), tip=lin('#e4e6e4'), spinner=0.13):
    """A separate object with its origin at the hub, so the game can spin it."""
    p = Mesh(name)
    p.revolve([(-spinner * r * 1.5, 0.001), (-spinner * r * 1.1, spinner * r * 0.55), (0, spinner * r), (spinner * r * 0.8, spinner * r)], (0, 0), 'detail', METAL, 14, (0.8, 0.25), cap1=True)
    for b in range(blades):
        a = b * math.tau / blades
        ca, sa = math.cos(a), math.sin(a)
        rings, cols = [], []
        for q, w, tw in ((0.1, 0.55, 62), (0.3, 1.0, 45), (0.6, 1.05, 30), (0.86, 0.85, 22), (0.861, 0.85, 22), (1.0, 0.5, 18)):
            c, tw = chord * r * w, math.radians(tw)
            ring = []
            for u, h in ((-1, 0), (-.3, .13), (.5, .1), (1, 0), (.5, -.03), (-.3, -.04)):
                along, deep = u * math.cos(tw) - h * math.sin(tw), u * math.sin(tw) + h * math.cos(tw)
                ring.append((ca * q * r - sa * along * c, sa * q * r + ca * along * c, deep * c))
                cols.append(tip if q > 0.86 else color)
            rings.append(ring)
        p.loft(rings, 'detail', cols, uv2=(0.1, 0.5))
    p.center = (center[0], center[1], center[2] - L / 2)
    return p


def disc(name, center, r, L):
    """What a fast propeller looks like: a faint disc. Shown instead of the blades."""
    p = Mesh(name)
    n = 32
    p.piece([(math.cos(i * math.tau / n) * r, math.sin(i * math.tau / n) * r, 0) for i in range(n)], [tuple(range(n))], 'blur',
            uv=[(0.5 + 0.5 * math.cos(i * math.tau / n), 0.5 + 0.5 * math.sin(i * math.tau / n)) for i in range(n)], outward=np.array([0, 0, 1.0]))
    p.center = (center[0], center[1], center[2] - L / 2)
    return p


def fin_uv(L, fin):
    """Undistorted square for tail art, sized so a logo fits between the front and back of this fin.
    fin: (height, leading edge, chord) going up. The nose is always toward u = 0."""
    y0, y1 = fin[1][0], fin[-1][0]
    y = (y0 + y1) / 2 - (y1 - y0) * 0.02
    lead, chord = (np.interp(y, [f[0] for f in fin], [f[k] for f in fin]) for k in (1, 2))
    mid, size = lead + chord * 0.52, min(y1 - y0, chord * 1.3)
    return lambda p: ((p[2] + L / 2 - mid) / size + 0.5, (p[1] - y) / size + 0.5)
