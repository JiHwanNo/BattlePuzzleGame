"""Build the little pirate crew with Blender 4.5. Run in a fresh background Blender."""

import argparse
import math
import sys
from math import cos, pi, sin
from pathlib import Path

import bmesh
import bpy
from mathutils import Vector

CREW = (
    "Scout",
    "Cutlass",
    "Helm",
    "Lantern",
    "Bomber",
    "Barrel",
    "Gunner",
    "Hook",
    "Drummer",
    "Anchor",
    "Diver",
    "Coral",
    "Claw",
    "Potion",
    "Banner",
    "Moon",
    "Coin",
    "Chest",
    "King",
)
COLORS = {
    "ivory": "FFDBA7",
    "white": "FFF4D6",
    "socket": "351919",
    "pupil": "FF7804",
    "red": "E21C34",
    "wine": "950F29",
    "navy": "2C3683",
    "blue": "234CD0",
    "indigo": "3C2B87",
    "gold": "FFA607",
    "lemon": "FFD33B",
    "black": "292135",
    "dark": "151328",
    "brown": "883B1C",
    "wood": "C66522",
    "iron": "4958A4",
    "steel": "C7D9FF",
    "mint": "4FFFD0",
    "foam": "ADEFD0",
    "glass": "5ECDE5",
    "teal": "007387",
    "aqua": "05C4D0",
    "orange": "FF7808",
    "pink": "EA087A",
    "violet": "8827D4",
    "grape": "511C83",
    "light": "FFE15D",
    "cherry": "EB2225",
}
MATS = {}
CACHE = {}


def linear(code):
    return tuple((int(code[i : i + 2], 16) / 255) ** 2.2 for i in (0, 2, 4)) + (1,)


def material(name):
    if name in MATS:
        return MATS[name]
    m = bpy.data.materials.new(name)
    m.use_nodes = True
    p = m.node_tree.nodes.get("Principled BSDF")
    color = linear(COLORS[name])
    m.diffuse_color = color
    p.inputs["Base Color"].default_value = color
    p.inputs["Roughness"].default_value = 0.31
    p.inputs["Specular IOR Level"].default_value = 0.28
    if name in ("gold", "lemon", "steel", "iron"):
        p.inputs["Metallic"].default_value = 0.48
        p.inputs["Roughness"].default_value = 0.245
    if name in ("socket", "dark"):
        p.inputs["Roughness"].default_value = 0.62
        p.inputs["Specular IOR Level"].default_value = 0.06
    if name in ("pupil", "light", "mint", "foam", "violet", "pink", "ivory"):
        p.inputs["Emission Color"].default_value = color
        p.inputs["Emission Strength"].default_value = {
            "pupil": 1.38,
            "light": 1.6,
            "mint": 0.45,
            "foam": 0.35,
            "ivory": 0.14,
        }.get(name, 0.18)
    MATS[name] = m
    return m


def add(parent, name, data=None, loc=(0, 0, 0), color=None):
    ob = bpy.data.objects.new(name, data)
    collection.objects.link(ob)
    ob.parent = parent
    ob.location = loc
    if data is None:
        ob.empty_display_type = "PLAIN_AXES"
        ob.empty_display_size = 0.12
    if color:
        if not data.materials:
            data.materials.append(material(color))
        ob.material_slots[0].link = "OBJECT"
        ob.material_slots[0].material = material(color)
    return ob


def mesh(name, verts, faces, smooth=True):
    data = bpy.data.meshes.new(name)
    data.from_pydata(verts, [], faces)
    data.update()
    if smooth:
        data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
    return data


def ball(parent, name, loc, size, color, tilt=0):
    if "Sphere" not in CACHE:
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=40, v_segments=24, radius=1)
        data = bpy.data.meshes.new("Pearl")
        bm.to_mesh(data)
        bm.free()
        data.polygons.foreach_set("use_smooth", [True] * len(data.polygons))
        CACHE["Sphere"] = data
    ob = add(parent, name, CACHE["Sphere"], loc, color)
    ob.scale = (size,) * 3 if isinstance(size, (int, float)) else size
    ob.rotation_euler.y = tilt
    return ob


def stem(parent, name, start, end, radius, color):
    a, b = Vector(start), Vector(end)
    ob = ball(parent, name, (a + b) * 0.5, (radius, radius, (a - b).length * 0.5 + radius * 0.54), color)
    ob.rotation_euler = (a - b).to_track_quat("Z", "Y").to_euler()
    return ob


def bevel(ob, width):
    if width:
        mod = ob.modifiers.new("Rounded edges", "BEVEL")
        mod.width = width
        mod.segments = 4
        mod.harden_normals = True
        ob.modifiers.new("Clean normals", "WEIGHTED_NORMAL")
    return ob


