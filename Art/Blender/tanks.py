import bmesh
import bpy
import json
import math
import os
import sys
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit

MODE = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else "preview"
TEXTURES = os.path.abspath(os.path.join(kit.ROOT, "..", "Textures"))


def b(point):
    x, y, z = point
    return Vector((-x, -z, y))


def tex(name):
    return os.path.join(TEXTURES, name + ".png")


def ubox(lo, hi, mat, bevel=0.0, segments=3):
    center = [(lo[i] + hi[i]) / 2 for i in range(3)]
    size = [max(0.001, abs(hi[i] - lo[i])) for i in range(3)]
    return kit.box("Piece", (size[0], size[2], size[1]), location=tuple(b(center)), mat=mat, bevel=bevel, segments=segments)


def cyl(center, radius, height, mat, axis="y", vertices=24):
    rotation = {"y": (0, 0, 0), "z": (math.radians(90), 0, 0), "x": (0, math.radians(90), 0)}[axis]
    return kit.cylinder("Piece", radius, height, location=tuple(b(center)), rotation=rotation, mat=mat, vertices=vertices)


def rod(start, end, radius, mat, vertices=12):
    a, c = b(start), b(end)
    direction = c - a
    obj = kit.cylinder("Piece", radius, max(0.001, direction.length), location=tuple((a + c) / 2), mat=mat, vertices=vertices)
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = direction.to_track_quat('Z', 'Y')
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return obj


def path(points, radius, mat):
    pieces = []
    for index in range(len(points) - 1):
        pieces.append(rod(points[index], points[index + 1], radius, mat))
        pieces.append(sphere(points[index + 1], radius, mat, 10))
    return pieces


