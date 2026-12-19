# Realistic freeride ski gear for the rider, modelled in Unity space (+x right, +y up, +z forward, metres).
# One FBX per material (prefix "Gear"), exported via Tools/Blender/kit.py conventions for SpruceModels.LoadSingle.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/rider_gear.py -- [outFolder] [preview.png]
#
# Defaults when arguments are omitted:
#   outFolder   = <repo>/Assets/Game/Models/Blender/Gear
#   preview.png = <repo>/devir/goruntuler/gear.png  (pass "none" to skip preview)
#
# Models exported (12 models, 40 FBX files):
#   GearBootL / GearBootR  {Shell,Dark,Accent,Metal}  origin at ankle pivot (sole y=-0.070), +z toe
#   GearBinding            {Dark,Accent,Metal}        origin on ski top sheet under boot centre (y=0), +z tip
#   GearPole               {Shaft,Dark,Accent,Metal}  origin at grip centre, -y down to tip (1.20 m), +z finger side
#   GearHelmet             {Shell,Dark,Accent,Metal}  origin at head centre, +z forward
#   GearGoggles            {Frame,Strap,Lens}         origin at head centre (worn over eyes), +z forward
#   GearBeanie             {Fabric,Accent}            origin at head centre, +z forward
#   GearBeaniePom          {Fabric,Accent,Pom}        origin at head centre (with yarn pom-pom), +z forward
#   GearNeckGaiter         {Fabric,Accent,Dark}       origin at mid-neck (head - 0.12 y), +z forward
#   GearGloveL / GearGloveR{Shell,Dark,Accent}        origin at wrist, +y gauntlet up forearm, -y fingers, +z palm curl
#   GearBackpack           {Fabric,Dark,Accent,Metal} origin at pack centre, +z toward back, -z outer face

import math
import os
import sys

SCRIPT_DIR = os.path.dirname(os.path.abspath(__file__))
REPO_ROOT = os.path.abspath(os.path.join(SCRIPT_DIR, "..", ".."))
sys.path.insert(0, SCRIPT_DIR)

import bmesh
import bpy
from mathutils import Euler, Matrix, Vector
from kit import Model, to_blender


# --------------------------------------------------------------------------- CLI arguments

def parse_args():
    raw = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    folder = raw[0] if len(raw) >= 1 and raw[0] else os.path.join(REPO_ROOT, "Assets", "Game", "Models", "Blender")
    if len(raw) >= 2:
        shot = None if raw[1].lower() == "none" else raw[1]
    else:
        shot = os.path.join(REPO_ROOT, "devir", "goruntuler", "gear.png")
    os.makedirs(folder, exist_ok=True)
    if shot:
        parent = os.path.dirname(os.path.abspath(shot))
        if parent:
            os.makedirs(parent, exist_ok=True)
    return folder, shot


# --------------------------------------------------------------------------- math & mesh helpers (Unity space)

def clamp(x, lo, hi):
    return lo if x < lo else hi if x > hi else x


def lerp(a, b, t):
    return a + (b - a) * t


def smoothstep(e0, e1, x):
    t = clamp((x - e0) / (e1 - e0), 0.0, 1.0)
    return t * t * (3.0 - 2.0 * t)


def ends_profile(t, end=0.15):
    d = min(t, 1.0 - t)
    if d >= end:
        return 1.0
    k = 1.0 - d / max(end, 1e-5)
    return math.sqrt(max(0.01, 1.0 - k * k))


def catmull_rom(pts, count):
    p = [Vector(v) for v in pts]
    if len(p) == 1:
        return [p[0].copy() for _ in range(count)]
    out = []
    for i in range(count):
        f = i / max(1, count - 1) * (len(p) - 1)
        k = min(int(f), len(p) - 2)
        t = f - k
        a = p[max(k - 1, 0)]
        b = p[k]
        c = p[k + 1]
        d = p[min(k + 2, len(p) - 1)]
        t2 = t * t
        t3 = t2 * t
        v = 0.5 * (
            2.0 * b
            + (c - a) * t
            + (2.0 * a - 5.0 * b + 4.0 * c - d) * t2
            + (3.0 * b - a - 3.0 * c + d) * t3
        )
        out.append(v)
    return out


def spline_1d(t, vals):
    f = clamp(t * (len(vals) - 1), 0.0, len(vals) - 1.0001)
    k = int(f)
    u = f - k
    a = vals[max(k - 1, 0)]
    b = vals[k]
    c = vals[k + 1]
    d = vals[min(k + 2, len(vals) - 1)]
    u2 = u * u
    u3 = u2 * u
    return 0.5 * (2.0 * b + (c - a) * u + (2.0 * a - 5.0 * b + 4.0 * c - d) * u2 + (3.0 * b - a - 3.0 * c + d) * u3)


def superellipse(angle, rx, ry, sq=1.0):
    c = math.cos(angle)
    s = math.sin(angle)
    e = 1.0 / max(sq, 0.2)
    return math.copysign(abs(c) ** e, c) * rx, math.copysign(abs(s) ** e, s) * ry


def _safe_face(g, verts):
    try:
        g.faces.new(verts)
    except ValueError:
        pass


def add_torus_grid(m, mat, rings):
    """Water-tight manifold from a cyclic list of cyclic vertex-coordinate rings (Unity space)."""
    g = bmesh.new()
    bm_rings = [[g.verts.new(p) for p in ring] for ring in rings]
    nr = len(bm_rings)
    ns = len(bm_rings[0])
    for r in range(nr):
        r0 = bm_rings[r]
        r1 = bm_rings[(r + 1) % nr]
        for i in range(ns):
            j = (i + 1) % ns
            _safe_face(g, (r0[i], r0[j], r1[j], r1[i]))
    m._add(mat, g, Matrix.Identity(4))


def add_dome_grid(m, mat, rings, bot_apex, top_apex):
    """Water-tight manifold from open list of cyclic rings closed with single apex vertices at both ends."""
    g = bmesh.new()
    bm_rings = [[g.verts.new(p) for p in ring] for ring in rings]
    vb = g.verts.new(bot_apex)
    vt = g.verts.new(top_apex)
    nr = len(bm_rings)
    ns = len(bm_rings[0])
    for r in range(nr - 1):
        r0 = bm_rings[r]
        r1 = bm_rings[r + 1]
        for i in range(ns):
            j = (i + 1) % ns
            _safe_face(g, (r0[i], r0[j], r1[j], r1[i]))
    for i in range(ns):
        j = (i + 1) % ns
        _safe_face(g, (vb, bm_rings[0][j], bm_rings[0][i]))
        _safe_face(g, (vt, bm_rings[-1][i], bm_rings[-1][j]))
    m._add(mat, g, Matrix.Identity(4))


def add_thick_grid(m, mat, outer_grid, inner_grid):
    """Water-tight closed curved slab from matching (ny+1)x(nx+1) outer and inner grids (Unity space)."""
    g = bmesh.new()
    ny = len(outer_grid) - 1
    nx = len(outer_grid[0]) - 1
    o = [[g.verts.new(p) for p in row] for row in outer_grid]
    n = [[g.verts.new(p) for p in row] for row in inner_grid]
    for j in range(ny):
        for i in range(nx):
            _safe_face(g, (o[j][i], o[j][i + 1], o[j + 1][i + 1], o[j + 1][i]))
            _safe_face(g, (n[j][i], n[j + 1][i], n[j + 1][i + 1], n[j][i + 1]))
    for i in range(nx):
        _safe_face(g, (o[0][i + 1], o[0][i], n[0][i], n[0][i + 1]))
        _safe_face(g, (o[ny][i], o[ny][i + 1], n[ny][i + 1], n[ny][i]))
    for j in range(ny):
        _safe_face(g, (o[j][0], o[j + 1][0], n[j + 1][0], n[j][0]))
        _safe_face(g, (o[j + 1][nx], o[j][nx], n[j][nx], n[j + 1][nx]))
    m._add(mat, g, Matrix.Identity(4))


def add_loft(m, mat, path, sides, size_fn, outward=(1, 0, 0), outwards=None, sq=1.0,
             closed_loop=False, cap=True, round_caps=False):
    """Lofted tube along a 3D Unity path. size_fn(t) -> (r_outward, r_other)."""
    pts = [Vector(p) for p in path]
    n = len(pts)
    if n < 2:
        return
    base_out = Vector(outward).normalized()
    frames = []
    for i in range(n):
        if closed_loop:
            tang = pts[(i + 1) % n] - pts[(i - 1) % n]
        else:
            tang = pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]
        if tang.length < 1e-6:
            tang = Vector((0.0, 1.0, 0.0))
        else:
            tang.normalize()
        hint = Vector(outwards[i]).normalized() if outwards is not None else base_out
        side = hint - tang * hint.dot(tang)
        if side.length < 1e-4:
            alt = Vector((0.0, 0.0, 1.0)) if abs(tang.z) < 0.8 else Vector((1.0, 0.0, 0.0))
            side = alt - tang * alt.dot(tang)
        side.normalize()
        other = tang.cross(side).normalized()
        frames.append((side, other, tang))

    rings = []
    for i in range(n):
        t = i / max(1, n - 1)
        rx, ry = size_fn(t)
        side, other, _ = frames[i]
        ring = []
        for s in range(sides):
            ang = s * 2.0 * math.pi / sides
            u, v = superellipse(ang, rx, ry, sq)
            ring.append(pts[i] + side * u + other * v)
        rings.append(ring)

    if closed_loop:
        add_torus_grid(m, mat, rings)
        return

    if cap:
        if round_caps:
            rx0, ry0 = size_fn(0.0)
            rx1, ry1 = size_fn(1.0)
            tip0 = pts[0] - frames[0][2] * min(rx0, ry0) * 0.55
            tip1 = pts[-1] + frames[-1][2] * min(rx1, ry1) * 0.55
            add_dome_grid(m, mat, rings, tip0, tip1)
        else:
            add_dome_grid(m, mat, rings, pts[0], pts[-1])
    else:
        g = bmesh.new()
        bm_rings = [[g.verts.new(p) for p in ring] for ring in rings]
        for r in range(n - 1):
            for i in range(sides):
                j = (i + 1) % sides
                _safe_face(g, (bm_rings[r][i], bm_rings[r][j], bm_rings[r + 1][j], bm_rings[r + 1][i]))
        m._add(mat, g, Matrix.Identity(4))


def add_lathe_closed(m, mat, rz, at=(0, 0, 0), rot=(0, 0, 0), sides=16):
    """Water-tight lathe around local Y. Endpoints with r<=1e-5 become clean apex fans."""
    g = bmesh.new()
    bot_apex = None
    top_apex = None
    pts = list(rz)
    if pts[0][0] <= 1e-5:
        bot_apex = g.verts.new((0.0, pts[0][1], 0.0))
        pts = pts[1:]
    if pts and pts[-1][0] <= 1e-5:
        top_apex = g.verts.new((0.0, pts[-1][1], 0.0))
        pts = pts[:-1]
    rings = []
    for r, y in pts:
        r_safe = max(r, 2e-4)
        ring = [g.verts.new((math.cos(i * 2.0 * math.pi / sides) * r_safe, y,
                             math.sin(i * 2.0 * math.pi / sides) * r_safe)) for i in range(sides)]
        rings.append(ring)
    for r0, r1 in zip(rings, rings[1:]):
        for i in range(sides):
            j = (i + 1) % sides
            _safe_face(g, (r0[i], r0[j], r1[j], r1[i]))
    if bot_apex is not None and rings:
        for i in range(sides):
            j = (i + 1) % sides
            _safe_face(g, (bot_apex, rings[0][j], rings[0][i]))
    if top_apex is not None and rings:
        for i in range(sides):
            j = (i + 1) % sides
            _safe_face(g, (top_apex, rings[-1][i], rings[-1][j]))
    m._add(mat, g, Model.place(at, rot))


def count_tris(objs):
    return sum(sum(max(0, len(p.vertices) - 2) for p in o.data.polygons) for o in objs)


# --------------------------------------------------------------------------- 1. SKI BOOTS (L & R)

