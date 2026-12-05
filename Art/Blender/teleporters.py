import bpy
import json
import math
import os
import sys
from mathutils import Euler, Matrix, Vector

sys.path.append(os.path.dirname(os.path.abspath(__file__)))
import kit


def place(obj, rotation=(0, 0, 0), location=(0, 0, 0)):
    matrix = Matrix.Translation(Vector(location)) @ Euler(rotation).to_matrix().to_4x4()
    obj.data.transform(matrix)
    obj.data.update()
    return obj


def box(name, size, location, mat, bevel=0.0, rotation=(0, 0, 0)):
    return place(kit.box(name, size, location=(0, 0, 0), mat=mat, bevel=bevel), rotation, location)


def cyl(name, radius, depth, location, mat, rotation=(0, 0, 0), vertices=32, bevel=0.0):
    return place(kit.cylinder(name, radius, depth, location=(0, 0, 0), mat=mat, vertices=vertices, bevel=bevel), rotation, location)


def ring(name, major, minor, location, mat, rotation=(0, 0, 0)):
    obj = kit.torus(name, major, minor, location=(0, 0, 0), mat=mat, major_segments=48, minor_segments=10)
    return place(obj, rotation, location)


def turned(name, profile, location, mat, segments=40):
    return place(kit.lathe(name, profile, segments=segments, mat=mat), (0, 0, 0), location)


def materials():
    return {
        "dark": kit.material("PortDark", (0.06, 0.065, 0.07), metallic=0.4, roughness=0.45),
        "steel": kit.material("PortSteel", (0.42, 0.43, 0.45), metallic=0.8, roughness=0.3),
        "hazard": kit.material("PortHazard", (0.85, 0.6, 0.05), roughness=0.5),
        "black": kit.material("PortBlack", (0.015, 0.015, 0.02), roughness=0.6),
        "blue": kit.material("PortBlue", (0.1, 0.45, 1.0), emission=(0.15, 0.55, 1.0), emission_strength=1.6),
        "glass": kit.material("PortGlass", (0.3, 0.7, 1.0), roughness=0.1, emission=(0.25, 0.7, 1.0), emission_strength=1.6, alpha=0.6),
        "red": kit.material("PortRed", (0.8, 0.05, 0.03), emission=(1.0, 0.06, 0.02), emission_strength=1.4),
        "redglass": kit.material("PortRedGlass", (0.6, 0.06, 0.04), roughness=0.1, emission=(0.9, 0.08, 0.03), emission_strength=0.7, alpha=0.6),
    }


def teleporter(m):
    parts = [
        cyl("Mount", 0.42, 0.05, (0, 0, -0.025), m["dark"], vertices=40, bevel=0.01),
        cyl("Stem", 0.09, 0.22, (0, 0, -0.16), m["steel"], vertices=20),
        turned("Housing", [(0.0, -0.27), (0.2, -0.27), (0.36, -0.33), (0.42, -0.42), (0.44, -0.5), (0.0, -0.5)], (0, 0, 0), m["dark"], segments=48),
        ring("EmitterRing", 0.4, 0.035, (0, 0, -0.53), m["blue"]),
        cyl("EmitterRim", 0.37, 0.04, (0, 0, -0.52), m["black"], vertices=48),
        cyl("Lens", 0.3, 0.03, (0, 0, -0.555), m["glass"], vertices=48),
        cyl("LensCore", 0.12, 0.02, (0, 0, -0.58), m["blue"], vertices=32),
    ]
    for index in range(6):
        angle = index * math.pi / 3
        parts.append(box("Fin", (0.04, 0.16, 0.2), (math.cos(angle) * 0.33, math.sin(angle) * 0.33, -0.33), m["steel"],
                         rotation=(0, 0, angle + math.pi / 2)))
        parts.append(cyl("Bolt", 0.025, 0.02, (math.cos(angle + 0.5) * 0.36, math.sin(angle + 0.5) * 0.36, -0.06), m["steel"], vertices=10))
    for index in range(3):
        angle = index * math.tau / 3 + 0.3
        parts.append(cyl("Coil", 0.035, 0.12, (math.cos(angle) * 0.2, math.sin(angle) * 0.2, -0.22), m["blue"], vertices=12))
    return kit.join("Teleporter", parts)


def inverse(m):
    parts = [
        cyl("Base", 0.78, 0.06, (0, 0, 0.03), m["dark"], vertices=56, bevel=0.015),
        cyl("Plate", 0.7, 0.03, (0, 0, 0.075), m["black"], vertices=56),
        ring("OuterGlow", 0.66, 0.025, (0, 0, 0.095), m["red"]),
        cyl("Grid", 0.56, 0.02, (0, 0, 0.1), m["redglass"], vertices=48),
        ring("InnerGlow", 0.3, 0.02, (0, 0, 0.115), m["red"]),
        cyl("Hub", 0.12, 0.03, (0, 0, 0.125), m["steel"], vertices=24),
    ]
    for index in range(12):
        angle = index * math.tau / 12
        parts.append(box("Stripe", (0.1, 0.05, 0.012), (math.cos(angle) * 0.735, math.sin(angle) * 0.735, 0.066),
                         m["hazard"] if index % 2 == 0 else m["black"], rotation=(0, 0, angle + math.pi / 2)))
    for index in range(4):
        angle = index * math.pi / 2 + math.pi / 4
        parts.append(box("Emitter", (0.09, 0.09, 0.22), (math.cos(angle) * 0.62, math.sin(angle) * 0.62, 0.17), m["steel"], bevel=0.01))
        parts.append(box("EmitterTip", (0.06, 0.06, 0.04), (math.cos(angle) * 0.62, math.sin(angle) * 0.62, 0.3), m["red"]))
    return kit.join("InverseTeleporter", parts)


def export(model, name):
    kit.export(model, name)


kit.reset()
m = materials()
mode = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else "preview"
for name, build in (("Teleporter", teleporter), ("InverseTeleporter", inverse)):
    for obj in list(bpy.data.objects):
        bpy.data.objects.remove(obj, do_unlink=True)
    model = build(m)
    bpy.ops.object.select_all(action='DESELECT')
    model.select_set(True)
    bpy.context.view_layer.objects.active = model
    if mode == "export":
        export(model, name)
    else:
        if name == "Teleporter":
            place(model, rotation=(math.pi, 0, 0))
        kit.preview(model, name, elevation=22.0 if name == "InverseTeleporter" else 28.0, resolution=700)
