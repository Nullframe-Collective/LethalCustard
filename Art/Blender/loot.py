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
SHIFT = [0.0]


def b(point):
    x, y, z = point
    return Vector((-(x + SHIFT[0]), -z, y))


def tex(name):
    return os.path.join(TEXTURES, name + ".png")


def finish(obj, mat, unwrap=True):
    if mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
    if unwrap:
        kit.unwrap(obj)
    kit.smooth(obj)
    return obj


def ubox(lo, hi, mat, bevel=0.0, segments=3):
    center = [(lo[i] + hi[i]) / 2 for i in range(3)]
    size = [max(0.001, abs(hi[i] - lo[i])) for i in range(3)]
    return kit.box("Piece", (size[0], size[2], size[1]), location=tuple(b(center)), mat=mat, bevel=bevel, segments=segments)


def cyl(center, radius, height, mat, axis="y", vertices=32, bevel=0.0):
    rotation = {"y": (0, 0, 0), "z": (math.radians(90), 0, 0), "x": (0, math.radians(90), 0)}[axis]
    return kit.cylinder("Piece", radius, height, location=tuple(b(center)), rotation=rotation, mat=mat, vertices=vertices, bevel=bevel)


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


def sphere(center, radius, mat, segments=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(8, segments // 2), radius=radius)
    obj = kit.mesh_object("Piece", bm)
    obj.location = b(center)
    return finish(obj, mat)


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
    verts = [bm.verts.new(b(corner)) for corner in corners]
    face = bm.faces.new(verts)
    uv = bm.loops.layers.uv.new("UVMap")
    for loop, coords in zip(face.loops, ((0, 0), (1, 0), (1, 1), (0, 1))):
        loop[uv].uv = coords
    bm.normal_update()
    wanted = b(c + normal) - b(c)
    if face.normal.dot(wanted) < 0:
        face.normal_flip()
    obj = kit.mesh_object("Piece", bm)
    obj.data.materials.append(mat)
    return obj


def gear_outline(teeth, outer, root):
    points = []
    for index in range(teeth):
        base = 2 * math.pi * index / teeth
        step = 2 * math.pi / teeth
        for fraction, radius in ((0.0, root), (0.18, outer), (0.48, outer), (0.66, root)):
            angle = base + step * fraction
            points.append((math.cos(angle) * radius, math.sin(angle) * radius))
    return points


def cut(target, cutters):
    for cutter in cutters:
        mod = target.modifiers.new("Cut", 'BOOLEAN')
        mod.operation = 'DIFFERENCE'
        mod.object = cutter
        mod.solver = 'EXACT'
        kit.apply(target)
        bpy.data.objects.remove(cutter, do_unlink=True)
    return target


kit.reset()
plastic = kit.material("LootPlastic", (1, 1, 1), metallic=0.0, roughness=0.45, texture=tex("LootPlastic"))
chrome = kit.material("LootChrome", (1, 1, 1), metallic=0.9, roughness=0.22, texture=tex("LootChrome"))
steel = kit.material("LootSteel", (1, 1, 1), metallic=0.7, roughness=0.5, texture=tex("LootSteel"))
brass = kit.material("LootBrass", (1, 1, 1), metallic=0.8, roughness=0.38, texture=tex("LootBrass"))
gold = kit.material("LootGold", (1, 1, 1), metallic=0.95, roughness=0.2, texture=tex("LootGold"))
wood = kit.material("LootWood", (1, 1, 1), metallic=0.0, roughness=0.55, texture=tex("LootWood"))
grille = kit.material("LootGrille", (1, 1, 1), roughness=0.8, texture=tex("LootGrille"))
dial = kit.material("LootDial", (1, 1, 1), roughness=0.3, texture=tex("LootDial"))
battery_label = kit.material("LootBatteryLabel", (1, 1, 1), roughness=0.5, texture=tex("LootBatteryLabel"))
badge = kit.material("LootToasterBadge", (1, 1, 1), metallic=0.3, roughness=0.3, texture=tex("LootToasterBadge"))
tape_label = kit.material("LootTapeLabel", (1, 1, 1), roughness=0.7, texture=tex("LootTapeLabel"))
plaque = kit.material("LootPlaque", (1, 1, 1), metallic=0.7, roughness=0.3, texture=tex("LootPlaque"))
bell_top = kit.material("LootBellTop", (1, 1, 1), metallic=0.4, roughness=0.3, texture=tex("LootBellTop"))
lead = kit.material("LootLead", (0.42, 0.42, 0.44), metallic=0.8, roughness=0.55)
red = kit.material("LootRedPaint", (0.72, 0.06, 0.05), roughness=0.35)
black = kit.material("LootRubber", (0.03, 0.03, 0.03), roughness=0.85)
bread = kit.material("LootBread", (0.78, 0.52, 0.24), roughness=0.9)
crust = kit.material("LootCrust", (0.45, 0.25, 0.09), roughness=0.9)
glass = kit.material("LootSmokedGlass", (0.05, 0.05, 0.06), metallic=0.1, roughness=0.08)
white = kit.material("LootWhitePlastic", (0.9, 0.9, 0.88), roughness=0.4)

items = []


def item(name, pieces):
    obj = kit.join("Loot_" + name, [piece for piece in pieces if piece])
    bpy.context.scene.cursor.location = b((0, 0, 0))
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    items.append(obj)
    return obj


def battery():
    parts = [ubox((-0.17, 0.0, -0.1), (0.17, 0.2, 0.1), plastic, bevel=0.012),
             ubox((-0.176, 0.198, -0.106), (0.176, 0.232, 0.106), plastic, bevel=0.008)]
    for index in range(5):
        x = -0.06 + index * 0.03
        parts.append(ubox((x - 0.006, 0.232, -0.08), (x + 0.006, 0.238, 0.0), plastic))
    for side, mat in ((-1, red), (1, black)):
        x = side * 0.115
        parts.append(cyl((x, 0.238, 0.05), 0.03, 0.012, mat))
        parts.append(lathe((x, 0.244, 0.05), [(0.0, 0.0), (0.022, 0.0), (0.02, 0.02), (0.016, 0.04), (0.0, 0.041)], lead, 24))
    parts.append(ubox((-0.135, 0.233, -0.03), (-0.095, 0.237, -0.022), red))
    parts.append(ubox((-0.119, 0.233, -0.046), (-0.111, 0.237, -0.006), red))
    parts.append(ubox((0.095, 0.233, -0.03), (0.135, 0.237, -0.022), black))
    for x in (-0.14, 0.14):
        parts.append(rod((x, 0.232, -0.04), (x * 0.85, 0.3, -0.04), 0.009, black))
    parts.append(rod((-0.119, 0.3, -0.04), (0.119, 0.3, -0.04), 0.011, black))
    parts.append(decal((0.0, 0.1, 0.1012), (0, 0, 1), (0, 1, 0), 0.31, 0.155, battery_label))
    parts.append(decal((0.0, 0.1, -0.1012), (0, 0, -1), (0, 1, 0), 0.31, 0.155, battery_label))
    item("Battery", parts)


def toaster():
    parts = [ubox((-0.15, 0.02, -0.09), (0.15, 0.215, 0.09), chrome, bevel=0.045, segments=5),
             ubox((-0.155, 0.0, -0.095), (0.155, 0.028, 0.095), plastic, bevel=0.01)]
    for z in (-0.035, 0.035):
        parts.append(ubox((-0.11, 0.2, z - 0.014), (0.11, 0.218, z + 0.014), black))
    parts.append(ubox((-0.08, 0.15, 0.022), (0.07, 0.262, 0.046), bread, bevel=0.01))
    parts.append(ubox((-0.083, 0.255, 0.02), (0.073, 0.27, 0.048), crust, bevel=0.012))
    parts.append(ubox((0.15, 0.06, -0.012), (0.158, 0.19, 0.012), black))
    parts.append(ubox((0.152, 0.17, -0.025), (0.19, 0.185, 0.025), plastic, bevel=0.005))
    parts.append(cyl((0.095, 0.075, 0.094), 0.022, 0.02, plastic, axis="z"))
    parts.append(ubox((0.093, 0.075, 0.103), (0.097, 0.092, 0.106), white))
    parts.append(decal((-0.035, 0.12, 0.0925), (0, 0, 1), (0, 1, 0), 0.13, 0.065, badge))
    parts.append(ubox((-0.12, 0.004, -0.098), (0.12, 0.018, -0.094), steel))
    item("Toaster", parts)


def radio():
    parts = [ubox((-0.18, 0.02, -0.065), (0.18, 0.24, 0.065), wood, bevel=0.018, segments=4)]
    for x in (-0.15, 0.15):
        for z in (-0.045, 0.045):
            parts.append(cyl((x, 0.01, z), 0.014, 0.02, black, vertices=16))
    parts.append(ubox((-0.165, 0.035, 0.064), (0.165, 0.225, 0.067), plastic, bevel=0.004))
    parts.append(decal((-0.07, 0.13, 0.068), (0, 0, 1), (0, 1, 0), 0.17, 0.17, grille))
    parts.append(decal((0.09, 0.175, 0.068), (0, 0, 1), (0, 1, 0), 0.14, 0.035, dial))
    for x in (0.055, 0.125):
        parts.append(cyl((x, 0.085, 0.075), 0.019, 0.018, chrome, axis="z"))
        parts.append(ubox((x - 0.002, 0.085, 0.084), (x + 0.002, 0.102, 0.086), black))
    for x in (-0.12, 0.12):
        parts.append(rod((x, 0.236, 0.0), (x, 0.29, 0.0), 0.008, chrome))
    parts.append(rod((-0.12, 0.29, 0.0), (0.12, 0.29, 0.0), 0.012, black))
    parts.append(cyl((0.155, 0.245, -0.045), 0.012, 0.012, chrome))
    parts.append(rod((0.155, 0.25, -0.045), (0.2, 0.39, -0.06), 0.006, chrome))
    parts.append(rod((0.2, 0.39, -0.06), (0.235, 0.5, -0.07), 0.0045, chrome))
    parts.append(sphere((0.236, 0.503, -0.07), 0.008, chrome, 10))
    item("Radio", parts)


def tape():
    parts = [ubox((-0.094, 0.0, -0.052), (0.094, 0.025, 0.052), plastic, bevel=0.003)]
    parts.append(ubox((-0.055, 0.0251, -0.028), (0.055, 0.0256, 0.012), glass))
    for x in (-0.034, 0.034):
        parts.append(cyl((x, 0.0256, -0.008), 0.016, 0.0012, white, vertices=20))
        parts.append(cyl((x, 0.0262, -0.008), 0.006, 0.0012, black, vertices=12))
    parts.append(decal((0.0, 0.0258, 0.033), (0, 1, 0), (0, 0, -1), 0.15, 0.03, tape_label))
    parts.append(decal((0.0, 0.0125, 0.0525), (0, 0, 1), (0, 1, 0), 0.16, 0.019, tape_label))
    item("Tape", parts)


def gear():
    body = kit.extrude_outline("Piece", gear_outline(16, 0.18, 0.152), 0.038, mat=brass, bevel=0.002)
    body.location = b((0, 0.019, 0))
    holes = []
    for index in range(5):
        angle = 2 * math.pi * index / 5
        holes.append(cyl((math.cos(angle) * 0.095, 0.019, math.sin(angle) * 0.095), 0.034, 0.06, brass, vertices=24))
    holes.append(cyl((0, 0.019, 0), 0.022, 0.08, brass, vertices=24))
    cut(body, holes)
    kit.unwrap(body)
    parts = [body, lathe((0, 0.0, 0), [(0.022, 0.0), (0.05, 0.0), (0.05, 0.05), (0.022, 0.05)], brass, 32),
             cyl((0, 0.025, 0), 0.021, 0.064, steel, vertices=20)]
    for index in range(6):
        angle = 2 * math.pi * index / 6 + 0.3
        parts.append(cyl((math.cos(angle) * 0.04, 0.051, math.sin(angle) * 0.04), 0.005, 0.004, steel, vertices=10))
    item("Gear", parts)


def bell():
    parts = [lathe((0, 0.03, 0), [(0.0, 0.0), (0.085, 0.0), (0.088, 0.008), (0.082, 0.03), (0.065, 0.055), (0.035, 0.07), (0.0, 0.074)], chrome, 48),
             lathe((0, 0.0, 0), [(0.0, 0.0), (0.06, 0.0), (0.06, 0.03), (0.0, 0.03)], steel, 32),
             decal((0, 0.1045, 0), (0, 1, 0), (0, 0, -1), 0.04, 0.04, bell_top),
             cyl((0, 0.012, -0.075), 0.02, 0.06, black, axis="x"),
             ubox((-0.012, 0.0, -0.1), (0.012, 0.03, -0.05), steel, bevel=0.003),
             rod((0.03, 0.03, 0.05), (0.075, 0.035, 0.1), 0.006, steel),
             ubox((0.065, 0.03, 0.095), (0.1, 0.04, 0.125), red, bevel=0.004)]
    item("Bell", parts)


def trophy():
    parts = [ubox((-0.095, 0.0, -0.095), (0.095, 0.06, 0.095), wood, bevel=0.008),
             ubox((-0.075, 0.06, -0.075), (0.075, 0.095, 0.075), wood, bevel=0.006),
             decal((0, 0.03, 0.0955), (0, 0, 1), (0, 1, 0), 0.15, 0.045, plaque),
             lathe((0, 0.095, 0), [(0.0, 0.0), (0.045, 0.0), (0.045, 0.012), (0.02, 0.03), (0.014, 0.08), (0.03, 0.105), (0.0, 0.11)], gold, 40),
             lathe((0, 0.2, 0), [(0.0, 0.0), (0.035, 0.0), (0.07, 0.035), (0.098, 0.1), (0.108, 0.17), (0.112, 0.18), (0.1, 0.18),
                                 (0.094, 0.11), (0.066, 0.045), (0.0, 0.035)], gold, 48)]
    for side in (-1, 1):
        parts.append(kit.torus("Piece", 0.045, 0.009, location=tuple(b((side * 0.112, 0.31, 0))), rotation=(math.radians(90), 0, 0),
                               mat=gold, major_segments=28, minor_segments=8))
    parts.append(lathe((0, 0.38, 0), [(0.0, 0.0), (0.03, 0.0), (0.02, 0.02), (0.0, 0.03)], gold, 24))
    item("Trophy", parts)


builders = [battery, toaster, radio, tape, gear, bell, trophy]
for index, build in enumerate(builders):
    SHIFT[0] = (index - 3) * 0.45 if MODE == "preview" else 0.0
    build()

if MODE == "export":
    spec = {}
    for obj in items:
        for slot in obj.material_slots:
            if slot.material:
                spec[slot.material.name] = json.loads(slot.material["unity"])
    with open(os.path.join(kit.EXPORT, "Loot.materials.json"), "w", encoding="utf-8") as handle:
        json.dump(spec, handle, indent=2)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in items:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(kit.EXPORT, "Loot.fbx"), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='COPY', embed_textures=False, bake_space_transform=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.EXPORT, "Loot.blend"))
else:
    bpy.ops.object.select_all(action='DESELECT')
    for obj in items:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = items[0]
    bpy.ops.object.duplicate()
    bpy.ops.object.join()
    whole = bpy.context.active_object
    for obj in items:
        obj.hide_render = True
    kit.preview(whole, "Loot", distance=7.0, elevation=20.0, azimuth=0.0, resolution=1600)
