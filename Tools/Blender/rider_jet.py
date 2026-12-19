"""
The jet rig worn on the back over the wingsuit: a faired container along the spine with two small turbines grown into its
shoulders. Millimetres, +x right, +y to the head, +z to the body (the back's plane is z = 48, as of the backpack); written for
rider_pack.py. With a picture path as second argument it also renders itself.

    blender -b --factory-startup -P rider_jet.py -- <work dir> [picture.png]
"""
import bpy, json, math, os, sys
import numpy as np

args = sys.argv[sys.argv.index('--') + 1:]
WORK = args[0]
SHELL, ACCENT, CARBON, METAL, DARK, GLOW = range(6)
V, N, UV, T, TAG = [], [], [], [], []


def grid(tag, p, closed=False, flip=False, away=None):
    """A sheet of points [row][column], smooth all over; the normal comes from the sheet itself."""
    p = np.asarray(p, float)
    if closed: p = np.concatenate([p, p[:, :1]], 1)
    du = np.gradient(p, axis=1); dv = np.gradient(p, axis=0)
    if closed: du[:, 0] = du[:, -1] = (p[:, 1] - p[:, -2]) / 2
    n = np.cross(du, dv); l = np.linalg.norm(n, axis=2, keepdims=True)
    # A row drawn together into a point takes the normal of the row beside it.
    for r in range(len(n)):
        if l[r].max() < 1e-6: q = 1 if r == 0 else r - 1; n[r] = n[q]; l[r] = l[q]
    n /= np.maximum(l, 1e-9)
    if away is not None: flip = (n @ np.array(away, float)).sum() < 0
    if flip: n = -n
    at = len(V); h, w = p.shape[:2]
    for j in range(h):
        for i in range(w): V.append(p[j, i] / 1000); N.append(n[j, i]); UV.append([i / max(1, w - 1), j / max(1, h - 1)])
    for j in range(h - 1):
        for i in range(w - 1):
            a, b, c, d = at + j * w + i, at + j * w + i + 1, at + (j + 1) * w + i, at + (j + 1) * w + i + 1
            for t in ((a, b, d), (a, d, c)):
                if len({tuple(np.round(V[x], 7)) for x in t}) < 3: continue
                T.extend(t if not flip else t[::-1]); TAG.append(tag)


def lathe(tag, line, at, sides=32, flip=False, squash=1.0):
    """(radius, y) points turned about the y axis; corners sharper than about 35 degrees stay sharp."""
    line = [np.array(q, float) for q in line]; runs, run = [], [line[0]]
    for i in range(1, len(line)):
        run.append(line[i])
        if i + 1 < len(line):
            a, b = line[i] - line[i - 1], line[i + 1] - line[i]
            if np.dot(a, b) / (np.linalg.norm(a) * np.linalg.norm(b) + 1e-9) < 0.82: runs.append(run); run = [line[i]]
    runs.append(run)
    for r in runs:
        grid(tag, [[(at[0] + q[0] * math.cos(a), at[1] + q[1], at[2] + q[0] * math.sin(a) * squash) for a in np.linspace(0, 2 * math.pi, sides, endpoint=False)] for q in r], True, not flip)


# --- The container: a teardrop along the spine, flat on the back. Half width, depth and middle at each height.
ys = np.array([-250, -235, -190, -120, -30, 60, 130, 180, 212, 226.0])
ws = np.array([20, 44, 72, 92, 106, 112, 106, 88, 58, 22.0])
ds = np.array([10, 26, 50, 72, 88, 92, 82, 62, 38, 14.0])
def curve(y, k): return np.interp(y, YS, K[k])
YS = np.linspace(-250, 226, 200)
K = []
for q in (ws, ds):
    s = np.interp(YS, ys, q)
    for _ in range(60): s[1:-1] = (s[:-2] + 2 * s[1:-1] + s[2:]) / 4
    K.append(s)

def body(y, a, off=0.0):
    """a: -1 (left edge, at the back's plane) .. 0 (the ridge) .. 1 (right edge)."""
    w, d = curve(y, 0) + off, curve(y, 1) + off
    t = a * math.pi / 2; n = 2 / 2.7
    x = w * math.copysign(abs(math.sin(t)) ** n, t); z = abs(math.cos(t)) ** n
    ridge = 9 * math.exp(-(a / 0.16) ** 2) * min(1, d / 60)                       # a keel down the middle
    return np.array([x, y, 44 - d * z - ridge])

