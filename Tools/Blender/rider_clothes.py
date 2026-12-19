"""
The riders' clothes: cut as loose patterns, dropped on the body and left to hang by Blender's cloth solver, so every fold
is one that cloth makes. Boxy, dropped shoulders, wide sleeves caught at the cuff, wide straight legs stacked on the boot.

    blender -b --factory-startup -P rider_clothes.py -- <work dir> <Male|Female> <Jacket|Hoodie|TallTee|Pants> <0 regular|1 baggy|2 oversized> [preview.png]

Reads body-<who>.json from the work dir, writes clothes-<who>-<piece>-<fit>.json there: in the skeleton's rest pose and the
game's body space (+x right, +y up, +z front), with weights by bone. The cloth hangs on a relaxed stance, and the stance is
then taken back out of it bone by bone, so the same stance in the game brings back exactly what the solver made.
"""
import bpy, bmesh, hashlib, sys, json, math, os, time
import numpy as np
from mathutils import Vector
from mathutils.bvhtree import BVHTree

args = sys.argv[sys.argv.index('--') + 1:]
WORK, WHO, PIECE, FIT = args[0], args[1], args[2], int(args[3])
PREVIEW = args[4] if len(args) > 4 else None
F = [0.0, 0.6, 1.0][FIT]
female = WHO == 'Female'
lerp = lambda a, b, t: a + (b - a) * t

NAMES = ["pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head", "clavicle_l", "upperarm_l", "lowerarm_l", "hand_l",
         "clavicle_r", "upperarm_r", "lowerarm_r", "hand_r", "thigh_l", "calf_l", "foot_l", "thigh_r", "calf_r", "foot_r"]
PARENT = [-1, 0, 1, 2, 3, 4, 3, 6, 7, 8, 3, 10, 11, 12, 0, 14, 15, 0, 17, 18]

game = json.load(open(os.path.join(WORK, 'body-%s.json' % WHO)))
REST = np.array([game['bones'][n]['p'] for n in NAMES])
part = max(game['parts'].values(), key=lambda p: len(p['v']))
body_v = np.array(part['v']); body_t = np.array(part['t']).reshape(-1, 3)
body_w = np.zeros((len(body_v), 20))
bone_of = [NAMES.index(n) for n in part['bn']]
for i, w in enumerate(part['w']):
    for k in range(0, 8, 2): body_w[i, bone_of[int(w[k])]] += w[k + 1]
body_w /= body_w.sum(1, keepdims=True)


def turn(axis, deg):
    a = np.array(axis, float); a /= np.linalg.norm(a); t = math.radians(deg); c, s = math.cos(t), math.sin(t); x, y, z = a
    return np.array([[c + x*x*(1-c), x*y*(1-c) - z*s, x*z*(1-c) + y*s], [y*x*(1-c) + z*s, c + y*y*(1-c), y*z*(1-c) - x*s], [z*x*(1-c) - y*s, z*y*(1-c) + x*s, c + z*z*(1-c)]])


def stance():
    """A relaxed stand: arms hanging a little away from the body and bent, feet apart, knees soft."""
    R = [np.eye(3)] * 20
    for side, s in (('l', 1), ('r', -1)):
        i = NAMES.index
        R[i('clavicle_' + side)] = turn((0, 0, 1), 4 * s)
        R[i('upperarm_' + side)] = turn((1, 0, 0), -10) @ turn((0, 0, 1), 54 * s)
        R[i('lowerarm_' + side)] = turn((0, 1, 0), 24 * s)
        R[i('thigh_' + side)] = turn((0, 0, 1), -4 * s) @ turn((1, 0, 0), -9)
        R[i('calf_' + side)] = turn((1, 0, 0), 16)
        R[i('foot_' + side)] = turn((1, 0, 0), -7) @ turn((0, 0, 1), 4 * s)
    M = np.zeros((20, 4, 4))
    for b in range(20):
        L = np.eye(4); L[:3, :3] = R[b]; L[:3, 3] = REST[b] - R[b] @ REST[b]
        M[b] = L if PARENT[b] < 0 else M[PARENT[b]] @ L
    return M


M = stance()
FOOT_AT = {16: M[16].copy(), 19: M[19].copy()}         # where each boot stands
for b_, size in ((9, 0.5), (13, 0.5), (16, 0.85), (19, 0.85)):          # SkinBody.handScale, footScale
    L = np.diag([size, size, size, 1.0]); L[:3, 3] = REST[b_] * (1 - size); M[b_] = M[b_] @ L
at = lambda b: (M[b] @ np.append(REST[b], 1))[:3]
def bend(v, w): return np.einsum('ij,ijk->ik', np.hstack([v, np.ones((len(v), 1))]), np.einsum('ib,bkl->ilk', w, M))[:, :3]
def unbend(v, w):
    A = np.einsum('ib,bkl->ikl', w, M)
    return np.linalg.solve(A, np.hstack([v, np.ones((len(v), 1))])[..., None])[:, :3, 0]


posed = bend(body_v, body_w)
J = {n: at(i) for i, n in enumerate(NAMES)}
toB = lambda v: np.asarray(v)[..., [0, 2, 1]]          # game (left-handed, y up) to Blender (z up)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene


def mesh_object(name, v, faces, collide=None):
    me = bpy.data.meshes.new(name); me.from_pydata([tuple(x) for x in toB(v)], [], [tuple(int(i) for i in reversed(f)) for f in faces]); me.update()
    o = bpy.data.objects.new(name, me); scene.collection.objects.link(o)
    for p in me.polygons: p.use_smooth = True
    if collide is not None:
        o.modifiers.new('c', 'COLLISION'); o.collision.thickness_outer = collide; o.collision.cloth_friction = 12; o.collision.damping = 0.6
    return o


def tube(rings, n=48, power=2.0, caps=True):
    """A closed skin through rings (centre, right vector, front vector)."""
    v, f = [], []
    for c, a, b in rings:
        for k in range(n):
            t = 2 * math.pi * k / n; cx, sx = math.cos(t), math.sin(t); p = 2 / power
            v.append(np.array(c) + np.array(a) * math.copysign(abs(cx) ** p, cx) + np.array(b) * math.copysign(abs(sx) ** p, sx))
    for r in range(len(rings) - 1):
        for k in range(n):
            a, b = r * n + k, r * n + (k + 1) % n
            f.append((a, b, b + n, a + n))
    if caps: f.append(tuple(reversed(range(n)))); f.append(tuple((len(rings) - 1) * n + k for k in range(n)))
    return np.array(v), f


def outward(o):
    bm = bmesh.new(); bm.from_mesh(o.data); bmesh.ops.recalc_face_normals(bm, faces=bm.faces); bm.to_mesh(o.data); bm.free()


def apply(o):
    bpy.context.view_layer.objects.active = o
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear(); o.data = me


def union(objects, voxel):
    base = objects[0]
    for o in objects: outward(o)
    for o in objects[1:]:
        m = base.modifiers.new('u', 'BOOLEAN'); m.operation = 'UNION'; m.solver = 'EXACT'; m.object = o
    apply(base)
    for o in objects[1:]: bpy.data.objects.remove(o)
    m = base.modifiers.new('r', 'REMESH'); m.mode = 'VOXEL'; m.voxel_size = voxel; apply(base)
    m = base.modifiers.new('s', 'SMOOTH'); m.factor = 0.5; m.iterations = 6; apply(base)
    return base