def build_boot(side, folder):
    """
    Realistic 4-buckle freeride alpine ski boot (GearBootL for side=-1, GearBootR for side=+1).
    Origin: ankle pivot (0, 0, 0); sole bottom at y = -0.070 m; +z = toe; outside buckles on x = side.
    BSL = 0.323 m (heel z = -0.135, toe z = +0.188), cuff top y = +0.205, liner tongue y = +0.232.
    """
    tag = "GearBootL" if side < 0 else "GearBootR"
    m = Model(tag)
    heel_z = -0.135
    toe_z = 0.188
    sole_y = -0.070

    # Anatomical planform along z (t = 0 heel -> 1 toe)
    widths = [0.052, 0.062, 0.064, 0.068, 0.069, 0.064, 0.048]
    tops = [0.022, 0.044, 0.046, 0.032, 0.014, -0.004, -0.018]

    def boot_xc(t):
        # Slight anatomical curve: forefoot shifts subtly toward the medial (big-toe) side
        return -side * 0.0045 * math.sin(math.pi * clamp(t, 0.0, 1.0))

    # --- 1. Lower shell (anatomical 2-piece overlap shell resting on sole) ---
    n_st = 18
    n_sd = 22
    shell_rings = []
    for k in range(n_st):
        t = k / (n_st - 1)
        z = lerp(heel_z + 0.006, toe_z - 0.008, t)
        w = spline_1d(t, widths) * lerp(0.76, 1.0, ends_profile(t, 0.12))
        y_top = spline_1d(t, tops)
        y_bot = sole_y + 0.016
        yc = 0.5 * (y_top + y_bot)
        hy = max(0.014, 0.5 * (y_top - y_bot)) * lerp(0.78, 1.0, ends_profile(t, 0.10))
        xc = boot_xc(t)
        ring = []
        for s in range(n_sd):
            ang = s * 2.0 * math.pi / n_sd
            u, v = superellipse(ang, w, hy, sq=1.65)
            # Flatter bottom, slightly sculpted instep overlap ridge on top
            if v < 0.0:
                v *= 0.88
            else:
                ridge = 0.003 * math.exp(-((u - side * 0.012) / 0.018) ** 2) * smoothstep(0.32, 0.65, t)
                v += ridge
            ring.append(Vector((xc + u, yc + v, z)))
        shell_rings.append(ring)
    add_dome_grid(
        m, "Shell", shell_rings,
        Vector((boot_xc(0.0), sole_y + 0.034, heel_z + 0.001)),
        Vector((boot_xc(1.0), sole_y + 0.025, toe_z - 0.001)),
    )

    # --- 2. ISO 5355 / GripWalk sole with toe & heel binding lugs + tread cleats ---
    sole_rings = []
    n_sole = 14
    for k in range(n_sole):
        t = k / (n_sole - 1)
        z = lerp(heel_z - 0.005, toe_z + 0.005, t)
        w = (spline_1d(t, widths) + 0.0035) * lerp(0.74, 1.0, ends_profile(t, 0.09))
        # Taper slightly narrow at the flat toe/heel binding shelves
        if t > 0.88:
            w = min(w, 0.044)
        elif t < 0.12:
            w = min(w, 0.048)
        xc = boot_xc(t)
        h_top = sole_y + 0.019
        ring = []
        for s in range(12):
            ang = s * 2.0 * math.pi / 12
            u, v = superellipse(ang, w, 0.5 * (h_top - sole_y), sq=2.4)
            ring.append(Vector((xc + u, 0.5 * (h_top + sole_y) + v, z)))
        sole_rings.append(ring)
    add_dome_grid(
        m, "Dark", sole_rings,
        Vector((boot_xc(0.0), sole_y + 0.009, heel_z - 0.007)),
        Vector((boot_xc(1.0), sole_y + 0.009, toe_z + 0.007)),
    )
    # ISO toe binding shelf (stepped flat flange at toe) & heel binding shelf
    m.box("Dark", (boot_xc(0.95), sole_y + 0.0095, toe_z - 0.004), (0.072, 0.019, 0.026), bevel=0.003, segments=1)
    m.box("Dark", (boot_xc(0.05), sole_y + 0.014, heel_z + 0.010), (0.078, 0.028, 0.032), bevel=0.003, segments=1)
    # Vibram rubber tread cleats underneath forefoot & heel
    for tz in (-0.112, -0.084, -0.056, 0.042, 0.074, 0.106, 0.138):
        tt = (tz - heel_z) / (toe_z - heel_z)
        tw = spline_1d(tt, widths) * 1.48
        m.box("Dark", (boot_xc(tt), sole_y - 0.0018, tz), (tw, 0.0045, 0.013), bevel=0.0012, segments=1)

    # --- 3. Articulated forward-leaning upper cuff (closed thick torus-grid shell) ---
    # Lean forward ~13.5 deg: z_center goes from -0.046 at y=-0.012 to +0.008 at y=+0.205
    cuff_stations = [
        # (y_outer, z_c, rx, rz, thick, rear_lift, front_dip)
        (-0.010, -0.046, 0.066, 0.076, 0.007, 0.000, 0.000),
        (0.030, -0.036, 0.067, 0.078, 0.007, 0.002, 0.000),
        (0.075, -0.025, 0.068, 0.079, 0.007, 0.004, -0.002),
        (0.122, -0.013, 0.070, 0.081, 0.007, 0.007, -0.005),
        (0.165, -0.002, 0.071, 0.082, 0.007, 0.010, -0.008),
        (0.202, 0.007, 0.072, 0.083, 0.007, 0.014, -0.012),
    ]
    cuff_sides = 22

    def cuff_ring(y_base, zc, rx, rz, rear_lift, front_dip, rad_off=0.0, y_off=0.0):
        pts = []
        for s in range(cuff_sides):
            ang = s * 2.0 * math.pi / cuff_sides
            u, v = superellipse(ang, rx + rad_off, rz + rad_off, sq=1.35)
            # Rear calf spoiler rises higher (-z), front shin notches slightly lower (+z)
            sf = math.sin(ang)  # +1 front (+z), -1 back (-z)
            dy = rear_lift * max(0.0, -sf) + front_dip * max(0.0, sf)
            pts.append(Vector((u, y_base + dy + y_off, zc + v)))
        return pts

    cuff_rings = []
    # Outer wall bottom -> top
    for st in cuff_stations:
        cuff_rings.append(cuff_ring(st[0], st[1], st[2], st[3], st[5], st[6], 0.0, 0.0))
    # Top rolled rim
    top_st = cuff_stations[-1]
    cuff_rings.append(cuff_ring(top_st[0], top_st[1], top_st[2], top_st[3], top_st[5], top_st[6], -0.0035, 0.003))
    # Inner wall top -> bottom
    for st in reversed(cuff_stations):
        cuff_rings.append(cuff_ring(st[0], st[1], st[2], st[3], st[5], st[6], -st[4], 0.0))
    # Bottom rolled rim
    bot_st = cuff_stations[0]
    cuff_rings.append(cuff_ring(bot_st[0], bot_st[1], bot_st[2], bot_st[3], bot_st[5], bot_st[6], -0.0035, -0.002))
    add_torus_grid(m, "Shell", cuff_rings)

    # Rear cuff spine reinforcement + ski/walk mode lock lever + ankle canting rivets
    spine_path = catmull_rom([
        (0.0, 0.008, -0.118),
        (0.0, 0.075, -0.105),
        (0.0, 0.145, -0.088),
        (0.0, 0.195, -0.074),
    ], 7)
    add_loft(m, "Dark", spine_path, 8, lambda t: (0.017 * (1.0 - 0.18 * t), 0.008), outward=(1, 0, 0), sq=2.0)
    m.box("Metal", (0.0, 0.068, -0.114), (0.022, 0.036, 0.010), rot=(-14, 0, 0), bevel=0.002, segments=1)
    for sx in (-1.0, 1.0):
        add_lathe_closed(
            m, "Dark",
            [(0.0, 0.0), (0.016, 0.0), (0.016, 0.004), (0.012, 0.006), (0.0, 0.006)],
            at=(sx * 0.065, 0.008, -0.042), rot=(0, 0, -sx * 90), sides=12,
        )
        add_lathe_closed(
            m, "Metal",
            [(0.0, 0.004), (0.009, 0.004), (0.009, 0.009), (0.006, 0.010), (0.0, 0.010)],
            at=(sx * 0.065, 0.008, -0.042), rot=(0, 0, -sx * 90), sides=10,
        )

    # --- 4. Inner padded thermo-liner tongue & rear calf spoiler ---
    liner_path = catmull_rom([
        (0.0, 0.060, -0.024),
        (0.0, 0.140, -0.005),
        (0.0, 0.210, 0.012),
        (0.0, 0.232, 0.019),
    ], 7)
    add_loft(
        m, "Dark", liner_path, 14,
        lambda t: (lerp(0.060, 0.056, t), lerp(0.068, 0.064, t)),
        outward=(1, 0, 0), sq=1.3, round_caps=True,
    )
    # Front liner tongue pull loop + rear calf pull loop
    add_loft(
        m, "Accent",
        catmull_rom([(-0.012, 0.220, 0.072), (0.0, 0.246, 0.080), (0.012, 0.220, 0.072)], 7),
        6, lambda t: (0.006, 0.0025), outward=(0, 0, 1), sq=2.0,
    )
    add_loft(
        m, "Accent",
        catmull_rom([(-0.012, 0.222, -0.046), (0.0, 0.246, -0.055), (0.012, 0.222, -0.046)], 7),
        6, lambda t: (0.006, 0.0025), outward=(0, 0, 1), sq=2.0,
    )

    # --- 5. Four micro-adjust aluminium buckles (2 lower shell, 2 upper cuff) ---
    # Lower shell buckles (toe z=+0.106, instep 45-deg heel-hold z=+0.032)
    for b_idx, (bz, y_bias) in enumerate(((0.106, 0.0), (0.032, 0.005))):
        bt = (bz - heel_z) / (toe_z - heel_z)
        bw = spline_1d(bt, widths) + 0.002
        y_top = spline_1d(bt, tops) + y_bias
        y_bot = sole_y + 0.016
        yc = 0.5 * (y_top + y_bot)
        hy = 0.5 * (y_top - y_bot) + 0.002
        xc = boot_xc(bt)
        arc_pts = []
        arc_out = []
        for i in range(9):
            a = math.radians(lerp(18.0, 162.0, i / 8.0))
            u, v = superellipse(a, bw, hy, sq=1.65)
            # Tilt the instep buckle slightly rearward on the sides for authentic 45-deg heel lock
            z_off = -0.012 * math.cos(a) * side if b_idx == 1 else 0.0
            arc_pts.append(Vector((xc + u, yc + v, bz + z_off)))
            arc_out.append(Vector((u / bw, v / hy, 0.0)).normalized())
        # Toothed ladder catch on medial half (Dark)
        med_pts = arc_pts[:5] if side < 0 else arc_pts[4:]
        med_out = arc_out[:5] if side < 0 else arc_out[4:]
        add_loft(m, "Dark", med_pts, 6, lambda t: (0.004, 0.011), outwards=med_out, sq=2.2)
        # Wire bail + micro-adjust barrel across the instep (Metal)
        bail_pts = arc_pts[2:7]
        bail_out = arc_out[2:7]
        add_loft(m, "Metal", bail_pts, 6, lambda t: (0.0032, 0.0045), outwards=bail_out, sq=1.4)
        # Sculpted outside aluminium buckle lever + pivot bracket (Metal)
        lx = xc + side * (bw + 0.003)
        ly = yc + hy * 0.52
        m.box("Metal", (lx, ly, bz), (0.010, 0.019, 0.038), rot=(0, 0, -side * 18), bevel=0.0025, segments=1)
        m.box("Dark", (lx - side * 0.003, ly - 0.006, bz), (0.007, 0.022, 0.024), bevel=0.0015, segments=1)
        # Lever tip tab
        m.box("Accent", (lx + side * 0.004, ly + 0.005, bz + 0.016), (0.007, 0.014, 0.012), rot=(0, 0, -side * 22), bevel=0.002, segments=1)

    # Upper cuff buckles (lower cuff y=+0.068, upper cuff y=+0.128)
    for cy, cz, crx, crz in ((0.068, -0.026, 0.070, 0.081), (0.128, -0.011, 0.072, 0.083)):
        c_pts = []
        c_out = []
        # Wrap around front of shin (+z is angle +90 deg) from medial side to lateral side
        for i in range(10):
            a = math.radians(lerp(18.0, 162.0, i / 9.0))
            u, v = superellipse(a, crx, crz, sq=1.35)
            c_pts.append(Vector((u, cy, cz + v)))
            c_out.append(Vector((u / crx, 0.0, v / crz)).normalized())
        med_pts = c_pts[:5] if side < 0 else c_pts[5:]
        med_out = c_out[:5] if side < 0 else c_out[5:]
        add_loft(m, "Dark", med_pts, 6, lambda t: (0.0038, 0.012), outwards=med_out, sq=2.4)
        add_loft(m, "Metal", c_pts[2:8], 6, lambda t: (0.0032, 0.005), outwards=c_out[2:8], sq=1.5)
        # Sculpted aluminium cuff buckle lever on outside face
        ang_l = math.radians(150.0 if side < 0 else 30.0)
        ux, vz = superellipse(ang_l, crx + 0.004, crz + 0.004, sq=1.35)
        m.box("Metal", (ux, cy, cz + vz), (0.010, 0.021, 0.044), rot=(0, -side * 26, 0), bevel=0.0025, segments=1)
        m.box("Dark", (ux - side * 0.004, cy, cz + vz - 0.005), (0.007, 0.024, 0.026), rot=(0, -side * 26, 0), bevel=0.0015, segments=1)
        m.box("Accent", (ux + side * 0.005, cy, cz + vz + 0.018), (0.007, 0.015, 0.013), rot=(0, -side * 28, 0), bevel=0.002, segments=1)

    # --- 6. 45 mm Velcro power strap + metal cam buckle around top of cuff ---
    ps_pts = []
    ps_out = []
    ps_y = 0.172
    ps_zc = -0.001
    for i in range(20):
        a = i * 2.0 * math.pi / 20
        u, v = superellipse(a, 0.074, 0.085, sq=1.35)
        dy = 0.008 * max(0.0, -math.sin(a)) - 0.005 * max(0.0, math.sin(a))
        ps_pts.append(Vector((u, ps_y + dy, ps_zc + v)))
        ps_out.append(Vector((u / 0.074, 0.0, v / 0.085)).normalized())
    add_loft(m, "Accent", ps_pts, 6, lambda t: (0.0045, 0.022), outwards=ps_out, sq=2.8, closed_loop=True)
    # Cam buckle housing on front-outside of power strap
    cam_a = math.radians(118.0 if side < 0 else 62.0)
    cu, cv = superellipse(cam_a, 0.077, 0.088, sq=1.35)
    m.box("Metal", (cu, ps_y - 0.003, ps_zc + cv), (0.026, 0.046, 0.011), rot=(0, side * 28, 0), bevel=0.002, segments=1)

    return m.finish(folder)