def panel(tag, y0, y1, a0, a1, off=0.0, ny=16, na=12, gap=1.6, thick=5):
    """A plate of the skin, its edge rolled in, with a joint left round it."""
    wide = 110.0 * math.pi / 2
    ga = gap / wide; rim = [(0, -thick), (0, -1.4), (0.9, -0.35), (2.4, 0)]
    vs = [(gap + e, o) for e, o in rim]
    Y = [(y0 + e, o) for e, o in vs] + [(y, 0) for y in np.linspace(y0 + gap + 6, y1 - gap - 6, ny)] + [(y1 - e, o) for e, o in vs[::-1]]
    A = [(a0 + e / wide, o) for e, o in vs] + [(a, 0) for a in np.linspace(a0 + (gap + 6) / wide, a1 - (gap + 6) / wide, na)] + [(a1 - e / wide, o) for e, o in vs[::-1]]
    grid(tag, [[body(y, a, off + min(oy, oa)) for a, oa in A] for y, oy in Y], flip=True)

# What shows in the joints, and the closed underside.
grid(DARK, [[body(y, a, -4.5) for a in np.linspace(-1, 1, 41)] for y in np.linspace(-246, 222, 40)], flip=True)
pad = lambda y, x: (x * (curve(y, 0) - 4), y, 46 + 2 * (1 - x * x))
grid(CARBON, [[pad(y, x) for x in np.linspace(1, -1, 9)] for y in np.linspace(-246, 222, 24)], away=(0, 0, 1))
for s in (-1, 1):
    lo, hi = (0.17, 1.0) if s > 0 else (-1.0, -0.17)
    mid = 0.60 * s
    panel(SHELL, 118, 222, lo, hi)                                                # shoulders
    a, b = sorted((0.17 * s, mid)); panel(SHELL, -70, 118, a, b)                   # the two main lids
    a, b = sorted((mid, 1.0 * s)); panel(CARBON, -70, 118, a, b)                   # flanks, where the turbines grow out
    panel(CARBON, -165, -70, lo, hi)
    panel(SHELL, -246, -165, lo, hi)
panel(ACCENT, 60, 224, -0.17, 0.17, 0.6, na=10)                                   # the keel: colour, then carbon
panel(CARBON, -120, 60, -0.17, 0.17, 0.6, na=10)
panel(ACCENT, -247, -120, -0.17, 0.17, 0.6, na=10)

def out_of(y, a):
    e = 1e-2; p = body(y, a); n = np.cross(body(y, a + e) - p, body(y + 1, a) - p); return p, n / np.linalg.norm(n)

def frame(n):
    n = np.asarray(n, float) / np.linalg.norm(n); u = np.cross(n, (0, 1, 0)); u = u / np.linalg.norm(u) if np.linalg.norm(u) > 1e-6 else np.array([1.0, 0, 0]); return u, np.cross(n, u), n

def stud(tag, p, n, r, h, sides=12, hollow=0.0):
    u, v, n = frame(n)
    ring = lambda rr, hh: [p + n * hh + (u * math.cos(a) + v * math.sin(a)) * rr for a in np.linspace(0, 2 * math.pi, sides, endpoint=False)]
    grid(tag, [ring(r, -1), ring(r, h * 0.7)], True); grid(tag, [ring(r, h * 0.7), ring(r * 0.82, h)], True)
    grid(tag, [ring(r * 0.82, h), ring(1e-4, h - hollow)], True)

for s in (-1, 1):                                                                 # quarter-turn fasteners along the joints
    for y in (106, 60, 14, -32, -58): 
        for a in (0.235, 0.545): stud(METAL, *out_of(y, a * s), 3.1, 1.3, hollow=0.7)
    for y in (-82, -152): stud(METAL, *out_of(y, 0.26 * s), 3.1, 1.3, hollow=0.7)
    for k in range(6):                                                            # louvres in the carbon below
        p, n = out_of(-96 - k * 9.5, 0.50 * s); u, v, n = frame(n)
        grid(DARK, [[p + u * x + np.array([0, y, 0]) + n * h for x in np.linspace(-17, 17, 5)] for y, h in ((-2.6, 0.2), (-1, 3.4), (2.4, 0.2))], flip=True)

