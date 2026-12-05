"""Interior finishes and detail for the Dropship generator (dimensions in metres)."""

import json
import struct
import zlib
from pathlib import Path

import bpy
import numpy as np
from mathutils import Matrix, Vector

import kit


def _linear_color(rgb):
    def channel(value):
        value /= 255
        return value / 12.92 if value < 0.04045 else ((value + 0.055) / 1.055) ** 2.4

    return tuple(channel(value) for value in rgb)


def _png(path, pixels):
    def chunk(tag, data):
        return struct.pack(">I", len(data)) + tag + data + struct.pack(">I", zlib.crc32(tag + data))

    height, width, _ = pixels.shape
    rows = b"".join(b"\0" + row.tobytes() for row in pixels)
    path.write_bytes(
        b"\x89PNG\r\n\x1a\n"
        + chunk(b"IHDR", struct.pack(">IIBBBBB", width, height, 8, 2, 0, 0, 0))
        + chunk(b"IDAT", zlib.compress(rows))
        + chunk(b"IEND", b"")
    )


def _surface_maps(folder):
    paths = [folder / name for name in ("CabinEnamel.png", "CabinDeck.png", "CabinDeckNormal.png")]
    if all(path.is_file() for path in paths):
        return paths

    folder.mkdir(parents=True, exist_ok=True)
    random = np.random.default_rng(1482)
    size = 512

    def noise(columns, rows):
        lattice = random.uniform(-1, 1, (rows, columns))
        x = np.arange(size) * columns / size
        y = np.arange(size) * rows / size
        i, j = x.astype(int), y.astype(int)
        u, v = x % 1, y % 1
        u = u * u * (3 - 2 * u)
        v = (v * v * (3 - 2 * v))[:, None]
        lo = lattice[j[:, None], i] * (1 - u) + lattice[j[:, None], (i + 1) % columns] * u
        hi = lattice[(j[:, None] + 1) % rows, i] * (1 - u) + lattice[(j[:, None] + 1) % rows, (i + 1) % columns] * u
        return lo * (1 - v) + hi * v

    grain = random.normal(0, 0.65, (size, size))
    mottling = 4.3 * noise(7, 7) + 2.2 * noise(28, 32)
    enamel = mottling + 1.1 * noise(12, 140) + grain

    y, x = np.mgrid[:size, :size] / size
    # Four rows of shallow non-slip ribs per tile. Both axes wrap at the tile edge.
    row = np.floor(y * 4).astype(int)
    u = np.abs((x * 4 + (row % 2) * 0.5) % 1 - 0.5)
    v = np.abs(y * 4 % 1 - 0.5)
    distance = np.hypot(np.maximum(u - 0.22, 0), v)
    ribs = np.clip((0.087 - distance) / 0.045, 0, 1)
    ribs = ribs * ribs * (3 - 2 * ribs)
    height = 0.54 * ribs + 0.025 * noise(80, 80)
    nx = np.roll(height, 1, axis=1) - np.roll(height, -1, axis=1)
    ny = np.roll(height, -1, axis=0) - np.roll(height, 1, axis=0)
    normal = np.dstack((nx * 2.1, ny * 2.1, np.ones_like(nx)))
    normal /= np.linalg.norm(normal, axis=2, keepdims=True)

    def rgb(base, variation):
        return np.rint(np.clip(np.array(base) + variation[..., None], 0, 255)).astype(np.uint8)

    _png(paths[0], rgb((107, 123, 119), enamel))
    _png(paths[1], rgb((67, 75, 77), 0.65 * mottling + grain + 4.5 * ribs + 8 * ny))
    _png(paths[2], np.rint((normal * 0.5 + 0.5) * 255).astype(np.uint8))
    return paths


def _planar_uv(obj, metres_per_tile):
    """Project each face at a consistent scale across the entire cabin."""
    mesh = obj.data
    uv = mesh.uv_layers.active.data
    for polygon in mesh.polygons:
        axis = max(range(3), key=lambda index: abs(polygon.normal[index]))
        u, v = ((1, 2), (0, 2), (0, 1))[axis]
        for index in polygon.loop_indices:
            point = mesh.vertices[mesh.loops[index].vertex_index].co + obj.location
            uv[index].uv = (point[u] / metres_per_tile, point[v] / metres_per_tile)
    return obj


