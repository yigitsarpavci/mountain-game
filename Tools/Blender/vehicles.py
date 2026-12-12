# Vehicles, modelled in the space of the builder that places them (Unity axes, +z forward, metres).
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/vehicles.py -- <out folder> [preview.png]
#
# VehGroomer{Red,Dark,Steel,Glass,Yellow,Lamp,Iron}: the piste groomer of SummitBuilder.BuildGroomer,
#   at the same size as its old boxes: tracks either side of x = 0, blade ahead, tiller behind.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from kit import Model, preview, args

folder, shot = args()
bpy.ops.wm.read_factory_settings(use_empty=True)
m = Model("VehGroomer")

# ---- tracks: a rubber belt round rounded ends, steel cleats, road wheels and a sprocket ----------
def stadium(z0, z1, y0, y1, n=10):
    r = (y1 - y0) * 0.5
    cy = (y0 + y1) * 0.5
    pts = []
    for i in range(n + 1):                      # front end, top to bottom
        a = math.pi * 0.5 - math.pi * i / n
        pts.append((z1 - r + math.cos(a) * r, cy + math.sin(a) * r))
    for i in range(n + 1):                      # back end, bottom to top
        a = -math.pi * 0.5 - math.pi * i / n
        pts.append((z0 + r + math.cos(a) * r, cy + math.sin(a) * r))
    return pts

for sx in (-1.16, 1.16):
    out = math.copysign(1, sx)
    belt = stadium(-1.98, 1.78, 0.03, 0.72)
    m.profile("Dark", [(-z, y) for z, y in belt], 1.04, at=(sx, 0, 0), rot=(0, 90, 0))
    # cleats across the belt, over the top run and the bottom run
    z = -1.6
    while z < 1.45:
        m.box("Steel", (sx, 0.735, z), (1.06, 0.035, 0.07))
        m.box("Steel", (sx, 0.015, z), (1.06, 0.035, 0.07))
        z += 0.2
    # road wheels and the drive sprocket, seen through the open side of the belt
    for i, wz in enumerate((-1.45, -0.8, -0.15, 0.5, 1.15)):
        m.lathe("Iron", [(0.0, -0.03), (0.27, -0.03), (0.29, 0.0), (0.27, 0.03), (0.0, 0.03)], at=(sx + out * 0.53, 0.33, wz), rot=(0, 0, 90), sides=18)
        m.cyl("Dark", (sx + out * 0.5, 0.33, wz), (sx + out * 0.58, 0.33, wz), 0.08, 10)
    m.lathe("Iron", [(0.0, -0.04), (0.3, -0.04), (0.33, 0.0), (0.3, 0.04), (0.0, 0.04)], at=(sx + out * 0.53, 0.38, -1.62), rot=(0, 0, 90), sides=14)
    # side frame beam
    m.box("Steel", (sx + out * 0.36, 0.38, -0.1), (0.12, 0.2, 2.9), bevel=0.03)

# ---- body ----------------------------------------------------------------------------------------
m.box("Dark", (0, 0.56, -0.08), (1.3, 0.42, 3.3), bevel=0.05)                         # chassis
m.box("Red", (0, 1.12, -0.96), (2.02, 0.74, 1.88), bevel=0.14, segments=3)            # engine hood
for i in range(6):                                                                     # louvres on top
    m.box("Dark", (0, 1.495, -1.6 + i * 0.22), (1.5, 0.03, 0.08), bevel=0.01)
for sx in (-1.0, 1.0):
    for k in range(3):
        m.box("Dark", (sx * 1.015, 1.0 + k * 0.13, -1.05), (0.03, 0.06, 1.2), bevel=0.01)
m.cyl("Dark", (-0.76, 1.45, -0.35), (-0.76, 2.55, -0.35), 0.065, 12)                    # exhaust
m.cyl("Steel", (-0.76, 2.5, -0.35), (-0.76, 2.6, -0.35), 0.075, 12)
m.box("Steel", (0.45, 1.75, -1.25), (0.86, 0.46, 0.62), bevel=0.04)                     # storage box
m.tube("Steel", [(-0.92, 1.5, -1.82), (-0.92, 2.02, -1.82), (0.92, 2.02, -1.82), (0.92, 1.5, -1.82)], 0.025, 8)
for sx in (-0.92, 0.92):
    m.cyl("Steel", (sx, 2.02, -1.82), (sx, 2.02, -0.2), 0.025, 8)

