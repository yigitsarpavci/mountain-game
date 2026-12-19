# Skis and a snowboard for the ski racks (SummitBuilder.BuildSkiRack), in Unity axes, metres.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/rack_parts.py -- <out folder> [preview.png]
#
# RackSki{Paint,Dark}: one ski standing on its tail, 1.7 m long along y, centred on the origin;
#   the top sheet, the bindings and the curl of the tip face +z. Sidecut: wide tip and tail, narrow waist.
# RackBoard{Paint,Dark}: a snowboard 1.38 m long along y, centred; bindings and the curl face -z.
import sys, os, math
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import bpy, bmesh
from mathutils import Matrix
from kit import Model, preview, args

folder, shot = args()
bpy.ops.wm.read_factory_settings(use_empty=True)


def skin(m, mat, stations, parts, lift):
    """Graphics on a plank: patches lying just over its face between two fractions of its half width.
    parts: (y from, y to, u from, u to, slant); lift is signed, toward the face they are on."""
    def at(y):
        for a, b in zip(stations, stations[1:]):
            if a[0] <= y <= b[0]:
                k = (y - a[0]) / max(1e-6, b[0] - a[0])
                return [a[j] + (b[j] - a[j]) * k for j in range(4)]
        return stations[-1]
    for y0, y1, u0, u1, slant in parts:
        g = bmesh.new()
        steps, cols = 14, 4
        grid = []
        for i in range(steps + 1):
            row = []
            for j in range(cols + 1):
                u = u0 + (u1 - u0) * j / cols
                y = max(stations[0][0], min(stations[-1][0], y0 + (y1 - y0) * i / steps + slant * u))
                _, half, thick, z = at(y)
                row.append(g.verts.new((u * half, y, z + (thick * 0.5 + abs(lift)) * (1 if lift > 0 else -1))))
            grid.append(row)
        for a, b in zip(grid, grid[1:]):
            for j in range(cols):
                q = (a[j], a[j + 1], b[j + 1], b[j])
                g.faces.new(q if lift > 0 else tuple(reversed(q)))
        m._add(mat, g, Matrix.Identity(4))


def loft(m, mat, stations, sides=None):
    """A flat plank lofted through stations (y, half width, thickness, z of the middle);
    the ends are rounded off by giving the last stations small widths."""
    g = bmesh.new()
    rings = []
    for y, half, thick, z in stations:
        ring = [g.verts.new((-half, y, z - thick * 0.5)), g.verts.new((half, y, z - thick * 0.5)),
                g.verts.new((half, y, z + thick * 0.5)), g.verts.new((-half, y, z + thick * 0.5))]
        rings.append(ring)
    for a, b in zip(rings, rings[1:]):
        for k in range(4):
            g.faces.new((a[k], a[(k + 1) % 4], b[(k + 1) % 4], b[k]))
    g.faces.new(list(reversed(rings[0])))
    g.faces.new(rings[-1])
    m._add(mat, g, Matrix.Identity(4))


# ---- ski ----------------------------------------------------------------------------------------
ski = Model("RackSki")
L = 0.85
stations = []
n = 40
for i in range(n + 1):
    y = -L + 2 * L * i / n
    # sidecut: 105 mm tail, 78 mm waist a little behind the middle, 115 mm at the shovel
    if y < -0.05:
        w = 0.078 + (0.105 - 0.078) * ((-0.05 - y) / 0.72) ** 2
    else:
        w = 0.078 + (0.115 - 0.078) * min(1.0, ((y + 0.05) / 0.62)) ** 2
    # rounded ends
    if y > 0.7:
        w *= math.sqrt(max(0.0, 1 - ((y - 0.7) / 0.15) ** 2)) * 0.75 + 0.25 * (1 - (y - 0.7) / 0.15)
    if y < -0.78:
        w *= 0.55 + 0.45 * math.sqrt(max(0.0, 1 - ((-0.78 - y) / 0.07) ** 2))
    thick = 0.006 + 0.014 * max(0.0, 1 - abs(y + 0.05) / 0.85) ** 0.6
    z = 0.0
    if y > 0.5:
        z += 0.07 * ((y - 0.5) / 0.35) ** 2.2          # the shovel curls up
    if y < -0.68:
        z += 0.03 * ((-0.68 - y) / 0.17) ** 2          # a little twin-tip kick
    stations.append((y, max(0.012, w * 0.5), thick, z))
