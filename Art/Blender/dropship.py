import bmesh
import bpy
import json
import math
import os
import sys
from mathutils import Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit
import textures
from dropship_interior import Cabin, render_interiors

F = 0.5
DECK_X = 4.6
DECK_Z0 = -6.2
DECK_Z1 = 6.2
CAB_X = 2.8
CAB_Z0 = -4.6
CAB_Z1 = 3.6
WALL = 0.15
CEIL = 3.3
ROOF = 3.45
GATE_X0 = -1.4
GATE_X1 = 1.4
GATE_TOP = 2.9
STAIR_X0 = -3.8
STAIR_X1 = -3.0
STAIR_B = -0.1
STAIR_T = -3.9
LANDING_Z0 = -4.55
RAMP_LEN = 1.6
SIDE_RAMP = (0.3, 2.1)
BACK_RAMP = (-0.9, 0.9)


def b(point):
    x, y, z = point
    return Vector((-x, -z, y))


def hull_mesh(name, points, mat):
    bm = bmesh.new()
    for point in points:
        bm.verts.new(b(point))
    bmesh.ops.convex_hull(bm, input=bm.verts)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = kit.mesh_object(name, bm)
    obj.data.materials.append(mat)
    kit.unwrap(obj)
    kit.smooth(obj)
    return obj


def ubox(name, lo, hi, mat, bevel=0.0, segments=3):
    center = [(lo[i] + hi[i]) / 2 for i in range(3)]
    size = [abs(hi[i] - lo[i]) for i in range(3)]
    obj = kit.box(name, (size[0], size[2], size[1]), location=tuple(b(center)), mat=mat,
                  bevel=bevel, segments=segments)
    return obj


def rod(name, start, end, radius, mat, vertices=10):
    a, c = b(start), b(end)
    direction = c - a
    obj = kit.cylinder(name, radius, direction.length, location=tuple((a + c) / 2), mat=mat, vertices=vertices)
    obj.rotation_mode = 'QUATERNION'
    obj.rotation_quaternion = direction.to_track_quat('Z', 'Y')
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.transform_apply(location=False, rotation=True, scale=False)
    return obj


def ucyl(name, center, radius, height, mat, vertices=20):
    return kit.cylinder(name, radius, height, location=tuple(b(center)), mat=mat, vertices=vertices)


maps = textures.all_textures()
kit.reset()
paint = kit.material("ShipPaint", (1.0, 1.0, 1.0), metallic=0.45, roughness=0.55, texture=maps["ShipHull.png"])
dark = kit.material("ShipDark", (0.06, 0.06, 0.065), metallic=0.6, roughness=0.5)
steel = kit.material("ShipSteel", (0.24, 0.24, 0.25), metallic=0.85, roughness=0.35)
grate = kit.material("ShipFloor", (1.0, 1.0, 1.0), metallic=0.6, roughness=0.6, texture=maps["ShipTread.png"])
hazard = kit.material("ShipHazard", (0.85, 0.6, 0.03), metallic=0.0, roughness=0.6)
black = kit.material("ShipBlack", (0.015, 0.015, 0.015), metallic=0.0, roughness=0.8)
glass = kit.material("ShipGlass", (0.01, 0.02, 0.03), metallic=0.25, roughness=0.1, emission=(0.05, 0.2, 0.25), emission_strength=0.3)
lamp = kit.material("ShipLamp", (1.0, 0.95, 0.85), emission=(1.0, 0.93, 0.8), emission_strength=5.0)
red = kit.material("ShipRedLight", (1.0, 0.1, 0.05), emission=(1.0, 0.08, 0.03), emission_strength=4.0)
cabin = Cabin(ubox, b, CAB_X - WALL, F, CEIL, CAB_Z0 + WALL, CAB_Z1 - WALL)

hull = []