def disc(parent, name, loc, radius, depth, color, front=True, edge=0.025):
    key = ("Disc", radius, depth)
    if key not in CACHE:
        circle = [(radius * cos(i * pi / 32), radius * sin(i * pi / 32)) for i in range(64)]
        rings = [(x, y, z) for z in (-depth / 2, depth / 2) for x, y in circle]
        faces = [(i, (i + 1) % 64, (i + 1) % 64 + 64, i + 64) for i in range(64)]
        faces.extend([tuple(reversed(range(64))), tuple(range(64, 128))])
        CACHE[key] = mesh(name, rings, faces, False)
        for i in range(64):
            CACHE[key].polygons[i].use_smooth = True
    ob = add(parent, name, CACHE[key], loc, color)
    if front:
        ob.rotation_euler.x = pi / 2
    return bevel(ob, edge)


def ring(parent, name, loc, r, tube, color, front=True):
    key = ("Ring", r, tube)
    if key not in CACHE:
        vertices, faces = [], []
        for i in range(56):
            for j in range(16):
                a, b = i * pi / 28, j * pi / 8
                d = r + tube * cos(b)
                vertices.append((d * cos(a), d * sin(a), tube * sin(b)))
                k, l = i * 16 + j, i * 16 + (j + 1) % 16
                faces.append((k, (k + 16) % 896, (l + 16) % 896, l))
        CACHE[key] = mesh(name, vertices, faces)
    ob = add(parent, name, CACHE[key], loc, color)
    if front:
        ob.rotation_euler.x = pi / 2
    return ob


def line(parent, name, path, radius, color, loop=False):
    data = bpy.data.curves.new(name, "CURVE")
    data.dimensions = "3D"
    data.resolution_u = 8
    data.bevel_depth = radius
    data.bevel_resolution = 4
    data.use_fill_caps = True
    spline = data.splines.new("BEZIER")
    spline.bezier_points.add(len(path) - 1)
    for point, xyz in zip(spline.bezier_points, path):
        point.co = xyz
        point.handle_left_type = point.handle_right_type = "AUTO"
    spline.use_cyclic_u = loop
    return add(parent, name, data, color=color)


def plate(parent, name, loc, outline, depth, color, edge=0.035):
    # Outline in the XZ plane, extruded along local Y.
    n = len(outline)
    if (
        sum(
            x * outline[(i + 1) % n][1] - z * outline[(i + 1) % n][0] for i, (x, z) in enumerate(outline)
        )
        < 0
    ):
        outline = list(reversed(outline))
    verts = [(x, y, z) for y in (-depth / 2, depth / 2) for x, z in outline]
    faces = [tuple(range(n)), tuple(reversed(range(n, 2 * n)))]
    faces += [(i, i + n, (i + 1) % n + n, (i + 1) % n) for i in range(n)]
    return bevel(add(parent, name, mesh(name, verts, faces, False), loc, color), edge)


def skull(head, ghost):
    # Join the three small teeth into a single smooth, sculptable cranium.
    tint = "foam" if ghost else "ivory"
    if "Skull" not in CACHE:
        bm = bmesh.new()
        for x, z, s in [(0, 0, (0.935, 0.775, 0.746))] + [
            (x, -0.576, (0.181, 0.188, 0.169)) for x in (-0.267, 0, 0.267)
        ]:
            verts = bmesh.ops.create_uvsphere(bm, u_segments=64, v_segments=40, radius=1)["verts"]
            for v in verts:
                v.co = (v.co.x * s[0] + x, v.co.y * s[1] - (0.416 if z else 0), v.co.z * s[2] + z)
        data = bpy.data.meshes.new("Skull")
        bm.to_mesh(data)
        bm.free()
        ob = add(head, "Skull", data, color=tint)
        bpy.context.view_layer.objects.active = ob
        data.remesh_voxel_size = 0.023
        bpy.ops.object.voxel_remesh()
        mod = ob.modifiers.new("Polish", "SMOOTH")
        mod.factor, mod.iterations = 0.68, 6
        bpy.ops.object.modifier_apply(modifier=mod.name)
        ob.data.polygons.foreach_set("use_smooth", [True] * len(ob.data.polygons))
        CACHE["Skull"] = ob.data
    else:
        add(head, "Skull", CACHE["Skull"], color=tint)
    for sign in (-1, 1):
        # Project a tapered, tilted socket over the skull's double curvature.
        pts = []
        for i in range(64):
            a = 2 * pi * i / 64
            u, v = cos(a), sin(a)
            x = 0.367 + 0.255 * u
            z = -0.092 + 0.107 * u + (0.054 if v > 0 else 0.276) * v
            pts.append((sign * x, z))
        patch(head, "Eye socket", pts, "socket", 0.012)
        x, z = sign * 0.307, -0.163
        ball(head, "Ember", (x, surface(x, z) - 0.017, z), (0.067, 0.046, 0.071), "pupil")
    patch(
        head,
        "Nose",
        [
            (-0.117, -0.391),
            (-0.104, -0.34),
            (-0.032, -0.257),
            (0, -0.249),
            (0.032, -0.257),
            (0.104, -0.34),
            (0.117, -0.391),
            (0.08, -0.419),
            (0, -0.383),
            (-0.08, -0.419),
        ],
        "socket",
        0.012,
    )


