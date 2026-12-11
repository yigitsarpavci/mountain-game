# Models one spruce twig spray (main twig, side twigs, sub-twigs and a few thousand needles)
# and renders it straight down into a cut-out card texture for the game's spruces.
#
#   /Applications/Blender.app/Contents/MacOS/Blender -b -P Tools/Blender/spruce_branch.py -- <out.png>
#
# Card layout (2048x1280): the twig runs along +X from the trunk (u = 0.019) to its tip (u = 0.98),
# centred across (v = 0.5). The tree script maps its card UVs the same way.
import bpy, bmesh, math, random, sys
from mathutils import Vector

out = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "/tmp/spruce_branch.png"
random.seed(11)

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

verts, faces, cols = [], [], []

def lin(r, g, b):
    return (r, g, b, 1.0)

TWIG = lin(0.060, 0.034, 0.018)

def add_needle(base, direction, length, radius, colour):
    """A thin three-sided spike from base along direction."""
    d = direction.normalized()
    a = d.orthogonal().normalized()
    b = d.cross(a).normalized()
    i = len(verts)
    for k in range(3):
        ang = k * 2 * math.pi / 3
        verts.append(base + (a * math.cos(ang) + b * math.sin(ang)) * radius)
        cols.append(colour)
    verts.append(base + d * length)
    cols.append(colour)
    for k in range(3):
        faces.append((i + k, i + (k + 1) % 3, i + 3))

def add_twig(points, r0, r1, needle_len, spacing, tip_fresh=0.14):
    """A tapered twig along points, clothed in needles all round."""
    n = len(points)
    # bark: a four-sided tube
    ring = []
    for j, p in enumerate(points):
        t = j / (n - 1)
        tan = (points[min(j + 1, n - 1)] - points[max(j - 1, 0)]).normalized()
        a = tan.orthogonal().normalized()
        b = tan.cross(a).normalized()
        r = r0 + (r1 - r0) * t
        row = []
        for k in range(4):
            ang = k * math.pi / 2 + math.pi / 4
            row.append(len(verts))
            verts.append(p + (a * math.cos(ang) + b * math.sin(ang)) * r)
            cols.append(TWIG)
        ring.append(row)
    for j in range(n - 1):
        for k in range(4):
            faces.append((ring[j][k], ring[j][(k + 1) % 4], ring[j + 1][(k + 1) % 4], ring[j + 1][k]))

    # needles, spaced evenly along the twig's length
    lengths = [0.0]
    for j in range(1, n):
        lengths.append(lengths[-1] + (points[j] - points[j - 1]).length)
    total = lengths[-1]
    s = random.uniform(0, spacing)
    seg = 0
    while s < total:
        while seg < n - 2 and lengths[seg + 1] < s:
            seg += 1
        f = (s - lengths[seg]) / max(1e-6, lengths[seg + 1] - lengths[seg])
        p = points[seg].lerp(points[seg + 1], f)
        tan = (points[seg + 1] - points[seg]).normalized()
        t = s / total
        a = tan.orthogonal().normalized()
        b = tan.cross(a).normalized()
        ang = random.uniform(0, 2 * math.pi)
        radial = a * math.cos(ang) + b * math.sin(ang)
        radial.z = abs(radial.z) * 0.6 + radial.z * 0.4     # spruce needles brush upward a little
        d = tan * random.uniform(0.45, 0.75) + radial.normalized()
        length = needle_len * random.uniform(0.8, 1.15) * (0.75 if t > 0.92 else 1.0)
        fresh = t > 1.0 - tip_fresh
        shade = random.uniform(0.72, 1.3)
        if fresh:
            colour = lin(0.040 * shade, 0.085 * shade, 0.030 * shade)
        else:
            colour = lin(0.016 * shade, 0.044 * shade, 0.024 * shade * random.uniform(0.9, 1.25))
        add_needle(p + radial * (r0 * 0.5), d, length, length * 0.12, colour)
        s += spacing * random.uniform(0.7, 1.3)

def curve(start, direction, length, bend_to, bend, steps=6, sag=0.0):
    """Points from start, heading along direction and bending toward bend_to."""
    pts = [start]
    d = direction.normalized()
    for k in range(1, steps + 1):
        d = (d + bend_to.normalized() * bend / steps).normalized()
        p = pts[-1] + d * (length / steps)
        p.z -= sag * (k / steps) ** 2 * length * 0.2
        pts.append(p)
    return pts