def points(o): a = np.zeros(len(o.data.vertices) * 3); o.data.vertices.foreach_get('co', a); return toB(a.reshape(-1, 3))


def cut(o, planes):
    """Opens the closed pattern with clean edges. Each plane: a point, the way out, and which vertices it may touch."""
    bm = bmesh.new(); bm.from_mesh(o.data)
    for point, way, where in planes:
        mine = [f for f in bm.faces if where(toB(np.array(f.calc_center_median()))[None])[0]]
        geom = set(mine)
        for f in mine: geom.update(f.edges); geom.update(f.verts)
        bmesh.ops.bisect_plane(bm, geom=list(geom), dist=1e-4, plane_co=Vector(toB(np.array(point, float))), plane_no=Vector(toB(np.array(way, float))), clear_outer=False)
        w = Vector(toB(np.array(way, float))); c = Vector(toB(np.array(point, float)))
        bmesh.ops.delete(bm, geom=[f for f in bm.faces if (f.calc_center_median() - c).dot(w) > 0 and where(toB(np.array(f.calc_center_median()))[None])[0]], context='FACES')
    # Slivers left by the cut would tear the solver.
    edge = [v for v in bm.verts if v.is_boundary]
    bmesh.ops.remove_doubles(bm, verts=edge, dist=VOXEL * 0.45)
    bmesh.ops.triangulate(bm, faces=[f for f in bm.faces if len(f.verts) > 4])
    bm.to_mesh(o.data); bm.free()


def rims(o):
    """Vertices on open edges, as loops."""
    bm = bmesh.new(); bm.from_mesh(o.data); left = {e for e in bm.edges if e.is_boundary}; loops = []
    while left:
        e = left.pop(); loop = {e.verts[0].index, e.verts[1].index}; stack = list(e.verts)
        while stack:
            q = stack.pop()
            for x in q.link_edges:
                if x in left: left.discard(x); w = x.other_vert(q); loop.add(w.index); stack.append(w)
        loops.append(sorted(loop))
    bm.free(); return loops


def group(o, name, weights):
    g = o.vertex_groups.new(name=name)
    for i, w in enumerate(weights):
        if w > 0: g.add([i], float(min(1, w)), 'REPLACE')
    return name


def hang(o, pin, pulled=None, shrink=None, frames=110, stiff=1.0, weight=0.35, shrink_max=0.0, pressure=0.0):
    group(o, 'pin', pin)
    # What was hung before from the very same pattern is read back (delete <work dir>/hung to hang everything again).
    key = hashlib.md5(b''.join(np.asarray(x, float).round(5).tobytes() for x in (points(o), pin, *(q for q in (pulled, shrink) if q is not None))) + repr((frames, stiff, weight, shrink_max)).encode()).hexdigest()[:10]
    keep = os.path.join(WORK, 'hung', '%s-%s-%d-%s-%s.npy' % (WHO, PIECE, FIT, o.name, key))
    if os.path.exists(keep):
        o.data.vertices.foreach_set('co', np.load(keep).ravel()); o.data.update()
        for p in o.data.polygons: p.use_smooth = True
        return
    if pulled is not None:
        o.shape_key_add(name='Basis'); k = o.shape_key_add(name='pulled'); co = toB(pulled)
        k.data.foreach_set('co', co.reshape(-1))
        k.value = 0; k.keyframe_insert('value', frame=1); k.value = 1; k.keyframe_insert('value', frame=45)
    c = o.modifiers.new('cloth', 'CLOTH'); s = c.settings
    s.quality = 6; s.mass = weight; s.air_damping = 1.5
    s.tension_stiffness = s.compression_stiffness = 22 * stiff; s.shear_stiffness = 9 * stiff; s.bending_stiffness = 1.6 * stiff
    s.tension_damping = s.compression_damping = s.shear_damping = 8; s.bending_damping = 0.8
    s.vertex_group_mass = 'pin'; s.pin_stiffness = 1
    if shrink is not None: s.vertex_group_shrink = group(o, 'shrink', shrink); s.shrink_min = 0; s.shrink_max = shrink_max
    c.collision_settings.collision_quality = 2; c.collision_settings.distance_min = 0.004
    c.collision_settings.use_self_collision = True; c.collision_settings.self_distance_min = 0.004; c.collision_settings.self_friction = 8
    c.point_cache.frame_start = 1; c.point_cache.frame_end = frames; scene.frame_end = frames
    print('hang', o.name, len(o.data.vertices), 'vertices', flush=True); t0 = time.time()
    for f in range(1, frames + 1):
        scene.frame_set(f)
        if f % 20 == 0: print(f, round(time.time() - t0, 1), flush=True)
    dg = bpy.context.evaluated_depsgraph_get(); me = bpy.data.meshes.new_from_object(o.evaluated_get(dg))
    o.modifiers.clear()
    if o.data.shape_keys: o.shape_key_clear()
    o.animation_data_clear(); o.data = me
    co = np.empty(len(me.vertices) * 3); me.vertices.foreach_get('co', co); os.makedirs(os.path.dirname(keep), exist_ok=True); np.save(keep, co)
    for p in me.polygons: p.use_smooth = True


step = lambda a, b, x: (lambda t: t * t * (3 - 2 * t))(np.clip((x - a) / (b - a), 0, 1))

# ---------------------------------------------------------------------------------------------- the body under the clothes
shin = {15, 16, 18, 19}
low_leg = np.array([body_w[t][:, list(shin)].sum(1).min() > 0.5 and posed[t][:, 1].max() < J['calf_l'][1] - 0.12 for t in body_t])
body = mesh_object('body', posed, body_t[~low_leg], collide=0.006)
neckY = J['neck_01'][1]; crotch = J['pelvis'][1] - 0.10
# The game's own boot, in two hulls: the foot and the shaft the trouser leg falls over.
boot = np.vstack([np.array(q['v']) for q in json.load(open(os.path.join(WORK, 'boot.json'))).values()])
BOOT_LOW, BOOT_TOP = boot[:, 1].min(), boot[:, 1].max()
shaft = boot[boot[:, 1] > 0.045]; SHAFT = (shaft.min(0) + shaft.max(0)) / 2, np.ptp(shaft, axis=0) / 2


def on_boot(b_, q):
    """From the boot's own space (the ankle, flat and facing ahead) to the stance."""
    q = np.asarray(q) * ([1, 1, 1] if b_ == 16 else [-1, 1, 1]); F_ = FOOT_AT[b_]
    return (q + REST[b_]) @ F_[:3, :3].T + F_[:3, 3]


for b_ in (16, 19):
    for part_ in (boot[boot[:, 1] < 0.075], boot[boot[:, 1] > 0.04]):
        bm = bmesh.new(); [bm.verts.new(x) for x in toB(on_boot(b_, part_))]; h_ = bmesh.ops.convex_hull(bm, input=bm.verts)
        bmesh.ops.delete(bm, geom=[x for x in bm.verts if not x.link_faces], context='VERTS')
        me = bpy.data.meshes.new('shaft'); bm.to_mesh(me); bm.free(); o = bpy.data.objects.new('shaft', me); scene.collection.objects.link(o); outward(o)
        o.modifiers.new('c', 'COLLISION'); o.collision.thickness_outer = 0.005; o.collision.cloth_friction = 12