# --------------------------------------------------------------------------- 2. SKI BINDING

def build_binding(folder):
    """
    Modern freeride alpine ski binding (Marker Jester / Look Pivot style): toe piece, heel piece, brake arms.
    Origin: (0, 0, 0) on the ski top sheet directly under boot/ankle centre; +z = ski tip, +y = up.
    Sized to cradle GearBootL/R (heel z = -0.135, toe z = +0.188).
    """
    m = Model("GearBinding")

    # --- 1. Toe baseplate, AFD glide pad & mounting screws ---
    m.box("Dark", (0.0, 0.005, 0.218), (0.068, 0.010, 0.136), bevel=0.003, segments=1)
    # Stainless steel AFD (anti-friction device) under the boot toe sole
    m.box("Metal", (0.0, 0.0115, 0.172), (0.060, 0.005, 0.036), bevel=0.0015, segments=1)
    m.box("Dark", (0.0, 0.010, 0.172), (0.064, 0.006, 0.042), bevel=0.0015, segments=1)
    for sx in (-0.022, 0.022):
        for sz in (0.160, 0.268, -0.125, -0.236):
            add_lathe_closed(
                m, "Metal",
                [(0.0, 0.0), (0.0045, 0.0), (0.0045, 0.0025), (0.003, 0.0035), (0.0, 0.0035)],
                at=(sx, 0.010, sz), sides=8,
            )

    # --- 2. Freeride toe piece housing, transverse spring pod & articulated pincer wings ---
    # Sculpted tapered toe housing
    toe_path = catmull_rom([
        (0.0, 0.025, 0.194),
        (0.0, 0.028, 0.228),
        (0.0, 0.024, 0.266),
        (0.0, 0.018, 0.286),
    ], 8)
    add_loft(
        m, "Dark", toe_path, 10,
        lambda t: (lerp(0.035, 0.022, t * t), lerp(0.018, 0.010, t)),
        outward=(1, 0, 0), sq=2.0,
    )
    # Top hood graphic plate & DIN window + front adjustment screw
    m.box("Accent", (0.0, 0.044, 0.228), (0.042, 0.007, 0.056), rot=(-8, 0, 0), bevel=0.0025, segments=1)
    m.box("Metal", (0.0, 0.0475, 0.224), (0.020, 0.003, 0.026), rot=(-8, 0, 0), bevel=0.001, segments=1)
    m.cyl("Metal", (0.0, 0.024, 0.278), (0.0, 0.024, 0.292), 0.007, sides=10)
    # Transverse spring cylinder (iconic Marker Jester / Royal Family detail)
    m.cyl("Dark", (-0.044, 0.026, 0.222), (0.044, 0.026, 0.222), 0.013, sides=12)
    for sx in (-1.0, 1.0):
        m.cyl("Metal", (sx * 0.043, 0.026, 0.222), (sx * 0.048, 0.026, 0.222), 0.011, sides=10)
        # Toe pincer wing wrapping around the ISO boot toe lug (z=+0.176..+0.214)
        wing_pts = catmull_rom([
            (sx * 0.030, 0.028, 0.222),
            (sx * 0.046, 0.032, 0.204),
            (sx * 0.043, 0.035, 0.184),
            (sx * 0.034, 0.034, 0.175),
        ], 7)
        add_loft(m, "Dark", wing_pts, 8, lambda t: (0.0075, lerp(0.0085, 0.006, t)), outward=(0, 1, 0), sq=1.8)
        # Steel toe roller pin contacting boot lug
        m.cyl("Metal", (sx * 0.037, 0.019, 0.181), (sx * 0.037, 0.036, 0.181), 0.0045, sides=8)
        # Wing accent cap
        m.box("Accent", (sx * 0.044, 0.036, 0.198), (0.007, 0.006, 0.024), rot=(0, -sx * 18, 0), bevel=0.0015, segments=1)

    # --- 3. Heel track, slide rails, freestanding turret housing & release lever ---
    m.box("Dark", (0.0, 0.006, -0.178), (0.068, 0.012, 0.146), bevel=0.003, segments=1)
    for sx in (-0.026, 0.026):
        m.box("Metal", (sx, 0.013, -0.185), (0.007, 0.005, 0.118), bevel=0.001, segments=1)
    # Angled freeride heel turret body
    heel_path = catmull_rom([
        (0.0, 0.014, -0.185),
        (0.0, 0.036, -0.174),
        (0.0, 0.056, -0.162),
        (0.0, 0.066, -0.154),
    ], 7)
    add_loft(
        m, "Dark", heel_path, 12,
        lambda t: (lerp(0.036, 0.028, t), lerp(0.048, 0.036, t)),
        outward=(1, 0, 0), sq=2.0,
    )
    # Boot-heel hold-down cup / striker lip protruding forward onto boot heel shelf (z=-0.142..-0.120)
    m.box("Dark", (0.0, 0.046, -0.132), (0.060, 0.016, 0.028), bevel=0.003, segments=1)
    m.box("Metal", (0.0, 0.038, -0.126), (0.052, 0.005, 0.020), bevel=0.001, segments=1)
    # Turret side cheeks & rear DIN indicator
    m.box("Accent", (0.0, 0.067, -0.158), (0.046, 0.008, 0.044), rot=(12, 0, 0), bevel=0.0025, segments=1)
    m.cyl("Metal", (0.0, 0.042, -0.220), (0.0, 0.042, -0.232), 0.007, sides=10)
    # Long angled pole-release heel lever extending rearward (z = -0.180 to -0.278)
    lever_path = catmull_rom([
        (0.0, 0.050, -0.182),
        (0.0, 0.056, -0.226),
        (0.0, 0.066, -0.268),
        (0.0, 0.070, -0.282),
    ], 7)
    add_loft(m, "Dark", lever_path, 8, lambda t: (lerp(0.025, 0.020, t), 0.007), outward=(1, 0, 0), sq=2.2)
    m.box("Accent", (0.0, 0.069, -0.258), (0.032, 0.005, 0.036), rot=(-12, 0, 0), bevel=0.0015, segments=1)

    # --- 4. Ski brake assembly: underfoot pedal, dual bent steel brake arms & rubber prongs ---
    m.box("Dark", (0.0, 0.015, -0.098), (0.050, 0.009, 0.058), rot=(-4, 0, 0), bevel=0.0025, segments=1)
    m.cyl("Metal", (-0.036, 0.016, -0.126), (0.036, 0.016, -0.126), 0.0045, sides=8)
    for sx in (-1.0, 1.0):
        # Bent tubular steel brake arm clearing a ~105 mm freeride ski waist (x = +-0.056), retracted up
        arm_pts = catmull_rom([
            (sx * 0.034, 0.016, -0.126),
            (sx * 0.054, 0.018, -0.136),
            (sx * 0.058, 0.028, -0.175),
            (sx * 0.056, 0.042, -0.225),
            (sx * 0.052, 0.048, -0.250),
        ], 9)
        add_loft(m, "Metal", arm_pts, 8, lambda t: (0.0028, 0.0028), outward=(0, 1, 0), sq=1.0)
        # Moulded rubber brake paddle / claw at end of arm
        m.box("Dark", (sx * 0.052, 0.049, -0.264), (0.013, 0.016, 0.034), rot=(-14, sx * 6, 0), bevel=0.003, segments=1)

    return m.finish(folder)


# --------------------------------------------------------------------------- 3. SKI POLE

