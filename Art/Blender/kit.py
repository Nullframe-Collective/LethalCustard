import bpy
import bmesh
import json
import math
import os
from mathutils import Vector, Matrix

ROOT = os.path.dirname(os.path.abspath(__file__))
EXPORT = os.path.join(ROOT, "..", "Export")
PREVIEW = os.path.join(ROOT, "..", "Preview")


def reset():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    scene = bpy.context.scene
    scene.unit_settings.system = 'METRIC'
    scene.unit_settings.scale_length = 1.0
    return scene


def material(name, color, metallic=0.0, roughness=0.5, emission=None, emission_strength=0.0, alpha=1.0, texture=None):
    mat = bpy.data.materials.get(name) or bpy.data.materials.new(name)
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    bsdf = nodes.get("Principled BSDF")
    bsdf.inputs["Base Color"].default_value = (*color, 1.0)
    bsdf.inputs["Metallic"].default_value = metallic
    bsdf.inputs["Roughness"].default_value = roughness
    if emission is not None:
        bsdf.inputs["Emission Color"].default_value = (*emission, 1.0)
        bsdf.inputs["Emission Strength"].default_value = emission_strength
    if alpha < 1.0:
        bsdf.inputs["Alpha"].default_value = alpha
        mat.blend_method = 'BLEND'
    if texture:
        image = bpy.data.images.load(texture, check_existing=True)
        node = nodes.new("ShaderNodeTexImage")
        node.image = image
        mat.node_tree.links.new(node.outputs["Color"], bsdf.inputs["Base Color"])
    mat["unity"] = json.dumps({
        "color": list(color), "metallic": metallic, "smoothness": 1.0 - roughness,
        "emission": list(emission) if emission is not None else None, "emissionStrength": emission_strength,
        "alpha": alpha, "texture": os.path.basename(texture) if texture else None
    })
    return mat


def link(obj):
    bpy.context.collection.objects.link(obj)
    return obj


def mesh_object(name, bm):
    mesh = bpy.data.meshes.new(name)
    bm.to_mesh(mesh)
    bm.free()
    return link(bpy.data.objects.new(name, mesh))


def lathe(name, profile, segments=48, mat=None, cap_bottom=False, cap_top=False):
    bm = bmesh.new()
    rings = []
    for step in range(segments):
        angle = 2.0 * math.pi * step / segments
        ca, sa = math.cos(angle), math.sin(angle)
        rings.append([bm.verts.new((r * ca, r * sa, z)) for r, z in profile])
    for step in range(segments):
        a, b = rings[step], rings[(step + 1) % segments]
        for i in range(len(profile) - 1):
            if profile[i][0] < 1e-6 and profile[i + 1][0] < 1e-6:
                continue
            bm.faces.new((a[i], b[i], b[i + 1], a[i + 1]))
    if cap_bottom:
        bm.faces.new([ring[0] for ring in reversed(rings)])
    if cap_top:
        bm.faces.new([ring[-1] for ring in rings])
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-6)
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = mesh_object(name, bm)
    uv_cylinder(obj)
    if mat:
        obj.data.materials.append(mat)
    smooth(obj)
    return obj


def uv_cylinder(obj):
    mesh = obj.data
    if not mesh.uv_layers:
        mesh.uv_layers.new(name="UVMap")
    uv = mesh.uv_layers.active.data
    zs = [v.co.z for v in mesh.vertices]
    low, high = min(zs), max(zs)
    span = max(high - low, 1e-6)
    for poly in mesh.polygons:
        center = poly.center
        base = math.atan2(center.y, center.x)
        for loop in poly.loop_indices:
            co = mesh.vertices[mesh.loops[loop].vertex_index].co
            u = (math.atan2(co.y, co.x) / (2 * math.pi)) % 1.0
            cu = (base / (2 * math.pi)) % 1.0
            if u - cu > 0.5:
                u -= 1.0
            elif cu - u > 0.5:
                u += 1.0
            uv[loop].uv = (u, (co.z - low) / span)


def box(name, size, location=(0, 0, 0), mat=None, bevel=0.0, segments=3):
    bpy.ops.mesh.primitive_cube_add(size=1.0, location=location)
    obj = bpy.context.active_object
    obj.name = name
    obj.scale = size
    bpy.ops.object.transform_apply(scale=True)
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL')
        mod.width = bevel
        mod.segments = segments
        mod.limit_method = 'ANGLE'
        apply(obj)
    if mat:
        obj.data.materials.append(mat)
    unwrap(obj)
    smooth(obj)
    return obj