hull.append(ubox("DeckSlab", (-DECK_X, F - 0.22, DECK_Z0), (DECK_X, F, DECK_Z1), grate, bevel=0.02))
hull.append(ubox("DeckFrame", (-DECK_X - 0.06, F - 0.3, DECK_Z0 - 0.06), (DECK_X + 0.06, F - 0.18, DECK_Z1 + 0.06), dark, bevel=0.02))
hull.append(ubox("Skirt", (-DECK_X + 0.5, 0.0, DECK_Z0 + 0.5), (DECK_X - 0.5, F - 0.25, DECK_Z1 - 0.5), dark, bevel=0.05))
for x in (-DECK_X + 0.15, DECK_X - 0.15):
    for z in range(9):
        zz = DECK_Z0 + 0.2 + z * (DECK_Z1 - DECK_Z0 - 0.4) / 8
        hull.append(ubox("EdgeHazard", (x - 0.06, F + 0.001, zz - 0.18), (x + 0.06, F + 0.012, zz + 0.18), hazard if z % 2 == 0 else black))
for x in (-3.6, 3.6):
    for z in (-5.0, 5.0):
        hull.append(ucyl("ThrusterPod", (x, 0.2, z), 0.55, 0.36, steel, vertices=24))
        hull.append(ucyl("ThrusterRing", (x, 0.04, z), 0.42, 0.06, black, vertices=24))


def ramp(name, x0, x1, z0, z1, axis):
    if axis == 'x':
        top = [(x0, F, z0), (x0, F, z1)]
        low = [(x1, 0.0, z0), (x1, 0.0, z1)]
        base = [(x0, 0.0, z0), (x0, 0.0, z1)]
    else:
        top = [(x0, F, z0), (x1, F, z0)]
        low = [(x0, 0.0, z1), (x1, 0.0, z1)]
        base = [(x0, 0.0, z0), (x1, 0.0, z0)]
    hull.append(hull_mesh(name, top + low + base + [(p[0], p[1] - 0.05, p[2]) for p in top], grate))


for side in (-1, 1):
    ramp("SideRamp", side * DECK_X, side * (DECK_X + RAMP_LEN), SIDE_RAMP[0], SIDE_RAMP[1], 'x')
ramp("BackRamp", BACK_RAMP[0], BACK_RAMP[1], DECK_Z1, DECK_Z1 + RAMP_LEN, 'z')

RAIL_H = 1.05


def rail_line(start, end, gaps=()):
    length = math.dist((start[0], start[2]), (end[0], end[2]))
    steps = max(1, int(length / 1.3))
    cuts = [0.0]
    for gap in gaps:
        cuts += [gap[0], gap[1]]
    cuts.append(length)
    cuts.sort()
    for index in range(0, len(cuts), 2):
        a, c = cuts[index], cuts[index + 1]
        if c - a < 0.1:
            continue
        p = [start[i] + (end[i] - start[i]) * a / length for i in range(3)]
        q = [start[i] + (end[i] - start[i]) * c / length for i in range(3)]
        hull.append(rod("RailTop", (p[0], p[1] + RAIL_H, p[2]), (q[0], q[1] + RAIL_H, q[2]), 0.035, steel))
        hull.append(rod("RailMid", (p[0], p[1] + RAIL_H * 0.5, p[2]), (q[0], q[1] + RAIL_H * 0.5, q[2]), 0.025, steel))
        count = max(1, int((c - a) / 1.3))
        for post in range(count + 1):
            t = a + (c - a) * post / count
            r = [start[i] + (end[i] - start[i]) * t / length for i in range(3)]
            hull.append(rod("RailPost", (r[0], r[1], r[2]), (r[0], r[1] + RAIL_H, r[2]), 0.04, dark))
        hull.append(ubox("ToeBoard", (min(p[0], q[0]) - 0.02, p[1], min(p[2], q[2]) - 0.02),
                         (max(p[0], q[0]) + 0.02, p[1] + 0.12, max(p[2], q[2]) + 0.02), hazard))


edge_x = DECK_X - 0.05
edge_z0 = DECK_Z0 + 0.05
edge_z1 = DECK_Z1 - 0.05
side_gap = (SIDE_RAMP[0] - edge_z0, SIDE_RAMP[1] - edge_z0)
rail_line((edge_x, F, edge_z0), (edge_x, F, edge_z1), [side_gap])
rail_line((-edge_x, F, edge_z0), (-edge_x, F, edge_z1), [side_gap])
rail_line((-edge_x, F, edge_z0), (edge_x, F, edge_z0))
rail_line((-edge_x, F, edge_z1), (edge_x, F, edge_z1), [(BACK_RAMP[0] + edge_x, BACK_RAMP[1] + edge_x)])

