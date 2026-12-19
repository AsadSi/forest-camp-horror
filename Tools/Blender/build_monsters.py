"""
Builds the four camp creatures as low-poly, flat-shaded models and exports one FBX each.

Run from the repo root:
    blender -b --factory-startup --python Tools/Blender/build_monsters.py

Every creature is a hierarchy of parts whose origins sit at their joints
(Neck, ShoulderL/R, HipL/R, ...). Unity swings these parts procedurally
(see MonsterAnimator.cs), so no skeleton or animation clips are needed.
Models face -Y in Blender, which the exporter turns into +Z (forward) in Unity.
"""
import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

OUT_DIR = os.path.join(os.getcwd(), "Assets", "Art", "Monsters")

# Palette of the silhouette style. Names matter: Unity maps materials by name.
PALETTE = {
    "Silhouette": (0.012, 0.013, 0.017, 1),  # near black body
    "Rag": (0.03, 0.025, 0.02, 1),           # rotted cloth
    "Mask": (0.36, 0.34, 0.31, 1),           # pale blank face
    "Bone": (0.58, 0.54, 0.46, 1),
    "Pale": (0.36, 0.40, 0.38, 1),           # waterlogged skin
    "Hair": (0.006, 0.007, 0.008, 1),
    "Bark": (0.03, 0.022, 0.016, 1),
    "Eye": (1.0, 0.55, 0.15, 1),             # glowing ember eyes
}


# ---------------------------------------------------------------- helpers

def reset_scene():
    bpy.ops.wm.read_factory_settings(use_empty=True)


def material(name):
    mat = bpy.data.materials.get(name)
    if mat:
        return mat
    mat = bpy.data.materials.new(name)
    mat.use_nodes = True
    bsdf = mat.node_tree.nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = PALETTE[name]
    bsdf.inputs["Roughness"].default_value = 0.9
    if name == "Eye":
        bsdf.inputs["Emission Color"].default_value = PALETTE[name]
        bsdf.inputs["Emission Strength"].default_value = 4.0
    return mat


class Part:
    """A mesh object whose origin is the joint it rotates around."""

    def __init__(self, name, joint, parent=None):
        self.bm = bmesh.new()
        self.name = name
        self.joint = Vector(joint)
        self.parent = parent
        self.mats = []

    def _mat_index(self, mat):
        if mat not in self.mats:
            self.mats.append(mat)
        return self.mats.index(mat)

    def _add(self, geom_verts, mat, jitter, rng):
        idx = self._mat_index(mat)
        verts = [v for v in geom_verts if isinstance(v, bmesh.types.BMVert)]
        faces = {f for v in verts for f in v.link_faces}
        for f in faces:
            f.material_index = idx
        if jitter > 0:
            for v in verts:
                v.co += Vector((rng.uniform(-1, 1), rng.uniform(-1, 1), rng.uniform(-1, 1))) * jitter

    def limb(self, a, b, r1, r2, mat="Silhouette", seg=6, jitter=0.0, rng=None):
        """Tapered cylinder from point a to point b (world space)."""
        a, b = Vector(a), Vector(b)
        d = b - a
        res = bmesh.ops.create_cone(self.bm, cap_ends=True, segments=seg, radius1=r1, radius2=r2, depth=d.length)
        rot = d.to_track_quat("Z", "Y").to_matrix().to_4x4()
        m = Matrix.Translation((a + b) / 2 - self.joint) @ rot
        bmesh.ops.transform(self.bm, matrix=m, verts=res["verts"])
        self._add(res["verts"], mat, jitter, rng or random.Random(0))

    def blob(self, center, size, mat="Silhouette", seg=8, rings=6, jitter=0.0, rng=None, rot=(0, 0, 0)):
        """Squashed low-poly sphere."""
        res = bmesh.ops.create_uvsphere(self.bm, u_segments=seg, v_segments=rings, radius=1.0)
        m = (Matrix.Translation(Vector(center) - self.joint)
             @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
             @ Matrix.Diagonal(Vector(size)).to_4x4())
        bmesh.ops.transform(self.bm, matrix=m, verts=res["verts"])
        self._add(res["verts"], mat, jitter, rng or random.Random(0))

    def box(self, center, size, mat="Silhouette", rot=(0, 0, 0), taper=1.0):
        """Box, optionally tapered toward +Z (taper = top size / bottom size)."""
        res = bmesh.ops.create_cube(self.bm, size=1.0)
        for v in res["verts"]:
            if v.co.z > 0:
                v.co.x *= taper
                v.co.y *= taper
        m = (Matrix.Translation(Vector(center) - self.joint)
             @ Matrix.Rotation(rot[2], 4, "Z") @ Matrix.Rotation(rot[1], 4, "Y") @ Matrix.Rotation(rot[0], 4, "X")
             @ Matrix.Diagonal(Vector(size)).to_4x4())
        bmesh.ops.transform(self.bm, matrix=m, verts=res["verts"])
        self._add(res["verts"], mat, 0, None)

    def build(self, collection):
        mesh = bpy.data.meshes.new(self.name)
        self.bm.normal_update()
        self.bm.to_mesh(mesh)
        self.bm.free()
        for m in self.mats:
            mesh.materials.append(material(m))
        for p in mesh.polygons:
            p.use_smooth = False  # faceted look
        obj = bpy.data.objects.new(self.name, mesh)
        collection.objects.link(obj)
        obj.location = self.joint
        return obj