def surface(x, z):
    return -0.775 * math.sqrt(max(0.001, 1 - (x / 0.935) ** 2 - (z / 0.746) ** 2))


def patch(parent, name, points, color, offset):
    n = len(points)
    cx, cz = (sum(p[i] for p in points) / n for i in (0, 1))
    verts = [(cx, surface(cx, cz) - offset, cz)]
    faces = []
    for j in range(1, 10):
        for i, (x, z) in enumerate(points):
            u, v = cx + (x - cx) * j / 9, cz + (z - cz) * j / 9
            verts.append((u, surface(u, v) - offset, v))
            a, b = 1 + (j - 1) * n + i, 1 + (j - 1) * n + (i + 1) % n
            faces.append((0, a, b) if j == 1 else (a - n, a, b, b - n))
    if points[0][0] < cx:
        faces = [f[::-1] for f in faces]
    return add(parent, name, mesh(name, verts, faces), color=color)


def bones(parent, pos, size=1, tint="white"):
    root = add(parent, "Crossbones", loc=pos)
    root.scale = (size,) * 3
    for sign in (-1, 1):
        stem(root, "Bone", (-0.205, 0, -sign * 0.137), (0.205, 0, sign * 0.137), 0.042, tint)
        for side in (-1, 1):
            for d in (-1, 1):
                ball(
                    root,
                    "Knuckle",
                    (side * 0.205 + d * 0.022, 0, sign * (side * 0.137 - d * 0.035)),
                    0.049,
                    tint,
                )


def bandana(head, tint):
    # A hemisphere with a rolled seam follows the head instead of hiding the eyes.
    verts, faces = [], []
    for j in range(21):
        a = 0.255 + (pi / 2 - 0.255) * j / 20
        for i in range(64):
            b = i * pi / 32
            x = 0.997 * cos(a) * cos(b)
            verts.append((x, 0.847 * cos(a) * sin(b), 0.817 * sin(a) + 0.032 + 0.082 * x))
            if j:
                k, l = j * 64 + i, j * 64 + (i + 1) % 64
                faces.append((k - 64, l - 64, l, k))
    add(head, "Bandana", mesh("Silk", verts, faces), color=tint)
    line(head, "Hem", verts[:64:4], 0.024, tint, True)
    ball(head, "Knot", (-0.91, -0.276, 0.131), 0.17, tint)
    for i, (z, rot) in enumerate(((0.226, 0.219), (-0.087, -0.493))):
        ball(head, "Ribbon", (-1.17, -0.321, z), (0.321, 0.121, 0.133), tint, rot)


def hat(head, tint, king=False):
    ball(head, "Crown cloth", (0, 0.119, 0.472), (1.035, 0.76, 0.507), tint)
    brim = [
        (-1.134, 0.515),
        (-1.136, 0.65),
        (-1.032, 0.71),
        (-0.745, 0.699),
        (-0.391, 0.952),
        (-0.201, 1.033),
        (0, 1.058),
        (0.201, 1.033),
        (0.391, 0.952),
        (0.745, 0.699),
        (1.032, 0.71),
        (1.136, 0.65),
        (1.134, 0.515),
        (1.02, 0.263),
        (0.87, 0.177),
        (0.49, 0.277),
        (0, 0.319),
        (-0.49, 0.277),
        (-0.87, 0.177),
        (-1.02, 0.263),
    ]
    plate(head, "Tricorne", (0, -0.51, 0), brim, 0.53, tint, 0.09)
    line(head, "Gold braid", [(x, -0.746, z - 0.026) for x, z in brim[:13]], 0.062, "gold")
    if king:
        plate(
            head,
            "Royal crown",
            (0, -0.828, 0.78),
            [
                (-0.4, -0.18),
                (-0.53, 0.284),
                (-0.224, 0.112),
                (0, 0.478),
                (0.224, 0.112),
                (0.53, 0.284),
                (0.4, -0.18),
            ],
            0.144,
            "gold",
            0.049,
        )
        for x in (-1, 0, 1):
            ball(head, "Finial", (x * 0.485, -0.83, 1.033 if x else 1.171), 0.08, "lemon")
        ball(head, "Ruby", (0, -0.935, 0.818), (0.122, 0.072, 0.138), "red")
    elif tint == "grape":
        line(
            head,
            "Moon badge",
            [
                (0.062, -0.821, 0.835),
                (-0.138, -0.821, 0.694),
                (-0.069, -0.821, 0.525),
                (0.153, -0.821, 0.56),
            ],
            0.06,
            "gold",
        )
    else:
        bones(head, (0, -0.811, 0.637), 1.01)