def build_pole(folder):
    """
    Realistic 1.20 m freeride ski pole: tapered shaft, ergonomic grip, wrist strap, 95 mm powder basket, carbide tip.
    Origin: (0, 0, 0) = centre of hand grip (matches curled palm of GearGloveL/R).
    -y = down shaft to snow tip (y = -1.122 m), +y = pommel top (y = +0.078 m), +z = finger-groove front.
    """
    m = Model("GearPole")

    # --- 1. Moulded ergonomic rubber freeride grip (y = -0.082 to +0.078) ---
    grip_rings = []
    n_g = 18
    g_sides = 16
    for k in range(n_g):
        t = k / (n_g - 1)
        y = lerp(-0.082, 0.076, t)
        # Base oval cross-section (14 mm wide x 15.5 mm deep) with flared pommel & lower lip
        pommel = smoothstep(0.76, 0.96, t)
        lower_lip = math.exp(-((t - 0.07) / 0.045) ** 2)
        rx = 0.0138 + 0.0042 * pommel + 0.0032 * lower_lip
        rz = 0.0154 + 0.0055 * pommel + 0.0035 * lower_lip
        z_shift = 0.004 * pommel
        # Four anatomical front finger grooves along +z (between t=0.18 and t=0.72)
        finger_wave = 0.0
        if 0.14 < t < 0.76:
            env = math.sin(math.pi * (t - 0.14) / 0.62)
            finger_wave = 0.0024 * math.sin(4.0 * 2.0 * math.pi * (t - 0.14) / 0.62) * env
        ring = []
        for s in range(g_sides):
            ang = s * 2.0 * math.pi / g_sides
            u, v = superellipse(ang, rx, rz, sq=1.18)
            front = max(0.0, math.sin(ang))  # +z
            v += finger_wave * (front ** 1.5)
            # Slight rear pommel hook for palming / flicking heel risers
            back = max(0.0, -math.sin(ang))
            v -= 0.0045 * pommel * (back ** 1.5)
            ring.append(Vector((u, y, z_shift + v)))
        grip_rings.append(ring)
    add_dome_grid(m, "Dark", grip_rings, Vector((0.0, -0.084, 0.0)), Vector((0.0, 0.080, 0.002)))
    # Top inlaid pommel cap medallion
    add_lathe_closed(
        m, "Accent",
        [(0.0, 0.078), (0.013, 0.078), (0.012, 0.0815), (0.0, 0.082)],
        at=(0.0, 0.0, 0.002), sides=14,
    )
    # Extended freeride touring foam lower wrap (y = -0.178 to -0.082)
    add_lathe_closed(
        m, "Dark",
        [
            (0.0, -0.180), (0.0096, -0.178), (0.0116, -0.170), (0.0112, -0.155),
            (0.0118, -0.140), (0.0112, -0.125), (0.0118, -0.110), (0.0115, -0.095),
            (0.0128, -0.082), (0.0, -0.082),
        ],
        sides=14,
    )

    # --- 2. Woven wrist strap loop (exits rear -z pommel slot, twist-free Y-Z teardrop loop) ---
    strap_pts = catmull_rom([
        (0.0, 0.062, -0.014),
        (0.0, 0.052, -0.064),
        (0.0, 0.014, -0.118),
        (0.0, -0.044, -0.128),
        (0.0, -0.062, -0.104),
        (0.0, -0.036, -0.056),
        (0.0, 0.018, -0.028),
        (0.0, 0.054, -0.014),
    ], 22)
    add_loft(m, "Accent", strap_pts, 6, lambda t: (0.0105, 0.0022), outward=(1, 0, 0), sq=2.6)
    # Strap keeper wedge at pommel exit
    m.box("Dark", (0.0, 0.056, -0.022), (0.014, 0.016, 0.014), rot=(-18, 0, 0), bevel=0.002, segments=1)

    # --- 3. Tapered alloy/carbon shaft (18 mm OD -> 14 mm OD) ---
    add_lathe_closed(
        m, "Shaft",
        [
            (0.0, -1.045), (0.0070, -1.045), (0.0074, -0.820),
            (0.0080, -0.580), (0.0086, -0.340), (0.0090, -0.175), (0.0, -0.175),
        ],
        sides=16,
    )
    # Anodized accent bands
    add_lathe_closed(
        m, "Accent",
        [(0.0, -0.220), (0.0094, -0.220), (0.0094, -0.178), (0.0, -0.178)],
        sides=16,
    )
    add_lathe_closed(
        m, "Accent",
        [(0.0, -0.955), (0.0076, -0.955), (0.0076, -0.922), (0.0, -0.922)],
        sides=16,
    )

    # --- 4. 95 mm spoked freeride powder basket (y = -1.040) ---
    by = -1.040
    # Central locking hub & retaining collar
    add_lathe_closed(
        m, "Dark",
        [(0.0, by - 0.010), (0.0115, by - 0.010), (0.0145, by - 0.003), (0.0145, by + 0.005),
         (0.0110, by + 0.010), (0.0, by + 0.010)],
        sides=16,
    )
    add_lathe_closed(
        m, "Accent",
        [(0.0, by + 0.009), (0.0112, by + 0.009), (0.0112, by + 0.015), (0.0, by + 0.015)],
        sides=14,
    )
    # Outer saucer-dished powder ring (95 mm diameter, torus-grid)
    ring_prof = [
        (0.0375, by - 0.001),
        (0.0430, by - 0.0015),
        (0.0475, by + 0.0025),
        (0.0472, by + 0.0055),
        (0.0425, by + 0.0025),
        (0.0375, by + 0.0025),
    ]
    b_rings = []
    for r_p, y_p in ring_prof:
        b_rings.append([
            Vector((math.cos(i * 2.0 * math.pi / 24) * r_p, y_p, math.sin(i * 2.0 * math.pi / 24) * r_p))
            for i in range(24)
        ])
    add_torus_grid(m, "Dark", b_rings)
    # 6 radial tapered spokes joining hub to outer ring
    for k in range(6):
        ang = k * math.pi / 3.0
        ca, sa = math.cos(ang), math.sin(ang)
        sp_pts = [
            Vector((ca * 0.012, by + 0.0005, sa * 0.012)),
            Vector((ca * 0.026, by + 0.0002, sa * 0.026)),
            Vector((ca * 0.040, by + 0.0008, sa * 0.040)),
        ]
        add_loft(m, "Dark", sp_pts, 6, lambda t: (0.0022, lerp(0.0042, 0.0032, t)), outward=(0, 1, 0), sq=2.0)

    # --- 5. Lower ferrule & stepped carbide snow tip (y = -1.045 to -1.122) ---
    add_lathe_closed(
        m, "Dark",
        [(0.0, -1.102), (0.0048, -1.102), (0.0068, -1.076), (0.0082, -1.048), (0.0, -1.048)],
        sides=12,
    )
    add_lathe_closed(
        m, "Metal",
        [(0.0, -1.122), (0.0014, -1.121), (0.0034, -1.112), (0.0046, -1.104), (0.0044, -1.098), (0.0, -1.098)],
        sides=12,
    )

    return m.finish(folder)


# --------------------------------------------------------------------------- 4. FREERIDE HELMET

def _helmet_edge_sin(flat_x, flat_z):
    """Sin(latitude) of the freeride helmet lower cutline in head space (+z front, -z rear)."""
    if flat_z > 0.0:
        # High above the brows (leaves clean room for goggles), curves smoothly down past temples to ears
        t = flat_z ** 1.3
        return lerp(-0.32, 0.22, smoothstep(0.0, 1.0, t))
    # Deep wrap around occiput/nape in back
    return lerp(-0.32, -0.56, -flat_z)


def _helmet_surface(dx, dy, dz):
    """Outer surface point of the freeride helmet shell (Unity head space)."""
    cx, cy, cz = 0.0, 0.030, -0.008
    rx, ry, rz = 0.123, 0.127, 0.138
    px = cx + dx * rx
    py = cy + dy * ry
    pz = cz + dz * rz
    # Subtle sculpted low-profile front visor brim right above the brow cutline
    if dz > 0.45:
        az_w = smoothstep(0.45, 0.85, dz)
        lat_w = math.exp(-((dy - 0.24) / 0.11) ** 2)
        brim = 0.015 * az_w * lat_w
        pz += brim
        py -= brim * 0.18
    # Four recessed aero vent channels over the crown
    crown = smoothstep(0.32, 0.68, dy) * smoothstep(-0.78, -0.45, dz) * smoothstep(0.84, 0.50, dz)
    groove = 0.0
    for vx in (-0.42, -0.15, 0.15, 0.42):
        groove += math.exp(-((dx - vx) / 0.052) ** 2)
    px -= dx * 0.0048 * crown * groove
    py -= dy * 0.0048 * crown * groove
    pz -= dz * 0.0048 * crown * groove
    return Vector((px, py, pz))


def _helmet_normal(dx, dy, dz):
    return Vector((dx / 0.123, dy / 0.127, dz / 0.138)).normalized()


def build_helmet(folder):
    """
    Realistic freeride ski helmet (Smith Vantage / Giro Range style): thick double-walled shell,
    integrated low-profile brim, 8 vent grilles + slider, ear pads, rear goggle clip, BOA dial, Y chin strap.
    Origin: (0, 0, 0) = Head Space (eyes at (0, +0.005, +0.072)), +z forward, +y up.
    """
    m = Model("GearHelmet")

    # --- 1. Thick closed double-walled outer shell + EPS liner (dome_grid, zero open edges) ---
    n_lon = 40
    n_out = 18
    n_in = 8
    cx, cy, cz = 0.0, 0.030, -0.008
    rx, ry, rz = 0.123, 0.127, 0.138
    rings = []

    def unit_dir(a, lat):
        cl = math.cos(lat)
        return math.cos(a) * cl, math.sin(lat), math.sin(a) * cl

    # Inner EPS liner from inner crown down to inner rim
    for r in range(n_in):
        frac = (r + 1) / n_in  # 1/n_in near top -> 1.0 at rim
        ring = []
        for i in range(n_lon):
            a = i * 2.0 * math.pi / n_lon
            fx, fz = math.cos(a), math.sin(a)
            e_lat = math.asin(clamp(_helmet_edge_sin(fx, fz), -0.9, 0.9))
            lat = lerp(math.radians(84.0), e_lat + 0.03, frac)
            dx, dy, dz = unit_dir(a, lat)
            scale = 0.86
            ring.append(Vector((cx + dx * rx * scale, cy + dy * ry * scale, cz + dz * rz * scale)))
        rings.append(ring)

    # Rolled thick bottom rim (2 bevel rings bridging inner liner -> outer shell)
    for rim_s, lat_off in ((0.92, -0.018), (0.985, -0.012)):
        ring = []
        for i in range(n_lon):
            a = i * 2.0 * math.pi / n_lon
            fx, fz = math.cos(a), math.sin(a)
            e_lat = math.asin(clamp(_helmet_edge_sin(fx, fz), -0.9, 0.9)) + lat_off
            dx, dy, dz = unit_dir(a, e_lat)
            p_out = _helmet_surface(dx, dy, dz)
            p_c = Vector((cx, cy, cz))
            ring.append(p_c + (p_out - p_c) * rim_s)
        rings.append(ring)

    # Outer polycarbonate shell from lower rim up to crown
    for r in range(n_out):
        frac = r / n_out  # 0 at rim -> (n_out-1)/n_out near crown
        ring = []
        for i in range(n_lon):
            a = i * 2.0 * math.pi / n_lon
            fx, fz = math.cos(a), math.sin(a)
            e_lat = math.asin(clamp(_helmet_edge_sin(fx, fz), -0.9, 0.9))
            lat = lerp(e_lat, math.radians(85.0), frac)
            dx, dy, dz = unit_dir(a, lat)
            ring.append(_helmet_surface(dx, dy, dz))
        rings.append(ring)

    bot_apex = Vector((cx, cy + ry * 0.86, cz))
    top_apex = _helmet_surface(0.0, 1.0, 0.0)
    add_dome_grid(m, "Shell", rings, bot_apex, top_apex)

    # --- 2. Recessed vent grilles & active top vent slider ---
    for vx in (-0.42, -0.15, 0.15, 0.42):
        for z0, z1 in ((0.56, 0.14), (-0.16, -0.58)):
            v_pts = []
            v_out = []
            for k in range(5):
                zz = lerp(z0, z1, k / 4.0)
                d = Vector((vx, 0.82, zz)).normalized()
                n = _helmet_normal(d.x, d.y, d.z)
                v_pts.append(_helmet_surface(d.x, d.y, d.z) + n * 0.0012)
                v_out.append(n)
            add_loft(m, "Dark", v_pts, 6, lambda t: (0.0022, 0.0075 * ends_profile(t, 0.25)), outwards=v_out, sq=1.8)
    # Active vent slider switch on top centreline
    d_sl = Vector((0.0, 0.96, 0.28)).normalized()
    p_sl = _helmet_surface(d_sl.x, d_sl.y, d_sl.z)
    m.box("Accent", p_sl + Vector((0, 0.003, 0)), (0.016, 0.007, 0.030), rot=(15, 0, 0), bevel=0.002, segments=1)

    # --- 3. Plush detachable soft-shell ear pads (hanging smoothly beneath side shell) ---
    for sx in (-1.0, 1.0):
        pad_pts = catmull_rom([
            (sx * 0.114, -0.002, -0.010),
            (sx * 0.110, -0.036, -0.010),
            (sx * 0.100, -0.068, -0.006),
            (sx * 0.090, -0.088, 0.000),
        ], 8)
        pad_out = [Vector((sx, -0.15, 0.0)).normalized() for _ in pad_pts]
        add_loft(
            m, "Dark", pad_pts, 12,
            lambda t: (lerp(0.011, 0.0085, t), lerp(0.044, 0.028, t) * ends_profile(t, 0.18)),
            outwards=pad_out, sq=1.45, round_caps=True,
        )
        # Subtle acoustic vent trim bezel on each ear pad
        m.box("Accent", (sx * 0.112, -0.044, -0.008), (0.005, 0.028, 0.022), rot=(0, 0, sx * 12), bevel=0.002, segments=1)

    # --- 4. Rear goggle strap retainer clip & BOA nape fit dial ---
    clip_pts = catmull_rom([
        (0.0, 0.046, -0.143),
        (0.0, 0.020, -0.151),
        (0.0, -0.006, -0.147),
        (0.0, -0.022, -0.139),
    ], 7)
    add_loft(m, "Dark", clip_pts, 6, lambda t: (0.008, 0.003), outward=(1, 0, 0), sq=2.4)
    add_lathe_closed(
        m, "Metal",
        [(0.0, 0.0), (0.006, 0.0), (0.006, 0.0035), (0.004, 0.0045), (0.0, 0.0045)],
        at=(0.0, -0.016, -0.141), rot=(-75, 0, 0), sides=10,
    )
    # BOA fit dial at nape
    add_lathe_closed(
        m, "Dark",
        [(0.0, 0.0), (0.014, 0.0), (0.014, 0.009), (0.012, 0.011), (0.0, 0.011)],
        at=(0.0, -0.064, -0.114), rot=(-112, 0, 0), sides=14,
    )
    add_lathe_closed(
        m, "Accent",
        [(0.0, 0.004), (0.0148, 0.004), (0.0148, 0.008), (0.0, 0.008)],
        at=(0.0, -0.064, -0.114), rot=(-112, 0, 0), sides=14,
    )

    # --- 5. Y-split chin strap, padded neoprene chin sleeve & Fidlock quick-release buckle ---
    for sx in (-1.0, 1.0):
        # Front & rear Y-branches from inside ear pads meeting at jawline divider
        y_join = Vector((sx * 0.088, -0.076, 0.008))
        for anchor in (Vector((sx * 0.098, -0.028, 0.028)), Vector((sx * 0.096, -0.036, -0.040))):
            br = catmull_rom([anchor, (anchor + y_join) * 0.5 + Vector((sx * 0.003, 0.0, 0.0)), y_join], 5)
            add_loft(m, "Dark", br, 6, lambda t: (0.0022, 0.0065), outward=(sx, 0, 0), sq=2.4)
        # Y-divider buckle
        m.box("Dark", y_join + Vector((sx * 0.002, 0.0, 0.0)), (0.005, 0.014, 0.016), rot=(0, 0, sx * 18), bevel=0.001, segments=1)

    chin_pts = catmull_rom([
        (-0.088, -0.076, 0.008),
        (-0.070, -0.098, 0.040),
        (-0.038, -0.114, 0.068),
        (0.000, -0.119, 0.078),
        (0.038, -0.114, 0.068),
        (0.070, -0.098, 0.040),
        (0.088, -0.076, 0.008),
    ], 18)
    chin_out = [Vector((p.x, p.y - 0.03, p.z)).normalized() for p in chin_pts]
    add_loft(m, "Dark", chin_pts, 6, lambda t: (0.0024, 0.0072), outwards=chin_out, sq=2.4)
    # Soft padded chin sleeve under the chin centre
    add_loft(m, "Dark", chin_pts[6:12], 8, lambda t: (0.0055, 0.0105), outwards=chin_out[6:12], sq=1.6)
    # Quick-release metal/accent buckle on left jaw
    m.box("Metal", (-0.060, -0.104, 0.050), (0.010, 0.016, 0.022), rot=(22, -45, 0), bevel=0.002, segments=1)
    m.box("Accent", (-0.064, -0.105, 0.052), (0.006, 0.010, 0.012), rot=(22, -45, 0), bevel=0.0015, segments=1)

    return m.finish(folder)


