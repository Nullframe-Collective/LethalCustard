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
SHIFT = [0.0]


def b(point):
    x, y, z = point
    return Vector((-(x + SHIFT[0]), -z, y))


def finish(obj, mat):
    if mat:
        obj.data.materials.clear()
        obj.data.materials.append(mat)
    kit.unwrap(obj)
    kit.smooth(obj)
    return obj


def ubox(lo, hi, mat, bevel=0.0):
    center = [(lo[i] + hi[i]) / 2 for i in range(3)]
    size = [max(0.005, abs(hi[i] - lo[i])) for i in range(3)]
    return kit.box("Piece", (size[0], size[2], size[1]), location=tuple(b(center)), mat=mat, bevel=bevel)


def blob(center, radii, mat, segments=16):
    bm = bmesh.new()
    bmesh.ops.create_uvsphere(bm, u_segments=segments, v_segments=max(8, segments // 2), radius=1.0)
    for vert in bm.verts:
        vert.co = Vector((vert.co.x * radii[0], vert.co.y * radii[2], vert.co.z * radii[1]))
    obj = kit.mesh_object("Piece", bm)
    obj.location = b(center)
    return finish(obj, mat)


def hull(points, mat):
    bm = bmesh.new()
    for point in points:
        bm.verts.new(b(point))
    bmesh.ops.convex_hull(bm, input=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    return finish(kit.mesh_object("Piece", bm), mat)


def rod(start, end, radius, mat, vertices=10):
    a, c = b(start), b(end)
    direction = c - a
    obj = kit.cylinder("Piece", radius, max(0.01, direction.length), location=tuple((a + c) / 2), mat=mat, vertices=vertices)
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = direction.to_track_quat('Z', 'Y')
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return obj


def limb(points, radius, mat, joint=None):
    pieces = []
    for index in range(len(points) - 1):
        pieces.append(rod(points[index], points[index + 1], radius * (1.0 - 0.15 * index), mat))
        pieces.append(blob(points[index + 1], (radius * 1.15,) * 3, joint or mat, 10))
    return pieces


PARTS = []


def part(kind, name, pivot, pieces):
    obj = kit.join(kind + "_" + name, [piece for piece in pieces if piece])
    bpy.context.scene.cursor.location = b(pivot)
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    PARTS.append(obj)
    return obj


def mat(name, color, metallic=0.0, roughness=0.6, emission=None, strength=0.0):
    return kit.material("Creature" + name, color, metallic=metallic, roughness=roughness, emission=emission, emission_strength=strength)


kit.reset()
skin = mat("HoundSkin", (0.72, 0.68, 0.64), roughness=0.75)
gum = mat("Gum", (0.35, 0.03, 0.04), roughness=0.4)
bone = mat("Bone", (0.92, 0.88, 0.76), roughness=0.5)
void = mat("Void", (0.03, 0.025, 0.035), roughness=0.85)
mask = mat("Mask", (0.86, 0.85, 0.8), roughness=0.35)
cyan = mat("CyanGlow", (0.1, 0.8, 1.0), emission=(0.2, 0.9, 1.0), strength=6.0)
clay = mat("Clay", (0.85, 0.42, 0.14), roughness=0.9, emission=(0.35, 0.12, 0.02), strength=0.4)
clayDark = mat("ClayDark", (0.4, 0.17, 0.05), roughness=0.95)
gold = mat("GoldGlow", (1.0, 0.8, 0.2), emission=(1.0, 0.75, 0.15), strength=5.0)
ink = mat("Ink", (0.02, 0.02, 0.02), roughness=0.4)
feather = mat("Feather", (0.06, 0.06, 0.08), roughness=0.6)
yellow = mat("Yellow", (0.95, 0.75, 0.1), roughness=0.5)
sack = mat("Sack", (0.45, 0.32, 0.18), roughness=0.95)
shell = mat("Shell", (0.6, 0.08, 0.05), metallic=0.3, roughness=0.35)
shellDark = mat("ShellDark", (0.12, 0.03, 0.02), metallic=0.2, roughness=0.6)
pale = mat("Pale", (0.95, 0.93, 0.86), roughness=0.3)
green = mat("GreenGlow", (0.2, 1.0, 0.3), emission=(0.3, 1.0, 0.35), strength=5.0)
violet = mat("Violet", (0.45, 0.12, 0.6), roughness=0.45)
trim = mat("Trim", (0.95, 0.8, 0.2), metallic=0.6, roughness=0.3)
magenta = mat("MagentaGlow", (1.0, 0.2, 0.9), emission=(1.0, 0.2, 0.85), strength=6.0)
steel = mat("Steel", (0.45, 0.46, 0.5), metallic=0.85, roughness=0.3)
navy = mat("Navy", (0.12, 0.22, 0.55), metallic=0.5, roughness=0.4)
red = mat("RedGlow", (1.0, 0.1, 0.05), emission=(1.0, 0.08, 0.04), strength=8.0)


def hound():
    k = "Hound"
    part(k, "Body", (0, 0.75, 0), [
        blob((0, 0.74, -0.1), (0.26, 0.28, 0.6), skin),
        blob((0, 0.8, 0.32), (0.31, 0.33, 0.34), skin),
        *[ubox((-0.03, 0.98 - abs(z) * 0.08, z - 0.05), (0.03, 1.06 - abs(z) * 0.08, z + 0.05), bone) for z in (-0.5, -0.3, -0.1, 0.1, 0.3)],
        *[rod((side * 0.2, 0.9, z), (side * 0.27, 0.62, z + 0.02), 0.025, bone) for side in (-1, 1) for z in (0.15, 0.3, 0.45)],
    ])
    part(k, "Head", (0, 0.85, 0.62), [
        blob((0, 0.9, 0.9), (0.17, 0.16, 0.3), skin),
        ubox((-0.15, 0.82, 1.0), (0.15, 0.86, 1.18), gum),
        *[ubox((x - 0.012, 0.79, 1.0 + i * 0.03), (x + 0.012, 0.84, 1.02 + i * 0.03), bone) for i in range(5) for x in (-0.12, 0.12)],
    ])
    part(k, "Jaw", (0, 0.8, 0.75), [
        hull([(-0.13, 0.8, 0.78), (0.13, 0.8, 0.78), (-0.1, 0.7, 0.8), (0.1, 0.7, 0.8), (-0.07, 0.78, 1.17), (0.07, 0.78, 1.17), (0, 0.72, 1.12)], gum),
        *[ubox((x - 0.012, 0.79, 0.9 + i * 0.05), (x + 0.012, 0.84, 0.92 + i * 0.05), bone) for i in range(5) for x in (-0.09, 0.09)],
    ])
    for side, name in ((-1, "L"), (1, "R")):
        part(k, "LegF" + name, (side * 0.2, 0.72, 0.35), limb([(side * 0.2, 0.72, 0.35), (side * 0.23, 0.36, 0.45), (side * 0.22, 0.04, 0.4)], 0.07, skin) +
             [ubox((side * 0.22 - 0.06, 0, 0.36), (side * 0.22 + 0.06, 0.05, 0.52), skin)])
        part(k, "LegB" + name, (side * 0.18, 0.7, -0.45), limb([(side * 0.18, 0.7, -0.45), (side * 0.22, 0.42, -0.65), (side * 0.21, 0.04, -0.5)], 0.08, skin) +
             [ubox((side * 0.21 - 0.06, 0, -0.55), (side * 0.21 + 0.06, 0.05, -0.38), skin)])
    part(k, "Tail", (0, 0.8, -0.65), [rod((0, 0.8, -0.65), (0, 0.6, -1.1), 0.04, skin), rod((0, 0.6, -1.1), (0, 0.45, -1.3), 0.03, skin)])


def lurker():
    k = "Lurker"
    for side, name in ((-1, "L"), (1, "R")):
        part(k, "Leg" + name, (side * 0.14, 1.2, 0), limb([(side * 0.14, 1.2, 0), (side * 0.16, 0.62, 0.08), (side * 0.15, 0.06, -0.02)], 0.06, void) +
             [ubox((side * 0.15 - 0.06, 0, -0.08), (side * 0.15 + 0.06, 0.06, 0.18), void)])
        part(k, "Arm" + name, (side * 0.28, 2.05, 0), limb([(side * 0.28, 2.05, 0), (side * 0.33, 1.3, 0.04), (side * 0.35, 0.62, 0.1)], 0.045, void) +
             [rod((side * 0.35, 0.62, 0.1), (side * (0.33 + 0.04 * f), 0.3, 0.16 + 0.04 * f), 0.012, bone) for f in (-1, 0, 1)])
    part(k, "Body", (0, 1.2, 0), [
        hull([(-0.17, 1.12, -0.1), (0.17, 1.12, -0.1), (-0.17, 1.12, 0.1), (0.17, 1.12, 0.1),
              (-0.3, 2.08, -0.12), (0.3, 2.08, -0.12), (-0.3, 2.08, 0.1), (0.3, 2.08, 0.1)], void),
        *[ubox((-0.2 + i * 0.01, 1.5 + i * 0.12, 0.1), (0.2 - i * 0.01, 1.52 + i * 0.12, 0.13), shellDark) for i in range(4)],
        rod((0, 2.06, 0), (0, 2.28, 0.02), 0.05, void),
    ])
    part(k, "Head", (0, 2.25, 0), [
        blob((0, 2.42, 0.0), (0.12, 0.18, 0.13), void),
        hull([(-0.1, 2.3, 0.11), (0.1, 2.3, 0.11), (-0.11, 2.56, 0.1), (0.11, 2.56, 0.1), (0, 2.44, 0.16), (0, 2.28, 0.13)], mask),
        ubox((-0.07, 2.45, 0.145), (0.07, 2.47, 0.16), cyan),
    ])


def watcher():
    k = "Watcher"
    part(k, "Body", (0, 0.5, 0), [
        ubox((-0.42, 0.45, -0.3), (0.42, 1.32, 0.3), clay, bevel=0.04),
        *[ubox((-0.43, y, -0.31), (0.43, y + 0.04, 0.31), clayDark) for y in (0.62, 0.86, 1.1)],
        ubox((-0.55, 1.12, -0.22), (0.55, 1.32, 0.22), clay, bevel=0.03),
    ])
    part(k, "Head", (0, 1.32, 0), [
        ubox((-0.3, 1.32, -0.28), (0.3, 1.78, 0.28), clay, bevel=0.05),
        ubox((-0.32, 1.72, -0.3), (0.32, 1.8, 0.3), clayDark, bevel=0.02),
        ubox((-0.17, 1.39, 0.27), (0.17, 1.71, 0.3), ink),
        blob((0, 1.55, 0.3), (0.13, 0.13, 0.05), gold),
        blob((0, 1.55, 0.345), (0.05, 0.05, 0.02), ink),
    ])
    for side, name in ((-1, "L"), (1, "R")):
        part(k, "Leg" + name, (side * 0.2, 0.5, 0), [ubox((side * 0.2 - 0.13, 0, -0.15), (side * 0.2 + 0.13, 0.5, 0.15), clayDark, bevel=0.03),
                                                       ubox((side * 0.2 - 0.15, 0, -0.18), (side * 0.2 + 0.15, 0.08, 0.24), clay, bevel=0.02)])
        part(k, "Arm" + name, (side * 0.5, 1.22, 0), [ubox((side * 0.5 - 0.1, 0.62, -0.1), (side * 0.5 + 0.1, 1.24, 0.1), clay, bevel=0.03),
                                                       ubox((side * 0.5 - 0.11, 0.55, -0.12), (side * 0.5 + 0.11, 0.66, 0.12), clayDark, bevel=0.02)])


def magpie():
    k = "Magpie"
    part(k, "Body", (0, 0.45, 0), [
        blob((0, 0.5, 0), (0.22, 0.25, 0.3), feather),
        blob((0, 0.45, 0.1), (0.17, 0.18, 0.2), yellow),
        blob((0, 0.66, -0.24), (0.2, 0.19, 0.17), sack),
        rod((-0.16, 0.74, -0.15), (0.16, 0.74, -0.15), 0.015, sack),
    ])
    part(k, "Head", (0, 0.68, 0.2), [
        blob((0, 0.78, 0.28), (0.14, 0.14, 0.14), feather),
        hull([(-0.06, 0.8, 0.38), (0.06, 0.8, 0.38), (-0.05, 0.72, 0.38), (0.05, 0.72, 0.38), (0, 0.75, 0.62)], yellow),
        *[blob((x, 0.83, 0.38), (0.035, 0.035, 0.02), gold, 8) for x in (-0.07, 0.07)],
        hull([(0, 0.9, 0.25), (0, 1.02, 0.18), (0, 0.92, 0.1), (0.01, 0.91, 0.18), (-0.01, 0.91, 0.18)], feather),
    ])
    for side, name in ((-1, "L"), (1, "R")):
        part(k, "Wing" + name, (side * 0.2, 0.6, 0.05), [hull([(side * 0.18, 0.62, 0.15), (side * 0.2, 0.42, 0.1), (side * 0.48, 0.55, -0.3),
                                                               (side * 0.36, 0.38, -0.25), (side * 0.2, 0.6, 0.12), (side * 0.22, 0.4, 0.08)], feather)])
        part(k, "Leg" + name, (side * 0.1, 0.3, 0), limb([(side * 0.1, 0.3, 0), (side * 0.11, 0.15, -0.03), (side * 0.1, 0.02, 0.02)], 0.022, yellow) +
             [rod((side * 0.1, 0.01, 0.0), (side * (0.1 + 0.05 * f), 0.01, 0.12), 0.012, yellow) for f in (-1, 0, 1)])
    part(k, "Tail", (0, 0.45, -0.28), [hull([(-0.08, 0.5, -0.25), (0.08, 0.5, -0.25), (-0.14, 0.42, -0.62), (0.14, 0.42, -0.62), (0, 0.46, -0.6)], feather)])


def rammer():
    k = "Rammer"
    part(k, "Body", (0, 0.75, 0), [
        blob((0, 0.85, -0.05), (0.62, 0.42, 0.95), shell),
        blob((0, 0.62, 0), (0.52, 0.26, 0.85), shellDark),
        *[ubox((-0.5 + abs(z) * 0.15, 1.18 - abs(z) * 0.18, z - 0.03), (0.5 - abs(z) * 0.15, 1.24 - abs(z) * 0.18, z + 0.03), shellDark) for z in (-0.6, -0.3, 0.0, 0.3, 0.6)],
        ubox((-0.015, 0.95, -0.95), (0.015, 1.28, 0.75), ink),
    ])
    part(k, "Head", (0, 0.7, 0.8), [
        blob((0, 0.72, 1.02), (0.36, 0.3, 0.3), shellDark),
        hull([(-0.13, 0.78, 1.2), (0.13, 0.78, 1.2), (-0.13, 0.98, 1.18), (0.13, 0.98, 1.18), (0, 1.4, 1.78)], bone),
        hull([(-0.3, 0.85, 1.05), (-0.22, 0.95, 1.1), (-0.55, 1.15, 1.25)], bone),
        hull([(0.3, 0.85, 1.05), (0.22, 0.95, 1.1), (0.55, 1.15, 1.25)], bone),
        *[blob((x, 0.8, 1.25), (0.045, 0.045, 0.03), red, 8) for x in (-0.18, 0.18)],
    ])
    for z, row in ((0.5, "F"), (-0.05, "M"), (-0.6, "B")):
        for side, name in ((-1, "L"), (1, "R")):
            part(k, "Leg" + row + name, (side * 0.48, 0.62, z), limb([(side * 0.48, 0.62, z), (side * 0.86, 0.42, z + 0.05), (side * 0.92, 0.03, z)], 0.075, shellDark))


def leech():
    k = "Leech"
    spots = [(0.38, 0.16, 0.17), (0.12, 0.14, 0.16), (-0.12, 0.12, 0.14), (-0.34, 0.1, 0.11), (-0.52, 0.07, 0.08)]
    for index, (z, height, radius) in enumerate(spots):
        pieces = [blob((0, height, z), (radius, radius * 0.95, radius * 1.15), pale)]
        if index == 0:
            pieces.append(kit.torus("Piece", 0.11, 0.03, location=tuple(b((0, 0.17, 0.55))), rotation=(math.radians(90), 0, 0), mat=green,
                                    major_segments=20, minor_segments=8))
            pieces.extend(blob((math.cos(a) * 0.08, 0.17 + math.sin(a) * 0.08, 0.56), (0.018, 0.018, 0.03), bone, 6)
                          for a in [i * math.pi / 4 for i in range(8)])
            pieces.append(blob((0, 0.17, 0.5), (0.08, 0.08, 0.04), gum))
        else:
            pieces.append(ubox((-radius * 0.9, height + radius * 0.6, z - 0.01), (radius * 0.9, height + radius * 0.75, z + 0.01), green))
        part(k, "Seg" + str(index + 1), (0, height, z), pieces)


def rattler():
    k = "Rattler"
    part(k, "Body", (0, 0.3, 0), [
        ubox((-0.34, 0.26, -0.34), (0.34, 0.96, 0.34), violet, bevel=0.03),
        *[ubox((x * 0.35 - 0.02, 0.24, z * 0.35 - 0.02), (x * 0.35 + 0.02, 0.98, z * 0.35 + 0.02), trim) for x in (-1, 1) for z in (-1, 1)],
        ubox((-0.36, 0.94, -0.36), (0.36, 0.98, 0.36), trim),
        ubox((-0.2, 0.5, 0.33), (0.2, 0.75, 0.36), magenta),
    ])
    part(k, "Spin", (0, 0.62, -0.36), [
        rod((0, 0.62, -0.34), (0, 0.62, -0.55), 0.03, trim),
        hull([(-0.02, 0.62, -0.55), (0.02, 0.62, -0.55), (-0.02, 0.62, -0.6), (0.02, 0.62, -0.6),
              (-0.2, 0.72, -0.58), (-0.2, 0.52, -0.58), (0.2, 0.72, -0.58), (0.2, 0.52, -0.58)], trim),
    ])
    part(k, "Spring", (0, 0.96, 0), [kit.torus("Piece", 0.09, 0.022, location=tuple(b((0, 1.0 + i * 0.06, 0))), mat=steel,
                                                major_segments=16, minor_segments=6) for i in range(5)])
    part(k, "Head", (0, 1.28, 0), [
        blob((0, 1.45, 0), (0.21, 0.2, 0.2), pale),
        ubox((-0.12, 1.36, 0.17), (0.12, 1.4, 0.2), ink),
        *[ubox((x - 0.01, 1.355, 0.185), (x + 0.01, 1.4, 0.2), bone) for x in (-0.08, -0.04, 0.0, 0.04, 0.08)],
        *[blob((x, 1.5, 0.18), (0.04, 0.05, 0.02), magenta, 8) for x in (-0.08, 0.08)],
        hull([(-0.14, 1.6, -0.05), (0.14, 1.6, -0.05), (0, 1.85, 0.0), (-0.1, 1.6, 0.08), (0.1, 1.6, 0.08)], violet),
        blob((0, 1.86, 0), (0.04, 0.04, 0.04), trim, 8),
    ])
    for side, name in ((-1, "L"), (1, "R")):
        part(k, "Leg" + name, (side * 0.18, 0.3, 0), [rod((side * 0.18, 0.3, 0), (side * 0.2, 0.04, 0.02), 0.04, steel),
                                                        ubox((side * 0.2 - 0.07, 0, -0.06), (side * 0.2 + 0.07, 0.05, 0.12), violet)])


def sentinel():
    k = "Sentinel"
    for index, name in enumerate("ABC"):
        angle = math.radians(90 + index * 120)
        out = Vector((math.cos(angle), 0, math.sin(angle)))
        knee = (out.x * 0.55, 1.15, out.z * 0.55)
        foot = (out.x * 0.85, 0.04, out.z * 0.85)
        part(k, "Leg" + name, (out.x * 0.15, 0.95, out.z * 0.15),
             limb([(out.x * 0.15, 0.95, out.z * 0.15), knee, foot], 0.06, steel, navy) +
             [ubox((foot[0] - 0.08, 0, foot[2] - 0.08), (foot[0] + 0.08, 0.05, foot[2] + 0.08), navy)])
    part(k, "Body", (0, 0.95, 0), [
        kit.cylinder("Piece", 0.22, 0.2, location=tuple(b((0, 0.95, 0))), mat=navy, vertices=16),
        ubox((-0.3, 1.02, -0.28), (0.3, 1.5, 0.28), navy, bevel=0.03),
        *[ubox((-0.31, y, -0.29), (0.31, y + 0.03, 0.29), steel) for y in (1.12, 1.3)],
        ubox((-0.2, 1.08, -0.4), (0.2, 1.42, -0.28), steel, bevel=0.02),
    ])
    part(k, "Head", (0, 1.5, 0), [
        blob((0, 1.62, 0), (0.22, 0.15, 0.22), steel),
        ubox((-0.16, 1.6, 0.17), (0.16, 1.68, 0.22), red),
        rod((0.12, 1.55, 0.1), (0.12, 1.55, 0.62), 0.04, steel),
        rod((0.12, 1.55, 0.62), (0.12, 1.55, 0.68), 0.05, ink),
        rod((-0.1, 1.75, -0.05), (-0.1, 2.05, -0.1), 0.012, steel),
        blob((-0.1, 2.06, -0.1), (0.025, 0.025, 0.025), red, 8),
    ])


builders = [hound, lurker, watcher, magpie, rammer, leech, rattler, sentinel]
for index, build in enumerate(builders):
    SHIFT[0] = (index - 3.5) * 2.4 if MODE == "preview" else 0.0
    build()

if MODE == "export":
    spec = {}
    for obj in PARTS:
        for slot in obj.material_slots:
            if slot.material:
                spec[slot.material.name] = json.loads(slot.material["unity"])
    with open(os.path.join(kit.EXPORT, "Creatures.materials.json"), "w", encoding="utf-8") as handle:
        json.dump(spec, handle, indent=2)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in PARTS:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(kit.EXPORT, "Creatures.fbx"), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='COPY', embed_textures=False, bake_space_transform=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.EXPORT, "Creatures.blend"))
else:
    bpy.ops.object.select_all(action='DESELECT')
    for obj in PARTS:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = PARTS[0]
    bpy.ops.object.duplicate()
    bpy.ops.object.join()
    whole = bpy.context.active_object
    for obj in PARTS:
        obj.hide_render = True
    kit.preview(whole, "Creatures", distance=30.0, elevation=8.0, azimuth=0.0, resolution=1600)