def assemble(name, parts):
    """parts: list of Part. Parent each to its .parent (by name), keeping world positions."""
    col = bpy.data.collections.new(name)
    bpy.context.scene.collection.children.link(col)
    root = bpy.data.objects.new(name, None)
    col.objects.link(root)
    objs = {}
    for p in parts:
        objs[p.name] = (p.build(col), p.parent)
    bpy.context.view_layer.update()
    for pname, (obj, parent) in objs.items():
        par = objs[parent][0] if parent else root
        obj.parent = par
        obj.matrix_parent_inverse = par.matrix_world.inverted()  # keep the part where it is
    bpy.context.view_layer.update()
    return root


def export(root, filename):
    bpy.ops.object.select_all(action="DESELECT")
    root.select_set(True)
    for c in root.children_recursive:
        c.select_set(True)
    bpy.context.view_layer.update()
    os.makedirs(OUT_DIR, exist_ok=True)
    bpy.ops.export_scene.fbx(
        filepath=os.path.join(OUT_DIR, filename),
        use_selection=True,
        object_types={"EMPTY", "MESH"},
        apply_unit_scale=True,
        apply_scale_options="FBX_SCALE_UNITS",
        axis_forward="-Z",
        axis_up="Y",
        mesh_smooth_type="FACE",
        add_leaf_bones=False,
    )


# ---------------------------------------------------------------- creatures
# Coordinates: Z up, character faces -Y, X = its left/right (+X = character's left side).

def counselor():
    """Very tall, thin camp counselor in rotted rags; blank stretched face; arms far too long."""
    rng = random.Random(1)
    hip, shoulder = 1.55, 2.5
    body = Part("Body", (0, 0, hip))
    body.box((0, 0, 2.05), (0.42, 0.24, 0.95), taper=1.35)                       # chest widening to shoulders
    body.blob((0, 0, 1.58), (0.22, 0.15, 0.14))                                    # pelvis
    body.limb((0, 0, 1.75), (0, 0, 1.25), 0.32, 0.36, "Rag", seg=9, jitter=0.07, rng=rng)  # torn shirt hem
    body.limb((0, 0.02, 2.5), (0, -0.02, 2.72), 0.05, 0.045)                       # neck
    head = Part("Head", (0, -0.02, 2.72), "Body")
    head.blob((0, -0.03, 2.9), (0.12, 0.13, 0.19))
    head.blob((0, -0.11, 2.9), (0.09, 0.05, 0.15), "Mask", jitter=0.008, rng=rng)  # blank face
    parts = [body, head]
    for side, s in (("L", 1), ("R", -1)):
        arm = Part("Arm" + side, (s * 0.3, 0, shoulder), "Body")
        arm.limb((s * 0.3, 0, shoulder), (s * 0.4, -0.02, 1.6), 0.055, 0.04)
        arm.limb((s * 0.4, -0.02, 1.6), (s * 0.43, -0.06, 0.95), 0.04, 0.03)
        for i, dx in enumerate((-0.03, 0, 0.03)):
            arm.limb((s * 0.43, -0.06, 0.95), (s * (0.43 + dx * 2), -0.1 - 0.02 * i, 0.6), 0.012, 0.004)
        leg = Part("Leg" + side, (s * 0.1, 0, hip), "Body")
        leg.limb((s * 0.1, 0, hip), (s * 0.12, 0.02, 0.8), 0.06, 0.045)
        leg.limb((s * 0.12, 0.02, 0.8), (s * 0.12, 0.0, 0.06), 0.045, 0.035)
        leg.box((s * 0.12, -0.08, 0.04), (0.08, 0.24, 0.07))
        parts += [arm, leg]
    return assemble("Counselor", parts)