def costume(head, kind):
    kerchief = {
        "Scout": "red",
        "Lantern": "blue",
        "Bomber": "red",
        "Barrel": "red",
        "Hook": "aqua",
        "Anchor": "teal",
        "Potion": "pink",
        "Coin": "black",
        "Chest": "red",
    }
    if kind in kerchief:
        bandana(head, kerchief[kind])
        if kind == "Anchor":
            bones(head, (0, -0.759, 0.466), 0.85)
    elif kind == "Cutlass":
        line(
            head,
            "Strap",
            [
                (0, 0.69, 0.34),
                (-0.87, 0.12, 0.282),
                (-0.773, -0.347, 0.29),
                (-0.45, -0.629, 0.259),
                (0.055, -0.77, 0.11),
                (0.54, -0.639, -0.059),
                (0.923, -0.142, -0.11),
                (0.813, 0.342, 0.052),
            ],
            0.071,
            "black",
            True,
        )
        ball(
            head, "Patch", (0.399, -0.688, -0.061), (0.316, 0.13, 0.331), "black"
        ).rotation_euler.z = 0.36
    elif kind in ("Drummer", "Banner"):
        ball(head, "Sailor cap", (0, 0, 0.68), (0.906, 0.732, 0.312), "white", -0.1)
        ball(head, "Peak", (0, -0.337, 0.421), (0.902, 0.684, 0.137), "navy", -0.1)
        ball(head, "Badge", (0, -0.716, 0.635), 0.137, "gold")
    elif kind == "Coral":
        for t in range(-3, 4):
            a = t * 0.38
            ball(
                head,
                "Scallop",
                (0.66 * sin(a), -0.197, 0.39 + 0.368 * cos(a)),
                (0.263, 0.587, 0.448),
                "orange",
                a * 0.69,
            )
        ball(head, "Helmet band", (0, -0.28, 0.384), (0.953, 0.657, 0.145), "gold")
    elif kind == "Diver":
        # Open face porthole, keeping the ember eyes readable.
        ball(head, "Diving bell", (0, 0.173, 0), (1.025, 0.82, 0.92), "teal")
        rim = ring(head, "Porthole", (0, -0.447, 0.007), 0.827, 0.092, "gold")
        rim.scale = (1.13, 0.971, 1)
        for s in (-1, 1):
            ball(head, "Valve", (s * 0.938, -0.044, 0.021), (0.179, 0.334, 0.328), "gold")
        disc(head, "Stem", (0, 0, 0.984), 0.1, 0.21, "gold", False)
        ring(head, "Valve wheel", (0, 0, 1.112), 0.29, 0.058, "gold", False)
        stem(head, "Spoke", (-0.28, 0, 1.112), (0.28, 0, 1.112), 0.045, "gold")
    else:
        color = {"Claw": "cherry", "Banner": "navy", "Moon": "grape", "King": "black"}.get(
            kind, "indigo"
        )
        hat(head, color, kind == "King")
        if kind == "Claw":
            for s in (-1, 1):
                line(
                    head,
                    "Antenna",
                    [(s * 0.53, 0, 0.804), (s * 0.66, 0, 1.101), (s * 0.536, 0, 1.237)],
                    0.055,
                    "red",
                )
                ball(head, "Tip", (s * 0.536, 0, 1.237), 0.065, "red")


def sword(grip, king):
    tint = "gold" if king else "steel"
    length = 1.15 if king else 0.9
    blade = [
        (-0.12, 0.09),
        (0.103, 0.051),
        (0.276, 0.291),
        (0.309, 0.553),
        (0.204, 0.832),
        (0.122, length),
        (0.037, 0.611),
        (-0.075, 0.378),
    ]
    plate(grip, "Cutlass", (0, 0, 0.02), blade, 0.127, tint, 0.039)
    ball(grip, "Guard", (0, 0, 0.081), (0.307, 0.122, 0.087), "gold")
    ball(grip, "Pommel", (0, 0, -0.22), 0.086, "gold")


def wheel(grip):
    ring(grip, "Helm", (0, 0, 0), 0.397, 0.082, "wood")
    ring(grip, "Trim", (0, -0.052, 0), 0.393, 0.03, "gold")
    for j in range(8):
        x, z = 0.541 * sin(j * pi / 4), 0.541 * cos(j * pi / 4)
        stem(grip, "Spoke", (0, 0, 0), (x, 0, z), 0.048, "wood")
        ball(grip, "Grip", (x, 0, z), 0.061, "gold")
    disc(grip, "Hub", (0, 0, 0), 0.161, 0.211, "gold")