# ---- cab: red lower body, a glasshouse with leaning pillars, a crowned roof ------------------------
m.box("Red", (0, 1.08, 0.84), (2.04, 0.64, 1.56), bevel=0.1, segments=3)
m.box("Dark", (0, 1.7, 0.74), (1.8, 0.86, 1.3))                                         # the dark inside
m.box("Glass", (0, 1.82, 1.5), (1.86, 0.9, 0.04), rot=(-16, 0, 0), bevel=0.015)         # windscreen
m.box("Glass", (0, 1.82, 0.03), (1.86, 0.84, 0.04), bevel=0.015)                        # back window
for sx in (-1.0, 1.0):
    m.box("Glass", (sx * 0.95, 1.82, 0.76), (0.04, 0.86, 1.4), bevel=0.015)
    m.cyl("Dark", (sx * 0.96, 1.38, 1.6), (sx * 0.96, 2.22, 1.36), 0.05, 10)            # A pillar
    m.cyl("Dark", (sx * 0.96, 1.38, 0.0), (sx * 0.96, 2.22, 0.0), 0.055, 10)            # B pillar
    m.cyl("Dark", (sx * 0.96, 1.98, 1.3), (sx * 1.24, 1.98, 1.42), 0.02, 6)             # mirror stalk
    m.box("Dark", (sx * 1.27, 1.84, 1.42), (0.06, 0.32, 0.14), bevel=0.02)
m.box("Red", (0, 2.27, 0.66), (2.1, 0.16, 1.74), bevel=0.07, segments=3)                 # roof
m.sphere("Red", (0, 2.33, 0.66), 1.0, 16, scale=(1.0, 0.08, 0.84))
# light bar and beacons
m.box("Steel", (0, 2.44, 1.22), (1.86, 0.06, 0.09), bevel=0.01)
for lx in (-0.68, -0.24, 0.24, 0.68):
    m.box("Lamp", (lx, 2.44, 1.28), (0.22, 0.1, 0.06), bevel=0.015)
for bx in (-0.78, 0.78):
    m.cyl("Dark", (bx, 2.36, 0.25), (bx, 2.44, 0.25), 0.08, 12)
    m.sphere("Yellow", (bx, 2.48, 0.25), 0.075, 12, scale=(1, 1.3, 1))
for hx in (-0.76, 0.76):
    m.box("Lamp", (hx, 1.15, 1.63), (0.26, 0.13, 0.04), bevel=0.02)

# ---- blade: a curved moldboard with folding wings, a yellow top edge, push arms and rams ----------
def blade(x, y):
    curl = 0.16 * ((y - 0.55) / 0.48) ** 2              # concave face, curling forward at top and bottom
    wing = 0.42 * max(0.0, abs(x) - 1.15)               # the wings fold forward
    return 2.42 + curl + wing
m.sheet("Red", -1.85, 1.85, 0.08, 1.0, blade, 0.1, nx=22, ny=6)
m.sheet("Yellow", -1.86, 1.86, 1.0, 1.1, lambda x, y: blade(x, y) + 0.01, 0.12, nx=22, ny=1)
m.sheet("Steel", -1.86, 1.86, 0.02, 0.1, lambda x, y: blade(x, y) + 0.02, 0.12, nx=22, ny=1)
for sx in (-1.0, 1.0):
    m.cyl("Dark", (sx * 0.52, 0.42, 1.45), (sx * 0.72, 0.36, 2.36), 0.06, 10)
    m.cyl("Steel", (sx * 0.46, 0.9, 1.5), (sx * 0.58, 0.78, 2.32), 0.045, 10)
    m.cyl("Dark", (sx * 0.46, 0.9, 1.5), (sx * 0.52, 0.84, 1.9), 0.06, 10)

# ---- tiller and comb finisher ---------------------------------------------------------------------
for sx in (-0.58, 0.58):
    m.cyl("Dark", (sx, 0.62, -1.72), (sx, 0.42, -2.5), 0.055, 10)
