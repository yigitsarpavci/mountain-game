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
made = [(o, (0, 0, 0)) for o in m.finish(folder)]

if shot:
    preview(made, shot, cam_at=(5.5, 3.2, 6.5), cam_look=(0, 1.0, -0.2), lens=32)