def lantern(grip):
    ring(grip, "Handle", (0, 0, 0.358), 0.127, 0.044, "gold")
    for s in (-1, 1):
        ball(grip, "Hood", (0, 0, 0.202 * s), (0.295, 0.295, 0.095), "gold")
        stem(grip, "Rib", (s * 0.226, 0, -0.191), (s * 0.226, 0, 0.191), 0.023, "gold")
    ball(grip, "Glow", (0, 0, 0), 0.243, "light")
    ball(grip, "Cap", (0, 0, 0.284), 0.081, "gold")


def prop(grip, kind):
    if kind in ("Cutlass", "King"):
        sword(grip, kind == "King")
    elif kind == "Helm":
        wheel(grip)
    elif kind == "Lantern":
        lantern(grip)
    elif kind == "Bomber":
        ball(grip, "Bomb", (0, 0, 0), 0.448, "black")
        disc(grip, "Socket", (0, 0, 0.43), 0.134, 0.122, "gold", False)
        line(grip, "Wick", [(0, 0, 0.49), (0.142, 0, 0.492), (0.293, 0, 0.54)], 0.028, "brown")
        ball(grip, "Fire", (0.313, 0, 0.594), (0.097, 0.097, 0.183), "orange", 0.33)
        ball(grip, "Spark", (0.313, -0.08, 0.563), (0.069, 0.058, 0.104), "light", 0.33)
    elif kind == "Gunner":
        grip.rotation_euler.z = 0.53
        ball(grip, "Breech", (0, 0.262, 0), 0.382, "iron")
        disc(grip, "Cannon", (0, -0.047, 0), 0.386, 0.791, "navy", edge=0.067)
        ring(grip, "Muzzle", (0, -0.449, 0), 0.359, 0.094, "gold")
        disc(grip, "Bore", (0, -0.447, 0), 0.317, 0.035, "dark", edge=0.009)
        ring(grip, "Barrel band", (0, 0.18, 0), 0.377, 0.039, "gold")
    elif kind == "Hook":
        disc(grip, "Cuff", (0, 0, 0), 0.174, 0.152, "gold", False)
        line(
            grip,
            "Hook",
            [(0, 0, 0), (0.254, 0, 0.095), (0.339, 0, 0.336), (0.18, 0, 0.508), (0.025, 0, 0.396)],
            0.079,
            "steel",
        )
    elif kind == "Drummer":
        disc(grip, "Drum", (0, 0, 0), 0.447, 0.409, "red", False)
        for s in (-1, 1):
            ring(grip, "Snare", (0, 0, s * 0.196), 0.433, 0.047, "gold", False)
        disc(grip, "Drum skin", (0, 0, 0.215), 0.407, 0.035, "white", False, 0.009)
        for i in range(12):
            a, b = i * pi / 6, (i + 1) * pi / 6
            z = 0.156 * (-1) ** i
            stem(
                grip,
                "Cord",
                (0.45 * cos(a), 0.45 * sin(a), z),
                (0.45 * cos(b), 0.45 * sin(b), -z),
                0.022,
                "lemon",
            )
    elif kind == "Anchor":
        line(grip, "Flukes", [(-0.496, 0, -0.056), (0, 0, -0.418), (0.496, 0, -0.056)], 0.114, "iron")
        stem(grip, "Shaft", (0, 0, -0.409), (0, 0, 0.556), 0.102, "iron")
        stem(grip, "Stock", (-0.457, 0, 0.232), (0.457, 0, 0.232), 0.077, "steel")
        ring(grip, "Eye", (0, 0, 0.622), 0.134, 0.068, "iron")
        for s in (-1, 1):
            plate(
                grip,
                "Fluke",
                (s * 0.486, 0, -0.012),
                [(-0.165, 0), (0, 0.213), (0.165, 0)],
                0.179,
                "iron",
            )
    elif kind in ("Coral", "Moon", "Banner"):
        stem(grip, "Staff", (0, 0, -0.411), (0, 0, 1.18), 0.054, "gold")
        if kind == "Coral":
            line(
                grip,
                "Trident",
                [
                    (-0.31, 0, 1.08),
                    (-0.229, 0, 0.805),
                    (0, 0, 0.747),
                    (0.229, 0, 0.805),
                    (0.31, 0, 1.08),
                ],
                0.057,
                "gold",
            )
            for s in (-1, 0, 1):
                plate(
                    grip,
                    "Prong",
                    (s * 0.31, 0, 1.037 if s else 1.183),
                    [(-0.126, 0), (0, 0.243), (0.126, 0)],
                    0.127,
                    "gold",
                )
        elif kind == "Moon":
            line(
                grip,
                "Crescent",
                [
                    (0.1, 0, 1.409),
                    (-0.249, 0, 1.303),
                    (-0.318, 0, 0.998),
                    (-0.099, 0, 0.771),
                    (0.266, 0, 0.9),
                ],
                0.091,
                "gold",
            )
            ball(grip, "Moonstone", (0.078, -0.018, 1.1), 0.211, "violet")
        else:
            stem(grip, "Mast", (0, 0, 1.06), (0, 0, 2.45), 0.054, "gold")
            ball(grip, "Finial", (0, 0, 2.45), 0.11, "gold")
            plate(
                grip,
                "Colors",
                (0, 0.013, 1.627),
                [
                    (0, 0),
                    (-0.63, 0.079),
                    (-1.32, 0.04),
                    (-1.15, 0.36),
                    (-1.32, 0.718),
                    (-0.57, 0.79),
                    (0, 0.714),
                ],
                0.092,
                "black",
            )
            bones(grip, (-0.607, -0.048, 2.041), 1.32)
    elif kind == "Claw":
        ball(grip, "Claw", (0, 0, 0), (0.338, 0.267, 0.356), "cherry")
        for s in (-1, 1):
            ball(grip, "Pincer", (0.285, 0, s * 0.253), (0.365, 0.201, 0.126), "cherry", s * 0.238)
    elif kind == "Potion":
        ball(grip, "Potion", (0, 0, 0), (0.377, 0.36, 0.361), "pink")
        disc(grip, "Bottle", (0, 0, 0.32), 0.179, 0.236, "violet", False)
        ring(grip, "Lip", (0, 0, 0.414), 0.168, 0.04, "white", False)
        disc(grip, "Cork", (0, 0, 0.49), 0.133, 0.124, "wood", False)
        ball(grip, "Shine", (-0.137, -0.293, 0.149), (0.068, 0.029, 0.092), "white", 0.4)
    elif kind == "Coin":
        disc(grip, "Doubloon", (0, 0, 0), 0.435, 0.141, "gold")
        ring(grip, "Beading", (0, -0.067, 0), 0.402, 0.048, "lemon")
        plate(
            grip,
            "Star",
            (0, -0.098, 0),
            [
                (0, 0.318),
                (0.105, 0.112),
                (0.302, 0),
                (0.105, -0.112),
                (0, -0.318),
                (-0.105, -0.112),
                (-0.302, 0),
                (-0.105, 0.112),
            ],
            0.083,
            "lemon",
        )