hull.append(cabin.surface("CabinFloor", (-CAB_X + WALL, F, CAB_Z0 + WALL), (CAB_X - WALL, F + 0.01, CAB_Z1 - WALL), cabin.deck))
hull.append(ubox("WallFront", (-CAB_X, F, CAB_Z0), (CAB_X, ROOF, CAB_Z0 + WALL), paint, bevel=0.02))
hull.append(ubox("WallBackA", (-CAB_X, F, CAB_Z1 - WALL), (GATE_X0, ROOF, CAB_Z1), paint, bevel=0.02))
hull.append(ubox("WallBackB", (GATE_X1, F, CAB_Z1 - WALL), (CAB_X, ROOF, CAB_Z1), paint, bevel=0.02))
hull.append(ubox("WallBackTop", (GATE_X0, GATE_TOP, CAB_Z1 - WALL), (GATE_X1, ROOF, CAB_Z1), paint))
hull.append(ubox("WallLeft", (-CAB_X, F, CAB_Z0), (-CAB_X + WALL, ROOF, CAB_Z1), paint, bevel=0.02))
hull.append(ubox("WallRight", (CAB_X - WALL, F, CAB_Z0), (CAB_X, ROOF, CAB_Z1), paint, bevel=0.02))
hull.append(ubox("GateFrame", (GATE_X0 - 0.16, F, CAB_Z1 - 0.02), (GATE_X0, GATE_TOP + 0.16, CAB_Z1 + 0.08), dark))
hull.append(ubox("GateFrame", (GATE_X1, F, CAB_Z1 - 0.02), (GATE_X1 + 0.16, GATE_TOP + 0.16, CAB_Z1 + 0.08), dark))
hull.append(ubox("GateFrame", (GATE_X0, GATE_TOP, CAB_Z1 - 0.02), (GATE_X1, GATE_TOP + 0.16, CAB_Z1 + 0.08), dark))
for index in range(10):
    xx = GATE_X0 + 0.08 + index * 0.28
    hull.append(ubox("GateHazard", (xx, GATE_TOP + 0.03, CAB_Z1 + 0.08), (xx + 0.14, GATE_TOP + 0.13, CAB_Z1 + 0.09), hazard))
hull.append(ubox("GateSill", (GATE_X0, F, CAB_Z1 - WALL - 0.14), (GATE_X1, F + 0.03, CAB_Z1 + 0.08), steel))
hull.append(ubox("GateHeader", (-CAB_X + WALL, GATE_TOP, CAB_Z1 - WALL - 0.16), (CAB_X - WALL, GATE_TOP + 0.14, CAB_Z1 - WALL), cabin.graphite))
hull.append(ubox("Roof", (-CAB_X - 0.12, ROOF - 0.12, CAB_Z0 - 0.12), (CAB_X + 0.12, ROOF, CAB_Z1 + 0.12), dark, bevel=0.03))
hull.append(cabin.surface("Ceiling", (-CAB_X + WALL, CEIL, CAB_Z0 + WALL), (CAB_X - WALL, CEIL + 0.02, CAB_Z1 - WALL), cabin.enamel))
ix = CAB_X - WALL
hull.append(ubox("WallInner", (-ix, F + 0.01, CAB_Z0 + WALL), (-ix + 0.02, CEIL, CAB_Z1 - WALL), cabin.bulkhead))
hull.append(ubox("WallInner", (ix - 0.02, F + 0.01, CAB_Z0 + WALL), (ix, CEIL, CAB_Z1 - WALL), cabin.bulkhead))
hull.append(cabin.surface("WallInner", (-ix, F + 0.01, CAB_Z1 - WALL - 0.02), (GATE_X0, CEIL, CAB_Z1 - WALL), cabin.enamel))
hull.append(cabin.surface("WallInner", (GATE_X1, F + 0.01, CAB_Z1 - WALL - 0.02), (ix, CEIL, CAB_Z1 - WALL), cabin.enamel))
hull.append(cabin.surface("WallInner", (GATE_X0, GATE_TOP, CAB_Z1 - WALL - 0.02), (GATE_X1, CEIL, CAB_Z1 - WALL), cabin.enamel))
for z in (-3.0, -1.2, 0.6, 2.4):
    hull.append(ubox("CeilingRib", (-ix, CEIL - 0.1, z - 0.06), (ix, CEIL, z + 0.06), cabin.frame))