m.box("Red", (0, 0.48, -2.62), (3.55, 0.38, 0.6), bevel=0.12, segments=3)
m.cyl("Dark", (-1.72, 0.28, -2.62), (1.72, 0.28, -2.62), 0.22, 18)
m.box("Dark", (0, 0.13, -3.0), (3.6, 0.04, 0.46), rot=(16, 0, 0))
for i in range(36):                                     # the comb that leaves corduroy
    x = -1.75 + i * 0.1
    m.box("Dark", (x, 0.05, -3.24), (0.05, 0.06, 0.08))
made = m.finish(folder)

# ==== the rideable vehicles (PrototypeSceneBuilder): bodies only; wheels, skis and bars move ====
# They sit in the vehicle's own space, +z forward, ground at 0, so the rider's seat stays where it was.

# ---- ATV: VehAtv{Paint,Dark} ------------------------------------------------------------------
a = Model("VehAtv")
a.box("Dark", (0, 0.44, 0), (0.42, 0.18, 1.3), bevel=0.04)                              # frame
for z0 in (0.55, -0.55):                                                                # fenders over the wheels
    def fender(x, z, z0=z0):
        return 0.58 + 0.13 * max(0.0, 1 - ((z - z0) / 0.36) ** 2) - 0.05 * (abs(x) / 0.5) ** 2
    a.sheet("Paint", -0.5, 0.5, z0 - 0.36, z0 + 0.36, lambda x, y, f=fender: 0, 0.01, nx=1, ny=1) if False else None
    for sx in (-1, 1):
        a.tube("Paint", [(sx * 0.48, 0.42, z0 + 0.36), (sx * 0.5, 0.62, z0 + 0.26), (sx * 0.5, 0.7, z0), (sx * 0.5, 0.62, z0 - 0.26), (sx * 0.48, 0.42, z0 - 0.34)], 0.03, 8)
    a.box("Paint", (0, 0.66, z0), (0.98, 0.07, 0.6), bevel=0.03, segments=3)
for z0 in (0.62, -0.62):                                                                # tubular racks
    a.tube("Dark", [(-0.36, 0.74, z0 - 0.18), (-0.36, 0.74, z0 + 0.18), (0.36, 0.74, z0 + 0.18), (0.36, 0.74, z0 - 0.18), (-0.36, 0.74, z0 - 0.18)], 0.016, 6)
    for x in (-0.2, 0, 0.2):
        a.cyl("Dark", (x, 0.74, z0 - 0.18), (x, 0.74, z0 + 0.18), 0.01, 6)
    for x in (-0.33, 0.33):                                                             # legs down onto the fender
        for z in (z0 - 0.15, z0 + 0.15):
            a.cyl("Dark", (x, 0.74, z), (x, 0.69, z), 0.014, 6)
a.box("Paint", (0, 0.72, 0.16), (0.42, 0.2, 0.44), bevel=0.08, segments=3)              # tank
a.box("Dark", (0, 0.75, -0.3), (0.36, 0.12, 0.66), bevel=0.05, segments=3)              # seat
a.box("Paint", (0, 0.6, -0.3), (0.46, 0.14, 0.7), bevel=0.04)                           # side panels
for sx in (-1, 1):
    a.box("Dark", (sx * 0.36, 0.36, 0.12), (0.32, 0.04, 0.5), bevel=0.01)               # footboards, bolted to the frame
    for k in range(5):
        a.box("Dark", (sx * 0.37, 0.385, -0.08 + k * 0.1), (0.28, 0.012, 0.02))
    a.cyl("Dark", (sx * 0.12, 0.46, -0.1), (sx * 0.5, 0.3, -0.55), 0.02, 6)             # swing arms / A-arms
    a.cyl("Dark", (sx * 0.12, 0.42, 0.25), (sx * 0.5, 0.3, 0.55), 0.02, 6)
a.box("Dark", (0, 0.5, 0.8), (0.7, 0.14, 0.08), bevel=0.03)                             # front bumper
for x in (-0.15, 0.15):
    a.cyl("Dark", (x, 0.48, 0.62), (x, 0.5, 0.78), 0.02, 6)                              # on brackets from the frame
a.sphere("Paint", (0, 0.8, 0.72), 0.13, 12, scale=(1.0, 0.6, 0.5))                      # headlight pod
a.cyl("Dark", (0.0, 0.78, 0.8), (0.0, 0.78, 0.84), 0.06, 12)
a.cyl("Dark", (0.15, 0.5, -0.7), (0.18, 0.52, -0.86), 0.035, 10)                        # exhaust
atv = a.finish(folder)

