"""Check projected geometry for every pose in the saved Blender scene."""

import sys

import bpy
import numpy as np

scene = bpy.context.scene
assert scene.camera and scene.camera.data.type == "ORTHO"
assert scene.frame_end == 32 * len(scene.collection.children)
cache = {}
dg = bpy.context.evaluated_depsgraph_get()
bad = []
for i, col in enumerate(scene.collection.children):
    objs = [ob for ob in col.objects if ob.type in ("CURVE", "MESH")]
    assert objs, col.name
    margin = 1.0
    for frame in range(i * 32 + 1, i * 32 + 33):
        scene.frame_set(frame)
        view = scene.camera.matrix_world.inverted()
        ortho = scene.camera.data.ortho_scale
        bounds = np.zeros(2)
        for ob in objs:
            if ob.name not in cache:
                evaluated = ob.evaluated_get(dg)
                mesh = evaluated.to_mesh()
                v = np.empty(len(mesh.vertices) * 3, dtype=np.float32)
                mesh.vertices.foreach_get("co", v)
                evaluated.to_mesh_clear()
                assert v.size, ob.name
                cache[ob.name] = v.reshape((-1, 3))
            mat = np.array(view @ ob.matrix_world, dtype=np.float32)[:2]
            xy = (mat[:, :3] @ cache[ob.name].T + mat[:, 3:4]) / ortho
            bounds = np.maximum(bounds, np.abs(xy).max(axis=1))
        margin = min(margin, 0.5 - bounds.max())
        if not np.isfinite(bounds).all() or bounds.max() >= 0.498:
            bad.append((frame, col.name, bounds.tolist()))
    print(col.name, "minimum margin at 256 px", round(margin * 256, 2))
print("Poses", scene.frame_end, "out of bounds", len(bad), bad[:30])
if bad:
    sys.exit(1)