for z in (-2.2, 1.2):
    hull.append(ubox("LampHousing", (-0.45, CEIL - 0.07, z - 0.35), (0.45, CEIL, z + 0.35), cabin.frame))

hull.append(ubox("WindowFrame", (-CAB_X - 0.03, 1.75, -1.4), (-CAB_X + WALL + 0.03, 2.45, -0.4), dark))
hull.append(ubox("Window", (-CAB_X - 0.04, 1.82, -1.33), (-CAB_X + WALL + 0.04, 2.38, -0.47), glass))

hull.append(ubox("Desk", (-1.15, F, CAB_Z0 + WALL), (1.85, 1.4, CAB_Z0 + 0.85), cabin.graphite, bevel=0.03))
hull.append(ubox("DeskTop", (-1.2, 1.4, CAB_Z0 + WALL), (1.9, 1.46, CAB_Z0 + 0.92), cabin.console, bevel=0.015))
for index in range(7):
    x = -0.9 + index * 0.25
    hull.append(ubox("DeskButton", (x, 1.46, CAB_Z0 + 0.62), (x + 0.1, 1.49, CAB_Z0 + 0.7), cabin.signal if index % 3 == 0 else cabin.status))
hull.append(ubox("DeskDial", (0.4, 1.46, CAB_Z0 + 0.35), (0.9, 1.5, CAB_Z0 + 0.55), black))
hull.append(ubox("MonitorBack", (-1.18, 1.5, CAB_Z0 + WALL), (1.82, CEIL - 0.05, CAB_Z0 + WALL + 0.08), cabin.graphite))
screens = [(-0.35, 2.05, 1.3, 0.85), (1.05, 2.05, 1.15, 0.85),
           (-0.72, 2.92, 0.6, 0.5), (-0.07, 2.92, 0.6, 0.5), (0.58, 2.92, 0.6, 0.5), (1.23, 2.92, 0.6, 0.5)]
front = CAB_Z0 + WALL + 0.08
for cx, cy, w, h in screens:
    hull.append(ubox("Bezel", (cx - w / 2 - 0.05, cy - h / 2 - 0.05, front), (cx + w / 2 + 0.05, cy + h / 2 + 0.05, front + 0.07), cabin.metal, bevel=0.015))
    hull.append(ubox("ScreenGlass", (cx - w / 2, cy - h / 2, front + 0.07), (cx + w / 2, cy + h / 2, front + 0.075), black))

tx = -CAB_X + WALL
hull.append(ubox("TerminalBody", (tx, F, -3.45), (tx + 0.7, 1.35, -2.15), cabin.graphite, bevel=0.03))
hull.append(ubox("TerminalTop", (tx, 1.35, -3.5), (tx + 0.82, 1.42, -2.1), cabin.console, bevel=0.015))
hull.append(ubox("TerminalHood", (tx, 1.42, -3.5), (tx + 0.28, 2.75, -2.1), cabin.console, bevel=0.03))
hull.append(ubox("TerminalVisor", (tx, 2.62, -3.5), (tx + 0.55, 2.75, -2.1), cabin.graphite, bevel=0.02))
hull.append(ubox("TerminalBezel", (tx + 0.28, 1.6, -3.3), (tx + 0.32, 2.5, -2.3), cabin.metal))
hull.append(ubox("TerminalGlass", (tx + 0.32, 1.66, -3.24), (tx + 0.325, 2.44, -2.36), black))
hull.append(ubox("Keyboard", (tx + 0.38, 1.42, -3.15), (tx + 0.62, 1.46, -2.45), dark, bevel=0.01))
for row in range(3):
    for key in range(8):
        z = -3.1 + key * 0.08
        x = tx + 0.42 + row * 0.06
        hull.append(ubox("Key", (x, 1.46, z), (x + 0.045, 1.475, z + 0.06), cabin.metal))