# --------------------------------------------------------------------------- 5. FREERIDE GOGGLES

def build_goggles(folder):
    """
    Oversized freeride spherical/toric goggles (mirrored lens as separate material GearGogglesLens).
    Origin: (0, 0, 0) = Head Space (worn over eyes at y=+0.005, z=+0.072), +z forward, +y up.
    Strap clears GearHelmet shell cleanly (r_x=0.130, r_z=0.147).
    """
    m = Model("GearGoggles")

    # Parametric spherical/toric lens surface (u in [-1, 1] left..right, v in [-1, 1] bottom..top)
    def lens_point(u, v, rad_off=0.0):
        az = u * math.radians(60.0)
        # Oversized freeride profile with deep cheek sweep & anatomical nose bridge cutout
        nose_cut = 0.024 * math.exp(-((u / 0.23) ** 2))
        temple_taper = 0.012 * (u ** 4)
        y_top = 0.050 - 0.008 * (u ** 2) - 0.004 * (u ** 4)
        y_bot = -0.044 + nose_cut + temple_taper
        # Smoothly round left/right corners at |u| -> 1
        corner = math.sqrt(max(0.12, 1.0 - 0.88 * (u ** 6)))
        yc = 0.5 * (y_top + y_bot)
        hy = 0.5 * (y_top - y_bot) * corner
        y = yc + v * hy
        # Spherical-toric dome outward bulge
        r_x = 0.108 + rad_off
        r_z = 0.122 + rad_off
        bulge = 0.009 * math.cos(v * math.pi * 0.5) * math.cos(u * math.pi * 0.35)
        x = math.sin(az) * (r_x + bulge)
        z = 0.004 + math.cos(az) * (r_z + bulge)
        return Vector((x, y, z))

    # --- 1. Mirrored spherical/toric lens (SEPARATE material: Lens) ---
    nx, ny = 26, 10
    o_grid = []
    i_grid = []
    for j in range(ny + 1):
        v = -1.0 + 2.0 * j / ny
        o_row = []
        i_row = []
        for i in range(nx + 1):
            u = -1.0 + 2.0 * i / nx
            o_row.append(lens_point(u, v, 0.0035))
            i_row.append(lens_point(u, v, 0.0))
        o_grid.append(o_row)
        i_grid.append(i_row)
    add_thick_grid(m, "Lens", o_grid, i_grid)

    # --- 2. Semi-frameless TPU chassis & plush triple-layer face foam gasket (Frame) ---
    # Trace closed perimeter loop around the lens edge, extrude back 20 mm to seal against forehead/cheeks/nose
    perim_uv = []
    # Top edge left -> right
    for i in range(17):
        perim_uv.append((-1.0 + 2.0 * i / 16.0, 1.0))
    # Right edge top -> bottom
    for j in range(1, 5):
        perim_uv.append((1.0, 1.0 - 2.0 * j / 4.0))
    # Bottom edge right -> left (following nose bridge cutout!)
    for i in range(1, 17):
        perim_uv.append((1.0 - 2.0 * i / 16.0, -1.0))
    # Left edge bottom -> top
    for j in range(1, 4):
        perim_uv.append((-1.0, -1.0 + 2.0 * j / 4.0))

    # Cross-section profile of frame + foam gasket: (radial_depth_offset, in_plane_inset_scale)
    frame_prof = [
        (0.0042, 1.035),   # outer front lip hugging lens rim
        (-0.0040, 1.035),  # TPU chassis side wall
        (-0.0110, 1.015),  # vent foam transition
        (-0.0220, 0.990),  # face-contacting fleece foam outer edge
        (-0.0235, 0.900),  # face-contacting fleece foam inner edge
        (-0.0080, 0.890),  # inner eye chamber wall
        (0.0005, 0.935),   # inner lens bezel seat
        (0.0042, 0.975),   # front inner lip
    ]
    gasket_rings = []
    for rad_d, inset in frame_prof:
        ring = []
        for u, v in perim_uv:
            p_edge = lens_point(u, v, rad_d)
            p_mid = lens_point(u * 0.88, 0.0, rad_d)
            # Pull inward toward eye chamber centreline for inner faces
            p = p_mid + (p_edge - p_mid) * inset
            ring.append(p)
        gasket_rings.append(ring)
    add_torus_grid(m, "Frame", gasket_rings)

    # --- 3. Side outrigger hinges (clear wide freeride helmet) ---
    for sx in (-1.0, 1.0):
        or_pts = catmull_rom([
            (sx * 0.094, 0.008, 0.068),
            (sx * 0.114, 0.010, 0.056),
            (sx * 0.128, 0.012, 0.036),
        ], 6)
        add_loft(m, "Frame", or_pts, 8, lambda t: (0.0045, lerp(0.017, 0.021, t)), outward=(sx, 0, 0), sq=2.4)

    # --- 4. Wide 42 mm elastic head strap (wraps around helmet) + twin adjuster slides ---
    s_pts = []
    s_out = []
    n_st = 28
    # From right outrigger (+x, z=+0.036) around back of helmet (z=-0.147) to left outrigger (-x, z=+0.036)
    for i in range(n_st):
        t = i / (n_st - 1)
        a = lerp(math.radians(15.0), math.radians(-195.0), t)  # +x -> -z -> -x
        x = math.cos(a) * 0.130
        z = -0.006 + math.sin(a) * 0.142
        # Slight upward curve over temples/rear clip
        y = 0.014 + 0.006 * max(0.0, -math.sin(a))
        s_pts.append(Vector((x, y, z)))
        s_out.append(Vector((x / 0.130, 0.0, (z + 0.006) / 0.142)).normalized())
    add_loft(m, "Strap", s_pts, 6, lambda t: (0.0024, 0.021), outwards=s_out, sq=2.8)

    # Twin strap-adjuster slide buckles on the sides
    for sx in (-1.0, 1.0):
        m.box("Frame", (sx * 0.126, 0.018, -0.052), (0.007, 0.046, 0.020), rot=(0, -sx * 18, 0), bevel=0.0018, segments=1)

    return m.finish(folder)


# --------------------------------------------------------------------------- 6. BEANIE & POM VARIANT

def build_beanie(with_pom, folder):
    """
    Ribbed freeride knit beanie with thick folded cuff & woven cuff patch (GearBeanie / GearBeaniePom).
    Origin: (0, 0, 0) = Head Space (same as GearHelmet), +z forward, +y up.
    """
    tag = "GearBeaniePom" if with_pom else "GearBeanie"
    m = Model(tag)

    n_lon = 44  # 22 distinct vertical knit ribs around circumference
    n_ribs = 22

    def cuff_base_y(fx, fz):
        # Sits neatly on forehead (+z), dips warmly over upper ears and nape (-z)
        if fz > 0.0:
            return lerp(-0.016, 0.028, smoothstep(0.0, 1.0, fz))
        return lerp(-0.016, -0.036, -fz)

    def crown_pt(a, frac, rad_scale=1.0, rib_amp=0.0024):
        """frac = 0 at cuff base -> 1 near top gathered crown apex."""
        fx, fz = math.cos(a), math.sin(a)
        y0 = cuff_base_y(fx, fz)
        # Subtle relaxed freeride slouch leaning back (-z) toward top
        y_top = 0.162
        slouch_z = -0.028 * (frac ** 1.6)
        lat = lerp(0.0, math.pi * 0.48, frac)
        r_lat = math.cos(lat)
        # Slightly bulbous knit dome profile
        swell = 1.0 + 0.06 * math.sin(frac * math.pi)
        rx = 0.099 * r_lat * swell * rad_scale
        rz = 0.111 * r_lat * swell * rad_scale
        # True 3D vertical knit ribbing tapering cleanly at gathered crown
        rib = rib_amp * math.cos(n_ribs * a) * smoothstep(1.0, 0.72, frac)
        x = fx * (rx + rib)
        z = -0.006 + slouch_z + fz * (rz + rib)
        y = lerp(y0, y_top, math.sin(lat))
        return Vector((x, y, z))

    # --- 1. Thick double-walled ribbed knit crown (dome_grid) ---
    rings = []
    # Inner crown lining (top -> bottom)
    for r in range(5):
        frac = lerp(0.88, 0.06, r / 4.0)
        rings.append([crown_pt(i * 2.0 * math.pi / n_lon, frac, rad_scale=0.92, rib_amp=0.0) for i in range(n_lon)])
    # Rolled inner rim transition
    rings.append([crown_pt(i * 2.0 * math.pi / n_lon, 0.01, rad_scale=0.96, rib_amp=0.001) for i in range(n_lon)])
    # Outer ribbed knit crown (bottom -> top)
    for r in range(11):
        frac = lerp(0.0, 0.94, r / 10.0)
        rings.append([crown_pt(i * 2.0 * math.pi / n_lon, frac, rad_scale=1.0, rib_amp=0.0024) for i in range(n_lon)])

    add_dome_grid(
        m, "Fabric", rings,
        Vector((0.0, 0.148, -0.032)),
        Vector((0.0, 0.164, -0.034)),
    )

    # --- 2. Thick folded ribbed cuff standing proud outside the crown (torus_grid) ---
    # Profile around the folded cuff: (frac_along_crown, radial_offset, y_offset)
    cuff_prof = [
        (0.00, 0.0015, -0.006),
        (0.02, 0.0078, -0.005),
        (0.10, 0.0096, 0.000),
        (0.22, 0.0094, 0.000),
        (0.34, 0.0088, 0.000),
        (0.41, 0.0068, 0.003),
        (0.42, 0.0012, 0.002),
        (0.24, -0.0005, 0.000),
        (0.06, -0.0005, -0.002),
    ]
    cuff_rings = []
    for cf, ro, yo in cuff_prof:
        ring = []
        for i in range(n_lon):
            a = i * 2.0 * math.pi / n_lon
            fx, fz = math.cos(a), math.sin(a)
            base = crown_pt(a, cf, rad_scale=1.0, rib_amp=0.0025 if ro > 0.003 else 0.0006)
            ring.append(base + Vector((fx * ro, yo, fz * ro)))
        cuff_rings.append(ring)
    add_torus_grid(m, "Fabric", cuff_rings)

    # --- 3. Woven brand label patch sewn onto front-left of folded cuff ---
    p_nx, p_ny = 6, 3
    po = []
    pi = []
    for j in range(p_ny + 1):
        cf = lerp(0.11, 0.30, j / p_ny)
        o_row = []
        i_row = []
        for i in range(p_nx + 1):
            a = math.radians(lerp(56.0, 80.0, i / p_nx))  # front-left (+z is 90 deg)
            fx, fz = math.cos(a), math.sin(a)
            base = crown_pt(a, cf, rad_scale=1.0, rib_amp=0.0)
            o_row.append(base + Vector((fx * 0.0132, 0.0, fz * 0.0132)))
            i_row.append(base + Vector((fx * 0.0085, 0.0, fz * 0.0085)))
        po.append(o_row)
        pi.append(i_row)
    add_thick_grid(m, "Accent", po, pi)

    # --- 4. Fluffy sculpted yarn pom-pom (only on GearBeaniePom) ---
    if with_pom:
        pc = Vector((0.0, 0.194, -0.042))
        p_u, p_v = 22, 11
        pom_rings = []
        for j in range(1, p_v):
            lat = lerp(-math.pi * 0.46, math.pi * 0.46, (j - 1) / (p_v - 2))
            cl, sl = math.cos(lat), math.sin(lat)
            ring = []
            for i in range(p_u):
                lon = i * 2.0 * math.pi / p_u
                # Multi-frequency organic yarn tuft displacement
                tuft = (
                    1.0
                    + 0.13 * math.sin(7.0 * lon) * math.cos(5.0 * lat)
                    + 0.09 * math.cos(11.0 * lon + 4.0 * lat)
                    + 0.06 * math.sin(5.0 * lon - 9.0 * lat)
                )
                r = 0.039 * tuft
                ring.append(pc + Vector((math.cos(lon) * cl * r, sl * r * 0.95, math.sin(lon) * cl * r)))
            pom_rings.append(ring)
        add_dome_grid(m, "Pom", pom_rings, pc + Vector((0.0, -0.034, 0.0)), pc + Vector((0.0, 0.041, 0.0)))

    return m.finish(folder)