extra = []            # more pieces: (vertices, faces, material, kind)
VOXEL = 0.019


def sleeve(side, r0, r1, r2, over, start=0.02):
    """Round the bent arm, longer than it: the spare length ends up in folds."""
    a, e, h = J['upperarm_' + side], J['lowerarm_' + side], J['hand_' + side]
    inward = (a - e) / np.linalg.norm(a - e)
    path = [a + inward * (0.06 - start) + np.array([0, -0.035, 0]), a * 0.55 + e * 0.45 + [0, -0.012, 0], e, e * 0.45 + h * 0.55, h, h + (h - e) / np.linalg.norm(h - e) * over]
    radii = [r0, lerp(r0, r1, 0.6), r1, lerp(r1, r2, 0.5), r2, r2]
    if PIECE == 'TallTee':          # to the elbow only
        path = [path[0], a * 0.5 + e * 0.5 + [0, -0.012, 0], e + (e - a) / np.linalg.norm(e - a) * 0.06]; radii = [r0, r0 * 0.97, r0 * 0.95]
    rings = []
    for i, p in enumerate(path):
        d = path[min(i + 1, len(path) - 1)] - path[max(i - 1, 0)]; d /= np.linalg.norm(d)
        u = np.cross(d, [0, 0, 1.0]); u /= np.linalg.norm(u); w = np.cross(u, d)
        rings.append((p, u * radii[i], w * radii[i]))
    v, f = tube(rings, 40); return mesh_object('sleeve', v, f)


def trunk(rows, power=2.5):
    z = J['spine_01'][2] - 0.018
    v, f = tube([((0, y, z + dz), (a, 0, 0), (0, 0, b)) for y, a, b, dz in rows], 72, power); return mesh_object('trunk', v, f)


def hood(size):
    """Lying on the back: from the neckline it rises, falls over behind and turns back up to its open edge, forming a sack."""
    n, m = 72, 26
    prof = np.array([(0, 0), (0.012, 0.035), (0.05, 0.045), (0.10, 0.02), (0.135, -0.045), (0.135, -0.12), (0.115, -0.185), (0.135, -0.215), (0.165, -0.18), (0.175, -0.11), (0.165, -0.04), (0.135, 0.02), (0.09, 0.055), (0.05, 0.072)]) * size
    side = np.array([(0, 0), (0.008, 0.02), (0.018, 0.037), (0.030, 0.045), (0.042, 0.044), (0.050, 0.036), (0.055, 0.026), (0.06, 0.02), (0.064, 0.026), (0.063, 0.04), (0.058, 0.054), (0.05, 0.065), (0.04, 0.072), (0.03, 0.075)]) * lerp(1, size, 0.5)
    s = np.linspace(0, 13, m); pick = lambda P: np.stack([np.interp(s, range(14), P[:, k]) for k in (0, 1)], 1)
    prof, side = pick(prof), pick(side)
    v, f = [], []
    for k in range(n):
        t = 2 * math.pi * k / n; d = np.array([math.sin(t), 0, math.cos(t)])          # t = 0 in front
        back = step(-0.25, 0.85, -d[2]); front = step(0.55, 1.0, d[2])
        c = NECK_AT + d * [NECK_R[0], 0, NECK_R[1]] + [0, 0.022 * -d[2], 0]
        for q in range(m):
            o, y = lerp(side[q], prof[q], back); y = y * lerp(1, 0.75, front); o = o * lerp(1, 0.7, front)
            v.append(c + d * [lerp(1, 0.9, back), 0, 1] * o + [0, y, 0])
    for k in range(n):
        for q in range(m - 1):
            a, b = k * m + q, ((k + 1) % n) * m + q; f.append((a, b, b + 1, a + 1))
    return np.array(v), f, n, m


wide = lerp(0.93, 1.0, 0 if female else 1)
if PIECE == 'Pants':
    waist = J['pelvis'][1] + 0.085
    hip = lerp(0.188, 0.208, F) * (0.97 if female else 1); thigh = lerp(0.116, 0.142, F); knee = lerp(0.096, 0.130, F); hem = lerp(0.100, 0.132, F)
    spare = lerp(0.03, 0.10, F)
    z = J['pelvis'][2] + 0.005
    v, f = tube([((0, waist, z + 0.005), (0.168 * wide, 0, 0), (0, 0, 0.118)), ((0, waist - 0.05, z), (hip * 0.95, 0, 0), (0, 0, 0.135)), ((0, waist - 0.12, z - 0.005), (hip, 0, 0), (0, 0, lerp(0.14, 0.158, F))), ((0, crotch - lerp(0.0, 0.02, F), z), (hip * 0.98, 0, 0), (0, 0, lerp(0.128, 0.15, F)))], 64, 2.3)
    pieces = [mesh_object('seat', v, f)]
    for side in 'lr':
        h, k, a = J['thigh_' + side], J['calf_' + side], J['foot_' + side]; sx = np.sign(h[0])
        out = np.array([sx, 0, 0]); d = (a - k) / np.linalg.norm(a - k)
        path = [(h + [0, 0.02, 0] + out * (thigh - 0.112) * 0.55, thigh), (h + [0, -0.12, 0] + out * (thigh - 0.10) * 0.65, thigh * 0.99), (k + out * (knee - 0.085) * 0.5, knee), (a + [0, 0.04, 0.01] + out * (hem - 0.09) * 0.35, hem), (a + d * (spare) + [0, 0, 0.01] + out * (hem - 0.09) * 0.35, hem)]
        v, f = tube([(p, (r, 0, 0), (0, 0, r * 1.02)) for p, r in path], 44, 2.2); pieces.append(mesh_object('leg', v, f))
    cloth = union(pieces, VOXEL)
    bottom = J['foot_l'][1] + 0.045
    cut(cloth, [((0, waist - 0.01, 0), (0, 1, 0), lambda c: c[:, 1] > waist - 0.06)] +
               [((0, bottom - spare, 0), (0, -1, 0), lambda c: c[:, 1] < 0.4)])
    v = v0 = points(cloth); pulled = v.copy()
    pin = step(waist - 0.055, waist - 0.02, v[:, 1])
    # The hem is drawn up over the boot, clear of it all round and lower at the heel: the spare length stacks on the shaft.
    for side, b_ in (('l', 16), ('r', 19)):
        s_ = np.sign(J['foot_' + side][0]); ring = (v[:, 1] < bottom - spare + 0.03) & (v[:, 0] * s_ > 0)
        ctr = np.array([v[ring][:, 0].mean(), 0, v[ring][:, 2].mean()]); out_ = v - ctr; ang = np.arctan2(out_[:, 2], out_[:, 0] * -s_)
        room = lerp(0.010, 0.024, F); q = np.stack([SHAFT[0][0] + np.cos(ang) * (SHAFT[1][0] + room), (v[:, 1] - (bottom - spare)) + 0.035 + 0.030 * np.sin(ang) + 0.006 * np.sin(3 * ang + s_), SHAFT[0][2] + np.sin(ang) * (SHAFT[1][2] + room)], 1)
        pulled[ring] = on_boot(b_, q if b_ == 16 else q)[ring]; pin = np.maximum(pin, ring)
    hang(cloth, pin, pulled=pulled, frames=120, stiff=lerp(1.4, 1.1, F), weight=0.45)