class Cabin:
    def __init__(self, box, point, width, floor, ceiling, nose, tail):
        self.box = box
        self.point = point
        self.width = width
        self.floor = floor
        self.ceiling = ceiling
        self.nose = nose
        self.tail = tail
        self.details = []
        enamel, deck, normal = _surface_maps(Path(kit.ROOT).parent / "Textures")

        self.enamel = kit.material("CabinEnamel", (1, 1, 1), roughness=0.83, texture=str(enamel))
        self.deck = kit.material("CabinDeck", (1, 1, 1), metallic=0.06, roughness=0.84, texture=str(deck))
        self.enamel.diffuse_color = (*_linear_color((107, 123, 119)), 1)
        self.deck.diffuse_color = (*_linear_color((67, 75, 77)), 1)
        tree = self.deck.node_tree
        bump_texture = tree.nodes.new("ShaderNodeTexImage")
        bump_texture.image = bpy.data.images.load(str(normal), check_existing=True)
        bump_texture.image.colorspace_settings.name = "Non-Color"
        bump = tree.nodes.new("ShaderNodeNormalMap")
        tree.links.new(bump_texture.outputs["Color"], bump.inputs["Color"])
        tree.links.new(bump.outputs["Normal"], tree.nodes["Principled BSDF"].inputs["Normal"])
        self.deck["unity"] = json.dumps(dict(json.loads(self.deck["unity"]), normalTexture=normal.name))

        self.bulkhead = self.solid("Bulkhead", (64, 77, 75), 0.85)
        self.graphite = self.solid("Graphite", (40, 50, 51), 0.81)
        self.frame = self.solid("Frame", (76, 91, 90), 0.7)
        self.metal = self.solid("Hardware", (119, 131, 123), 0.62, metallic=0.18)
        self.console = self.solid("Console", (101, 116, 107), 0.78)
        self.hatch = self.solid("Hatch", (90, 107, 104), 0.73)
        self.rubber = self.solid("Rubber", (35, 41, 40), 0.9)
        self.ochre = self.solid("Ochre", (168, 111, 55), 0.82)
        self.paint = self.solid("Marking", (186, 147, 76), 0.9)
        self.text = self.solid("Stencil", (213, 215, 184), 0.84)
        self.white_light = self.solid("Diffuser", (220, 219, 192), 0.74, glow=1.12)
        self.status = self.solid("Status", (111, 184, 157), 0.63, glow=0.82)
        self.signal = self.solid("Signal", (214, 159, 77), 0.68, glow=0.8)

    @staticmethod
    def solid(name, rgb, roughness, metallic=0, glow=0):
        color = _linear_color(rgb)
        mat = kit.material("Cabin" + name, color, roughness=roughness, metallic=metallic,
                           emission=color if glow else None, emission_strength=glow)
        mat.diffuse_color = (*color, 1)
        return mat

    def surface(self, name, lo, hi, material):
        obj = self.box(name, lo, hi, material)
        return _planar_uv(obj, 0.64 if material == self.deck else 1.2)

    def detail(self, name, lo, hi, material, bevel=0):
        if material in (self.enamel, self.deck):
            obj = self.surface(name, lo, hi, material)
        else:
            obj = self.box(name, lo, hi, material, bevel, segments=1 if bevel < 0.012 else 2)
        self.details.append(obj)

    def side(self, sign, name, span, height, depth, material, bevel=0):
        a, c = sorted(sign * (self.width - value) for value in depth)
        self.detail(name, (a, height[0], span[0]), (c, height[1], span[1]), material, bevel)

    def label(self, name, text, origin, across, normal, size, material=None):
        curve = bpy.data.curves.new(name, 'FONT')
        curve.body = text
        curve.size = size
        curve.space_character = 1.11
        curve.resolution_u = 3
        obj = kit.link(bpy.data.objects.new(name, curve))
        u = self.point(across)
        n = self.point(normal)
        obj.rotation_euler = Matrix((u, n.cross(u), n)).transposed().to_euler()
        obj.location = self.point(origin)
        obj.data.materials.append(material or self.text)
        depsgraph = bpy.context.evaluated_depsgraph_get()
        mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(depsgraph))
        label = kit.link(bpy.data.objects.new(name, mesh))
        label.matrix_world = obj.matrix_world
        bpy.data.objects.remove(obj, do_unlink=True)
        bpy.data.curves.remove(curve)
        self.details.append(label)

    def wall_label(self, sign, name, text, z, y, depth, size, material=None):
        self.label(name, text, (sign * (self.width - depth), y, z), (0, 0, -sign),
                   (-sign, 0, 0), size, material)

    def vent(self, sign, center, y):
        self.side(sign, "VentFrame", (center - 0.34, center + 0.34), (y, y + 0.35),
                  (0.05, 0.103), self.frame, 0.013)
        self.side(sign, "VentRecess", (center - 0.28, center + 0.28), (y + 0.043, y + 0.306),
                  (0.102, 0.108), self.rubber, 0.007)
        for slat in range(5):
            h = y + 0.063 + slat * 0.051
            self.side(sign, "VentSlat", (center - 0.262, center + 0.262), (h, h + 0.018),
                      (0.108, 0.134), self.metal, 0.004)

    def walls(self):
        for sign in (-1, 1):
            self.side(sign, "KickPlate", (self.nose, self.tail - 0.1), (0.53, 0.89),
                      (0.02, 0.05), self.graphite, 0.012)
            self.side(sign, "WallBumper", (self.nose, self.tail - 0.1), (0.91, 0.99),
                      (0.021, 0.077), self.rubber, 0.01)
            self.side(sign, "UpperServiceRaceway", (self.nose, self.tail - 0.13), (2.96, 3.11),
                      (0.02, 0.103), self.graphite, 0.012)
            self.side(sign, "UpperServiceCap", (self.nose, self.tail - 0.13), (2.992, 3.035),
                      (0.1, 0.123), self.frame, 0.006)

            seams = (-4.41, -3.66, -1.72, -0.18, 1.06, 1.92, 3.36)
            for first, second in zip(seams, seams[1:]):
                for low, high in ((1.02, 1.31), (1.355, 2.88)):
                    self.side(sign, "EnamelCassette", (first + 0.012, second - 0.012), (low, high),
                              (0.02, 0.043), self.enamel)
                for z in (first + 0.053, second - 0.053):
                    for y in (1.105, 2.8):
                        self.side(sign, "PanelFastener", (z - 0.013, z + 0.013), (y - 0.013, y + 0.013),
                                  (0.043, 0.049), self.metal, 0.004)

            for z in (-3.69, -1.74, 1.9):
                self.side(sign, "BulkheadStiffener", (z - 0.025, z + 0.025), (0.99, 2.96),
                          (0.042, 0.084), self.frame, 0.009)

        self.vent(1, -0.68, 2.28)
        self.vent(-1, 0.48, 1.99)
        self.side(1, "ServicePanel", (-1.03, -0.32), (1.46, 2.12), (0.044, 0.075), self.frame, 0.016)
        self.side(1, "ServicePanelInset", (-0.982, -0.369), (1.5, 2.08),
                  (0.075, 0.084), self.graphite, 0.008)
        for index in range(3):
            z = -0.91 + index * 0.15
            self.side(1, "ServiceIndicator", (z, z + 0.074), (1.81, 1.83),
                      (0.084, 0.093), self.status if index < 2 else self.signal, 0.004)
        self.side(1, "ServiceLatch", (-0.84, -0.53), (1.57, 1.607),
                  (0.084, 0.118), self.metal, 0.008)
        for z in (-1.43, -0.37):
            self.side(-1, "PortholeGasket", (z - 0.035, z + 0.035), (1.722, 2.478),
                      (0.031, 0.068), self.graphite, 0.011)
        for y in (1.736, 2.464):
            self.side(-1, "PortholeGasket", (-1.425, -0.375), (y - 0.022, y + 0.022),
                      (0.031, 0.068), self.graphite, 0.009)

    def deck_details(self):
        top = self.floor + 0.014
        # Thin strips define the removable deck plates and stay above the floor.
        for x in (-1.48, 1.48):
            self.detail("DeckChannel", (x - 0.025, top - 0.003, -3.63),
                        (x + 0.025, top, 3.09), self.graphite)
            for z in (-3.42, -2.06, -0.7, 0.66, 2.02):
                self.detail("LaneMarking", (x - 0.048, top, z), (x + 0.048, top + 0.002, z + 0.41),
                            self.paint)
        for z in (-3.63, -2.54, -1.18, 0.18, 1.54, 2.9):
            self.detail("DeckJoint", (-1.48, top - 0.003, z - 0.014),
                        (1.48, top, z + 0.014), self.graphite)
            for x in (-1.36, 1.36):
                self.detail("DeckAnchor", (x - 0.038, top - 0.003, z - 0.037),
                            (x + 0.038, top + 0.002, z + 0.039), self.frame, 0.004)

        self.detail("ThresholdMat", (-1.41, top - 0.003, 3.018), (1.41, top + 0.008, 3.294),
                    self.rubber, 0.004)
        for index in range(12):
            x = -1.35 + index * 0.225
            self.detail("ThresholdMarking", (x, top + 0.008, 3.116),
                        (x + 0.113, top + 0.01, 3.181), self.paint)

    def overhead(self):
        for x in (-2.14, 2.14):
            self.detail("CeilingConduit", (x - 0.063, 3.142, self.nose + 0.06),
                        (x + 0.063, self.ceiling, self.tail - 0.24), self.graphite, 0.012)
            self.detail("CeilingConduitLid", (x - 0.039, 3.126, self.nose + 0.12),
                        (x + 0.039, 3.148, self.tail - 0.3), self.frame, 0.007)
            for z in (-3.0, -1.2, 0.6, 2.4):
                self.detail("ConduitBracket", (x - 0.098, 3.107, z - 0.049),
                            (x + 0.098, 3.16, z + 0.049), self.metal, 0.008)

        for z in (-2.2, 1.2):
            self.detail("FixtureFrame", (-0.69, 3.195, z - 0.368), (0.69, 3.264, z + 0.368),
                        self.graphite, 0.022)
            for offset in (-0.125, 0.125):
                self.detail("LampRecess", (-0.57, 3.181, z + offset - 0.091),
                            (0.57, 3.2, z + offset + 0.091), self.frame, 0.01)
                self.detail("LampDiffuser", (-0.53, 3.166, z + offset - 0.051),
                            (0.53, 3.182, z + offset + 0.051), self.white_light, 0.011)
            for x in (-0.6, 0.6):
                self.detail("FixtureFastener", (x - 0.02, 3.182, z - 0.02),
                            (x + 0.02, 3.198, z + 0.02), self.metal, 0.005)

    def cockpit(self):
        self.detail("ConsoleKickPlate", (-1.125, 0.54, -3.748), (1.824, 0.72, -3.712), self.rubber, 0.01)
        for x in (-1.01, 0.51):
            self.detail("ConsoleCabinetFrame", (x, 0.777, -3.748), (x + 1.2, 1.318, -3.714),
                        self.frame, 0.022)
            self.detail("ConsoleCabinetDoor", (x + 0.037, 0.805, -3.714),
                        (x + 1.163, 1.286, -3.698), self.console, 0.013)
            self.detail("ConsoleCabinetHandle", (x + 0.42, 1.18, -3.698),
                        (x + 0.77, 1.224, -3.665), self.graphite, 0.008)
        for x in (-0.9, -0.65, -0.4, -0.15, 0.1, 0.35, 0.6):
            self.detail("ButtonMount", (x - 0.024, 1.458, -4.009),
                        (x + 0.124, 1.466, -3.877), self.graphite, 0.004)

        for x0, x1 in ((-1.24, -1.139), (1.817, 1.914)):
            self.detail("MonitorUpright", (x0, 1.467, -4.401), (x1, 3.253, -4.332), self.graphite, 0.012)
        self.detail("MonitorCrown", (-1.24, 3.228, -4.394), (1.914, 3.267, -4.269), self.graphite, 0.01)
        self.detail("MonitorStatusRail", (-1.12, 1.47, -4.405), (1.81, 1.544, -4.326), self.frame, 0.008)
        for x in (-0.98, -0.88, 1.61, 1.71):
            self.detail("MonitorStatus", (x, 1.497, -4.326), (x + 0.051, 1.518, -4.313), self.status, 0.003)

        self.side(-1, "TerminalCabinetDoor", (-3.393, -2.208), (0.61, 1.282), (0.7, 0.742), self.frame, 0.014)
        self.side(-1, "TerminalServiceHatch", (-3.327, -2.274), (0.675, 1.225),
                  (0.741, 0.755), self.console, 0.008)
        self.side(-1, "TerminalHandle", (-2.969, -2.621), (1.087, 1.137), (0.755, 0.796), self.graphite, 0.009)
        for z in (-3.432, -2.168):
            self.side(-1, "TerminalBumper", (z - 0.03, z + 0.03), (1.53, 2.593),
                      (0.279, 0.379), self.graphite, 0.009)
        self.side(-1, "TerminalStatusTray", (-3.28, -2.32), (1.496, 1.564), (0.28, 0.367), self.graphite, 0.008)
        for z in (-3.133, -3.023, -2.913):
            self.side(-1, "TerminalStatus", (z, z + 0.069), (1.523, 1.541), (0.367, 0.379), self.status, 0.003)

    def airlock(self):
        for sign in (-1, 1):
            a, c = sorted((sign * 1.421, sign * 1.61))
            self.detail("GateJamb", (a, 0.543, 3.279), (c, 2.885, 3.441), self.frame, 0.017)
            self.detail("GateJambInset", (a + 0.039, 0.619, 3.265), (c - 0.039, 2.822, 3.28),
                        self.graphite, 0.008)
            for y in (0.72, 1.8, 2.7):
                self.detail("GateJambSignal", (a + 0.067, y, 3.259), (c - 0.063, y + 0.065, 3.272),
                            self.signal, 0.007)
        self.side(1, "DoorStationGuard", (2.19, 2.81), (1.102, 1.165), (0.05, 0.116), self.graphite, 0.008)
        self.side(1, "DoorStationGuard", (2.19, 2.81), (1.77, 1.855), (0.05, 0.116), self.graphite, 0.008)
        for z in (2.206, 2.795):
            self.side(1, "DoorStationEdge", (z - 0.025, z + 0.025), (1.125, 1.828),
                      (0.05, 0.113), self.frame, 0.009)

        self.side(1, "LockerDoor", (0.298, 0.902), (0.62, 2.515), (0.55, 0.575), self.enamel)
        self.side(1, "LockerHandle", (0.461, 0.539), (1.235, 1.553), (0.568, 0.631), self.rubber, 0.012)
        self.side(1, "LockerHandleGrip", (0.481, 0.52), (1.271, 1.526), (0.626, 0.65), self.metal, 0.006)
        for level in range(4):
            y = 2.032 + level * 0.056
            self.side(1, "LockerVent", (0.406, 0.794), (y, y + 0.023), (0.575, 0.583), self.graphite, 0.004)

        for z in (2.283, 3.152):
            self.side(-1, "ShelfUpright", (z - 0.024, z + 0.024), (0.538, 2.45),
                      (0.331, 0.73), self.frame, 0.014)
        for level in range(4):
            y = self.floor + 0.08 + level * 0.55
            self.side(-1, "ShelfRetainingLip", (2.299, 3.14), (y - 0.006, y + 0.092),
                      (0.695, 0.737), self.graphite, 0.007)
            if level < 3:
                z = 2.4 + (level % 2) * 0.2
                self.side(-1, "CaseLid", (z + 0.018, z + 0.331), (y + 0.256, y + 0.322),
                          (0.662, 0.68), self.ochre, 0.007)
                self.side(-1, "CaseLatch", (z + 0.155, z + 0.195), (y + 0.215, y + 0.294),
                          (0.68, 0.687), self.graphite, 0.006)

    def build(self):
        self.detail("CockpitWall", (-self.width + 0.015, self.floor + 0.016, self.nose + 0.001),
                    (self.width - 0.015, self.ceiling, self.nose + 0.026), self.enamel)
        self.walls()
        self.deck_details()
        self.overhead()
        self.cockpit()
        self.airlock()
        return kit.join("CabinTrim", self.details)