# --------------------------------------------------------------------------- 7. NECK GAITER

def build_neck_gaiter(folder):
    """
    Bunched fleece/merino freeride neck gaiter pulled over chin/mouth, with top binding & rear toggle.
    Origin: (0, 0, 0) = mid-neck centre (attaches to neck at (0,0,0), or to head at (0, -0.12, 0)).
    +z forward, +y up. Height spans y = -0.075 (in collar) to y = +0.088 (over mouth/chin).
    """
    m = Model("GearNeckGaiter")

    n_lon = 30
    n_out = 20
    n_in = 6

    def gaiter_pt(a, v, thick_off=0.0):
        """v in [0..1] from collarbone hem (0) to upper face rim (1)."""
        fx, fz = math.cos(a), math.sin(a)
        # Higher in front (+z) over chin/nose, slightly lower at nape (-z)
        y_top = 0.074 + 0.015 * fz
        y_bot = -0.075 + 0.008 * fz
        y = lerp(y_bot, y_top, v)
        # Flared slightly wider at collarbone base, snug at neck, contoured forward for chin/nose
        rx_base = lerp(0.092, 0.074, smoothstep(0.0, 0.72, v)) + 0.004 * smoothstep(0.75, 1.0, v)
        rz_base = lerp(0.086, 0.078, smoothstep(0.0, 0.65, v)) + 0.008 * smoothstep(0.60, 1.0, v)
        # Natural asymmetric accordion fabric folds concentrated around mid-neck
        fold_env = math.sin(v * math.pi) * (1.0 - 0.35 * smoothstep(0.75, 1.0, v))
        fold = (
            0.0052 * math.sin(v * 3.4 * 2.0 * math.pi + 0.55 * fz + 0.35 * fx)
            + 0.0022 * math.cos(v * 6.0 * 2.0 * math.pi - 0.8 * fx)
        ) * fold_env
        if thick_off < 0.0:
            fold *= 0.25
        # Chin/nose forward relief on front upper half
        chin_fwd = 0.012 * max(0.0, fz) ** 1.4 * smoothstep(0.45, 0.95, v)
        rx = rx_base + fold + thick_off
        rz = rz_base + fold + thick_off
        return Vector((fx * rx, y, fz * rz + chin_fwd))

    rings = []
    # Outer wall bottom -> top
    for k in range(n_out):
        v = k / (n_out - 1)
        rings.append([gaiter_pt(i * 2.0 * math.pi / n_lon, v, 0.0) for i in range(n_lon)])
    # Rolled top edge
    rings.append([gaiter_pt(i * 2.0 * math.pi / n_lon, 1.0, -0.0022) + Vector((0, 0.002, 0)) for i in range(n_lon)])
    # Inner wall top -> bottom
    for k in range(n_in):
        v = 1.0 - k / (n_in - 1)
        rings.append([gaiter_pt(i * 2.0 * math.pi / n_lon, v, -0.0048) for i in range(n_lon)])
    # Rolled bottom edge
    rings.append([gaiter_pt(i * 2.0 * math.pi / n_lon, 0.0, -0.0022) + Vector((0, -0.002, 0)) for i in range(n_lon)])
    add_torus_grid(m, "Fabric", rings)

    # Top elastic edge binding (Accent)
    top_pts = [gaiter_pt(i * 2.0 * math.pi / 24, 0.99, 0.0006) for i in range(24)]
    top_out = [Vector((math.cos(i * 2.0 * math.pi / 24), 0.2, math.sin(i * 2.0 * math.pi / 24))).normalized() for i in range(24)]
    add_loft(m, "Accent", top_pts, 6, lambda t: (0.0028, 0.0042), outwards=top_out, sq=1.6, closed_loop=True)

    # Subtle contoured breathable mouth/nose seam panel on front
    mouth_pts = []
    mouth_out = []
    for k in range(11):
        a = math.radians(lerp(42.0, 138.0, k / 10.0))
        v = 0.72 + 0.14 * math.sin(k / 10.0 * math.pi)
        mouth_pts.append(gaiter_pt(a, v, 0.0018))
        mouth_out.append(Vector((math.cos(a), 0.0, math.sin(a))).normalized())
    add_loft(m, "Accent", mouth_pts, 6, lambda t: (0.0018, 0.0026), outwards=mouth_out, sq=1.6)

    # Rear cinch cord loop + cylindrical barrel cordlock toggle at nape
    nape_p = gaiter_pt(math.radians(-90.0), 0.90, 0.003)
    add_loft(
        m, "Dark",
        catmull_rom([
            nape_p + Vector((-0.006, 0.0, 0.0)),
            nape_p + Vector((0.0, -0.012, -0.018)),
            nape_p + Vector((0.006, 0.0, 0.0)),
        ], 7),
        6, lambda t: (0.0018, 0.0018), outward=(1, 0, 0),
    )
    add_lathe_closed(
        m, "Dark",
        [(0.0, -0.009), (0.0065, -0.009), (0.0065, 0.009), (0.0, 0.009)],
        at=nape_p + Vector((0.0, -0.006, -0.011)), rot=(0, 0, 90), sides=10,
    )

    return m.finish(folder)


# --------------------------------------------------------------------------- 8. CHUNKY FREERIDE GLOVES (L & R)

def build_glove(side, folder):
    """
    Chunky insulated freeride ski glove in a half-closed C-grip wrapping a 29 mm ski pole grip.
    GearGloveL (side=-1, thumb on -x) and GearGloveR (side=+1, thumb on +x).
    Origin: (0, 0, 0) = wrist joint; +y = gauntlet up forearm; -y = hand/fingers; +z = palm curl side.
    Enclosed pole grip channel centre: (0, -0.072, +0.036), bore diameter ~0.029 m, pole axis along X.
    """
    tag = "GearGloveL" if side < 0 else "GearGloveR"
    m = Model(tag)
    tx = float(side)  # thumb & index side (-1 for left hand, +1 for right hand)

    # --- 1. Flared snow-lock gauntlet cuff (closed thick torus-grid, y = +0.002 to +0.102) ---
    cuff_st = [
        (0.004, 0.045, 0.036),
        (0.035, 0.050, 0.042),
        (0.068, 0.056, 0.048),
        (0.098, 0.060, 0.053),
    ]
    c_sides = 18

    def c_ring(y, rx, rz, off=0.0):
        return [
            Vector((superellipse(i * 2.0 * math.pi / c_sides, rx + off, rz + off, sq=1.25)[0],
                    y,
                    superellipse(i * 2.0 * math.pi / c_sides, rx + off, rz + off, sq=1.25)[1]))
            for i in range(c_sides)
        ]

    g_rings = [c_ring(y, rx, rz, 0.0) for y, rx, rz in cuff_st]
    g_rings.append(c_ring(0.103, 0.057, 0.050, 0.0))
    for y, rx, rz in reversed(cuff_st):
        g_rings.append(c_ring(y, rx, rz, -0.006))
    g_rings.append(c_ring(0.000, 0.042, 0.033, 0.0))
    add_torus_grid(m, "Dark", g_rings)

    # Elastic wrist cinch strap + back-of-wrist Velcro tab + palmar pull-on loop
    w_pts = [Vector((math.cos(i * 2.0 * math.pi / 16) * 0.0485, 0.015, math.sin(i * 2.0 * math.pi / 16) * 0.0405)) for i in range(16)]
    w_out = [Vector((math.cos(i * 2.0 * math.pi / 16), 0.0, math.sin(i * 2.0 * math.pi / 16))).normalized() for i in range(16)]
    add_loft(m, "Accent", w_pts, 6, lambda t: (0.0032, 0.010), outwards=w_out, sq=2.6, closed_loop=True)
    m.box("Dark", (0.0, 0.015, -0.043), (0.032, 0.018, 0.007), bevel=0.002, segments=1)
    add_loft(
        m, "Accent",
        catmull_rom([(-0.011, 0.095, 0.052), (0.0, 0.116, 0.056), (0.011, 0.095, 0.052)], 6),
        6, lambda t: (0.005, 0.0022), outward=(0, 0, 1), sq=2.0,
    )

    # --- 2. Chunky insulated palm & back-of-hand shell (y = +0.012 to -0.074) ---
    palm_path = catmull_rom([
        (0.0, 0.014, 0.000),
        (tx * 0.002, -0.016, 0.002),
        (tx * 0.003, -0.046, 0.004),
        (tx * 0.002, -0.072, 0.006),
    ], 8)
    add_loft(
        m, "Shell", palm_path, 18,
        lambda t: (lerp(0.043, 0.050, smoothstep(0.0, 0.85, t)) * lerp(0.92, 1.0, ends_profile(t, 0.15)),
                   lerp(0.032, 0.024, t) * lerp(0.85, 1.0, ends_profile(t, 0.15))),
        outward=(1, 0, 0), sq=1.55, round_caps=True,
    )
    # Padded knuckle bumper armor across back of MCP joints (-z)
    knuck_pts = catmull_rom([
        (-0.042, -0.066, -0.016),
        (-0.016, -0.068, -0.023),
        (0.016, -0.068, -0.023),
        (0.042, -0.066, -0.016),
    ], 7)
    add_loft(m, "Accent", knuck_pts, 8, lambda t: (0.007, 0.011 * ends_profile(t, 0.22)), outward=(0, 0, -1), sq=1.6, round_caps=True)

    # Reinforced goat-leather palm grip patch (+z face)
    patch_pts = catmull_rom([
        (tx * 0.004, -0.014, 0.021),
        (tx * 0.004, -0.042, 0.021),
        (tx * 0.002, -0.068, 0.020),
    ], 5)
    add_loft(
        m, "Dark", patch_pts, 10,
        lambda t: (lerp(0.036, 0.042, t), 0.0075),
        outward=(1, 0, 0), sq=1.8, round_caps=True,
    )

    # --- 3. Four chunky articulated half-closed fingers wrapping a 29 mm pole grip ---
    # Pole grip centre sits at (0, -0.072, +0.036), radius ~0.0145 m.
    # Each finger curls smoothly ~130 deg from MCP knuckle into +z around the grip channel.
    finger_specs = [
        # (x_offset, radius_base, length_scale, z_knuckle)
        (tx * 0.033, 0.0122, 0.96, 0.000),   # index
        (tx * 0.011, 0.0128, 1.04, -0.002),  # middle
        (-tx * 0.011, 0.0122, 0.98, -0.001), # ring
        (-tx * 0.032, 0.0108, 0.84, 0.002),  # pinky
    ]
    for fx, fr, fl, fz0 in finger_specs:
        # C-curve wrapping cleanly outside r=0.016 from grip centre (0, -0.072, +0.036)
        r_arc = 0.0285 * lerp(0.88, 1.04, (fl - 0.84) / 0.20)
        f_pts = catmull_rom([
            (fx, -0.064, fz0),
            (fx, -0.090, 0.008 + fz0),
            (fx, -0.072 - r_arc * 1.05, 0.034),
            (fx, -0.072 - r_arc * 0.65, 0.036 + r_arc * 0.92),
            (fx, -0.072 + r_arc * 0.06, 0.036 + r_arc * 0.82),
        ], 8)
        add_loft(
            m, "Shell", f_pts, 10,
            lambda t, r0=fr: (r0 * lerp(1.04, 0.84, t), r0 * lerp(0.96, 0.80, t)),
            outward=(1, 0, 0), sq=1.25, round_caps=True,
        )
        # Reinforced leather inner fingertip/grip pad on the pole-facing side of each finger
        pad_f = [p + Vector((0.0, 0.004, -0.004)) for p in f_pts[3:]]
        add_loft(
            m, "Dark", pad_f, 6,
            lambda t, r0=fr: (r0 * 0.86, r0 * 0.56),
            outward=(1, 0, 0), sq=1.3, round_caps=True,
        )

    # --- 4. Opposed chunky articulated thumb curving over the index/pole grip ---
    thumb_pts = catmull_rom([
        (tx * 0.034, -0.018, 0.010),
        (tx * 0.052, -0.038, 0.028),
        (tx * 0.048, -0.054, 0.050),
        (tx * 0.026, -0.056, 0.059),
    ], 8)
    add_loft(
        m, "Shell", thumb_pts, 10,
        lambda t: (lerp(0.0155, 0.0122, t), lerp(0.0145, 0.0115, t)),
        outward=(0, 1, 0), sq=1.2, round_caps=True,
    )
    # Leather thumb-crotch reinforcement pad
    t_pad = [p + Vector((-tx * 0.004, -0.003, -0.004)) for p in thumb_pts[1:]]
    add_loft(m, "Dark", t_pad, 6, lambda t: (0.011, 0.008), outward=(0, 1, 0), sq=1.3, round_caps=True)

    return m.finish(folder)