def arch(m, mat, xa, xb, cy, cz, r, thick, steps=18, spread=0.94):
    """A curved band over a wheel: from xa to xb across, round the arch centred (cy, cz)."""
    import bmesh
    from mathutils import Matrix
    g = bmesh.new()
    lo, hi = min(xa, xb), max(xa, xb)
    rows = []
    for i in range(steps + 1):
        a_ = math.pi * (0.5 - spread / 2 + spread * i / steps)
        ring = []
        for rad in (r + thick, r):
            y, z = cy + rad * math.sin(a_), cz + rad * math.cos(a_)
            ring += [g.verts.new((lo, y, z)), g.verts.new((hi, y, z))]
        rows.append(ring)     # outer lo, outer hi, inner lo, inner hi
    for r0, r1 in zip(rows, rows[1:]):
        g.faces.new((r0[0], r0[1], r1[1], r1[0]))      # top
        g.faces.new((r0[2], r1[2], r1[3], r0[3]))      # underside
        g.faces.new((r0[0], r1[0], r1[2], r0[2]))      # inner edge
        g.faces.new((r0[1], r0[3], r1[3], r1[1]))      # outer edge
    for ring, flip in ((rows[0], False), (rows[-1], True)):
        f = (ring[0], ring[2], ring[3], ring[1])
        g.faces.new(tuple(reversed(f)) if flip else f)
    bmesh.ops.recalc_face_normals(g, faces=g.faces)
    m._add(mat, g, Matrix.Identity(4))

# ---- car (open snow jeep): VehCar{Paint,Dark} ---------------------------------------------------
c = Model("VehCar")
c.box("Dark", (0, 0.46, 0), (1.3, 0.12, 2.7), bevel=0.03)                               # floor pan
for sx in (-1, 1):
    c.box("Paint", (sx * 0.72, 0.76, -0.05), (0.1, 0.48, 2.5), bevel=0.04, segments=3)  # tub sides
    for z0 in (0.88, -0.88):                                                            # arched fenders
        pts = [(sx * 1.04, 0.86, z0 + 0.5)]
        for i in range(9):
            a_ = math.pi * i / 8
            pts.append((sx * 1.04, 0.62 + 0.46 * math.sin(a_), z0 + 0.5 * math.cos(a_)))
        pts.append((sx * 1.04, 0.86, z0 - 0.5))
        c.tube("Dark", pts[1:-1], 0.05, 8)
        arch(c, "Dark", sx * 0.72, sx * 1.16, 0.62, z0, 0.5, 0.035)                    # a curved fender over the arch, meeting the tub
    c.cyl("Dark", (sx * 0.72, 0.98, 0.5), (sx * 0.7, 1.74, 0.42), 0.035, 10)            # windscreen posts on the tub sides
    c.tube("Dark", [(sx * 0.72, 0.98, -0.4), (sx * 0.72, 1.9, -0.6), (sx * 0.72, 0.98, -1.05)], 0.045, 10)  # roll bar on them too
    c.sphere("Paint", (sx * 0.6, 0.92, 1.44), 0.1, 12, scale=(1, 1, 0.5))               # round headlights
    c.cyl("Dark", (sx * 0.6, 0.92, 1.42), (sx * 0.6, 0.92, 1.48), 0.105, 12)
c.box("Paint", (0, 0.86, 1.08), (1.38, 0.3, 0.72), bevel=0.08, segments=3)              # bonnet
c.box("Dark", (0, 0.86, 1.46), (1.0, 0.26, 0.04), bevel=0.01)                           # grille
for k in range(7):
    c.box("Paint", (-0.39 + k * 0.13, 0.86, 1.475), (0.04, 0.22, 0.02))