def torso(body, kind):
    if kind == "Lantern":
        ball(body, "Wisp", (0, 0, 0.811), (0.39, 0.346, 0.493), "mint")
        line(
            body,
            "Curl",
            [
                (0, 0, 0.685),
                (-0.245, 0, 0.377),
                (-0.624, 0, 0.277),
                (-0.813, 0, 0.494),
                (-0.636, 0, 0.624),
                (-0.554, 0, 0.506),
            ],
            0.143,
            "mint",
        )
        return
    ball(body, "Jacket", (0, 0, 0.565), (0.473, 0.39, 0.486), "navy")
    if kind == "Barrel":
        ball(body, "Cask", (0, 0, 0.644), (0.72, 0.639, 0.648), "wood")
        for z in (0.423, 0.829):
            ring(body, "Hoops", (0, 0, z), 0.629, 0.067, "black", False).scale.x = 1.105
        return
    if kind == "Chest":
        for y, z, w, h, c in [
            (0, 0.61, 0.764, 0.331, "wine"),
            (0, 0.844, 0.791, 0.08, "gold"),
            (0, 0.369, 0.791, 0.078, "gold"),
            (0.529, 1.366, 0.852, 0.63, "wood"),
        ]:
            plate(
                body,
                "Chest",
                (0, y, z),
                [(-w, -h), (w, -h), (w, h), (-w, h)],
                1.17 if y == 0 else 0.42,
                c,
                0.068,
            )
        for x in (-0.59, 0, 0.59):
            ball(body, "Trim", (x, -0.582, 0.602), (0.093, 0.071, 0.29), "gold")
        disc(body, "Lock", (0, -0.657, 0.638), 0.169, 0.089, "gold")
        ball(body, "Keyhole", (0, -0.715, 0.638), 0.068, "dark")
        return
    tint = "grape" if kind == "Moon" else "red"
    ball(body, "Scarf", (0, 0, 0.914), (0.569, 0.521, 0.195), tint)
    ball(body, "Sash", (0, -0.369, 0.866), (0.453, 0.163, 0.188), tint)
    if kind in ("Helm", "Gunner", "King", "Claw", "Moon"):
        ball(body, "Cape", (-0.28, 0.269, 0.694), (0.862, 0.312, 0.387), tint, -0.133)
        ball(body, "Clasp", (0, -0.532, 0.903), 0.115, "gold")
    elif kind in ("Scout", "Hook", "Cutlass", "Coin"):
        ball(body, "Scarf end", (-0.695, 0.103, 0.832), (0.563, 0.185, 0.146), "red", 0.206)