# --------------------------------------------------------------------------- 9. FREERIDE BACKPACK

def build_backpack(folder):
    """
    25 L freeride backcountry backpack with ergonomic S-curved shoulder straps, chest/sternum strap,
    padded hip belt with buckle, and an avalanche shovel T-handle protruding from the top avy sleeve.
    Origin: (0, 0, 0) = pack centre (matches CharacterBuilder backpack); +z = forward toward rider's back,
    -z = outer rear face of pack, +y = up.
    """
    m = Model("GearBackpack")

    # --- 1. Sculpted freeride main pack shell (compact teardrop profile, y = -0.22 to +0.225) ---
    body_path = catmull_rom([
        (0.0, -0.220, -0.025),
        (0.0, -0.090, -0.032),
        (0.0, 0.075, -0.026),
        (0.0, 0.222, -0.012),
    ], 11)
    add_loft(
        m, "Fabric", body_path, 28,
        lambda t: (lerp(0.140, 0.112, t * t) * lerp(0.76, 1.0, ends_profile(t, 0.16)),
                   lerp(0.072, 0.052, t) * lerp(0.78, 1.0, ends_profile(t, 0.16))),
        outward=(1, 0, 0), sq=2.7, round_caps=True,
    )

    # Reinforced Hypalon dark base pan wrapping lower shell
    base_path = catmull_rom([(0.0, -0.228, -0.026), (0.0, -0.150, -0.031)], 5)
    add_loft(
        m, "Dark", base_path, 28,
        lambda t: (lerp(0.118, 0.143, math.sqrt(max(t, 0.05))), lerp(0.060, 0.075, math.sqrt(max(t, 0.05)))),
        outward=(1, 0, 0), sq=2.7, round_caps=True,
    )

    # Molded EVA ergonomic back panel (+z face contacting rider's jacket) with spine air channel
    for sx in (-1.0, 1.0):
        pad_p = catmull_rom([
            (sx * 0.062, -0.175, 0.044),
            (sx * 0.064, -0.015, 0.046),
            (sx * 0.056, 0.148, 0.042),
        ], 6)
        add_loft(m, "Dark", pad_p, 8, lambda t: (0.046 * ends_profile(t, 0.2), 0.013), outward=(1, 0, 0), sq=1.8, round_caps=True)

    # --- 2. Outer avalanche-tool pocket, top goggle pocket, zippers, carry straps & grab handle ---
    avy_path = catmull_rom([
        (0.0, -0.178, -0.096),
        (0.0, -0.055, -0.110),
        (0.0, 0.075, -0.098),
    ], 7)
    add_loft(
        m, "Fabric", avy_path, 24,
        lambda t: (lerp(0.102, 0.088, t) * ends_profile(t, 0.18), 0.024 * ends_profile(t, 0.22)),
        outward=(1, 0, 0), sq=2.7, round_caps=True,
    )
    # High-vis freeride accent bar & U-zip track on avy pocket
    zip_pts = catmull_rom([
        (-0.085, -0.070, -0.118),
        (-0.076, 0.038, -0.120),
        (0.000, 0.074, -0.118),
        (0.076, 0.038, -0.120),
        (0.085, -0.070, -0.118),
    ], 12)
    add_loft(m, "Dark", zip_pts, 6, lambda t: (0.004, 0.004), outward=(0, 0, -1), sq=2.0)
    m.box("Accent", (0.0, 0.028, -0.124), (0.118, 0.020, 0.006), bevel=0.002, segments=1)
    m.box("Metal", (0.086, -0.080, -0.120), (0.008, 0.024, 0.005), bevel=0.001, segments=1)
    # Top goggle pocket zip & pull
    gz_pts = catmull_rom([
        (-0.072, 0.168, -0.068),
        (0.000, 0.186, -0.074),
        (0.072, 0.168, -0.068),
    ], 7)
    add_loft(m, "Dark", gz_pts, 6, lambda t: (0.0038, 0.0038), outward=(0, 0, -1), sq=2.0)
    m.box("Metal", (-0.074, 0.160, -0.070), (0.008, 0.020, 0.005), bevel=0.001, segments=1)

    # Diagonal ski-carry strap across outer face + side compression straps + top grab handle
    diag_pts = catmull_rom([
        (-0.116, -0.135, -0.062),
        (-0.042, -0.048, -0.128),
        (0.046, 0.068, -0.122),
        (0.104, 0.160, -0.056),
    ], 10)
    add_loft(m, "Dark", diag_pts, 6, lambda t: (0.003, 0.011), outward=(0, 0, -1), sq=2.6)
    m.box("Dark", (-0.042, -0.048, -0.131), (0.028, 0.022, 0.009), rot=(0, 0, 50), bevel=0.002, segments=1)
    for sx in (-1.0, 1.0):
        for sy in (-0.070, 0.072):
            c_pts = catmull_rom([
                (sx * 0.100, sy, -0.095),
                (sx * 0.138, sy, -0.028),
                (sx * 0.115, sy, 0.036),
            ], 4)
            add_loft(m, "Dark", c_pts, 6, lambda t: (0.0025, 0.0085), outward=(sx, 0, 0), sq=2.6)
    # Top haul / grab handle
    add_loft(
        m, "Dark",
        catmull_rom([(-0.044, 0.212, 0.018), (0.0, 0.260, 0.020), (0.044, 0.212, 0.018)], 8),
        6, lambda t: (0.0045, 0.010), outward=(0, 0, 1), sq=2.2,
    )

    # --- 3. Anatomical S-curved shoulder straps, sternum/chest strap & padded hip belt ---
    # Straps and belt are drawn at a looser fit first and pulled in here so they hug the torso
    # (a large loop away from the chest read badly): x narrowed, depth from the back panel shortened.
    def snug(p):
        return Vector((p[0] * 0.84, p[1], 0.046 + (p[2] - 0.046) * 0.78))

    # Torso extends forward from pack back panel (z=+0.048) to chest front (z~0.28)
    for sx in (-1.0, 1.0):
        sh_pts = catmull_rom([
            (sx * 0.078, 0.184, 0.046),
            (sx * 0.132, 0.236, 0.118),
            (sx * 0.152, 0.214, 0.218),
            (sx * 0.134, 0.110, 0.296),
            (sx * 0.132, -0.010, 0.290),
            (sx * 0.156, -0.118, 0.205),
            (sx * 0.144, -0.172, 0.046),
        ], 16)
        sh_pts = [snug(q) for q in sh_pts]
        sh_out = []
        for p in sh_pts:
            # Point outward away from torso centre (0, 0.02, 0.175)
            d = Vector((p.x, (p.y - 0.02) * 0.5, p.z - 0.150))
            sh_out.append(d.normalized() if d.length > 1e-4 else Vector((sx, 0, 1)).normalized())
        add_loft(
            m, "Dark", sh_pts, 6,
            lambda t: (0.0065 if t < 0.72 else 0.0032, lerp(0.028, 0.014, smoothstep(0.65, 0.85, t))),
            outwards=sh_out, sq=2.4,
        )
    # Freeride airbag/radio accent badge on left shoulder strap (visible from front POV like pcrop_02)
    m.box("Accent", tuple(snug((-0.138, 0.138, 0.292))), (0.024, 0.056, 0.010), rot=(-18, -14, 0), bevel=0.0025, segments=1)

    # Chest / sternum strap across front of shoulder straps + quick-release whistle buckle
    chest_pts = catmull_rom([
        (-0.134, 0.088, 0.299),
        (-0.065, 0.088, 0.312),
        (0.000, 0.088, 0.316),
        (0.065, 0.088, 0.312),
        (0.134, 0.088, 0.299),
    ], 10)
    chest_pts = [snug(q) for q in chest_pts]
    add_loft(m, "Dark", chest_pts, 6, lambda t: (0.0028, 0.0095), outward=(0, 0, 1), sq=2.6)
    m.box("Dark", tuple(snug((0.0, 0.088, 0.318))), (0.036, 0.022, 0.010), bevel=0.002, segments=1)
    m.box("Accent", tuple(snug((0.022, 0.088, 0.320))), (0.014, 0.014, 0.009), bevel=0.002, segments=1)  # safety whistle tab

    # Padded freeride hip belt wings wrapping around waist + front aluminium quick-release buckle
    hip_pts = catmull_rom([
        (-0.130, -0.178, 0.044),
        (-0.186, -0.182, 0.145),
        (-0.162, -0.185, 0.254),
        (-0.082, -0.186, 0.298),
        (0.000, -0.186, 0.308),
        (0.082, -0.186, 0.298),
        (0.162, -0.185, 0.254),
        (0.186, -0.182, 0.145),
        (0.130, -0.178, 0.044),
    ], 20)
    hip_pts = [snug(q) for q in hip_pts]
    hip_out = [Vector((p.x, 0.0, p.z - 0.165)).normalized() for p in hip_pts]
    add_loft(
        m, "Dark", hip_pts, 6,
        lambda t: (lerp(0.0075, 0.0035, smoothstep(0.22, 0.36, abs(t - 0.5) * -1.0 + 0.5)),
                   lerp(0.034, 0.019, 1.0 - smoothstep(0.18, 0.40, abs(t - 0.5)))),
        outwards=hip_out, sq=2.4,
    )
    m.box("Metal", tuple(snug((0.0, -0.186, 0.312))), (0.056, 0.042, 0.012), bevel=0.003, segments=1)
    m.box("Accent", tuple(snug((0.0, -0.186, 0.317))), (0.022, 0.018, 0.006), bevel=0.0015, segments=1)

    # --- 4. Avalanche shovel handle protruding from top-right avy sleeve ---
    sh_base = Vector((0.054, 0.148, -0.068))
    sh_top = Vector((0.090, 0.308, -0.092))
    sh_dir = (sh_top - sh_base).normalized()
    # Oval/fluted telescopic aluminium shaft + spring lock pin + collar
    m.cyl("Metal", sh_base, sh_top, 0.0115, sides=12, radius_b=0.0110)
    m.cyl("Dark", sh_base + sh_dir * 0.042, sh_base + sh_dir * 0.060, 0.0135, sides=12)
    # Ergonomic safety-orange/red T-grip shovel handle perpendicular to shaft
    t_axis = Vector((0.94, -0.18, 0.28)).normalized()
    t_axis = (t_axis - sh_dir * t_axis.dot(sh_dir)).normalized()
    # Neck collar joining shaft into T-bar
    m.cyl("Accent", sh_top - sh_dir * 0.018, sh_top + sh_dir * 0.012, 0.015, sides=12, radius_b=0.014)
    # Sculpted curved T-handle bar (112 mm wide)
    t_pts = catmull_rom([
        sh_top - t_axis * 0.056 - sh_dir * 0.005,
        sh_top - t_axis * 0.026 + sh_dir * 0.003,
        sh_top + sh_dir * 0.006,
        sh_top + t_axis * 0.026 + sh_dir * 0.003,
        sh_top + t_axis * 0.056 - sh_dir * 0.005,
    ], 9)
    add_loft(
        m, "Accent", t_pts, 10,
        lambda t: (0.0125 * lerp(0.92, 1.0, ends_profile(t, 0.15)), 0.0145),
        outward=sh_dir, sq=1.35, round_caps=True,
    )
    # Rubber grip end caps on T-handle
    for s_end in (-1.0, 1.0):
        ep = sh_top + t_axis * (s_end * 0.054) - sh_dir * 0.005
        m.sphere("Dark", ep, 0.0135, segments=8, scale=(1.0, 1.0, 1.0))

    return m.finish(folder)