# --- The turbines.
X, Z, TOP, END = 158.0, -8.0, 168.0, -232.0
for s in (-1, 1):
    c = (X * s, 0.0, Z)
    # The fairing that carries each: the skin of the flank drawn out into the nacelle.
    def arm(y, t, e):
        k = math.sin(max(0, min(1, (y + 150) / 270)) * math.pi) ** 0.5            # a wing section from front to back
        th = (9 + 21 * k) * (1 + 0.7 * (2 * e - 1) ** 2)
        return np.array([s * (78 + (X - 78) * e), y, Z + 12 * (1 - e) + th * t])
    for side in (-1, 1):
        grid(SHELL if side < 0 else CARBON, [[arm(y, side, e) for e in np.linspace(0, 0.9, 12)] for y in np.linspace(-150, 120, 28)], away=(0, 0, side))
    for y in (-150, 120):
        grid(CARBON, [[arm(y, t, e) for e in np.linspace(0, 0.9, 12)] for t in np.linspace(-1, 1, 5)], away=(0, y, 0))
    L = lambda tag, line, **k: lathe(tag, line, c, **k)
    # Lip, cowl, colour band, carbon, then the hot end.
    L(METAL, [(36, TOP - 46), (38.5, TOP - 20), (40.5, TOP - 5), (43.5, TOP), (47, TOP - 3), (49.5, TOP - 12)], flip=True, sides=40)
    L(SHELL, [(49.0, TOP - 13.5), (50, TOP - 14), (53, TOP - 45), (54.5, TOP - 90), (54.5, TOP - 122), (53.6, TOP - 123)], flip=True, sides=40)
    L(ACCENT, [(53.6, TOP - 125), (54.6, TOP - 126), (54.6, TOP - 143), (53.6, TOP - 144)], flip=True, sides=40)
    L(CARBON, [(53.4, TOP - 146), (54.4, TOP - 147), (53.5, TOP - 200), (50, TOP - 262), (47, TOP - 292), (45, TOP - 293)], flip=True, sides=40)
    L(DARK, [(50, TOP - 13), (51, TOP - 100), (51, TOP - 200), (44, TOP - 300)], flip=True)
    L(METAL, [(43.5, TOP - 290), (45.5, TOP - 296), (45.5, TOP - 304), (43, TOP - 309)], flip=True, sides=40)
    # Petals of the nozzle: overlapping leaves, each a little dished.
    for k in range(14):
        a0 = k * 2 * math.pi / 14; leaf = []
        for y, r in ((TOP - 306, 44.5), (TOP - 330, 43.0), (TOP - 356, 39.5), (TOP - 382, 34.5), (TOP - 397, 31.5)):
            leaf.append([(c[0] + (r + 1.6 * math.sin(q * math.pi) + 1.3 * q) * math.cos(a0 + (q - 0.06) * 0.50), y, c[2] + (r + 1.6 * math.sin(q * math.pi) + 1.3 * q) * math.sin(a0 + (q - 0.06) * 0.50)) for q in np.linspace(0, 1, 6)])
        grid(METAL, leaf, flip=False)
        stud(DARK, np.array([c[0] + 45.5 * math.cos(a0 + 0.22), TOP - 300, c[2] + 45.5 * math.sin(a0 + 0.22)]), (math.cos(a0 + 0.22), 0, math.sin(a0 + 0.22)), 2.2, 1.6, 8)
    L(DARK, [(42, TOP - 306), (36, TOP - 356), (30.5, TOP - 396)], sides=36)        # inside of the nozzle
    L(METAL, [(31.5, TOP - 397), (30.0, TOP - 398)], sides=36, flip=True)
    L(GLOW, [(38, TOP - 322), (20, TOP - 322)], sides=36, flip=True)                            # the burner, deep inside
    L(METAL, [(20, TOP - 318), (17, TOP - 350), (8, TOP - 378), (0.001, TOP - 384)], sides=24, flip=True)
    # Intake: the duct, the fan and its spinner.
    L(DARK, [(36.5, TOP - 46), (36.5, TOP - 62)], sides=36)
    L(DARK, [(37, TOP - 62), (0.001, TOP - 62)], sides=24)
    for k in range(16):
        a0 = k * 2 * math.pi / 16; rows = []
        for r in np.linspace(11, 36.2, 6):
            tw = 0.5 + 0.75 * (r - 11) / 25; w = 3.2 + 2.6 * (r - 11) / 25; e = np.array([math.cos(a0), 0, math.sin(a0)]); f = np.array([-math.sin(a0), 0, math.cos(a0)])
            rows.append([np.array([c[0], TOP - 46, c[2]]) + e * r + (f * math.sin(tw) + np.array([0, 1, 0]) * math.cos(tw)) * q * w for q in (-1, 0, 1)])
        grid(METAL, rows); grid(METAL, rows, flip=True)
    L(CARBON, [(12.5, TOP - 52), (12, TOP - 40), (8, TOP - 26), (0.001, TOP - 18)], sides=24)
    # Fuel line, igniter box, fasteners round the cowl.
    for k in range(10):
        a = k * 2 * math.pi / 10 + 0.2; d = np.array([math.cos(a), 0, math.sin(a)])
        for y, r in ((TOP - 24, 50.6), (TOP - 113, 54.6), (TOP - 156, 54.2)): stud(METAL, np.array([c[0], y, c[2]]) + d * r, d, 2.1, 1.0, 8, 0.5)
    def hose(points, r, tag, sides=10):
        q = np.array(points, float); t = np.linspace(0, len(q) - 1, 34); i = np.minimum(t.astype(int), len(q) - 2); f = (t - i)[:, None]
        P = np.pad(q, ((1, 1), (0, 0)), mode='edge'); a, b, d, e = P[i], P[i + 1], P[i + 2], P[i + 3]
        m = 0.5 * (2 * b + (d - a) * f + (2 * a - 5 * b + 4 * d - e) * f ** 2 + (3 * b - a - 3 * d + e) * f ** 3); rows = []
        for j in range(len(m)):
            u, v, _ = frame(m[min(j + 1, len(m) - 1)] - m[max(j - 1, 0)]); rows.append([m[j] + (u * math.cos(g) + v * math.sin(g)) * r for g in np.linspace(0, 2 * math.pi, sides, endpoint=False)])
        grid(tag, rows, True)
    hose([(s * 86, -100, -18), (s * 104, -128, -44), (s * 132, -126, -62), (s * 150, -104, -62)], 5.2, DARK)
    hose([(s * 92, -84, -8), (s * 112, -108, -34), (s * 136, -102, -56), (s * 154, -80, -61)], 3.4, METAL)
    for q in ((s * 150, -104, -62), (s * 154, -80, -61)): stud(METAL, np.array(q, float), (0, 0.5, -1), 7, 5, 6)
    stud(GLOW, *out_of(150, 0.52 * s), 5, 2.2, 14)                                   # position lights
    stud(METAL, *out_of(150, 0.52 * s), 6.6, 1.2, 14)