else:
    tee = PIECE == 'TallTee'; jacket = PIECE == 'Jacket'
    hem = J['pelvis'][1] - (lerp(0.05, 0.135, F) if jacket else lerp(0.04, 0.11, F) if not tee else lerp(0.14, 0.27, F))
    a = lerp(0.222, 0.272, F) * wide; b = lerp(0.160, 0.188, F)
    sy = J['upperarm_l'][1]; sx = abs(J['upperarm_l'][0])
    top = neckY + 0.012
    rows = [(hem, a * 0.97, b * 0.97, 0), (hem + 0.12, a, b, 0), (sy - 0.22, a, b, 0), (sy - 0.06, lerp(a, sx + 0.03, 0.45), b * 0.93, 0), (sy + 0.015, sx + 0.015, b * 0.74, -0.006), (neckY - 0.012, 0.125, 0.105, -0.012), (top, 0.092, 0.092, -0.010), (top + 0.04, 0.09, 0.09, -0.008)]
    pieces = [trunk(rows)]
    r0 = lerp(0.103, 0.120, F); r1 = lerp(0.074, 0.098, F); r2 = lerp(0.062, 0.084, F)
    if tee: r1, r2 = r0 * 0.92, r0 * 0.9
    over = lerp(0.04, 0.11, F)
    for side in 'lr': pieces.append(sleeve(side, r0, r1, r2, over))
    cloth = union(pieces, VOXEL)
    ends = []
    for side in 'lr':
        e, h = J['lowerarm_' + side], J['hand_' + side]; d = (h - e) / np.linalg.norm(h - e)
        if tee: u = J['upperarm_' + side]; d = (e - u) / np.linalg.norm(e - u); ends.append((e + d * lerp(-0.05, 0.035, F), d, np.sign(h[0])))
        else: ends.append((h + d * over, d, np.sign(h[0])))
    planes = [((0, hem + 0.012, 0), (0, -1, 0), lambda c: np.abs(c[:, 0]) < a * 1.04), ((0, top, 0), (0, 1, 0), lambda c: (np.abs(c[:, 0]) < 0.14) & (c[:, 1] > top - 0.05))]
    for p, d, s_ in ends: planes.append((p - d * 0.012, d, lambda c, s_=s_, p=p, d=d: (c[:, 0] * s_ > (a * 1.04 if tee else sx * 0.9)) & (np.linalg.norm(np.cross(c - p, d), axis=1) < (r0 * 1.12 if tee else 0.2)) & ((c - p) @ d > -0.06)))
    cut(cloth, planes)
    v = v0 = points(cloth); pulled = v.copy()
    pin = step(top - 0.03, top - 0.012, v[:, 1]) * (np.abs(v[:, 0]) < 0.14)
    shrink = np.zeros(len(v))
    if not tee:
        # The cuff is drawn back to the wrist and closed on the glove: the spare sleeve stacks up behind it.
        for (p, d, s_), side in zip(ends, 'lr'):
            along = (v - p) @ d; mine = v[:, 0] * s_ > sx * 0.9; h = J['hand_' + side]
            ring = mine & (along > -0.045); ctr = p + d * along[:, None]; out = v - ctr; r = np.linalg.norm(out, axis=1, keepdims=True)
            to = h - d * 0.012 + d * along[:, None]; pulled[ring] = (to + out / np.maximum(r, 1e-6) * 0.047)[ring]; pin = np.maximum(pin, ring)
    if not tee:
        band = step(hem + 0.055, hem + 0.03, v[:, 1]) * (np.abs(v[:, 0]) < a * 1.05); shrink = np.maximum(shrink, band)
    hang(cloth, pin, pulled=None if tee else pulled, shrink=None if tee else shrink, shrink_max=lerp(0.04, 0.16, F) if not jacket else 0.0, frames=120, stiff=2.2 if jacket else 1.2, weight=0.4 if jacket else 0.35)
    # The neck's edge as it ended up, for the collar and the hood.
    v = points(cloth); loop = max((np.array(l) for l in rims(cloth)), key=lambda l: v[l][:, 1].mean())
    ring = v[loop]; NECK_AT = np.array([0, ring[:, 1].mean(), (ring[:, 2].min() + ring[:, 2].max()) / 2]); NECK_R = (np.ptp(ring[:, 0]) / 2, np.ptp(ring[:, 2]) / 2)
    if not tee:
        cloth.modifiers.new('c', 'COLLISION'); cloth.collision.thickness_outer = 0.004; cloth.collision.cloth_friction = 10
        hv, hf, n, m = hood(lerp(0.9, 1.12, F))
        h = mesh_object('hood', hv, hf)
        sub = h.modifiers.new('s', 'SUBSURF'); sub.levels = 1; apply(h)
        q = points(h); d = np.linalg.norm((q - NECK_AT) / [NECK_R[0], 0.05, NECK_R[1]], axis=1)
        tmp = points(h); near = np.array([min(np.linalg.norm(tmp[i] - hv[::m], axis=1)) for i in range(len(tmp))])
        hang(h, (near < 0.012).astype(float), frames=70, stiff=1.3, weight=0.3)
        hood_o = h
        cloth.modifiers.clear()