dx = CAB_X - WALL
hull.append(ubox("DoorPanel", (dx - 0.06, 1.1, 2.22), (dx, 1.8, 2.78), cabin.graphite, bevel=0.01))
hull.append(ubox("DoorDisplay", (dx - 0.065, 1.5, 2.3), (dx - 0.06, 1.7, 2.7), black))
hull.append(ubox("DoorCamBezel", (dx - 0.06, 1.88, 2.25), (dx, 2.36, 2.75), cabin.metal))
hull.append(ubox("DoorCamGlass", (dx - 0.065, 1.92, 2.29), (dx - 0.06, 2.32, 2.71), black))

hull.append(ubox("Shelf", (-CAB_X + WALL, F, 2.3), (-2.3, 2.4, 3.15), cabin.graphite))
for level in range(4):
    y = F + 0.08 + level * 0.55
    hull.append(ubox("ShelfBoard", (-2.3, y, 2.28), (-1.93, y + 0.04, 3.17), cabin.frame))
    if level < 3:
        hull.append(ubox("Crate", (-2.28, y + 0.04, 2.4 + (level % 2) * 0.2), (-1.98, y + 0.36, 2.75 + (level % 2) * 0.2), cabin.ochre, bevel=0.02))
hull.append(ubox("Locker", (CAB_X - WALL - 0.55, F, 0.25), (CAB_X - WALL, 2.6, 0.95), cabin.graphite, bevel=0.02))

for x in (STAIR_X0, STAIR_X1):
    hull.append(hull_mesh("Stringer", [(x - 0.04, F, STAIR_B), (x + 0.04, F, STAIR_B), (x - 0.04, ROOF - 0.2, STAIR_T),
                                        (x + 0.04, ROOF - 0.2, STAIR_T), (x - 0.04, F + 0.25, STAIR_B), (x + 0.04, F + 0.25, STAIR_B),
                                        (x - 0.04, ROOF, STAIR_T), (x + 0.04, ROOF, STAIR_T)], dark))
steps = 12
for index in range(steps):
    t = (index + 1) / (steps + 1)
    z = STAIR_B + (STAIR_T - STAIR_B) * t
    y = F + (ROOF - F) * t
    hull.append(ubox("Step", (STAIR_X0 + 0.04, y - 0.04, z - 0.16), (STAIR_X1 - 0.04, y, z + 0.16), grate))
hull.append(ubox("Landing", (STAIR_X0 - 0.05, ROOF - 0.12, LANDING_Z0), (-CAB_X + 0.1, ROOF, STAIR_T), grate))
hull.append(ubox("LandingLeg", (STAIR_X0, F, LANDING_Z0), (STAIR_X0 + 0.12, ROOF - 0.12, LANDING_Z0 + 0.12), dark))
hull.append(rod("StairRail", (STAIR_X0 - 0.02, F + 0.95, STAIR_B), (STAIR_X0 - 0.02, ROOF + 0.95, STAIR_T), 0.03, steel))
hull.append(rod("StairRailPost", (STAIR_X0 - 0.02, F, STAIR_B), (STAIR_X0 - 0.02, F + 0.95, STAIR_B), 0.035, dark))
hull.append(rod("LandingRail", (STAIR_X0 - 0.02, ROOF + 0.95, STAIR_T), (STAIR_X0 - 0.02, ROOF + 0.95, LANDING_Z0), 0.03, steel))
hull.append(rod("LandingRail", (STAIR_X0 - 0.02, ROOF + 0.95, LANDING_Z0), (-CAB_X, ROOF + 0.95, LANDING_Z0), 0.03, steel))
for corner in ((STAIR_X0 - 0.02, LANDING_Z0), (-CAB_X, LANDING_Z0)):
    hull.append(rod("LandingPost", (corner[0], ROOF, corner[1]), (corner[0], ROOF + 0.95, corner[1]), 0.035, dark))