def render_interiors(cabin, folder, screens, monitor_plane, terminal_wall, door_wall):
    """Render the model with temporary lighting and stand-ins for live displays."""
    scene = bpy.context.scene
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 16
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 5
    scene.render.resolution_x = 1280
    scene.render.resolution_y = 800
    scene.render.resolution_percentage = 100
    scene.view_settings.view_transform = 'AgX'
    scene.view_settings.exposure = 0.45
    Path(folder).mkdir(parents=True, exist_ok=True)

    for z in (-2.2, 1.2):
        data = bpy.data.lights.new("CabinPreviewLight", 'AREA')
        data.energy = 180
        data.color = (1, 0.92, 0.79)
        data.shape = 'RECTANGLE'
        data.size = 1.06
        data.size_y = 0.39
        obj = kit.link(bpy.data.objects.new(data.name, data))
        obj.location = cabin.point((0, 3.135, z))
    data = bpy.data.lights.new("BounceFill", 'POINT')
    data.energy = 35
    data.color = (0.78, 0.91, 1)
    data.shadow_soft_size = 1.0
    obj = kit.link(bpy.data.objects.new(data.name, data))
    obj.location = cabin.point((0.6, 2.4, -0.1))

    display = Cabin.solid("PreviewDisplay", (18, 39, 38), 0.82, glow=0.38)
    phosphor = Cabin.solid("PreviewPhosphor", (142, 221, 163), 0.69, glow=0.75)
    warm = Cabin.solid("PreviewAlert", (226, 167, 77), 0.69, glow=0.65)
    for (cx, cy, w, h), lines in zip(screens, (
        ("NAVIGATION", "ORBITAL HOLD", "SYSTEMS READY"),
        ("EXTERIOR CAMERA", "AWAITING LINK"),
        ("QUOTA", "$0 / $300"),
        ("DEADLINE", "3 DAYS"),
        ("SIGNAL", "STANDBY"),
        ("CABIN CAM", "LINK ONLINE"),
    )):
        z = monitor_plane + 0.077
        cabin.box("PreviewMonitor", (cx - w / 2, cy - h / 2, z - 0.001),
                  (cx + w / 2, cy + h / 2, z + 0.001), display)
        for row, line in enumerate(lines):
            cabin.label("PreviewReadout", line, (cx + w * 0.43, cy + h * 0.25 - row * h * 0.20, z + 0.002),
                        (-1, 0, 0), (0, 0, 1), min(w * 0.10, 0.092), phosphor)

    cabin.box("PreviewTerminal", (terminal_wall + 0.327, 1.66, -3.24),
              (terminal_wall + 0.329, 2.44, -2.36), display)
    for row, line in enumerate(("CUSTARD OS", "CREDITS  $60", 'TYPE "HELP"', "> _")):
        cabin.wall_label(-1, "PreviewTerminalText", line, -3.18, 2.33 - row * 0.134, 0.33, 0.075, phosphor)

    cabin.box("PreviewDoorDisplay", (door_wall - 0.074, 1.5, 2.3),
              (door_wall - 0.072, 1.7, 2.7), display)
    cabin.wall_label(1, "PreviewDoorDisplayText", "SEALED", 2.643, 1.567, 0.075, 0.063, warm)
    for z, mat in ((2.62, phosphor), (2.38, warm)):
        cabin.box("PreviewDoorButton", (door_wall - 0.105, 1.247, z - 0.048),
                  (door_wall - 0.071, 1.353, z + 0.048), mat, 0.013)
    cabin.box("PreviewLeverBase", (1.39, 1.43, -4.15), (1.61, 1.51, -3.85), cabin.graphite, 0.024)
    kit.cylinder("PreviewLeverShaft", 0.024, 0.29, location=cabin.point((1.5, 1.655, -4)),
                 mat=cabin.metal, vertices=12)
    kit.box("PreviewLeverGrip", (0.11, 0.092, 0.105), location=cabin.point((1.5, 1.81, -4)),
            mat=warm, bevel=0.032)

    settings = (
        ("DropshipCabinAirlock", (1.12, 1.79, -1.43), (0.05, 1.75, 3.0)),
        ("DropshipCabinCockpit", (1.76, 1.78, -0.27), (-0.58, 1.85, -4.26)),
    )
    for name, eye, aim in settings:
        data = bpy.data.cameras.new(name)
        data.lens = 22
        data.clip_start = 0.045
        cam = kit.link(bpy.data.objects.new(name, data))
        cam.location = cabin.point(eye)
        cam.rotation_euler = (cabin.point(aim) - cam.location).to_track_quat('-Z', 'Y').to_euler()
        scene.camera = cam
        scene.render.filepath = str(Path(folder) / (name + ".png"))
        bpy.ops.render.render(write_still=True)