def rootback():
    """Wet bark and roots. Stands still like a dead stump, then runs on all fours."""
    rng = random.Random(2)
    body = Part("Body", (0, 0, 1.0))
    # Long gnarled trunk lying along Y (front = -Y).
    body.limb((0, 0.9, 1.05), (0, -0.7, 1.15), 0.33, 0.27, "Bark", seg=7, jitter=0.06, rng=rng)
    for i in range(7):  # splinters along the back
        y = -0.5 + i * 0.22
        body.limb((rng.uniform(-0.1, 0.1), y, 1.3), (rng.uniform(-0.25, 0.25), y + rng.uniform(-0.2, 0.2), 1.6 + rng.uniform(0, 0.35)),
                  0.05, 0.005, "Bark", seg=4)
    head = Part("Head", (0, -0.75, 1.15), "Body")
    head.blob((0, -0.95, 1.12), (0.2, 0.26, 0.18), "Bark", jitter=0.03, rng=rng)
    for x, z in ((-0.08, 1.15), (0.08, 1.15)):
        head.blob((x, -1.16, z), (0.025, 0.02, 0.025), "Eye", seg=6, rings=4)
    for i in range(6):  # root antlers
        a = (i / 5 - 0.5) * 1.6
        head.limb((0, -0.9, 1.25), (math.sin(a) * 0.45, -0.85 + rng.uniform(-0.1, 0.15), 1.75 + rng.uniform(0, 0.25)), 0.035, 0.005, "Bark", seg=4)
    parts = [body, head]
    for name, x, y in (("ArmL", 0.28, -0.55), ("ArmR", -0.28, -0.55), ("LegL", 0.28, 0.65), ("LegR", -0.28, 0.65)):
        leg = Part(name, (x, y, 1.0), "Body")
        kx = x * 1.9
        leg.limb((x, y, 1.0), (kx, y - 0.05, 0.7), 0.07, 0.05, "Bark", seg=5)
        leg.limb((kx, y - 0.05, 0.7), (x * 1.5, y - 0.15, 0.02), 0.05, 0.02, "Bark", seg=5)
        for k in (-1, 0, 1):  # root toes
            leg.limb((x * 1.5, y - 0.15, 0.05), (x * 1.5 + k * 0.15, y - 0.3, 0.0), 0.02, 0.004, "Bark", seg=4)
        parts.append(leg)
    return assemble("Rootback", parts)


def drowned():
    """Pale, swollen, waterlogged; very long fingers; wet hair hides the face."""
    rng = random.Random(3)
    hip, shoulder = 1.05, 1.9
    body = Part("Body", (0, 0, hip))
    body.blob((0, 0, 1.5), (0.34, 0.27, 0.48), "Pale", seg=9, rings=7, jitter=0.03, rng=rng)  # bloated torso
    body.blob((0, 0, 1.08), (0.24, 0.18, 0.14), "Pale")
    head = Part("Head", (0, -0.02, 1.98), "Body")
    head.blob((0, -0.03, 2.13), (0.14, 0.15, 0.17), "Pale")
    # Hair: a ragged skirt hanging from the crown down to the chest, covering the face.
    head.limb((0, -0.02, 2.32), (0, -0.06, 1.55), 0.08, 0.24, "Hair", seg=10, jitter=0.03, rng=rng)
    parts = [body, head]
    for side, s in (("L", 1), ("R", -1)):
        arm = Part("Arm" + side, (s * 0.32, 0, shoulder), "Body")
        arm.limb((s * 0.32, 0, shoulder), (s * 0.45, -0.05, 1.3), 0.075, 0.06, "Pale")
        arm.limb((s * 0.45, -0.05, 1.3), (s * 0.5, -0.1, 0.78), 0.06, 0.045, "Pale")
        for i in range(4):
            fx = s * (0.47 + i * 0.025)
            arm.limb((fx, -0.12, 0.78), (fx + s * 0.02, -0.16 - i * 0.01, 0.38), 0.014, 0.004, "Pale", seg=4)
        leg = Part("Leg" + side, (s * 0.14, 0, hip), "Body")
        leg.limb((s * 0.14, 0, hip), (s * 0.17, 0.02, 0.55), 0.11, 0.08, "Pale")
        leg.limb((s * 0.17, 0.02, 0.55), (s * 0.17, 0, 0.05), 0.075, 0.06, "Pale")
        leg.box((s * 0.17, -0.07, 0.04), (0.12, 0.26, 0.07), "Pale")
        parts += [arm, leg]
    return assemble("Drowned", parts)