q = dict(v=np.array(V).tolist(), n=np.array(N).tolist(), uv=UV, t=T, tag=TAG)
# The axes of the game are left-handed as the other gear's: faces turn the way rider_headlamp.py's do.
v = np.array(V); t = np.array(T).reshape(-1, 3); n = np.array(N)
face = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); bad = (face * n[t].mean(1)).sum(1) < 0
t[bad] = t[bad][:, ::-1]; q['t'] = t.reshape(-1).tolist()
json.dump(q, open(os.path.join(WORK, 'gear-JetRig.json'), 'w')); print('JetRig', len(V), len(TAG), 'turned', int(bad.sum()))

if len(args) > 1:
    for o in list(bpy.data.objects): bpy.data.objects.remove(o)
    me = bpy.data.meshes.new('j'); me.from_pydata([(a, b, c) for a, b, c in v], [], t.tolist()); o = bpy.data.objects.new('j', me); bpy.context.collection.objects.link(o)
    for name, col, metal, rough in (('s', (.02, .022, .027), 0, .35), ('a', (.55, .12, .03), 0, .35), ('c', (.012, .012, .014), 0.2, .28), ('m', (.45, .42, .38), 1, .3), ('d', (.006, .006, .006), 0, .6), ('g', (1, .4, .1), 0, .5)):
        m = bpy.data.materials.new(name); m.use_nodes = True; m.use_backface_culling = True; b = m.node_tree.nodes['Principled BSDF']; b.inputs['Base Color'].default_value = col + (1,); b.inputs['Metallic'].default_value = metal; b.inputs['Roughness'].default_value = rough
        if name == 'g': b.inputs['Emission Color'].default_value = (1, .5, .2, 1); b.inputs['Emission Strength'].default_value = 4
        me.materials.append(m)
    for p, g in zip(me.polygons, TAG): p.material_index = g; p.use_smooth = True
    me.normals_split_custom_set_from_vertices([tuple(x) for x in n])
    from mathutils import Vector
    sc = bpy.context.scene; sc.render.engine = 'BLENDER_EEVEE'; sc.render.resolution_x, sc.render.resolution_y = 700, 700
    w = bpy.data.worlds.new('w'); sc.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.5, .6, .8, 1); w.node_tree.nodes['Background'].inputs[1].default_value = 0.8
    li = bpy.data.objects.new('l', bpy.data.lights.new('l', 'SUN')); li.data.energy = 4; li.rotation_euler = Vector((0.5, 0.6, 1)).to_track_quat('-Z', 'Y').to_euler(); bpy.context.collection.objects.link(li)
    cam = bpy.data.objects.new('c', bpy.data.cameras.new('c')); cam.data.lens = 60; bpy.context.collection.objects.link(cam); sc.camera = cam
    for i, at in enumerate(((0, -0.25, -1.15), (0.7, -0.75, -0.6), (-0.55, 0.75, -0.65))):
        cam.location = at; cam.rotation_euler = (Vector((0, -0.02, 0)) - Vector(at)).to_track_quat('-Z', 'Y').to_euler(); sc.render.filepath = args[1].replace('.png', '%d.png' % i); bpy.ops.render.render(write_still=True)
