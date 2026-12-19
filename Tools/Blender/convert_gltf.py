"""
Converts downloaded glTF models to FBX for Unity (the project has no glTF importer).

Run from the repo root:
    blender -b --factory-startup --python Tools/Blender/convert_gltf.py -- <folder with unzipped models>

Each subfolder <Name>/ holding a scene.gltf becomes Assets/Art/Scenery/<Name>.fbx; its colour and
normal maps are copied to Assets/Art/Scenery/Textures/<Name>/ (the Unity builder makes the materials). Models are recentred so their origin sits at the bottom centre, which is
what the Unity scene builder expects when it places and scales them.

Shrink large downloaded textures first (they are often 2048-4096 px). On macOS, only the big ones:
    find <folder> -path '*/textures/*' -size +1000k -exec sips -Z 1024 {} \;
"""
import os
import sys

import bpy
from mathutils import Vector

src = sys.argv[sys.argv.index("--") + 1]
out_dir = os.path.join(os.getcwd(), "Assets", "Art", "Scenery")
os.makedirs(out_dir, exist_ok=True)

for name in sorted(os.listdir(src)):
    folder = os.path.join(src, name)
    gltf = os.path.join(folder, "scene.gltf")
    if not os.path.isfile(gltf):
        continue
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=gltf)

    meshes = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    bpy.context.view_layer.update()
    # World-space bounds of everything imported.
    lo = Vector((1e9, 1e9, 1e9))
    hi = Vector((-1e9, -1e9, -1e9))
    for o in meshes:
        for c in o.bound_box:
            w = o.matrix_world @ Vector(c)
            lo = Vector(map(min, lo, w))
            hi = Vector(map(max, hi, w))

    # Put everything under one root whose origin is the bottom centre of the model.
    root = bpy.data.objects.new(name, None)
    bpy.context.scene.collection.objects.link(root)
    pivot = Vector(((lo.x + hi.x) / 2, (lo.y + hi.y) / 2, lo.z))
    for o in bpy.context.scene.objects:
        if o.parent is None and o is not root:
            world = o.matrix_world.copy()
            o.parent = root
            o.matrix_world = world
    for o in root.children:
        o.location -= pivot

    bpy.ops.object.select_all(action="SELECT")
    path = os.path.join(out_dir, name + ".fbx")
    bpy.ops.export_scene.fbx(filepath=path, use_selection=True, object_types={"EMPTY", "MESH"},
                             apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS",
                             axis_forward="-Z", axis_up="Y", path_mode="STRIP",
                             mesh_smooth_type="FACE", add_leaf_bones=False)
    size = hi - lo
    import shutil
    tex_out = os.path.join(out_dir, "Textures", name)
    os.makedirs(tex_out, exist_ok=True)
    for f in os.listdir(os.path.join(folder, "textures")):
        if "_baseColor" in f or "_normal" in f:
            shutil.copy2(os.path.join(folder, "textures", f), tex_out)
    print(f"converted {name}: {size.x:.2f} x {size.y:.2f} x {size.z:.2f} m -> {path}")