def key(ob, frame, loc=None, rot=None, scale=None):
    for name, val in [("location", loc), ("rotation_euler", rot), ("scale", scale)]:
        if val is not None:
            setattr(ob, name, val)
            ob.keyframe_insert(data_path=name, frame=frame)


def pirate(kind, index):
    global collection
    collection = bpy.data.collections.new(f"{index + 1:02} {kind}")
    scene.collection.children.link(collection)
    first = index * 32 + 1
    x = index * 6
    root = add(None, kind, loc=(x, 0, 0))
    body = add(root, "Spine")
    torso(body, kind)
    head = add(body, "Head", loc=(0, 0, 1.676))
    skull(head, kind == "Lantern")
    costume(head, kind)
    feet = []
    if kind != "Lantern":
        for s in (-1, 1):
            feet.append(ball(root, "Boot", (s * 0.267, -0.046, 0.21), (0.218, 0.29, 0.204), "navy"))
    mount = add(body, "Equipment pivot")
    coords = {
        "Cutlass": (0.513, -0.514, 0.61),
        "Helm": (0.318, -0.713, 0.627),
        "Lantern": (0.611, -0.536, 0.668),
        "Bomber": (0.193, -0.661, 0.578),
        "Gunner": (0.273, -0.674, 0.664),
        "Hook": (0.51, -0.434, 0.569),
        "Drummer": (0.076, -0.652, 0.569),
        "Anchor": (0.288, -0.763, 0.607),
        "Coral": (0.757, -0.573, 0.538),
        "Claw": (0.562, -0.507, 0.722),
        "Potion": (0.106, -0.642, 0.586),
        "Banner": (0.773, -0.593, 0.59),
        "Moon": (0.876, -0.686, 0.51),
        "Coin": (0.159, -0.697, 0.581),
        "King": (0.544, -0.561, 0.605),
    }
    anchor = coords.get(kind, (0.482, -0.258, 0.582))
    grip = add(mount, "Tool", loc=anchor)
    prop(grip, kind)
    if kind in ("Helm", "Coin", "Anchor", "Cutlass", "King", "Hook", "Coral", "Moon", "Claw", "Banner"):
        grip.rotation_euler.z = -0.31
    if kind in ("Coral", "Moon", "Banner"):
        grip.rotation_euler.y = 0.15
    if kind == "Moon":
        grip.scale = (0.9,) * 3
    if kind == "Banner":
        grip.rotation_euler.z = -0.55
    if kind == "Claw":
        grip.rotation_euler.y = -0.193
    if kind not in ("Lantern", "Chest", "Barrel"):
        hand = (
            (0.456, -0.439, 0.559)
            if kind in ("Helm", "Anchor", "Gunner", "Drummer", "Bomber", "Potion", "Coin")
            else anchor
        )
        stem(mount, "Right arm", (0.287, -0.092, 0.661), hand, 0.132, "navy")
        ball(mount, "Right mitten", hand, 0.17, "navy")
    if kind not in ("Lantern", "Chest"):
        arm = add(body, "Left shoulder")
        hand = (-0.507, -0.234, 0.591)
        if kind in ("Coin", "Bomber", "Potion", "Drummer", "Gunner", "Anchor"):
            hand = (-0.287, -0.736, 0.57)
        elif kind == "Barrel":
            hand = (-0.721, -0.18, 0.577)
            ball(body, "Right mitten", (0.721, -0.18, 0.577), 0.171, "navy")
        stem(arm, "Left arm", (-0.315, -0.088, 0.636), hand, 0.133, "navy")
        ball(arm, "Left mitten", hand, 0.177, "navy")
        if kind == "Drummer":
            stem(arm, "Mallet", hand, (-0.602, -0.754, 1.067), 0.044, "wood")
            ball(arm, "Beater", (-0.602, -0.754, 1.067), 0.114, "lemon")
    else:
        arm = None
    if kind == "Lantern":
        ball(body, "Spirit hand", (-0.216, -0.36, 0.771), 0.16, "foam")
    rest_grip = grip.rotation_euler.copy()
    for pose, action in enumerate(("Idle", "Walk", "Attack", "Special")):
        start = first + pose * 8
        scene.timeline_markers.new(kind + " / " + action, frame=start)
        special, attack, walk = (pose == 3), (pose == 2), (pose == 1)
        for direction in range(8):
            f = start + direction
            key(root, f, rot=(0, 0, direction * pi / 4))
            # Turn the wrist in profile so the edge of the weapon does not hide its shape.
            wrist = rest_grip.copy()
            if direction in (2, 6) and rest_grip.z < 0:
                wrist.z = -0.93
            key(grip, f, rot=wrist)
            tall = kind in ("Banner", "King", "Claw", "Diver")
            key(camera, f, loc=(x, -12, 3.805 if kind == "Banner" else (3.627 if tall else 3.406)))
            camera.data.ortho_scale = {"Banner": 4.17, "Moon": 3.89, "Coral": 3.76}.get(
                kind, 3.91 if tall else 3.61
            )
            camera.data.keyframe_insert(data_path="ortho_scale", frame=f)
            key(lights, f, loc=(x, 0, 0))
            rise = 0.127 if special else (0.033 if walk else 0)
            key(body, f, loc=(0, -0.096 * attack, rise), rot=(0.104 * attack, -0.081 * special, 0))
            key(
                head,
                f,
                rot=(0.083 * attack - 0.104 * special, 0.042 * walk, -0.196 * sin(direction * pi / 4)),
            )
            key(
                mount,
                f,
                loc=(0, -0.23 * attack, 0.164 * special + 0.059 * attack),
                rot=(0.064 * walk, -0.194 * special, 0.093 * attack),
            )
            if arm:
                key(arm, f, rot=(0, -0.104 * walk + 0.237 * special, 0.121 * walk))
            for i, foot in enumerate(feet):
                s = i * 2 - 1
                key(
                    foot,
                    f,
                    loc=(
                        s * 0.267,
                        -0.041 - s * (0.313 if walk else 0.096 * attack),
                        0.215 + (0.104 if walk and i == 0 else 0) + 0.068 * special,
                    ),
                    rot=(s * 0.382 * walk, 0, 0),
                )
    # Keep the selected sprite centered while the other collections stay editable.
    return root