def sphere(center, radius, mat, segments=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(8, segments // 2), radius=radius)
    obj = kit.mesh_object("Piece", bm)
    obj.location = b(center)
    obj.data.materials.append(mat)
    kit.unwrap(obj)
    kit.smooth(obj)
    return obj


def lathe(center, profile, mat, segments=40):
    obj = kit.lathe("Piece", profile, segments=segments, mat=mat)
    obj.location = b(center)
    return obj


def decal(center, facing, up, width, height, mat):
    c, normal, u = Vector(center), Vector(facing).normalized(), Vector(up).normalized()
    r = normal.cross(u)
    corners = [c - r * width / 2 - u * height / 2, c + r * width / 2 - u * height / 2,
               c + r * width / 2 + u * height / 2, c - r * width / 2 + u * height / 2]
    bm = bmesh.new()
    face = bm.faces.new([bm.verts.new(b(corner)) for corner in corners])
    uv = bm.loops.layers.uv.new("UVMap")
    for loop, coords in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop[uv].uv = coords
    bm.normal_update()
    if face.normal.dot(b(c + normal) - b(c)) < 0:
        face.normal_flip()
    obj = kit.mesh_object("Piece", bm)
    obj.data.materials.append(mat)
    return obj


kit.reset()
paint = kit.material("GearTankPaint", (1, 1, 1), metallic=0.35, roughness=0.35, texture=tex("GearTankPaint"))
label = kit.material("GearTankLabel", (1, 1, 1), roughness=0.5, texture=tex("GearTankLabel"))
chrome = kit.material("LootChrome", (1, 1, 1), metallic=0.9, roughness=0.22, texture=tex("LootChrome"))
plastic = kit.material("LootPlastic", (1, 1, 1), metallic=0.0, roughness=0.45, texture=tex("LootPlastic"))
rubber = kit.material("LootRubber", (0.03, 0.03, 0.03), roughness=0.85)
webbing = kit.material("GearWebbing", (0.08, 0.09, 0.11), roughness=0.95)
accent = kit.material("GearAccent", (0.95, 0.3, 0.05), roughness=0.4)

TANK_Z = -0.115
parts = [ubox((-0.16, -0.29, -0.035), (0.16, 0.29, 0.0), plastic, bevel=0.012)]
for x in (-0.086, 0.086):
    parts.append(lathe((x, 0, TANK_Z), [(0.0, -0.27), (0.052, -0.268), (0.071, -0.256), (0.076, -0.232), (0.076, 0.155), (0.071, 0.188),
                                         (0.052, 0.214), (0.026, 0.226), (0.0, 0.228)], paint, 40))
    parts.append(lathe((x, 0, TANK_Z), [(0.0, -0.285), (0.079, -0.285), (0.081, -0.27), (0.08, -0.215), (0.0, -0.215)], rubber, 32))
    parts.append(cyl((x, 0.245, TANK_Z), 0.019, 0.04, chrome))
    parts.append(cyl((x + (0.045 if x > 0 else -0.045), 0.27, TANK_Z), 0.03, 0.018, rubber, axis="x"))
    parts.append(decal((x, 0.0, TANK_Z - 0.0775), (0, 0, -1), (0, 1, 0), 0.085, 0.15, label))
parts.append(rod((-0.086, 0.27, TANK_Z), (0.086, 0.27, TANK_Z), 0.016, chrome))
parts.append(ubox((-0.035, 0.255, TANK_Z - 0.03), (0.035, 0.3, TANK_Z + 0.03), chrome, bevel=0.008))
parts.append(cyl((0.0, 0.31, TANK_Z), 0.022, 0.025, accent))
for y in (-0.16, 0.08):
    parts.append(ubox((-0.17, y, TANK_Z - 0.082), (0.17, y + 0.04, -0.03), webbing, bevel=0.004))
    parts.append(ubox((-0.03, y - 0.005, TANK_Z - 0.09), (0.03, y + 0.045, TANK_Z - 0.078), chrome, bevel=0.004))
for side in (-1, 1):
    parts += path([(side * 0.11, 0.28, -0.01), (side * 0.12, 0.33, 0.07), (side * 0.125, 0.22, 0.15), (side * 0.12, 0.02, 0.15)], 0.016, webbing)
parts.append(rod((-0.12, 0.08, 0.15), (0.12, 0.08, 0.15), 0.012, webbing))
parts.append(ubox((-0.025, 0.06, 0.14), (0.025, 0.1, 0.165), chrome, bevel=0.004))
parts += path([(0.03, 0.29, TANK_Z), (0.1, 0.36, TANK_Z + 0.05), (0.17, 0.33, 0.02), (0.19, 0.24, 0.1)], 0.012, rubber)
parts.append(sphere((0.19, 0.22, 0.11), 0.03, rubber, 14))
parts.append(cyl((0.19, 0.22, 0.14), 0.016, 0.03, accent, axis="z"))
parts += path([(-0.03, 0.29, TANK_Z), (-0.11, 0.34, TANK_Z + 0.02), (-0.17, 0.2, -0.03)], 0.01, rubber)
parts.append(cyl((-0.17, 0.18, -0.03), 0.028, 0.02, chrome, axis="z"))
parts.append(cyl((-0.17, 0.18, -0.019), 0.022, 0.002, label, axis="z"))

model = kit.join("Gear_Tanks", [part for part in parts if part])
bpy.context.scene.cursor.location = b((0, 0, 0))
bpy.ops.object.select_all(action='DESELECT')
model.select_set(True)
bpy.context.view_layer.objects.active = model
bpy.ops.object.origin_set(type='ORIGIN_CURSOR')

if MODE == "export":
    spec = {slot.material.name: json.loads(slot.material["unity"]) for slot in model.material_slots if slot.material}
    with open(os.path.join(kit.EXPORT, "Tanks.materials.json"), "w", encoding="utf-8") as handle:
        json.dump(spec, handle, indent=2)
    bpy.ops.object.select_all(action='DESELECT')
    model.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(kit.EXPORT, "Tanks.fbx"), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='COPY', embed_textures=False, bake_space_transform=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.EXPORT, "Tanks.blend"))
else:
    model.location.z += 0.3
    bpy.ops.object.transform_apply(location=True, rotation=False, scale=False)
    kit.preview(model, "TanksBack", distance=1.9, elevation=15.0, azimuth=180.0, resolution=1000)
    kit.preview(model, "TanksSide", distance=1.9, elevation=20.0, azimuth=60.0, resolution=1000)
