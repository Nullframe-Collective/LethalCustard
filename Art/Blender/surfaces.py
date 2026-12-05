import bpy
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit


def _bake_plane(path, build, resolution=1024):
    kit.reset()
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.view_settings.view_transform = 'Standard'
    bpy.ops.mesh.primitive_plane_add(size=2.0)
    plane = bpy.context.active_object
    mat = bpy.data.materials.new("Surface")
    mat.use_nodes = True
    nodes = mat.node_tree.nodes
    nodes.clear()
    out = nodes.new("ShaderNodeOutputMaterial")
    emit = nodes.new("ShaderNodeEmission")
    mat.node_tree.links.new(emit.outputs[0], out.inputs[0])
    build(mat.node_tree, emit)
    plane.data.materials.append(mat)
    cam_data = bpy.data.cameras.new("Cam")
    cam_data.type = 'ORTHO'
    cam_data.ortho_scale = 2.0
    cam = kit.link(bpy.data.objects.new("Cam", cam_data))
    cam.location = (0, 0, 2)
    scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def wood(path, dark=(0.16, 0.075, 0.035), light=(0.42, 0.22, 0.1)):
    def build(tree, emit):
        nodes, links = tree.nodes, tree.links
        coord = nodes.new("ShaderNodeTexCoord")
        mapping = nodes.new("ShaderNodeMapping")
        mapping.inputs["Scale"].default_value = (1.0, 6.0, 1.0)
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 3.0
        noise.inputs["Detail"].default_value = 8.0
        noise.inputs["Distortion"].default_value = 1.2
        wave = nodes.new("ShaderNodeTexWave")
        wave.wave_type = 'BANDS'
        wave.bands_direction = 'X'
        wave.inputs["Scale"].default_value = 4.0
        wave.inputs["Distortion"].default_value = 6.0
        wave.inputs["Detail"].default_value = 3.0
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = (*dark, 1)
        ramp.color_ramp.elements[1].color = (*light, 1)
        fine = nodes.new("ShaderNodeTexNoise")
        fine.inputs["Scale"].default_value = 140.0
        mix = nodes.new("ShaderNodeMix")
        mix.data_type = 'RGBA'
        mix.blend_type = 'MULTIPLY'
        mix.inputs["Factor"].default_value = 0.25
        links.new(coord.outputs["Generated"], mapping.inputs["Vector"])
        links.new(mapping.outputs["Vector"], noise.inputs["Vector"])
        links.new(noise.outputs["Color"], wave.inputs["Vector"])
        links.new(wave.outputs["Fac"], ramp.inputs["Fac"])
        links.new(mapping.outputs["Vector"], fine.inputs["Vector"])
        links.new(ramp.outputs["Color"], mix.inputs[6])
        links.new(fine.outputs["Color"], mix.inputs[7])
        links.new(mix.outputs[2], emit.inputs["Color"])
    _bake_plane(path, build)


def felt(path, color=(0.035, 0.17, 0.08)):
    def build(tree, emit):
        nodes, links = tree.nodes, tree.links
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 220.0
        noise.inputs["Detail"].default_value = 4.0
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = (color[0] * 0.75, color[1] * 0.75, color[2] * 0.75, 1)
        ramp.color_ramp.elements[1].color = (color[0] * 1.2, color[1] * 1.2, color[2] * 1.2, 1)
        links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
        links.new(ramp.outputs["Color"], emit.inputs["Color"])
    _bake_plane(path, build)
