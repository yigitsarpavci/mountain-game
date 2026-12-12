# Casino chairs and gaming tables (CasinoBuilder.Chair and Table), in Unity axes, metres.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/casino_parts.py -- <out folder> [preview.png]
#
# CasinoChair{Velvet,Gold}: feet at 0, seat top 0.45, sitter facing +z, the back at z = -0.47.
#   A tufted, rounded seat and a curved back in velvet on a brass frame: four splayed legs, rails.
# CasinoTable{W}{Wood,Felt,Pad,Gold} for W = 29 (2.9 x 1.25) and 21 (2.1 x 0.95): top at 0.775,
#   centred. A rounded wooden top with a felt playing field set in it, a padded leather arm rail
#   round the edge, an apron, two turned pedestals with brass feet.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy
from kit import Model, preview, args

folder, shot = args()
bpy.ops.wm.read_factory_settings(use_empty=True)

# ---- chair ---------------------------------------------------------------------------------------
c = Model("CasinoChair")
seat = 0.45
# seat cushion: a crowned slab with rounded edges, buttons pressed in
c.box("Velvet", (0, seat - 0.035, -0.24), (0.5, 0.08, 0.46), bevel=0.035, segments=3)
c.sphere("Velvet", (0, seat - 0.01, -0.24), 0.24, 14, scale=(1.0, 0.12, 0.9))
# back: curved in plan, a little reclined, rounded top
def back_surface(x, y):
    return -0.47 - 0.07 * (x / 0.26) ** 2 - 0.06 * (y - (seat + 0.1)) / 0.6
c.sheet("Velvet", -0.25, 0.25, seat + 0.1, seat + 0.72, back_surface, 0.07, nx=12, ny=8)
for bx, by in ((-0.12, 0.62), (0.12, 0.62), (0.0, 0.8), (-0.12, 0.95), (0.12, 0.95)):
    c.sphere("Gold", (bx, seat + by - 0.45 + 0.1, back_surface(bx, seat + by - 0.35) + 0.005), 0.012, 6)
# brass frame: legs splaying out, seat rail, back posts sweeping up into a top rail
for sx in (-1, 1):
    for z0, z1 in ((-0.04, 0.0), (-0.46, -0.5)):
        c.cyl("Gold", (sx * 0.22, seat - 0.08, z0), (sx * 0.26, 0.0, z1), 0.016, 10, radius_b=0.012)
        c.sphere("Gold", (sx * 0.26, 0.008, z1), 0.018, 8)
    c.tube("Gold", [(sx * 0.24, seat - 0.06, -0.44), (sx * 0.25, seat + 0.3, -0.53), (sx * 0.24, seat + 0.74, -0.58)], 0.014, 8)
c.tube("Gold", [(-0.24, seat + 0.74, -0.58), (-0.12, seat + 0.78, -0.6), (0.12, seat + 0.78, -0.6), (0.24, seat + 0.74, -0.58)], 0.016, 8)
c.box("Gold", (0, seat - 0.085, -0.24), (0.47, 0.02, 0.43), bevel=0.008)
for z in (-0.06, -0.44):
    c.cyl("Gold", (-0.24, 0.16, z - 0.0), (0.24, 0.16, z), 0.008, 8)
chair = c.finish(folder)

# ---- tables --------------------------------------------------------------------------------------
TOP = 0.775
def rounded_rect(w, d, r, n=6):
    pts = []
    for cx, cz, a0 in ((w / 2 - r, d / 2 - r, 0), (-w / 2 + r, d / 2 - r, 90), (-w / 2 + r, -d / 2 + r, 180), (w / 2 - r, -d / 2 + r, 270)):
        for i in range(n + 1):
            a = math.radians(a0 + 90 * i / n)
            pts.append((cx + math.cos(a) * r, cz + math.sin(a) * r))
    return pts

tables = []
for tag, w, d in (("29", 2.9, 1.25), ("21", 2.1, 0.95)):
    t = Model("CasinoTable" + tag)
    # top board and apron (outline in x-z: the profile runs in x-y, so turn it to lie flat)
    t.profile("Wood", rounded_rect(w + 0.14, d + 0.14, 0.2), 0.06, at=(0, TOP - 0.04, 0), rot=(90, 0, 0))
    t.profile("Wood", rounded_rect(w - 0.1, d - 0.1, 0.14), 0.14, at=(0, TOP - 0.12, 0), rot=(90, 0, 0))
    t.profile("Felt", rounded_rect(w - 0.12, d - 0.12, 0.14), 0.012, at=(0, TOP - 0.004, 0), rot=(90, 0, 0))
    # padded arm rail all round: a tube following the edge
    rail = [(x, TOP + 0.02, z) for x, z in rounded_rect(w + 0.02, d + 0.02, 0.17, 8)]
    rail.append(rail[0])
    t.tube("Pad", rail, 0.045, 12)
    # pedestals: turned columns on brass-shod feet
    for x in (-w * 0.36, w * 0.36):
        t.lathe("Wood", [(0.0, 0.0), (0.09, 0.0), (0.07, 0.06), (0.05, 0.1), (0.075, 0.2), (0.045, 0.32),
                         (0.045, 0.55), (0.07, 0.6), (0.05, TOP - 0.2), (0.11, TOP - 0.17), (0.0, TOP - 0.17)],
                at=(x, 0.06, 0), sides=20)
        t.box("Wood", (x, 0.05, 0), (0.22, 0.07, d * 0.55), bevel=0.03)
        for sz in (-1, 1):
            t.lathe("Gold", [(0.0, 0.0), (0.045, 0.0), (0.05, 0.02), (0.035, 0.04), (0.0, 0.04)],
                    at=(x, 0.0, sz * d * 0.25), sides=12)
    tables += t.finish(folder)

if shot:
    made = [(o, (0, 0, -0.2)) for o in chair] + [(o, (0.6, 0, 1.4)) for o in tables if "29" in o.name]
    preview(made, shot, cam_at=(3.2, 1.9, -2.2), cam_look=(0.4, 0.5, 0.7), lens=35)