def studio():
    global scene, collection, camera, lights
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.name = "Little Pirates"
    collection = scene.collection
    scene.world = bpy.data.worlds.new("Studio")
    scene.world.use_nodes = True
    scene.world.node_tree.nodes["Background"].inputs[0].default_value = (0.351, 0.318, 0.389, 1)
    scene.view_settings.view_transform = "Standard"
    scene.render.engine = "CYCLES"
    scene.cycles.samples = 12
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.render.resolution_percentage = 100
    scene.render.resolution_x = scene.render.resolution_y = 512
    scene.frame_end = 32 * len(CREW)
    camera = add(None, "Portrait", bpy.data.cameras.new("Portrait"))
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = 3.61
    camera.rotation_euler = (pi / 2 - 0.164, 0, 0)
    scene.camera = camera
    lights = add(None, "Lighting rig")
    for name, pos, energy, size, color in (
        ("Softbox", (-3.9, -4.7, 6.3), 517, 2.75, (1, 0.916, 0.824)),
        ("Fill", (4, -4, 3.5), 191, 4.5, (0.842, 0.907, 1)),
        ("Rim", (1, 3, 5), 229, 3.95, (1, 0.854, 0.69)),
    ):
        ob = add(lights, name, bpy.data.lights.new(name, "AREA"), pos)
        ob.data.energy, ob.data.size, ob.data.color = energy, size, color
        ob.rotation_euler = (Vector((0, 0, 1.3)) - ob.location).to_track_quat("-Z", "Y").to_euler()


def render(folder, frames, res, samples):
    scene.render.resolution_x = scene.render.resolution_y = res
    scene.cycles.samples = samples
    scene.render.use_persistent_data = True
    for frame in frames:
        if not scene.frame_start <= frame <= scene.frame_end:
            raise ValueError(frame)
        for i, group in enumerate(scene.collection.children):
            group.hide_render = i != (frame - 1) // 32
        scene.frame_set(frame)
        scene.render.filepath = str(folder / f"{frame:03}.png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("output", type=Path)
    parser.add_argument("--frames", type=int, nargs="+")
    parser.add_argument("--size", type=int, default=512)
    parser.add_argument("--samples", type=int, default=12)
    parser.add_argument("--reuse", action="store_true")
    parser.add_argument("--all", action="store_true")
    args = parser.parse_args(sys.argv[sys.argv.index("--") + 1 :])
    folder = args.output.resolve()
    folder.mkdir(parents=True, exist_ok=True)
    if not args.reuse:
        studio()
        for index, kind in enumerate(CREW):
            pirate(kind, index)
        for action in bpy.data.actions:
            for curve in action.fcurves:
                for point in curve.keyframe_points:
                    point.interpolation = "CONSTANT"
        for screen in bpy.data.screens:
            for area in screen.areas:
                if area.type == "VIEW_3D":
                    space = area.spaces.active
                    space.region_3d.view_perspective = "CAMERA"
                    space.overlay.show_overlays = False
                    space.shading.color_type = "MATERIAL"
        scene.frame_set(10)
        if (folder / "LittlePirates.blend").exists():
            raise FileExistsError("Choose a new output folder to preserve the existing model.")
        bpy.context.preferences.filepaths.save_version = 0
        bpy.ops.wm.save_as_mainfile(filepath=str(folder / "LittlePirates.blend"), compress=True)
    else:
        scene = bpy.context.scene
    if args.frames or args.all:
        render(folder, args.frames or range(1, scene.frame_end + 1), args.size, args.samples)
