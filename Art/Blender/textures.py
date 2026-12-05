import bpy
import os
import sys

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import kit

TEXTURES = os.path.abspath(os.path.join(kit.ROOT, "..", "Textures"))


def _bake(path, build, resolution=1024):
    kit.reset()
    scene = bpy.context.scene
    scene.render.engine = 'BLENDER_EEVEE_NEXT'
    scene.render.resolution_x = resolution
    scene.render.resolution_y = resolution
    scene.view_settings.view_transform = 'Standard'
    bpy.ops.mesh.primitive_plane_add(size=2.0)
    plane = bpy.context.active_object
    mat = bpy.data.materials.new("Bake")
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
    bpy.context.scene.camera = cam
    scene.render.filepath = path
    bpy.ops.render.render(write_still=True)


def _coord(tree, scale):
    coord = tree.nodes.new("ShaderNodeTexCoord")
    mapping = tree.nodes.new("ShaderNodeMapping")
    mapping.inputs["Scale"].default_value = (scale, scale, 1.0)
    tree.links.new(coord.outputs["Generated"], mapping.inputs["Vector"])
    return mapping.outputs["Vector"]


def _mix(tree, a, b, factor, blend='MULTIPLY'):
    mix = tree.nodes.new("ShaderNodeMix")
    mix.data_type = 'RGBA'
    mix.blend_type = blend
    if isinstance(factor, float):
        mix.inputs["Factor"].default_value = factor
    else:
        tree.links.new(factor, mix.inputs["Factor"])
    tree.links.new(a, mix.inputs[6])
    tree.links.new(b, mix.inputs[7])
    return mix.outputs[2]


def plates(path, base, seam, variation=0.08, grime=0.35):
    def build(tree, emit):
        nodes, links = tree.nodes, tree.links
        vector = _coord(tree, 1.0)
        brick = nodes.new("ShaderNodeTexBrick")
        brick.offset = 0.0
        brick.inputs["Color1"].default_value = (*[c * (1 + variation) for c in base], 1)
        brick.inputs["Color2"].default_value = (*[c * (1 - variation) for c in base], 1)
        brick.inputs["Mortar"].default_value = (*seam, 1)
        brick.inputs["Scale"].default_value = 1.0
        brick.inputs["Mortar Size"].default_value = 0.006
        brick.inputs["Brick Width"].default_value = 0.5
        brick.inputs["Row Height"].default_value = 0.5
        links.new(vector, brick.inputs["Vector"])
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 6.0
        noise.inputs["Detail"].default_value = 10.0
        links.new(vector, noise.inputs["Vector"])
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].position = 0.35
        ramp.color_ramp.elements[0].color = (1 - grime, 1 - grime, 1 - grime, 1)
        ramp.color_ramp.elements[1].position = 0.7
        ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
        links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
        scratch = nodes.new("ShaderNodeTexWave")
        scratch.wave_type = 'BANDS'
        scratch.inputs["Scale"].default_value = 60.0
        scratch.inputs["Distortion"].default_value = 18.0
        scratch.inputs["Detail"].default_value = 4.0
        links.new(vector, scratch.inputs["Vector"])
        scratch_ramp = nodes.new("ShaderNodeValToRGB")
        scratch_ramp.color_ramp.elements[0].position = 0.9
        scratch_ramp.color_ramp.elements[0].color = (1, 1, 1, 1)
        scratch_ramp.color_ramp.elements[1].position = 0.97
        scratch_ramp.color_ramp.elements[1].color = (1.35, 1.35, 1.35, 1)
        links.new(scratch.outputs["Fac"], scratch_ramp.inputs["Fac"])
        rivets = nodes.new("ShaderNodeTexVoronoi")
        rivets.inputs["Scale"].default_value = 32.0
        links.new(vector, rivets.inputs["Vector"])
        rivet_ramp = nodes.new("ShaderNodeValToRGB")
        rivet_ramp.color_ramp.elements[0].position = 0.05
        rivet_ramp.color_ramp.elements[0].color = (0.7, 0.7, 0.7, 1)
        rivet_ramp.color_ramp.elements[1].position = 0.08
        rivet_ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
        links.new(rivets.outputs["Distance"], rivet_ramp.inputs["Fac"])
        color = _mix(tree, brick.outputs["Color"], ramp.outputs["Color"], 1.0)
        color = _mix(tree, color, scratch_ramp.outputs["Color"], 1.0)
        color = _mix(tree, color, rivet_ramp.outputs["Color"], 0.6)
        links.new(color, emit.inputs["Color"])
    _bake(path, build)


def tread(path, base):
    def build(tree, emit):
        nodes, links = tree.nodes, tree.links
        vector = _coord(tree, 1.0)
        mapping = nodes.new("ShaderNodeMapping")
        mapping.inputs["Rotation"].default_value = (0, 0, 0.785)
        mapping.inputs["Scale"].default_value = (20.0, 20.0, 1.0)
        links.new(vector, mapping.inputs["Vector"])
        bricks = nodes.new("ShaderNodeTexBrick")
        bricks.offset = 0.5
        bricks.inputs["Color1"].default_value = (*[c * 2.6 for c in base], 1)
        bricks.inputs["Color2"].default_value = (*[c * 2.3 for c in base], 1)
        bricks.inputs["Mortar"].default_value = (*base, 1)
        bricks.inputs["Scale"].default_value = 1.0
        bricks.inputs["Mortar Size"].default_value = 0.14
        bricks.inputs["Brick Width"].default_value = 0.7
        bricks.inputs["Row Height"].default_value = 0.35
        links.new(mapping.outputs["Vector"], bricks.inputs["Vector"])
        noise = nodes.new("ShaderNodeTexNoise")
        noise.inputs["Scale"].default_value = 8.0
        noise.inputs["Detail"].default_value = 8.0
        links.new(vector, noise.inputs["Vector"])
        ramp = nodes.new("ShaderNodeValToRGB")
        ramp.color_ramp.elements[0].color = (0.65, 0.62, 0.58, 1)
        ramp.color_ramp.elements[1].color = (1, 1, 1, 1)
        links.new(noise.outputs["Fac"], ramp.inputs["Fac"])
        links.new(_mix(tree, bricks.outputs["Color"], ramp.outputs["Color"], 1.0), emit.inputs["Color"])
    _bake(path, build)


def all_textures():
    os.makedirs(TEXTURES, exist_ok=True)
    targets = {
        "ShipHull.png": lambda path: plates(path, (0.11, 0.115, 0.125), (0.03, 0.03, 0.035)),
        "ShipInner.png": lambda path: plates(path, (0.32, 0.33, 0.33), (0.12, 0.12, 0.13), variation=0.06, grime=0.25),
        "ShipTread.png": lambda path: tread(path, (0.07, 0.07, 0.075)),
    }
    for name, make in targets.items():
        path = os.path.join(TEXTURES, name)
        if not os.path.exists(path):
            make(path)
    return {name: os.path.join(TEXTURES, name) for name in targets}


if __name__ == "__main__":
    all_textures()