# main twig along +X with a lazy wobble
main = [Vector((x, 0.025 * math.sin(x * math.pi * 1.3), 0.0)) for x in [i / 12 for i in range(13)]]
add_twig(main, 0.009, 0.0025, 0.020, 0.0013)

side = 1
t = 0.06
while t < 0.95:
    base = Vector((t, 0.025 * math.sin(t * math.pi * 1.3), 0.0))
    reach = 0.34 * (1 - t) ** 0.75 * min(1.0, 0.45 + t / 0.13) * random.uniform(0.85, 1.1)
    ang = math.radians(random.uniform(44, 56))
    direction = Vector((math.cos(ang), side * math.sin(ang), random.uniform(-0.05, 0.08)))
    pts = curve(base, direction, reach, Vector((1, 0, 0)), 0.35, steps=5, sag=0.4)
    add_twig(pts, 0.005, 0.0018, 0.022, 0.0013)
    # sub-twigs on the outer side of the longer ones
    if reach > 0.09:
        for u, s2 in ((0.3, -1), (0.45, 1), (0.62, -1), (0.8, 1)):
            if u > 0.75 and reach < 0.18:
                continue
            k = u * (len(pts) - 1)
            p = pts[int(k)].lerp(pts[min(int(k) + 1, len(pts) - 1)], k - int(k))
            tan = (pts[-1] - pts[0]).normalized()
            perp = Vector((-tan.y, tan.x, 0)) * s2
            d2 = (tan * 1.3 + perp * 0.8).normalized()
            sub = curve(p, d2, reach * random.uniform(0.28, 0.38) * (1.15 - u * 0.5), tan, 0.3, steps=3)
            add_twig(sub, 0.0028, 0.0013, 0.02, 0.0015)
    side = -side
    t += random.uniform(0.026, 0.036)

mesh = bpy.data.meshes.new("Twig")
mesh.from_pydata([tuple(v) for v in verts], [], faces)
attr = mesh.color_attributes.new("Col", 'FLOAT_COLOR', 'POINT')
for i, c in enumerate(cols):
    attr.data[i].color = c
obj = bpy.data.objects.new("Twig", mesh)
scene.collection.objects.link(obj)
print("needle spray: %d verts, %d faces" % (len(verts), len(faces)))

# Emission = albedo darkened by ambient occlusion: a flat-lit, shadowed albedo card.
mat = bpy.data.materials.new("Needles")
mat.use_nodes = True
nt = mat.node_tree
nt.nodes.clear()
attr_node = nt.nodes.new("ShaderNodeAttribute")
attr_node.attribute_name = "Col"
ao = nt.nodes.new("ShaderNodeAmbientOcclusion")
ao.inputs["Distance"].default_value = 0.03
ao.samples = 16
emit = nt.nodes.new("ShaderNodeEmission")
outn = nt.nodes.new("ShaderNodeOutputMaterial")
nt.links.new(attr_node.outputs["Color"], ao.inputs["Color"])
nt.links.new(ao.outputs["Color"], emit.inputs["Color"])
nt.links.new(emit.outputs["Emission"], outn.inputs["Surface"])
mesh.materials.append(mat)

cam_data = bpy.data.cameras.new("Cam")
cam_data.type = 'ORTHO'
cam_data.ortho_scale = 1.04
cam = bpy.data.objects.new("Cam", cam_data)
cam.location = (0.5, 0.0, 3.0)
scene.collection.objects.link(cam)
scene.camera = cam

scene.render.engine = 'CYCLES'
scene.cycles.device = 'CPU'
scene.cycles.samples = 48
scene.render.film_transparent = True
scene.render.resolution_x = 2048
scene.render.resolution_y = 1280
scene.render.image_settings.file_format = 'PNG'
scene.render.image_settings.color_mode = 'RGBA'
scene.view_settings.view_transform = 'Standard'
scene.view_settings.look = 'None'
scene.world = bpy.data.worlds.new("W")
scene.render.filepath = out
bpy.ops.render.render(write_still=True)
print("wrote", out)