# ------------------------------------------------------------------------------------------- from the hung cloth to a garment
FINISH = r'''
MAIN, ACCENT, GEAR, HARNESS = 0, 1, 2, 3
full = BVHTree.FromPolygons([Vector(x) for x in posed], [tuple(int(i) for i in t) for t in body_t])
ARM = [7, 8, 9, 11, 12, 13]


def tree_of(keep):
    t = [tuple(int(i) for i in q) for q, k in zip(body_t, keep) if k]
    return BVHTree.FromPolygons([Vector(x) for x in posed], t), t


arm_share = body_w[:, ARM].sum(1)[body_t].mean(1)
on_trunk, on_arm = tree_of(arm_share < 0.35), tree_of(arm_share > 0.15)


def body_weights(v, arm):
    w = np.zeros((len(v), 20))
    for i, p in enumerate(v):
        tree, tris = on_arm if arm[i] else on_trunk
        q, _, f, _ = tree.find_nearest(Vector(p)); t = tris[f]
        d = np.array([1 / (1e-5 + np.linalg.norm(posed[k] - np.array(q)) ** 2) for k in t]); d /= d.sum()
        w[i] = d @ body_w[list(t)]
    # Fingers and toes do not carry cloth.
    for s_ in (0, 4): w[:, 8 + s_] += w[:, 9 + s_] * 0.9; w[:, 9 + s_] *= 0.1
    return w


def smooth(a, edges, n, keep=0.4, hold=None):
    deg = np.bincount(edges.ravel(), minlength=len(a)).astype(float); shape = (-1,) + (1,) * (a.ndim - 1)
    for _ in range(n):
        s_ = np.zeros_like(a); np.add.at(s_, edges[:, 0], a[edges[:, 1]]); np.add.at(s_, edges[:, 1], a[edges[:, 0]])
        new = keep * a + (1 - keep) * s_ / np.maximum(deg, 1).reshape(shape)
        a = new if hold is None else np.where(hold.reshape(shape), a, new)
    return a


def four(w):
    k = np.argsort(-w, 1)[:, 4:]; w = w.copy(); np.put_along_axis(w, k, 0, 1); w[w < 0.01] = 0
    return w / w.sum(1, keepdims=True)


def normals(v, t):
    n = np.zeros_like(v); m = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]])
    for k in range(3): np.add.at(n, t[:, k], m)
    return n / np.maximum(np.linalg.norm(n, axis=1, keepdims=True), 1e-12)


def arrays(o):
    """Positions and triangles wound for the game (left-handed, clockwise seen from outside)."""
    o.data.calc_loop_triangles(); t = np.zeros(len(o.data.loop_triangles) * 3, int); o.data.loop_triangles.foreach_get('vertices', t)
    return points(o), t.reshape(-1, 3)[:, [0, 2, 1]]


def lower(o, triangles):
    n = sum(len(p.vertices) - 2 for p in o.data.polygons)
    if n <= triangles: return
    m = o.modifiers.new('d', 'DECIMATE'); m.ratio = triangles / n; m.use_symmetry = False; apply(o)


hi_v, hi_t = arrays(cloth)
edges = np.unique(np.sort(np.vstack([hi_t[:, [0, 1]], hi_t[:, [1, 2]], hi_t[:, [2, 0]]]), 1), axis=0)
hi_n = normals(hi_v, hi_t)
if PIECE == 'Pants':
    arm = np.zeros(len(hi_v), bool); w = body_weights(hi_v, arm)
    w = smooth(w, edges, 22)
    # A leg's cloth goes with its own leg; the cuff lies half on the boot.
    for s_, (th, ca, fo), (th2, ca2, fo2) in ((-1, (14, 15, 16), (17, 18, 19)), (1, (17, 18, 19), (14, 15, 16))):
        side = hi_v[:, 0] * s_ > 0; low = step(crotch - 0.02, crotch - 0.12, hi_v[:, 1]) * side
        for x, y_ in ((th2, th), (ca2, ca), (fo2, fo)): move = w[:, x] * low; w[:, x] -= move; w[:, y_] += move
        # The boot is stiff: as far up as it reaches the cloth goes with it, and so never through it.
        ankle = J['foot_l'][1]; f = 0.97 * step(ankle + BOOT_TOP + 0.07, ankle + BOOT_TOP - 0.10, hi_v[:, 1]) * side; keep = w.copy(); w *= (1 - f)[:, None]; w[:, fo] += f
    turnover = np.stack([np.arctan2(v0[:, 0] - np.where(v0[:, 1] < crotch, np.sign(v0[:, 0]) * abs(J['calf_l'][0]), 0), v0[:, 2] - J['pelvis'][2]), v0[:, 1]], 1)
    round_ = np.where(v0[:, 1] < crotch, 0.75, 1.25)
else:
    trunk_a = a * 1.0; inside = (np.abs(v0[:, 0]) / trunk_a) ** 2.5 + (np.abs(v0[:, 2] - (J['spine_01'][2] - 0.018)) / b) ** 2.5 < 1.12
    arm = ~inside & (np.abs(v0[:, 0]) > sx * 0.8)
    w = body_weights(hi_v, arm)
    # Below the waist the hem hangs off the hips, only a little with each thigh.
    legs = [14, 15, 16, 17, 18, 19]; loose = w[:, legs].sum(1) * 0.62; w[:, legs] *= 0.38; w[:, 0] += loose
    w = smooth(w, edges, 26)
    e, h = J['lowerarm_l'], J['hand_l']
    ang = np.arctan2(v0[:, 0], v0[:, 2] - J['spine_01'][2]); turnover = np.stack([ang, v0[:, 1]], 1); round_ = np.full(len(v0), 1.3)
    for side, s_ in (('l', -1), ('r', 1)):
        m_ = arm & (v0[:, 0] * s_ > 0); u_, e, h = J['upperarm_' + side], J['lowerarm_' + side], J['hand_' + side]; d = (h - u_) / np.linalg.norm(h - u_); rel = v0 - u_; al = rel @ d
        x_ = np.cross(d, [0, 0, 1.0]); x_ /= np.linalg.norm(x_); y_ = np.cross(x_, d)
        turnover[m_] = np.stack([np.arctan2(rel @ y_, -(rel @ x_) * s_), al + 3], 1)[m_]; round_[m_] = 0.62
w = four(w)
hi_uv = np.stack([turnover[:, 0] / (2 * math.pi) * round_, turnover[:, 1]], 1) * 0.5

# Creases: where the cloth turns in on itself, finer than the rays below can tell.
lap = smooth(hi_v, edges, 1, keep=0) - hi_v
crease = np.clip(np.einsum('ij,ij->i', lap, hi_n) / 0.0035, -1, 1); crease = smooth(crease, edges, 2)

BUDGET = (2300 if PIECE != 'Pants' else 1700) if LOW else 7600 if PIECE != 'Pants' else 6400
work = cloth.copy(); work.data = cloth.data.copy(); scene.collection.objects.link(work); lower(work, BUDGET)
lo_v, lo_t = arrays(work); bpy.data.objects.remove(work)
hi_tree = BVHTree.FromPolygons([Vector(x) for x in hi_v], [tuple(int(i) for i in t) for t in hi_t])


def from_hi(p, what):
    q, _, f, _ = hi_tree.find_nearest(Vector(p)); t = hi_t[f]; d = np.array([1 / (1e-4 + np.linalg.norm(hi_v[k] - np.array(q))) ** 2 for k in t]); d /= d.sum()
    return [d @ x[t] for x in what]


out = dict(v=[], n=[], uv=[], w=[], ao=[], t=[], tag=[])


def add(v, t, n=None, uv=None, w=None, cre=None, tag=MAIN):
    base = len(out['v']); n = normals(v, t) if n is None else n
    uv = np.stack([v[:, 0] + v[:, 2], v[:, 1]], 1) * 0.5 if uv is None else uv
    if w is None: w = np.array([from_hi(p, (globals()['w_hi'],))[0] for p in v])
    out['v'] += list(v); out['n'] += list(n); out['uv'] += list(uv); out['w'] += list(w); out['ao'] += list(np.zeros(len(v)) if cre is None else cre)
    out['t'] += list(t + base); out['tag'] += list(np.broadcast_to(tag, len(t)))


w_hi = w
got = [from_hi(p, (hi_n, w, crease)) for p in lo_v]
near_uv = np.array([hi_uv[min(hi_t[hi_tree.find_nearest(Vector(p))[2]], key=lambda k: np.linalg.norm(hi_v[k] - p))] for p in lo_v])
lo_n = np.array([g[0] for g in got]); lo_n /= np.linalg.norm(lo_n, axis=1, keepdims=True)
# The pattern wraps round: triangles across the seam get vertices of their own there.
seam_v, seam_t, seam = list(range(len(lo_v))), lo_t.copy(), {}
uv = list(near_uv)
for k, t in enumerate(lo_t):
    top_ = near_uv[t][:, 0].max()
    for j in range(3):
        i = int(t[j])
        if top_ - near_uv[i][0] > 0.16:
            if i not in seam: seam[i] = len(seam_v); seam_v.append(i); uv.append(near_uv[i] + [0.62 * 0.5 if top_ < 0.2 else 0.65 if PIECE != 'Pants' else 0.375 if near_uv[i][1] < crotch / 2 else 0.625, 0])
            seam_t[k, j] = seam[i]
seam_v = np.array(seam_v)
add(lo_v[seam_v], seam_t, lo_n[seam_v], np.array(uv), np.array([g[1] for g in got])[seam_v], np.array([g[2] for g in got])[seam_v])


def grid(P, tag, thick=0.0, taper=True):
    # A sheet of points (rows, columns, 3), its rim turned down to the cloth when it has thickness.
    R, C = P.shape[:2]; v = P.reshape(-1, 3); t = []
    for r_ in range(R - 1):
        for c in range(C - 1): i = r_ * C + c; t += [(i, i + C, i + 1), (i + 1, i + C, i + C + 1)]
    return v, np.array(t)


def on(p, lift):
    q, n_, f, _ = hi_tree.find_nearest(Vector(p)); n_ = from_hi(p, (hi_n,))[0]; n_ /= np.linalg.norm(n_); return np.array(q) + n_ * lift, n_


def facing(v, t, way):
    m = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]).sum(0)
    return t if m @ way > 0 else t[:, [0, 2, 1]]


def strap(path, width, lift, tag, thick=0.004, n=22, way=None):
    """A band laid on the cloth along a path (points near the surface); it bridges the small folds under it."""
    if LOW: n = max(5, n // 4)
    path = np.array(path, float); s_ = np.concatenate([[0], np.cumsum(np.linalg.norm(np.diff(path, axis=0), axis=1))]); k = np.linspace(0, s_[-1], n)
    mid = np.stack([np.interp(k, s_, path[:, j]) for j in range(3)], 1)
    if way is None: at_, ns = zip(*[on(p, lift) for p in mid])
    else:
        # Sewn straight: seen from its side the band keeps its line, and only lies higher or lower.
        way = np.array(way, float) / np.linalg.norm(way); at_, ns = [], []
        for p in mid:
            hits = [hi_tree.ray_cast(Vector(p + np.array([dx, 0, 0])), Vector(-way))[0] for dx in (-width * 0.5, 0, width * 0.5)]
            z_ = max([(np.array(q) - p) @ way for q in hits if q is not None] or [on(p, 0)[0] @ way - p @ way]); at_.append(p + way * (z_ + lift)); ns.append(way)
    at_ = np.array(at_); ns = np.array(ns)
    for _ in range(3):
        if way is not None:
            z_ = at_ @ way; s2 = z_.copy(); s2[1:-1] = (z_[:-2] + z_[1:-1] + z_[2:]) / 3; at_ += np.outer(np.maximum(s2 - z_, 0), way); continue
        soft = at_.copy(); soft[1:-1] = (at_[:-2] + at_[2:]) / 2; outward_ = np.einsum('ij,ij->i', soft - at_, ns); at_ += ns * np.maximum(outward_, 0)[:, None] * 0.8 + (soft - at_ - ns * outward_[:, None]) * 0.5
        ns[1:-1] = ns[:-2] + ns[1:-1] + ns[2:]; ns /= np.linalg.norm(ns, axis=1, keepdims=True)
    d = np.gradient(at_, axis=0); d /= np.linalg.norm(d, axis=1, keepdims=True); x = np.cross(d, ns); x /= np.linalg.norm(x, axis=1, keepdims=True)
    prof = [(-0.5, -lift - 0.004), (-0.5, thick * 0.6), (-0.42, thick), (0.42, thick), (0.5, thick * 0.6), (0.5, -lift - 0.004)]
    P = np.array([[at_[i] + x[i] * u * width + ns[i] * h_ for u, h_ in prof] for i in range(n)])
    v, t = grid(P, tag); add(v, facing(v, t, ns.mean(0)) if abs(ns.mean(0)).max() > 0.2 else t, tag=tag)


def patch(centre, way, w_, h_, tag, lift=0.004, n=9, m=9, flap=0.0, round_by=0.0):
    """A pocket or a label: a panel of cloth laid on from one side."""
    if LOW: n, m = max(2, n // 3), max(2, m // 3)
    way = np.array(way, float); way /= np.linalg.norm(way); up = np.array([0, 1.0, 0]); right = np.cross(up, way); right /= np.linalg.norm(right); up = np.cross(way, right)
    P = np.zeros((m + 2, n + 2, 3)); N = []
    lv = np.r_[-0.5, np.linspace(-0.5, 0.5, m), 0.5]; lu = np.r_[-0.5, np.linspace(-0.5, 0.5, n), 0.5]
    for i, b_ in enumerate(lv):
        for j, a_ in enumerate(lu):
            o_ = np.array(centre) + right * a_ * w_ + up * b_ * h_ + way * 0.5
            hit = hi_tree.ray_cast(Vector(o_), Vector(-way)); q = np.array(hit[0]) if hit[0] is not None else on(centre, 0)[0]
            rim = i in (0, m + 1) or j in (0, n + 1); P[i, j] = q + way * (-0.003 if rim else lift); N.append(way)
    inner = P[1:-1, 1:-1]
    for _ in range(3):
        soft = inner.copy(); soft[1:-1, 1:-1] = (inner[:-2, 1:-1] + inner[2:, 1:-1] + inner[1:-1, :-2] + inner[1:-1, 2:]) / 4
        out_ = ((soft - inner) @ way)[..., None]; inner += way * np.maximum(out_, 0)
    v, t = grid(P, tag); add(v, facing(v, t, way), tag=tag)


def ring_tube(centre, axis, radius, length, tag, n=24, rows=((0, 1.0), (0.25, 1.06), (0.5, 1.02), (0.75, 1.05), (1, 0.96), (1, 0.86), (0.4, 0.86))):
    axis = np.array(axis, float); axis /= np.linalg.norm(axis); x = np.cross(axis, [0, 0, 1.0]); x /= np.linalg.norm(x); y_ = np.cross(x, axis)
    if LOW: n = n // 3; rows = rows[::2] if rows[-1] in rows[::2] else rows[::2] + rows[-1:]
    radius = np.broadcast_to(radius, 2)
    P = np.array([[np.array(centre) + axis * length * l + (x * math.cos(q) * radius[0] + y_ * math.sin(q) * radius[1]) * k for q in np.linspace(0, 2 * math.pi, n + 1)] for l, k in rows])
    v, t = grid(P, tag); mid = np.array(centre) + axis * length * 0.3; m = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); c = v[t].mean(1) - mid; c -= np.outer(c @ axis, axis)
    first = slice(0, n * 2); t = t if (m[first] * c[first]).sum() > 0 else t[:, [0, 2, 1]]
    add(v, t, tag=tag)


zc = J['spine_01'][2]
if PIECE == 'Pants':
    for s_, side in ((-1, 'l'), (1, 'r')):
        k, h = J['calf_' + side], J['thigh_' + side]; c = h * 0.32 + k * 0.68
        patch(c + np.array([0, 0.015, -0.01]), (s_, 0, 0.12), 0.16, 0.19, 4, lift=0.011, n=9, m=9)        # cargo pocket (tag 4: only on cargo trousers)
        patch(c + np.array([0, 0.098, -0.01]), (s_, 0, 0.12), 0.168, 0.055, 4, lift=0.017, n=9, m=4)
        patch(c + np.array([0, 0.083, -0.01]), (s_, 0, 0.12), 0.03, 0.014, 5, lift=0.020, n=3, m=3)
        top_ = J['pelvis'][1] - 0.02
        strap([(s_ * 0.085, top_ + 0.02, zc + 0.2), (s_ * 0.12, top_ - 0.05, zc + 0.2), (s_ * 0.15, top_ - 0.13, zc + 0.17)], 0.008, 0.002, GEAR, 0.002, 10, way=(0, 0, 1))
        a_ = J['foot_' + side]
else:
    chest = J['spine_03'][1]
    front = lambda x, y: np.array([x, y, zc + 0.3])
    if not tee:
        for s_, side in ((-1, 'l'), (1, 'r')):
            h, e = J['hand_' + side], J['lowerarm_' + side]; d = (h - e) / np.linalg.norm(h - e)
            ring_tube(h - d * 0.062, d, 0.0475, 0.062, GEAR if jacket else MAIN)
        for q in (hood_o.copy(),):
            q.data = hood_o.data.copy(); scene.collection.objects.link(q)
            lower(q, int(BUDGET * 0.28)); hv, ht = arrays(q); hn = normals(hv, ht)
            hw = np.array([from_hi(p, (w,))[0] for p in hv]); hw[:, ARM] *= 0.25; hw[:, 4] += 0.15; hw /= hw.sum(1, keepdims=True)
            add(hv, ht, hn, None, four(hw)); bpy.data.objects.remove(q)
    nr = np.array([NECK_R[0], NECK_R[1]])
    if jacket:
        ring_tube(NECK_AT - [0, 0.012, 0], (0, 1, 0.10), nr * 0.97, 0.082, MAIN, 32, ((0, 1.02), (0.3, 1.0), (0.65, 0.97), (0.95, 0.96), (1.0, 0.93), (0.95, 0.89), (0.2, 0.90)))
        y0 = hi_v[(np.abs(hi_v[:, 0]) < 0.03) & (hi_v[:, 2] > zc)][:, 1].min() + 0.004; y1 = NECK_AT[1] - 0.02
        strap([front(0, y) for y in np.linspace(y0, y1, 24)], 0.05, 0.003, MAIN, 0.003, 30, way=(0, 0, 1))               # storm flap
        strap([front(0.021, y) for y in np.linspace(y0, y1, 24)], 0.007, 0.0065, GEAR, 0.002, 30, way=(0, 0, 1))         # zip beside it
        for s_ in (-1, 1):
            strap([front(s_ * 0.095, chest - 0.005), front(s_ * 0.105, chest - 0.15)], 0.009, 0.002, GEAR, 0.002, 10, way=(0, 0, 1))            # chest zips
            patch(front(s_ * 0.135, hem + 0.135), (s_ * 0.25, 0, 1), 0.155, 0.15, MAIN, 0.007, 8, 7); patch(front(s_ * 0.135, hem + 0.205), (s_ * 0.25, 0, 1), 0.163, 0.05, MAIN, 0.013, 8, 4)
        patch(front(-0.10, chest + 0.035), (0, 0, 1), 0.052, 0.022, ACCENT, 0.004, 4, 3)
    elif not tee:
        patch(front(0, hem + 0.15), (0, 0, 1), 0.31, 0.17, MAIN, 0.008, 14, 8)                             # kangaroo pocket
        for s_ in (-1, 1): strap([front(s_ * 0.035, NECK_AT[1] - 0.015), front(s_ * 0.045, chest + 0.06), front(s_ * 0.043, chest - 0.07)], 0.007, 0.004, ACCENT, 0.004, 14, way=(0, 0, 1))
        patch(front(0.10, chest + 0.02), (0, 0, 1), 0.045, 0.022, ACCENT, 0.004, 4, 3)
    else:
        ring_tube(NECK_AT - [0, 0.014, 0], (0, 1, 0.12), nr * 1.02, 0.026, MAIN, 32)
        patch(front(0, chest - 0.02), (0, 0, 1), 0.17, 0.06, ACCENT, 0.003, 10, 5)
        # Long sleeves of the layer under the tee.
        for s_, side in ((-1, 'l'), (1, 'r')):
            u_, e, h = J['upperarm_' + side], J['lowerarm_' + side], J['hand_' + side]; rows = []
            for f_, c_, ax, r_ in [(0, u_ * 0.35 + e * 0.65, e - u_, 0.036), (1, u_ * 0.15 + e * 0.85, e - u_, 0.041), (2, e, h - u_, 0.046), (3, e * 0.7 + h * 0.3, h - e, 0.0455), (4, e * 0.3 + h * 0.7, h - e, 0.042), (5, h - (h - e) * 0.04, h - e, 0.042)]:
                ax = ax / np.linalg.norm(ax); x = np.cross(ax, [0, 0, 1.0]); x /= np.linalg.norm(x); y_ = np.cross(x, ax)
                rows.append([c_ + (x * math.cos(q) + y_ * math.sin(q)) * r_ for q in np.linspace(0, 2 * math.pi, 17)])
            v, t = grid(np.array(rows), ACCENT); m = np.cross(v[t[:, 1]] - v[t[:, 0]], v[t[:, 2]] - v[t[:, 0]]); c_ = v[t].mean(1) - e; ax = (h - u_) / np.linalg.norm(h - u_); c_ -= np.outer(c_ @ ax, ax)
            add(v, t if (m * c_).sum() > 0 else t[:, [0, 2, 1]], w=four(body_weights(v, np.ones(len(v), bool))), tag=ACCENT)
    # The backpack's straps, worn only with it.
    back = J['spine_03'][2] - 0.3; sh = J['upperarm_l'][1] + 0.16
    for s_ in (-1, 1):
        path = [(s_ * 0.085, chest - 0.02, back), (s_ * 0.092, chest + 0.10, back), (s_ * 0.10, sh, zc - 0.10), (s_ * 0.105, sh + 0.02, zc), (s_ * 0.108, sh - 0.02, zc + 0.10), (s_ * 0.115, chest + 0.08, zc + 0.3), (s_ * 0.125, chest - 0.05, zc + 0.3), (s_ * 0.16, chest - 0.16, zc + 0.26), (s_ * 0.24, chest - 0.23, zc + 0.10), (s_ * 0.24, chest - 0.25, zc - 0.05)]
        strap(path, 0.052, 0.006, HARNESS, 0.009, 36)
    strap([front(x, chest + 0.02) for x in np.linspace(-0.115, 0.115, 12)], 0.018, 0.012, HARNESS, 0.004, 14)

v, n_, t = np.array(out['v']), np.array(out['n']), np.array(out['t'])
for i in np.where(~np.isfinite(n_).all(1) | (np.linalg.norm(n_, axis=1) < 0.1))[0]: n_[i] = from_hi(v[i], (hi_n,))[0]      # corners of flat slivers
n_ = np.nan_to_num(n_, nan=0.577); n_ /= np.linalg.norm(n_, axis=1, keepdims=True)
ww = four(np.array(out['w'])); tag = np.array(out['tag'])
# How much sky each place sees, past the folds, the hood, the arms and the body.
worn = tag[:] != HARNESS
shade = BVHTree.FromPolygons([Vector(x) for x in np.vstack([v, posed])], [tuple(int(i) for i in q) for q in np.vstack([t[worn & (tag != 4) & (tag != 5)], body_t + len(v)])])
rng = np.random.default_rng(1); rays = rng.normal(size=(40, 3)); rays /= np.linalg.norm(rays, axis=1, keepdims=True)
ao = np.zeros(len(v))
for i in range(len(v)):
    d = rays * np.sign(rays @ n_[i])[:, None]; c = d @ n_[i]; o_ = Vector(v[i] + n_[i] * 0.006); seen = 0
    for k in range(40): seen += c[k] * (shade.ray_cast(o_, Vector(d[k]), 0.35)[0] is None)
    ao[i] = seen / c.sum()
ao = np.clip(0.25 + 0.75 * ao, 0, 1) * (1 - 0.55 * np.clip(np.array(out['ao']), 0, 1)) + 0.10 * np.clip(-np.array(out['ao']), 0, 1)
# How freely each place can swing: the room between it and the body, none where it is held.
held = [from_hi(p, (pin,))[0] for p in v]
loose = np.array([np.clip((np.linalg.norm(np.array(full.find_nearest(Vector(p))[0]) - p) - 0.014) / 0.07, 0, 1) * (1 - min(1, h_)) for p, h_ in zip(v, held)])
rest_v = unbend(v, ww); far_ = np.abs(rest_v).max(1) > 2.0
if far_.any(): print('FAR', far_.sum(), 'tags', set(tag[far_]), v[far_][:2].round(2), [(NAMES[j], ww[far_][0][j].round(2)) for j in np.argsort(-ww[far_][0])[:4]], flush=True)
inv = np.linalg.inv(np.einsum('ib,bkl->ikl', ww, M)[:, :3, :3]); rest_n = np.einsum('ikl,il->ik', inv, n_); rest_n /= np.linalg.norm(rest_n, axis=1, keepdims=True)
name = 'clothes-%s-%s-%d%s' % (WHO, PIECE, FIT, '-lo' if LOW else '')
idx = np.argsort(-ww, 1)[:, :4]
json.dump(dict(v=rest_v.round(5).ravel().tolist(), n=rest_n.round(4).ravel().tolist(), uv=np.array(out['uv']).round(4).ravel().tolist(), ao=np.clip(ao, 0, 1.1).round(3).tolist(), loose=loose.round(3).tolist(),
               b=idx.ravel().tolist(), w=np.take_along_axis(ww, idx, 1).round(4).ravel().tolist(), t=t.ravel().tolist(), tag=tag.tolist(), bones=NAMES), open(os.path.join(WORK, name + '.json'), 'w'))
print(name, len(v), 'vertices', len(t), 'triangles; stretched back by', np.abs(bend(rest_v, ww) - v).max().round(6), flush=True)
'''
for LOW in (True, False): exec(compile(FINISH, 'finish', 'exec'), globals())