c.box("Paint", (0, 0.78, -1.3), (1.38, 0.5, 0.1), bevel=0.04)                           # tailgate
c.cyl("Dark", (-0.7, 1.74, 0.42), (0.7, 1.74, 0.42), 0.03, 8)                           # screen top
c.cyl("Dark", (-0.72, 1.9, -0.6), (0.72, 1.9, -0.6), 0.045, 10)                         # roll bar top
c.box("Dark", (0, 0.52, 1.46), (1.5, 0.14, 0.12), bevel=0.04)                           # front bumper, against the floor
c.box("Dark", (0, 0.52, -1.4), (1.5, 0.14, 0.12), bevel=0.04)                           # rear bumper
c.box("Dark", (0, 0.6, -0.42), (0.92, 0.16, 0.5), bevel=0.05, segments=3)               # bench seat, where the driver sits
c.box("Dark", (0, 0.72, -0.42), (0.92, 0.08, 0.48), bevel=0.035, segments=3)            # its cushion
c.box("Dark", (0, 1.04, -0.68), (0.92, 0.58, 0.12), rot=(-10, 0, 0), bevel=0.05, segments=3)
c.box("Dark", (0, 0.9, 0.62), (1.2, 0.3, 0.12), bevel=0.04)                             # dash
c.lathe("Dark", [(0.0, 0.0), (0.23, 0.0), (0.25, 0.08), (0.2, 0.1), (0.0, 0.1)], at=(0, 0.8, -1.36), rot=(90, 0, 0), sides=16)  # spare wheel on the tailgate
car = c.finish(folder)

# ---- snowmobile: VehSled{Paint,Dark,Glass} ------------------------------------------------------
n = Model("VehSled")
n.box("Dark", (0, 0.25, -0.45), (0.48, 0.3, 1.12), bevel=0.1, segments=3)               # belt round the rollers, up into the tunnel
for k in range(14):
    n.box("Dark", (0, 0.1, -0.98 + k * 0.08), (0.5, 0.025, 0.03))                       # lugs underneath
n.box("Paint", (0, 0.47, -0.5), (0.58, 0.14, 1.25), bevel=0.04)                         # tunnel
n.box("Dark", (0, 0.61, -0.4), (0.36, 0.15, 0.9), bevel=0.06, segments=3)               # seat on the tunnel
n.box("Dark", (0, 0.68, -0.82), (0.36, 0.1, 0.2), rot=(-15, 0, 0), bevel=0.04)          # seat hump
def shell(m, mat, stations, seg=14):
    """A smooth body through elliptical half-sections (z, half width, height above base, base y)."""
    import bmesh
    from mathutils import Matrix
    g = bmesh.new()
    rings = []
    for z, hw, h, base in stations:
        ring = []
        for k in range(seg + 1):
            a_ = math.pi * k / seg
            ring.append(g.verts.new((math.cos(a_) * hw, base + math.sin(a_) * h, z)))
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for k in range(seg):
            g.faces.new((r0[k], r0[k + 1], r1[k + 1], r1[k]))
        g.faces.new((r0[0], r1[0], r1[-1], r0[-1]))           # flat underside
    g.faces.new(list(reversed(rings[0])))
    g.faces.new(rings[-1])
    m._add(mat, g, Matrix.Identity(4))

# the cowl: wide over the engine, sweeping down to a rounded nose
shell(n, "Paint", [(0.02, 0.36, 0.42, 0.36), (0.25, 0.37, 0.4, 0.36), (0.5, 0.35, 0.33, 0.36), (0.75, 0.3, 0.24, 0.37),
                   (0.95, 0.22, 0.15, 0.38), (1.08, 0.13, 0.08, 0.4), (1.13, 0.04, 0.02, 0.42)])
n.box("Glass", (0, 0.79, 0.6), (0.5, 0.32, 0.02), rot=(-38, 0, 0), bevel=0.01)          # windscreen, standing on the cowl
n.sphere("Glass", (0, 0.62, 1.0), 0.13, 12, scale=(1, 0.5, 0.4))                         # headlight
n.box("Dark", (0, 0.52, -1.16), (0.58, 0.08, 0.12), bevel=0.03)                         # rear bumper
n.tube("Dark", [(-0.29, 0.5, -1.16), (-0.29, 0.62, -1.22), (0.29, 0.62, -1.22), (0.29, 0.5, -1.16)], 0.016, 6)  # grab bar
for sx in (-1, 1):
    n.box("Dark", (sx * 0.37, 0.38, 0.1), (0.22, 0.04, 0.62), bevel=0.01)               # running boards under the tunnel edge
    n.cyl("Dark", (sx * 0.16, 0.38, 0.6), (sx * 0.38, 0.28, 0.82), 0.02, 6)             # lower and upper arms out to the ski spindle
    n.cyl("Dark", (sx * 0.16, 0.5, 0.64), (sx * 0.38, 0.46, 0.8), 0.02, 6)
    n.cyl("Paint", (sx * 0.14, 0.6, 0.5), (sx * 0.36, 0.33, 0.8), 0.03, 8)              # shock