def antler_hollow():
    """Gaunt, skeletal, deer skull with broken antlers, ribcage showing."""
    rng = random.Random(4)
    hip, shoulder = 1.45, 2.25
    body = Part("Body", (0, 0, hip))
    body.box((0, 0, 1.85), (0.26, 0.16, 0.85), taper=1.15)
    for i in range(6):  # ribs
        z = 2.15 - i * 0.12
        w = 0.34 - abs(i - 2) * 0.02
        body.box((0, -0.06, z), (w, 0.08, 0.03), "Bone", rot=(0, 0, 0))
    body.limb((0, 0, 1.45), (0, 0, 2.35), 0.03, 0.03, "Bone", seg=4)  # spine
    body.blob((0, 0, 1.45), (0.17, 0.12, 0.1))
    head = Part("Head", (0, 0, 2.38), "Body")
    head.limb((0, 0, 2.38), (0, -0.03, 2.55), 0.04, 0.035)
    head.box((0, -0.12, 2.62), (0.16, 0.42, 0.16), "Bone", taper=0.6, rot=(math.radians(-80), 0, 0))  # long skull
    for x in (-0.05, 0.05):
        head.blob((x, -0.12, 2.66), (0.03, 0.02, 0.025), "Silhouette", seg=6, rings=4)  # eye sockets
    for s in (1, -1):  # antlers, one broken shorter
        top = 3.25 if s == 1 else 2.95
        head.limb((s * 0.05, 0, 2.66), (s * 0.3, 0.05, top), 0.025, 0.012, "Bone", seg=4)
        head.limb((s * 0.2, 0.03, 2.95), (s * 0.45, 0.0, 3.05), 0.015, 0.006, "Bone", seg=4)
        if s == 1:
            head.limb((s * 0.26, 0.04, 3.12), (s * 0.15, 0.1, 3.35), 0.012, 0.005, "Bone", seg=4)
    parts = [body, head]
    for side, s in (("L", 1), ("R", -1)):
        arm = Part("Arm" + side, (s * 0.2, 0, shoulder), "Body")
        arm.limb((s * 0.2, 0, shoulder), (s * 0.42, 0.02, 1.65), 0.035, 0.03)
        arm.limb((s * 0.42, 0.02, 1.65), (s * 0.46, -0.05, 1.0), 0.03, 0.02)
        for i in range(3):
            arm.limb((s * 0.46, -0.05, 1.0), (s * (0.44 + i * 0.03), -0.09, 0.78), 0.01, 0.003, "Bone", seg=4)
        leg = Part("Leg" + side, (s * 0.1, 0, hip), "Body")
        leg.limb((s * 0.1, 0, hip), (s * 0.16, -0.12, 0.8), 0.045, 0.035)    # knees bent forward, like a hind leg
        leg.limb((s * 0.16, -0.12, 0.8), (s * 0.15, 0.08, 0.3), 0.035, 0.025)
        leg.limb((s * 0.15, 0.08, 0.3), (s * 0.15, -0.02, 0.02), 0.025, 0.03, "Bone")  # hoof
        parts += [arm, leg]
    return assemble("AntlerHollow", parts)


def main():
    builders = {"Counselor.fbx": counselor, "Rootback.fbx": rootback, "Drowned.fbx": drowned, "AntlerHollow.fbx": antler_hollow}
    for filename, fn in builders.items():
        reset_scene()
        root = fn()
        export(root, filename)
        print("exported", filename)


main()