RX = CAB_X + 0.05
RZ0 = CAB_Z0 - 0.05
RZ1 = CAB_Z1 + 0.05
rail_line((-RX, ROOF, RZ0), (RX, ROOF, RZ0), [(0.0, 0.12)])
rail_line((-RX, ROOF, RZ1), (RX, ROOF, RZ1))
rail_line((-RX, ROOF, RZ0), (-RX, ROOF, RZ1), [(0.0, STAIR_T - RZ0 + 0.05)])
rail_line((RX, ROOF, RZ0), (RX, ROOF, RZ1))
hull.append(ubox("RoofUnit", (-1.6, ROOF, -3.6), (0.4, ROOF + 0.7, -1.8), steel, bevel=0.05))
for index in range(6):
    hull.append(ubox("RoofVent", (-1.5, ROOF + 0.7, -3.5 + index * 0.3), (0.3, ROOF + 0.73, -3.4 + index * 0.3), black))
hull.append(ubox("RoofBox", (0.9, ROOF, 0.2), (2.0, ROOF + 0.45, 1.4), dark, bevel=0.04))
hull.append(rod("Antenna", (-2.2, ROOF, -4.1), (-2.2, ROOF + 1.9, -4.1), 0.025, steel))
hull.append(ucyl("AntennaTip", (-2.2, ROOF + 1.95, -4.1), 0.06, 0.1, red, vertices=10))
hull.append(ubox("RearCamera", (-0.15, ROOF - 0.35, CAB_Z1), (0.15, ROOF - 0.15, CAB_Z1 + 0.25), black))
hull.append(ubox("DoorCamera", (1.75, GATE_TOP + 0.2, CAB_Z1), (2.05, GATE_TOP + 0.38, CAB_Z1 + 0.22), black))
for side in (-1, 1):
    hull.append(ubox("Floodlight", (side * CAB_X - 0.15, ROOF - 0.4, CAB_Z0 - 0.08), (side * CAB_X + 0.15, ROOF - 0.2, CAB_Z0), lamp))
    hull.append(ubox("TailLight", (side * CAB_X - 0.1, ROOF - 0.5, CAB_Z1), (side * CAB_X + 0.1, ROOF - 0.3, CAB_Z1 + 0.05), red))
for z in (-3.6, -1.6, 0.6, 2.4):
    hull.append(rod("WallPipe", (CAB_X + 0.06, 0.7, z), (CAB_X + 0.06, ROOF - 0.2, z), 0.05, steel))

ship = kit.join("Hull", [part for part in hull if part])
trim = cabin.build()
bpy.ops.object.select_all(action='DESELECT')

LEAF_Z0 = CAB_Z1 - WALL - 0.11
LEAF_Z1 = CAB_Z1 - WALL - 0.03