def cylinder(name, radius, depth, location=(0, 0, 0), rotation=(0, 0, 0), mat=None, vertices=32, bevel=0.0):
    bpy.ops.mesh.primitive_cylinder_add(radius=radius, depth=depth, vertices=vertices, location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL')
        mod.width = bevel
        mod.segments = 3
        mod.limit_method = 'ANGLE'
        apply(obj)
    if mat:
        obj.data.materials.append(mat)
    unwrap(obj)
    smooth(obj)
    return obj


def torus(name, major, minor, location=(0, 0, 0), rotation=(0, 0, 0), mat=None, major_segments=48, minor_segments=16):
    bpy.ops.mesh.primitive_torus_add(major_radius=major, minor_radius=minor, major_segments=major_segments,
                                     minor_segments=minor_segments, location=location, rotation=rotation)
    obj = bpy.context.active_object
    obj.name = name
    if mat:
        obj.data.materials.append(mat)
    unwrap(obj)
    smooth(obj)
    return obj


def extrude_outline(name, points, depth, mat=None, bevel=0.0):
    bm = bmesh.new()
    bottom = [bm.verts.new((x, y, -depth / 2)) for x, y in points]
    top = [bm.verts.new((x, y, depth / 2)) for x, y in points]
    bm.faces.new(list(reversed(bottom)))
    bm.faces.new(top)
    count = len(points)
    for i in range(count):
        j = (i + 1) % count
        bm.faces.new((bottom[i], bottom[j], top[j], top[i]))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    obj = mesh_object(name, bm)
    if bevel > 0:
        mod = obj.modifiers.new("Bevel", 'BEVEL')
        mod.width = bevel
        mod.segments = 3
        mod.limit_method = 'ANGLE'
        bpy.context.view_layer.objects.active = obj
        apply(obj)
    if mat:
        obj.data.materials.append(mat)
    unwrap(obj)
    smooth(obj)
    return obj


def apply(obj):
    bpy.context.view_layer.objects.active = obj
    for mod in list(obj.modifiers):
        bpy.ops.object.modifier_apply(modifier=mod.name)


def smooth(obj, angle=35.0):
    for poly in obj.data.polygons:
        poly.use_smooth = True
    if hasattr(obj.data, "set_sharp_from_angle"):
        obj.data.set_sharp_from_angle(angle=math.radians(angle))


def unwrap(obj):
    bpy.ops.object.select_all(action='DESELECT')
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    bpy.ops.object.mode_set(mode='EDIT')
    bpy.ops.mesh.select_all(action='SELECT')
    bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.02)
    bpy.ops.object.mode_set(mode='OBJECT')


def join(name, objects):
    bpy.ops.object.select_all(action='DESELECT')
    for obj in objects:
        obj.select_set(True)
    bpy.context.view_layer.objects.active = objects[0]
    bpy.ops.object.join()
    result = bpy.context.active_object
    result.name = name
    return result


def finish(name, objects, pivot_bottom=True):
    model = join(name, objects)
    bpy.ops.object.select_all(action='DESELECT')
    model.select_set(True)
    bpy.context.view_layer.objects.active = model
    bpy.ops.object.origin_set(type='ORIGIN_GEOMETRY', center='BOUNDS')
    if pivot_bottom:
        low = min((model.matrix_world @ Vector(c)).z for c in model.bound_box)
        model.location.z -= low
        bpy.context.scene.cursor.location = (model.location.x, model.location.y, 0.0)
        bpy.ops.object.origin_set(type='ORIGIN_CURSOR')
        model.location = (0, 0, 0)
    bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
    return model


def export(model, name):
    os.makedirs(EXPORT, exist_ok=True)
    spec = {slot.material.name: json.loads(slot.material["unity"]) for slot in model.material_slots if slot.material}
    with open(os.path.join(EXPORT, name + ".materials.json"), "w", encoding="utf-8") as handle:
        json.dump(spec, handle, indent=2)
    bpy.ops.object.select_all(action='DESELECT')
    model.select_set(True)
    bpy.ops.export_scene.fbx(filepath=os.path.join(EXPORT, name + ".fbx"), use_selection=True, apply_unit_scale=True,
                             apply_scale_options='FBX_SCALE_UNITS', axis_forward='-Z', axis_up='Y', mesh_smooth_type='FACE',
                             use_mesh_modifiers=True, path_mode='COPY', embed_textures=False, bake_space_transform=True)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(EXPORT, name + ".blend"))


def preview(model, name, distance=None, elevation=28.0, azimuth=35.0, resolution=900):
    os.makedirs(PREVIEW, exist_ok=True)
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.render.film_transparent = False
    scene.view_settings.view_transform = 'Standard'
    scene.view_settings.look = 'None'
    world = bpy.data.worlds.new("Preview")
    world.use_nodes = True
    world.node_tree.nodes["Background"].inputs[0].default_value = (0.02, 0.02, 0.025, 1)
    world.node_tree.nodes["Background"].inputs[1].default_value = 0.12
    scene.world = world
    size = max(model.dimensions)
    center = Vector((0, 0, model.dimensions.z / 2))
    distance = distance or size * 2.6
    el, az = math.radians(elevation), math.radians(azimuth)
    eye = center + Vector((math.cos(el) * math.sin(az), -math.cos(el) * math.cos(az), math.sin(el))) * distance
    cam_data = bpy.data.cameras.new("PreviewCam")
    cam_data.lens = 70
    cam_data.clip_start = 0.001
    cam = link(bpy.data.objects.new("PreviewCam", cam_data))
    cam.location = eye
    cam.rotation_euler = (center - eye).to_track_quat('-Z', 'Y').to_euler()
    scene.camera = cam
    key_data = bpy.data.lights.new("Key", 'AREA')
    key_data.energy = 5 * size * size * 40
    key_data.size = size * 2
    key = link(bpy.data.objects.new("Key", key_data))
    key.location = center + Vector((size * 1.5, -size * 1.2, size * 2.2))
    key.rotation_euler = (center - key.location).to_track_quat('-Z', 'Y').to_euler()
    rim_data = bpy.data.lights.new("Rim", 'AREA')
    rim_data.energy = 2 * size * size * 40
    rim_data.size = size * 2
    rim = link(bpy.data.objects.new("Rim", rim_data))
    rim.location = center + Vector((-size * 1.8, size * 1.6, size * 1.2))
    rim.rotation_euler = (center - rim.location).to_track_quat('-Z', 'Y').to_euler()
    floor_mat = material("PreviewFloor", (0.012, 0.04, 0.02), 0.0, 0.9)
    bpy.ops.mesh.primitive_plane_add(size=size * 12, location=(0, 0, -0.0005))
    floor = bpy.context.active_object
    floor.data.materials.append(floor_mat)
    scene.render.filepath = os.path.join(PREVIEW, name + ".png")
    bpy.ops.render.render(write_still=True)
    for obj in (cam, key, rim, floor):
        bpy.data.objects.remove(obj, do_unlink=True)
