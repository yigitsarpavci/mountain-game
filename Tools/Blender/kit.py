# Small modelling kit shared by the prop scripts (lift_parts.py, vehicles.py).
#
# Shapes are given in UNITY coordinates (x right, y up, z forward, metres) and converted, so a
# model lines up with the primitives it replaces in the C# builders. Each material gets its own
# mesh, exported as <prefix><Material>.fbx (one FBX per material, as SpruceModels.LoadSingle wants).
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix, Euler


def to_blender(p):
    """Unity (x, y, z) -> Blender, so that after FBX import it is Unity (x, y, z) again."""
    return Vector((-p[0], -p[2], p[1]))


class Model:
    def __init__(self, prefix):
        self.prefix = prefix
        self.parts = {}      # material -> bmesh

    def bm(self, mat):
        if mat not in self.parts:
            self.parts[mat] = bmesh.new()
        return self.parts[mat]

    def _add(self, mat, geom_bm, matrix):
        """Copy a temporary bmesh, transformed (in Unity space), into the material's bmesh."""
        geom_bm.transform(matrix)
        target = self.bm(mat)
        mapping = {}
        for v in geom_bm.verts:
            mapping[v] = target.verts.new(to_blender(v.co))
        for f in geom_bm.faces:
            try:
                target.faces.new([mapping[v] for v in f.verts])
            except ValueError:
                pass
        geom_bm.free()

    @staticmethod
    def place(at=(0, 0, 0), rot=(0, 0, 0), scale=(1, 1, 1)):
        """Unity-style placement: rotation in degrees, applied Y then X then Z like Unity's Euler."""
        r = Euler((math.radians(rot[0]), math.radians(rot[1]), math.radians(rot[2])), 'YXZ').to_matrix().to_4x4()
        s = Matrix.Diagonal((scale[0], scale[1], scale[2], 1))
        return Matrix.Translation(at) @ r @ s

    def box(self, mat, at, size, rot=(0, 0, 0), bevel=0.0, segments=2):
        b = bmesh.new()
        bmesh.ops.create_cube(b, size=1.0)
        bmesh.ops.scale(b, vec=size, verts=b.verts)
        if bevel > 0:
            bmesh.ops.bevel(b, geom=b.edges[:], offset=min(bevel, min(size) * 0.49), segments=segments, affect='EDGES', profile=0.5)
        self._add(mat, b, self.place(at, rot))

    def cyl(self, mat, a, b, radius, sides=16, radius_b=None, cap=True):
        """A cylinder (or cone) from point a to point b."""
        a, b = Vector(a), Vector(b)
        axis = b - a
        length = axis.length
        g = bmesh.new()
        bmesh.ops.create_cone(g, cap_ends=cap, segments=sides, radius1=radius, radius2=radius if radius_b is None else radius_b, depth=length)
        # create_cone runs along z, centred: aim z at the axis
        rot = Vector((0, 0, 1)).rotation_difference(axis.normalized()).to_matrix().to_4x4()
        self._add(mat, g, Matrix.Translation((a + b) * 0.5) @ rot)

    def tube(self, mat, points, radius, sides=10):
        """A bent tube through a list of points (each segment its own cylinder, joints hidden by spheres)."""
        for p, q in zip(points, points[1:]):
            self.cyl(mat, p, q, radius, sides)
        for p in points[1:-1]:
            self.sphere(mat, p, radius, sides)

    def sphere(self, mat, at, radius, segments=12, scale=(1, 1, 1)):
        g = bmesh.new()
        bmesh.ops.create_uvsphere(g, u_segments=segments, v_segments=max(6, segments // 2), radius=radius)
        self._add(mat, g, Matrix.Translation(at) @ Matrix.Diagonal((scale[0], scale[1], scale[2], 1)))

    def profile(self, mat, outline, depth, at=(0, 0, 0), rot=(0, 0, 0), bevel=0.0):
        """A flat outline drawn in the x-y plane (Unity), extruded along z by depth, centred."""
        g = bmesh.new()
        verts = [g.verts.new((x, y, -depth * 0.5)) for x, y in outline]
        face = g.faces.new(verts)
        ext = bmesh.ops.extrude_face_region(g, geom=[face])
        moved = [e for e in ext["geom"] if isinstance(e, bmesh.types.BMVert)]
        bmesh.ops.translate(g, vec=(0, 0, depth), verts=moved)
        bmesh.ops.triangulate(g, faces=g.faces[:])
        if bevel > 0:
            pass
        self._add(mat, g, self.place(at, rot))

    def sheet(self, mat, x0, x1, y0, y1, surface, thick, nx=12, ny=2):
        """A curved slab: its outer face at z = surface(x, y) (sign of z says which side is out), thickness inward."""
        g = bmesh.new()
        grid = []
        for layer in (0, 1):
            rows = []
            for j in range(ny + 1):
                y = y0 + (y1 - y0) * j / ny
                row = []
                for i in range(nx + 1):
                    x = x0 + (x1 - x0) * i / nx
                    z = surface(x, y)
                    z -= math.copysign(thick, z) * layer
                    row.append(g.verts.new((x, y, z)))
                rows.append(row)
            grid.append(rows)
        def quad(a, b, c, d):
            try:
                g.faces.new((a, b, c, d))
            except ValueError:
                pass
        for L in (0, 1):
            r = grid[L]
            for j in range(ny):
                for i in range(nx):
                    quad(r[j][i], r[j][i + 1], r[j + 1][i + 1], r[j + 1][i])
        o, n = grid[0], grid[1]
        for i in range(nx):
            quad(o[0][i], n[0][i], n[0][i + 1], o[0][i + 1])
            quad(o[ny][i], o[ny][i + 1], n[ny][i + 1], n[ny][i])
        for j in range(ny):
            quad(o[j][0], o[j + 1][0], n[j + 1][0], n[j][0])
            quad(o[j][nx], n[j][nx], n[j + 1][nx], o[j + 1][nx])
        self._add(mat, g, Matrix.Identity(4))

    def lathe(self, mat, rz, at=(0, 0, 0), rot=(0, 0, 0), sides=24):
        """Spin a list of (radius, height) points about the local y axis."""
        g = bmesh.new()
        rings = []
        for r, y in rz:
            ring = [g.verts.new((math.cos(a) * r, y, math.sin(a) * r)) for a in (i * 2 * math.pi / sides for i in range(sides))]
            rings.append(ring)
        for r0, r1 in zip(rings, rings[1:]):
            for i in range(sides):
                j = (i + 1) % sides
                try:
                    g.faces.new((r0[i], r0[j], r1[j], r1[i]))
                except ValueError:
                    pass
        self._add(mat, g, self.place(at, rot))

    def finish(self, folder, preview_colours=None):
        """Build one object per material, export each, and return the objects."""
        objs = []
        for mat, b in self.parts.items():
            bmesh.ops.remove_doubles(b, verts=b.verts, dist=1e-5)
            bmesh.ops.recalc_face_normals(b, faces=b.faces)
            name = self.prefix + mat
            mesh = bpy.data.meshes.new(name)
            b.to_mesh(mesh)
            b.free()
            planar_uvs(mesh)
            for poly in mesh.polygons:
                poly.use_smooth = False
            # smooth only gentle bends: auto-smooth by angle
            obj = bpy.data.objects.new(name, mesh)
            bpy.context.scene.collection.objects.link(obj)
            smooth_by_angle(mesh, 40)
            export(obj, folder)
            objs.append(obj)
        self.parts = {}
        return objs


def smooth_by_angle(mesh, degrees):
    """Split normals at sharp edges so flat panels stay crisp and rounded parts stay smooth."""
    b = bmesh.new()
    b.from_mesh(mesh)
    sharp = math.radians(degrees)
    bmesh.ops.split_edges(b, edges=[e for e in b.edges if e.is_manifold and e.calc_face_angle(0) > sharp])
    b.to_mesh(mesh)
    b.free()
    for poly in mesh.polygons:
        poly.use_smooth = True
    mesh.update()


def planar_uvs(mesh):
    uv = mesh.uv_layers.new(name="UVMap")
    for poly in mesh.polygons:
        n = poly.normal
        ax = max(range(3), key=lambda i: abs(n[i]))
        for li in poly.loop_indices:
            p = mesh.vertices[mesh.loops[li].vertex_index].co
            uv.data[li].uv = (p.y, p.z) if ax == 0 else (p.x, p.z) if ax == 1 else (p.x, p.y)


def export(obj, folder):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    path = os.path.join(folder, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={'MESH'},
                             mesh_smooth_type='OFF', axis_forward='-Z', axis_up='Y',
                             apply_scale_options='FBX_SCALE_ALL', bake_space_transform=True,
                             add_leaf_bones=False, bake_anim=False)
    print("wrote %s: %d verts" % (path, len(obj.data.vertices)))


COLOURS = {"Paint": (0.6, 0.05, 0.04), "Red": (0.6, 0.05, 0.04), "Dark": (0.04, 0.04, 0.045), "Steel": (0.55, 0.57, 0.6),
           "Glass": (0.15, 0.25, 0.3), "Seat": (0.08, 0.09, 0.12), "Yellow": (0.9, 0.65, 0.05), "Lamp": (1.0, 0.9, 0.6),
           "Rubber": (0.03, 0.03, 0.03), "Iron": (0.2, 0.2, 0.22),
           "Velvet": (0.3, 0.02, 0.09), "Gold": (0.83, 0.62, 0.18), "Wood": (0.18, 0.08, 0.04), "Felt": (0.03, 0.3, 0.12),
           "Pad": (0.05, 0.05, 0.06)}


def preview(objs_with_offsets, path, cam_at, cam_look, lens=35):
    """Render the given (object, unity offset) pairs with simple colours."""
    mats = {}
    for obj, off in objs_with_offsets:
        key = next((k for k in COLOURS if obj.name.endswith(k)), "Steel")
        if key not in mats:
            m = bpy.data.materials.new(key)
            m.use_nodes = True
            bsdf = m.node_tree.nodes["Principled BSDF"]
            bsdf.inputs["Base Color"].default_value = COLOURS[key] + (1,)
            bsdf.inputs["Roughness"].default_value = 0.1 if key == "Glass" else 0.45
            if key in ("Steel", "Iron"):
                bsdf.inputs["Metallic"].default_value = 0.8
            mats[key] = m
        obj.data.materials.append(mats[key])
        obj.location = to_blender(off)
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 48
    scene.render.resolution_x, scene.render.resolution_y = 1600, 900
    world = bpy.data.worlds.new("W")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.62, 0.72, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.8
    scene.world = world
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", 'SUN'))
    sun.data.energy = 4
    sun.rotation_euler = (math.radians(45), math.radians(10), math.radians(35))
    scene.collection.objects.link(sun)
    ground = bpy.data.meshes.new("Ground")
    ground.from_pydata([(-60, -60, 0), (60, -60, 0), (60, 60, 0), (-60, 60, 0)], [], [(0, 1, 2, 3)])
    g = bpy.data.objects.new("Ground", ground)
    scene.collection.objects.link(g)
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    cam.data.lens = lens
    cam.location = to_blender(cam_at)
    direction = to_blender(cam_look) - to_blender(cam_at)
    cam.rotation_euler = direction.to_track_quat('-Z', 'Y').to_euler()
    scene.collection.objects.link(cam)
    scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def args():
    a = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
    folder = a[0] if a else "/tmp"
    os.makedirs(folder, exist_ok=True)
    return folder, (a[1] if len(a) > 1 else None)