# ------------------------------------------------------------------------------------------------------------- preview
if PREVIEW:
    scene.render.engine = 'CYCLES'; scene.cycles.samples = 20; scene.render.resolution_x = 1300; scene.render.resolution_y = 900
    w = bpy.data.worlds.new('w'); scene.world = w; w.use_nodes = True; w.node_tree.nodes['Background'].inputs[0].default_value = (.7, .8, 1, 1); w.node_tree.nodes['Background'].inputs[1].default_value = .6
    if PIECE != 'x':
        for o in list(scene.objects):
            if o.type == 'MESH' and o.name.split('.')[0] not in ('body', 'shaft'): bpy.data.objects.remove(o)
        show = (tag != HARNESS) & (tag < 4) if not os.environ.get('PACK') else tag >= 0
        g_ = mesh_object('cloth', v, t[show]); g_.data.normals_split_custom_set_from_vertices([tuple(x) for x in toB(n_)])
        col = g_.data.color_attributes.new('ao', 'FLOAT_COLOR', 'POINT')
        for i, x in enumerate(ao): col.data[i].color = (x, x, x, 1)
    def paint(o, c):
        m = bpy.data.materials.new('m'); m.use_nodes = True; b_ = m.node_tree.nodes['Principled BSDF']; b_.inputs['Base Color'].default_value = (*c, 1); b_.inputs['Roughness'].default_value = .8; o.data.materials.clear(); o.data.materials.append(m)
        if o.name == 'cloth':
            nt = m.node_tree; a_ = nt.nodes.new('ShaderNodeAttribute'); a_.attribute_name = 'ao'; mx = nt.nodes.new('ShaderNodeMixRGB'); mx.blend_type = 'MULTIPLY'; mx.inputs[0].default_value = .8; mx.inputs[1].default_value = (*c, 1); nt.links.new(a_.outputs[0], mx.inputs[2]); nt.links.new(mx.outputs[0], b_.inputs['Base Color'])
            k_ = {MAIN: m, 4: m}
            for tg, cc in ((ACCENT, (.75, .7, .6)), (GEAR, (.02, .02, .02)), (HARNESS, (.05, .05, .05)), (5, (.02, .02, .02))):
                q_ = m.copy(); q_.node_tree.nodes[mx.name].inputs[1].default_value = (*cc, 1); k_[tg] = q_
            order = list(k_); 
            for tg in order[1:]: o.data.materials.append(k_[tg])
            for p_, tg in zip(o.data.polygons, tag[show]): p_.material_index = order.index(tg)
    objs = [o for o in scene.objects if o.type == 'MESH']
    for o in objs: paint(o, {'body': (.5, .35, .27), 'shaft': (.03, .03, .03), 'foot': (.03, .03, .03)}.get(o.name.split('.')[0], (.16, .2, .13) if PIECE != 'Pants' else (.35, .3, .24)))
    for k, ang in enumerate((0.0, 0.9, math.pi)):
        for o in objs:
            c = o.copy(); scene.collection.objects.link(c); c.rotation_euler = (0, 0, math.pi - ang); c.location = (k * 1.05 - 1.05, 0, 0)
    for o in objs: o.hide_render = True
    so = bpy.data.objects.new('s', bpy.data.lights.new('s', 'SUN')); so.data.energy = 3.2; so.rotation_euler = (.85, 0, .7); scene.collection.objects.link(so)
    co = bpy.data.objects.new('c', bpy.data.cameras.new('c')); scene.collection.objects.link(co); scene.camera = co; co.data.type = 'ORTHO'
    low = PIECE == 'Pants'; co.data.ortho_scale = 3.1 if not low else 2.6; co.location = (0, -4, 1.2 if not low else .55); co.rotation_euler = (math.pi / 2, 0, 0)
    scene.render.filepath = PREVIEW; bpy.ops.render.render(write_still=True)