loft(ski, "Paint", stations)
# a dark sole with steel edges showing under the top sheet, and the graphics printed on it
loft(ski, "Dark", [(y, h + 0.0012, t * 0.45, z - t * 0.42) for y, h, t, z in stations])
skin(ski, "Mark", stations, [(0.33, 0.62, -0.92, -0.1, 0.05), (0.42, 0.74, 0.12, 0.92, -0.05),
                             (-0.62, -0.34, -0.9, 0.9, 0.04), (-0.74, -0.68, -0.9, 0.9, 0.04)], 0.0008)
# bindings on the top sheet: toe piece, heel piece, the plate between and the brake arms
top = 0.012
ski.box("Dark", (0, 0.06, 0), (0.07, 0.36, 0.006), bevel=0.002)                        # plate
ski.box("Dark", (0, 0.2, top + 0.02), (0.07, 0.09, 0.045), bevel=0.012)                 # toe
ski.box("Dark", (0, 0.205, top + 0.045), (0.05, 0.04, 0.012), bevel=0.004)
ski.box("Dark", (0, -0.12, top + 0.025), (0.072, 0.12, 0.05), bevel=0.014)              # heel
ski.box("Dark", (0, -0.075, top + 0.05), (0.06, 0.05, 0.02), rot=(-25, 0, 0), bevel=0.005)
ski.box("Dark", (0, -0.2, top + 0.035), (0.05, 0.05, 0.03), rot=(30, 0, 0), bevel=0.006)  # heel lever
for sx in (-1, 1):
    ski.cyl("Dark", (sx * 0.04, -0.06, top + 0.005), (sx * 0.06, -0.02, top + 0.012), 0.005, 6)
ski_objs = ski.finish(folder)

# ---- snowboard ----------------------------------------------------------------------------------
board = Model("RackBoard")
H = 0.69
stations = []
n = 36
for i in range(n + 1):
    y = -H + 2 * H * i / n
    w = 0.25 + 0.04 * (abs(y) / 0.5) ** 2                 # sidecut: 250 mm waist, wider at the ends
    e = abs(y) - 0.52
    if e > 0:                                              # round nose and tail
        w *= math.sqrt(max(0.0, 1 - (e / 0.17) ** 2)) * 0.8 + 0.2 * (1 - e / 0.17)
    z = -0.06 * (max(0.0, e) / 0.17) ** 2                 # both ends kick up toward the bindings
    stations.append((y, max(0.02, w * 0.5), 0.012, z))
loft(board, "Paint", stations)
loft(board, "Dark", [(y, h + 0.0015, 0.005, z + 0.0065) for y, h, t, z in stations])
skin(board, "Mark", stations, [(0.36, 0.6, -0.95, 0.95, 0.08), (-0.1, 0.1, -0.95, -0.35, 0.1), (-0.1, 0.1, 0.35, 0.95, -0.1),
                               (-0.46, -0.38, -0.95, 0.95, 0.08), (-0.58, -0.5, -0.95, 0.95, 0.08)], -0.0008)
for by in (-0.24, 0.24):
    # baseplate and disc, high back, two straps
    board.box("Dark", (0, by, -0.012), (0.2, 0.26, 0.012), bevel=0.004)
    board.cyl("Dark", (0, by, -0.008), (0, by, -0.02), 0.06, 16)
    board.box("Dark", (0, by - 0.11, -0.07), (0.17, 0.03, 0.12), rot=(-15, 0, 0), bevel=0.01)
    board.box("Dark", (0, by + 0.02, -0.06), (0.22, 0.05, 0.02), rot=(0, 0, 0), bevel=0.008)
    board.box("Dark", (0, by + 0.1, -0.04), (0.21, 0.035, 0.016), bevel=0.006)
    for sx in (-1, 1):
        board.box("Dark", (sx * 0.1, by - 0.02, -0.04), (0.012, 0.2, 0.06), bevel=0.004)
board_objs = board.finish(folder)

if shot:
    made = [(o, (0, 1.0, 0)) for o in ski_objs] + [(o, (0.5, 0.8, 0)) for o in board_objs]
    preview(made, shot, cam_at=(1.6, 1.4, 1.8), cam_look=(0.25, 0.95, 0), lens=45)