# --------------------------------------------------------------------------- Eevee preview showcase

PREVIEW_MATS = {
    # suffix -> (base_rgb, roughness, metallic)
    "Shell":  ((0.10, 0.11, 0.13), 0.34, 0.05),   # matte-satin freeride graphite shell
    "Dark":   ((0.05, 0.055, 0.065), 0.62, 0.0),  # rubber / Cordura / fleece / liner
    "Accent": ((0.88, 0.24, 0.05), 0.42, 0.0),    # high-vis alpine orange-red trim & shovel T-grip
    "Metal":  ((0.76, 0.79, 0.83), 0.22, 0.90),   # anodized aluminium / steel buckles, brakes, shaft
    "Shaft":  ((0.18, 0.20, 0.24), 0.28, 0.65),   # dark gunmetal carbon-alloy pole shaft
    "Frame":  ((0.07, 0.075, 0.085), 0.50, 0.0),  # TPU goggle frame & face foam
    "Strap":  ((0.14, 0.16, 0.22), 0.72, 0.0),    # woven elastic goggle strap
    "Lens":   ((0.06, 0.42, 0.92), 0.05, 0.92),   # mirrored blue freeride spherical lens
    "Fabric": ((0.16, 0.26, 0.20), 0.88, 0.0),    # olive-khaki freeride knit / cordura / fleece
    "Pom":    ((0.90, 0.88, 0.83), 0.95, 0.0),    # cream wool yarn pom-pom
}

# Per-model material colour overrides so each piece reads distinctly in the group showcase
MODEL_OVERRIDES = {
    "GearBootLShell":      ((0.86, 0.87, 0.88), 0.30, 0.05),  # crisp freeride chalk-white boot shell
    "GearBootRShell":      ((0.86, 0.87, 0.88), 0.30, 0.05),
    "GearBeanieFabric":    ((0.68, 0.14, 0.10), 0.90, 0.0),   # rust-red knit beanie
    "GearBeaniePomFabric": ((0.12, 0.22, 0.36), 0.90, 0.0),   # alpine navy pom beanie
    "GearNeckGaiterFabric":((0.08, 0.09, 0.11), 0.90, 0.0),   # charcoal fleece gaiter
    "GearGloveLShell":     ((0.12, 0.12, 0.13), 0.55, 0.0),   # black insulated freeride leather/shell glove
    "GearGloveRShell":     ((0.12, 0.12, 0.13), 0.55, 0.0),
    "GearBackpackFabric":  ((0.24, 0.27, 0.20), 0.75, 0.0),   # olive-khaki backcountry pack
}


def make_material(name, rgb, rough, metal):
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    if bsdf:
        bsdf.inputs["Base Color"].default_value = (rgb[0], rgb[1], rgb[2], 1.0)
        bsdf.inputs["Roughness"].default_value = rough
        bsdf.inputs["Metallic"].default_value = metal
    return mat


def place_group(objs, unity_pos, blender_rot_deg=(0.0, 0.0, 0.0)):
    loc = to_blender(unity_pos)
    rot = Euler(tuple(math.radians(a) for a in blender_rot_deg), 'XYZ')
    for obj in objs:
        obj.location = loc
        obj.rotation_euler = rot


def render_preview_eevee(groups, shot_path):
    """Arrange all gear models on a clean 2-tier alpine studio plinth and render with Eevee."""
    mat_cache = {}
    for objs in groups.values():
        for obj in objs:
            if obj.name in MODEL_OVERRIDES:
                key = obj.name
                spec = MODEL_OVERRIDES[key]
            else:
                key = next((k for k in PREVIEW_MATS if obj.name.endswith(k)), "Dark")
                spec = PREVIEW_MATS[key]
            if key not in mat_cache:
                mat_cache[key] = make_material("Prev_" + key, *spec)
            obj.data.materials.clear()
            obj.data.materials.append(mat_cache[key])

    # Two-tier studio display layout (Unity x right, y up, z forward; camera looks from +z toward -z)
    # Note: Unity yaw +deg around +Y = Blender rotation -deg around +Z.
    shelf_y = 0.42
    # Back row (upper shelf at y = 0.42, z = -0.34): Backpack, Helmet, Goggles, Beanie, Pom Beanie, Neck Gaiter
    place_group(groups["GearBackpack"],   (-0.84, shelf_y + 0.228, -0.34), (0.0, 0.0, -142.0))
    place_group(groups["GearHelmet"],     (-0.42, shelf_y + 0.120, -0.32), (0.0, 0.0, -24.0))
    place_group(groups["GearGoggles"],    (-0.08, shelf_y + 0.046, -0.26), (0.0, 0.0, -16.0))
    place_group(groups["GearBeanie"],     (0.24,  shelf_y + 0.036, -0.30), (0.0, 0.0, -18.0))
    place_group(groups["GearBeaniePom"],  (0.54,  shelf_y + 0.036, -0.30), (0.0, 0.0, 14.0))
    place_group(groups["GearNeckGaiter"], (0.84,  shelf_y + 0.078, -0.30), (0.0, 0.0, -12.0))

    # Front row (floor y = 0.0, z = +0.16): Boot L, Boot R, Ski Binding, Glove L, Glove R
    place_group(groups["GearBootL"],      (-0.74, 0.072, 0.14), (0.0, 0.0, -48.0))
    place_group(groups["GearBootR"],      (-0.42, 0.072, 0.18), (0.0, 0.0, 42.0))
    place_group(groups["GearBinding"],    (-0.02, 0.000, 0.18), (0.0, 0.0, -56.0))
    place_group(groups["GearGloveL"],     (0.40,  0.112, 0.20), (-22.0, 0.0, -28.0))
    place_group(groups["GearGloveR"],     (0.68,  0.112, 0.20), (-22.0, 0.0, 28.0))

    # Foreground: Full 1.20 m Ski Pole laid horizontally along X (grip on right +x, powder basket on left -x)
    place_group(groups["GearPole"],       (0.50,  0.052, 0.50), (0.0, -90.0, 4.0))

    # Studio floor + clean upper display riser plinth
    scene = bpy.context.scene
    floor_mat = make_material("StudioFloor", (0.83, 0.86, 0.90), 0.72, 0.0)
    riser_mat = make_material("StudioRiser", (0.76, 0.80, 0.86), 0.58, 0.0)

    def add_studio_box(name, u_center, u_size, mat):
        b = bmesh.new()
        bmesh.ops.create_cube(b, size=1.0)
        bmesh.ops.scale(b, vec=u_size, verts=b.verts)
        bmesh.ops.bevel(b, geom=b.edges[:], offset=min(0.012, min(u_size) * 0.25), segments=2, affect='EDGES', profile=0.5)
        for v in b.verts:
            v.co = to_blender((v.co.x + u_center[0], v.co.y + u_center[1], v.co.z + u_center[2]))
        bmesh.ops.recalc_face_normals(b, faces=b.faces)
        mesh = bpy.data.meshes.new(name)
        b.to_mesh(mesh)
        b.free()
        obj = bpy.data.objects.new(name, mesh)
        obj.data.materials.append(mat)
        scene.collection.objects.link(obj)
        return obj

    add_studio_box("Floor", (0.0, -0.05, 0.0), (12.0, 0.10, 12.0), floor_mat)
    add_studio_box("UpperPlinth", (0.0, shelf_y * 0.5, -0.40), (2.25, shelf_y, 0.56), riser_mat)

    # Lighting: bright alpine studio key sun + cool sky fill + subtle rear rim
    world = bpy.data.worlds.new("GearStudioWorld")
    world.use_nodes = True
    bg = world.node_tree.nodes.get("Background")
    if bg:
        bg.inputs[0].default_value = (0.72, 0.80, 0.92, 1.0)
        bg.inputs[1].default_value = 0.95
    scene.world = world

    def add_light(name, kind, u_pos, u_look, energy, color, size=1.5):
        ld = bpy.data.lights.new(name, kind)
        ld.energy = energy
        ld.color = color
        if kind == 'AREA' and hasattr(ld, "size"):
            ld.size = size
        lo = bpy.data.objects.new(name, ld)
        lo.location = to_blender(u_pos)
        direction = to_blender(u_look) - to_blender(u_pos)
        lo.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
        scene.collection.objects.link(lo)
        return lo

    add_light("KeySun",  'SUN',  (2.4, 3.2, 2.6),  (0.0, 0.35, 0.0), 3.2, (1.00, 0.96, 0.90))
    add_light("FillKey", 'AREA', (-2.6, 1.8, 2.2), (0.0, 0.35, 0.0), 95.0, (0.80, 0.88, 1.00), size=2.4)
    add_light("RimBack", 'AREA', (0.3, 2.2, -2.2), (0.0, 0.40, 0.0), 110.0, (0.95, 0.97, 1.00), size=2.6)

    # Camera framed cleanly around both tiers + foreground ski pole
    cam_data = bpy.data.cameras.new("GearCam")
    cam_data.lens = 38.0
    cam = bpy.data.objects.new("GearCam", cam_data)
    cam_at = (0.0, 0.84, 2.82)
    cam_look = (0.0, 0.42, 0.02)
    cam.location = to_blender(cam_at)
    cam.rotation_euler = (to_blender(cam_look) - to_blender(cam_at)).to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam

    # Version-safe Eevee selection (Blender 3.x / 4.0-4.1 / 4.2-4.5 / 5.0+)
    engines = [e.identifier for e in scene.render.bl_rna.properties["engine"].enum_items]
    if "BLENDER_EEVEE_NEXT" in engines:
        scene.render.engine = "BLENDER_EEVEE_NEXT"
    elif "BLENDER_EEVEE" in engines:
        scene.render.engine = "BLENDER_EEVEE"
    else:
        scene.render.engine = "CYCLES"
    if hasattr(scene, "eevee") and hasattr(scene.eevee, "taa_render_samples"):
        scene.eevee.taa_render_samples = 32
    scene.render.resolution_x = 1920
    scene.render.resolution_y = 1080
    scene.render.resolution_percentage = 100
    scene.render.image_settings.file_format = 'PNG'
    scene.render.filepath = os.path.abspath(shot_path)
    bpy.ops.render.render(write_still=True)
    print("rendered preview (%s): %s" % (scene.render.engine, scene.render.filepath))


# --------------------------------------------------------------------------- main

def main():
    folder, shot = parse_args()
    bpy.ops.wm.read_factory_settings(use_empty=True)

    builders = [
        ("GearBootL",      lambda: build_boot(-1, folder)),
        ("GearBootR",      lambda: build_boot(1, folder)),
        ("GearBinding",    lambda: build_binding(folder)),
        ("GearPole",       lambda: build_pole(folder)),
        ("GearHelmet",     lambda: build_helmet(folder)),
        ("GearGoggles",    lambda: build_goggles(folder)),
        ("GearBeanie",     lambda: build_beanie(False, folder)),
        ("GearBeaniePom",  lambda: build_beanie(True, folder)),
        ("GearNeckGaiter", lambda: build_neck_gaiter(folder)),
        ("GearGloveL",     lambda: build_glove(-1, folder)),
        ("GearGloveR",     lambda: build_glove(1, folder)),
        ("GearBackpack",   lambda: build_backpack(folder)),
    ]

    only = os.environ.get('GEAR')        # one model alone, e.g. GEAR=GearBackpack
    if only: builders = [x for x in builders if x[0] == only]

    groups = {}
    print("=== Gear Export Triangle Summary ===")
    for name, fn in builders:
        objs = fn()
        groups[name] = objs
        parts_str = ", ".join("%s=%d" % (o.name, count_tris([o])) for o in objs)
        print("%-16s total=%5d tris  [%s]" % (name, count_tris(objs), parts_str))

    if shot:
        render_preview_eevee(groups, shot)


if __name__ == "__main__":
    main()