sled = n.finish(folder)

# ---- tyre: VehTyre{Dark,Paint}, unit diameter, unit width along x ------------------------------
w = Model("VehTyre")
w.lathe("Dark", [(0.3, -0.5), (0.47, -0.5), (0.5, -0.4), (0.5, 0.4), (0.47, 0.5), (0.3, 0.5)], rot=(0, 0, 90), sides=24)
for k in range(18):                                                                     # tread blocks
    ang = math.radians(k * 20)
    for sx in (-0.22, 0.22):
        w.box("Dark", (sx, math.sin(ang) * 0.505, math.cos(ang) * 0.505), (0.36, 0.04, 0.09), rot=(-k * 20 + 90, 0, 0))
w.lathe("Paint", [(0.0, -0.36), (0.31, -0.36), (0.31, 0.36), (0.0, 0.36)], rot=(0, 0, 90), sides=16)  # rim
for k in range(5):
    ang = math.radians(k * 72)
    w.sphere("Dark", (0.37, math.sin(ang) * 0.14, math.cos(ang) * 0.14), 0.035, 6)      # wheel nuts
tyre = w.finish(folder)

moving = []
if shot:
    import os
    def wheels(m, half, r, axle, width):
        for z in (axle, -axle):
            for sx in (-1, 1):
                m.cyl("Dark", (sx * (half - width), r, z), (sx * (half + width), r, z), r, 16)
    q = Model("PrevAtv"); wheels(q, 0.5, 0.27, 0.55, 0.13)
    q.box("Dark", (0, 0.9, 0.4), (0.08, 0.36, 0.08)); q.box("Dark", (0, 1.08, 0.38), (0.74, 0.05, 0.05))
    r_ = Model("PrevCar"); wheels(r_, 0.92, 0.4, 0.88, 0.17)
    r_.box("Dark", (0, 1.08, 0.38), (0.66, 0.05, 0.05)); r_.box("Dark", (0, 0.98, 0.54), (0.06, 0.06, 0.36))
    t_ = Model("PrevSled")
    for sx in (-0.45, 0.45):
        t_.box("Dark", (sx, 0.06, 0.82), (0.16, 0.045, 0.95)); t_.box("Paint", (sx - (0.07 if sx > 0 else -0.07), 0.32, 0.82), (0.06, 0.48, 0.09))
    for z in (0.02, -0.45, -0.92):
        for sx in (-0.27, 0.27):
            t_.cyl("Dark", (sx - 0.012, 0.2, z), (sx + 0.012, 0.2, z), 0.18, 16)
    t_.box("Dark", (0, 0.91, 0.41), (0.08, 0.34, 0.08)); t_.box("Dark", (0, 1.08, 0.38), (0.74, 0.05, 0.05))
    tmp = folder + "/preview_only"; os.makedirs(tmp, exist_ok=True)
    moving = [(o, (4.5, 0, 1)) for o in q.finish(tmp)] + [(o, (-4.5, 0, 1)) for o in r_.finish(tmp)] + [(o, (2, 0, 4)) for o in t_.finish(tmp)]
if shot:
    made = moving + [(o, (0, 0, 0)) for o in made] + [(o, (4.5, 0, 1)) for o in atv] + [(o, (-4.5, 0, 1)) for o in car] \
         + [(o, (2, 0, 4)) for o in sled] + [(o, (-2, 0.5, 4)) for o in tyre]
    preview(made, shot, cam_at=(9, 5, 11), cam_look=(0, 0.6, 1.5), lens=30)
    import sys
    for name, keep, eye, look in (("atv", (4.5, 0, 1), (7.2, 2.0, 3.6), (4.5, 0.6, 1)), ("car", (-4.5, 0, 1), (-1.0, 2.6, 4.8), (-4.5, 0.9, 1)), ("sled", (2, 0, 4), (4.3, 1.6, 6.2), (2, 0.5, 4))):
        preview([(o, off) for o, off in made if off == keep], shot.replace(".png", "_" + name + ".png"), cam_at=eye, cam_look=look, lens=40)