def leaf(name, x0, x1):
    parts = [ubox(name + "Plate", (x0, F + 0.03, LEAF_Z0), (x1, GATE_TOP - 0.01, LEAF_Z1), steel, bevel=0.015)]
    for face, depth in ((LEAF_Z0 - 0.025, LEAF_Z0), (LEAF_Z1, LEAF_Z1 + 0.025)):
        inside = face < LEAF_Z0
        frame = cabin.graphite if inside else dark
        stripe = cabin.paint if inside else hazard
        parts.append(ubox(name + "Edge", (x0, F + 0.03, face), (x0 + 0.1, GATE_TOP - 0.01, depth), frame))
        parts.append(ubox(name + "Edge", (x1 - 0.1, F + 0.03, face), (x1, GATE_TOP - 0.01, depth), frame))
        offset = 0.1 if inside else 0
        parts.append(ubox(name + "Edge", (x0 + offset, F + 0.03, face), (x1 - offset, F + 0.15, depth), frame))
        parts.append(ubox(name + "Edge", (x0 + offset, GATE_TOP - 0.13, face), (x1 - offset, GATE_TOP - 0.01, depth), frame))
        for y0, y1 in ((F + 0.3, 1.45), (1.6, GATE_TOP - 0.3)):
            parts.append(ubox(name + "Inset", (x0 + 0.22, y0, face), (x1 - 0.22, y0 + 0.06, depth), frame))
            parts.append(ubox(name + "Inset", (x0 + 0.22, y1 - 0.06, face), (x1 - 0.22, y1, depth), frame))
            offset = 0.06 if inside else 0
            parts.append(ubox(name + "Inset", (x0 + 0.22, y0 + offset, face), (x0 + 0.28, y1 - offset, depth), frame))
            parts.append(ubox(name + "Inset", (x1 - 0.28, y0 + offset, face), (x1 - 0.22, y1 - offset, depth), frame))
        for index in range(5):
            xx = x0 + 0.12 + index * (x1 - x0 - 0.3) / 4
            parts.append(ubox(name + "Hazard", (xx, F + 0.17, face), (xx + 0.08, F + 0.27, depth), stripe))
    center = (x0 + x1) / 2
    parts.append(ubox(name + "Window", (center - 0.2, 1.95, LEAF_Z0 - 0.03), (center + 0.2, 2.35, LEAF_Z1 + 0.03), glass))
    parts.append(ubox(name + "InnerSkin", (x0 + 0.103, F + 0.145, LEAF_Z0 - 0.009),
                      (x1 - 0.103, GATE_TOP - 0.13, LEAF_Z0 + 0.005), cabin.hatch, bevel=0.003, segments=1))
    parts.append(ubox(name + "WindowGasket", (center - 0.24, 1.91, LEAF_Z0 - 0.026),
                      (center + 0.24, 2.39, LEAF_Z0), cabin.rubber, bevel=0.009, segments=2))
    for y in (0.96, 1.055, 1.15):
        parts.append(ubox(name + "KickRib", (center - 0.31, y, LEAF_Z0 - 0.022),
                          (center + 0.31, y + 0.035, LEAF_Z0 - 0.007), cabin.frame, bevel=0.004, segments=1))
    for x in (x0 + 0.16, x1 - 0.19):
        parts.append(ubox(name + "Fastener", (x, 2.55, LEAF_Z0 - 0.023),
                          (x + 0.029, 2.579, LEAF_Z0 - 0.008), cabin.metal, bevel=0.004, segments=1))
    obj = kit.join(name, parts)
    bpy.context.scene.cursor.location = b(((x0 + x1) / 2, F, (LEAF_Z0 + LEAF_Z1) / 2))
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
    return obj


door_left = leaf("DoorL", GATE_X0 - 0.02, 0.01)
door_right = leaf("DoorR", -0.01, GATE_X1 + 0.02)

slope = math.atan2(ROOF - F, STAIR_X1 - STAIR_X0)
walk = [hull_mesh("StairSlope", [(STAIR_X0, F - 0.05, STAIR_B + 0.2), (STAIR_X1, F - 0.05, STAIR_B + 0.2),
                                 (STAIR_X0, ROOF, STAIR_T), (STAIR_X1, ROOF, STAIR_T),
                                 (STAIR_X0, ROOF - 0.15, STAIR_T), (STAIR_X1, ROOF - 0.15, STAIR_T),
                                 (STAIR_X0, F - 0.05, STAIR_B - 0.2), (STAIR_X1, F - 0.05, STAIR_B - 0.2)], black)]
walk_mesh = kit.join("Walk", walk)

os.makedirs(kit.EXPORT, exist_ok=True)
mode = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv and len(sys.argv) > sys.argv.index("--") + 1 else "preview"
if mode == "export":
    spec = {}
    parts = (ship, door_left, door_right, walk_mesh, trim)
    for obj in parts:
        for slot in obj.material_slots:
            if slot.material:
                spec[slot.material.name] = json.loads(slot.material["unity"])
    with open(os.path.join(kit.EXPORT, "Dropship.materials.json"), "w", encoding="utf-8") as handle:
        json.dump(spec, handle, indent=2)
    bpy.ops.object.select_all(action='DESELECT')
    for obj in parts:
        obj.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(kit.EXPORT, "Dropship.fbx"), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='COPY', embed_textures=False, bake_space_transform=True)
    bpy.ops.file.pack_all()
    walk_mesh.hide_render = True
    walk_mesh.hide_set(True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(kit.EXPORT, "Dropship.blend"))
else:
    walk_mesh.hide_render = True
    if mode != "interior":
        for view, elevation, azimuth in (("Front", 24.0, 150.0), ("Back", 22.0, -10.0), ("Side", 20.0, 80.0)):
            kit.preview(ship, "Dropship" + view, distance=26.0, elevation=elevation, azimuth=azimuth, resolution=1000)
    render_interiors(cabin, kit.PREVIEW, screens, front, tx, dx)
