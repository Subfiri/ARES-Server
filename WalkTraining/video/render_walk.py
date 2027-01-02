"""Draws a walk with Blender: blender -b --factory-startup -P render_walk.py -- <scene.json> <folder> <index> [<first frame> <frames>]

The scene is what Ares.WalkTraining writes. The pictures go into the folder as 00000.png and so on, 30 for each second of the video.
Everything in them is made here from plain shapes: only the lengths and the movement come from the scene.
"""

import json
import math
import os
import random
import sys

import bmesh
import bpy
from mathutils import Matrix, Quaternion, Vector

FPS = 30
WIDTH, HEIGHT = 960, 800
SENSOR = 36.0
COLORS = [(0.03, 0.42, 0.55), (0.85, 0.30, 0.05), (0.30, 0.55, 0.10), (0.50, 0.20, 0.60)]
RAIDER_HEIGHT = 1.8
RAIDERS_APART = 6.0
RAIDERS_ASIDE = 4.5


# The scene is in centimetres with Y to the right; Blender is in metres with Y to the left.
def place(value):
    return Vector((value["x"], -value["y"], value["z"])) / 100


def turn(value):
    return Quaternion((value["w"], -value["x"], value["y"], -value["z"]))


def material(name, color, rough=0.6, glow=0.0):
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    shader = made.node_tree.nodes["Principled BSDF"]
    shader.inputs["Base Color"].default_value = (*color, 1)
    shader.inputs["Roughness"].default_value = rough
    if glow:
        shader.inputs["Emission Color"].default_value = (*color, 1)
        shader.inputs["Emission Strength"].default_value = glow
    return made


def ground_material():
    """Grey with a line every metre and a stronger one every five."""
    made = material("ground", (0.42, 0.42, 0.40), 0.95)
    nodes, links = made.node_tree.nodes, made.node_tree.links
    axes = nodes.new("ShaderNodeSeparateXYZ")
    links.new(nodes.new("ShaderNodeNewGeometry").outputs["Position"], axes.inputs[0])

    def math_node(operation, first, second):
        node = nodes.new("ShaderNodeMath")
        node.operation = operation
        for index, value in enumerate((first, second)):
            if isinstance(value, (int, float)):
                node.inputs[index].default_value = value
            else:
                links.new(value, node.inputs[index])
        return node.outputs[0]

    def lines(apart, wide):
        both = [math_node("LESS_THAN", math_node("FLOORED_MODULO", math_node("ADD", axes.outputs[axis], wide / 2), apart), wide) for axis in (0, 1)]
        return math_node("MAXIMUM", *both)

    dark = math_node("MAXIMUM", math_node("MULTIPLY", lines(1.0, 0.03), 0.45), math_node("MULTIPLY", lines(5.0, 0.08), 0.85))
    mix = nodes.new("ShaderNodeMix")
    mix.data_type = "RGBA"
    links.new(dark, mix.inputs["Factor"])
    mix.inputs["A"].default_value = (0.42, 0.42, 0.40, 1)
    mix.inputs["B"].default_value = (0.07, 0.07, 0.08, 1)
    links.new(mix.outputs["Result"], nodes["Principled BSDF"].inputs["Base Color"])
    return made


def add(name, mesh, *materials):
    made = bpy.data.objects.new(name, mesh)
    for one in materials:
        mesh.materials.append(one)
    bpy.context.scene.collection.objects.link(made)
    return made


def built(name, build):
    """A mesh of what a function adds to an empty one."""
    shape = bmesh.new()
    build(shape)
    mesh = bpy.data.meshes.new(name)
    shape.to_mesh(mesh)
    shape.free()
    return mesh


def boxes(name, blocks):
    """One mesh of many turned boxes."""
    corners, faces = [], []
    for block in blocks:
        middle, rotation, half = place(block["middle"]), turn(block["turn"]), block["half"]
        first = len(corners)
        for x in (-1, 1):
            for y in (-1, 1):
                for z in (-1, 1):
                    corners.append(middle + rotation @ (Vector((x * half["x"], y * half["y"], z * half["z"])) / 100))
        faces += [[first + corner for corner in face] for face in ((0, 1, 3, 2), (4, 6, 7, 5), (0, 4, 5, 1), (2, 3, 7, 6), (0, 2, 6, 4), (1, 5, 7, 3))]
    mesh = bpy.data.meshes.new(name)
    mesh.from_pydata(corners, [], faces)
    return mesh


def relief(given):
    """The ground of a map from its heights: rows along Y, and nothing where no height is known."""
    corner, apart, across = given["corner"], given["apart"], given["across"]
    points, numbers = [], {}
    for index, height in enumerate(given["heights"]):
        if height is not None:
            row, column = divmod(index, across)
            numbers[row, column] = len(points)
            points.append(place({"x": corner["x"] + row * apart, "y": corner["y"] + column * apart, "z": height}))
    faces = [[numbers[one] for one in ((row, column), (row, column + 1), (row + 1, column + 1), (row + 1, column))]
             for row, column in numbers if all(one in numbers for one in ((row, column + 1), (row + 1, column + 1), (row + 1, column)))]
    mesh = bpy.data.meshes.new("relief")
    mesh.from_pydata(points, [], faces)
    return mesh


def spindle(name, rings, sides=10):
    """A part along X: rings of (how far along, half as wide, half as high)."""

    def build(shape):
        all_rings = [[shape.verts.new((along, wide * math.cos(2 * math.pi * side / sides), high * math.sin(2 * math.pi * side / sides))) for side in range(sides)]
                     for along, wide, high in rings]
        for before, after in zip(all_rings, all_rings[1:]):
            for side in range(sides):
                shape.faces.new((before[side], before[(side + 1) % sides], after[(side + 1) % sides], after[side]))
        shape.faces.new(all_rings[0])
        shape.faces.new(all_rings[-1])
        bmesh.ops.recalc_face_normals(shape, faces=shape.faces)

    return built(name, build)


def ball(name, radius):
    return built(name, lambda shape: bmesh.ops.create_uvsphere(shape, u_segments=20, v_segments=12, radius=radius))


class Arc:
    """The ARC: plain shapes of the right size, moved from picture to picture."""

    def __init__(self, scene, color):
        light = material("light parts", tuple(min(1, 0.35 + part) for part in color), 0.5)
        main = material("main parts", color, 0.45)
        dark = material("joints", (0.05, 0.05, 0.06), 0.4)
        eye = material("eye", (1.0, 0.85, 0.3), glow=4.0)
        first = scene["moments"][0]
        self.body = self.make_body(scene, main, light, eye)
        self.legs = []
        for index, leg in enumerate(first["legs"]):
            hip, knee, foot = place(leg["hip"]), place(leg["knee"]), place(leg["foot"])
            upper, lower = self.make_leg(index, (knee - hip).length, (foot - knee).length, main, light)
            joints = [add(f"hip {index}", ball("hip", 0.27), dark), add(f"knee {index}", ball("knee", 0.30), dark)]
            self.legs.append((upper, lower, joints))
        for made in [self.body, *(part for upper, lower, joints in self.legs for part in (upper, lower, *joints))]:
            made.rotation_mode = "QUATERNION"

    def make_body(self, scene, main, light, eye):
        least, most = place(scene["body"]["least"]), place(scene["body"]["most"])
        middle, half = (least + most) / 2, (most - least) / 2
        half = Vector(abs(part) for part in half)

        def build(shape):
            bmesh.ops.create_icosphere(shape, subdivisions=3, radius=1)
            for corner in shape.verts:
                # Rounder than a box and fuller than a ball.
                size = max(abs(part) for part in corner.co)
                corner.co = middle + Vector(part * (0.6 + (0.4 / size)) * full * 0.9 for part, full in zip(corner.co, half))
            for face in shape.faces:
                face.material_index = 1 if face.calc_center_median().z > middle.z + (0.45 * half.z) else 0

        made = add("body", built("body", build), main, light)
        seen = add("eye", ball("eye", 0.16), eye)
        seen.parent = made
        seen.location = (most.x - 0.04, middle.y, middle.z + (0.15 * half.z))
        return made

    def make_leg(self, index, upper, lower, main, light):
        one = spindle("upper", [(0.0, 0.15, 0.17), (0.35 * upper, 0.25, 0.28), (0.8 * upper, 0.20, 0.22), (upper, 0.15, 0.15)])
        other = spindle("lower", [(-0.25, 0.10, 0.10), (0.0, 0.26, 0.24), (0.25 * lower, 0.36, 0.28), (0.6 * lower, 0.24, 0.20), (0.93 * lower, 0.13, 0.13), (lower, 0.07, 0.07)])
        return add(f"upper {index}", one, main), add(f"lower {index}", other, light)

    def pose(self, body, rotation, legs):
        self.body.location, self.body.rotation_quaternion = body, rotation
        for (upper, lower, joints), (hip, knee, upper_turn, lower_turn) in zip(self.legs, legs):
            upper.location, upper.rotation_quaternion = hip, upper_turn
            lower.location, lower.rotation_quaternion = knee, lower_turn
            joints[0].location, joints[1].location = hip, knee


class Walk:
    """The moments of the scene, and what lies between them."""

    def __init__(self, scene):
        self.step = scene["stepSeconds"]
        self.moments = [(place(moment["place"]), turn(moment["turn"]),
                         [(place(leg["hip"]), place(leg["knee"]), turn(leg["upper"]), turn(leg["lower"])) for leg in moment["legs"]]) for moment in scene["moments"]]
        self.feet = [[place(leg["foot"]) for leg in moment["legs"]] for moment in scene["moments"]]
        self.check()

    def check(self):
        """The parts must meet when they are drawn: what is wrong here would look like a bad walk."""
        for (_, _, legs), feet in zip(self.moments, self.feet):
            for (hip, knee, upper, lower), foot in zip(legs, feet):
                # A knee sits a little off the line of the upper part, well within the ball that is drawn there.
                knee_apart = (hip + upper @ Vector(((knee - hip).length, 0, 0)) - knee).length
                foot_apart = (knee + lower @ Vector(((foot - knee).length, 0, 0)) - foot).length
                if knee_apart > 0.2 or foot_apart > 0.02:
                    raise ValueError(f"a leg is {knee_apart:.2f} m apart at the knee and {foot_apart:.2f} m at the foot")

    def at(self, moment):
        first = min(max(int(moment), 0), len(self.moments) - 2)
        share = min(max(moment - first, 0), 1)
        before, after = self.moments[first], self.moments[first + 1]
        legs = [(a[0].lerp(b[0], share), a[1].lerp(b[1], share), a[2].slerp(b[2], share), a[3].slerp(b[3], share)) for a, b in zip(before[2], after[2])]
        return before[0].lerp(after[0], share), before[1].slerp(after[1], share), legs

    def smooth(self, moment, seconds=1.5):
        """Where it is on average around a moment, and which way it is turned: what the camera goes along with."""
        reach = int(seconds / self.step)
        around = range(round(moment) - reach, round(moment) + reach + 1)
        middle, ahead, weights = Vector(), Vector(), 0.0
        for index in around:
            weight = max(0.0, 1 - abs(index - moment) / (reach + 1))
            here = self.moments[min(max(index, 0), len(self.moments) - 1)]
            # Before the first and after the last moment it goes on as it went there.
            beyond = min(index, 0) + max(index - len(self.moments) + 1, 0)
            end = (self.moments[1][0] - self.moments[0][0]) if index < 0 else (self.moments[-1][0] - self.moments[-2][0])
            middle += weight * (here[0] + beyond * end)
            ahead += weight * (here[1] @ Vector((1, 0, 0)))
            weights += weight
        ahead.z = 0
        return middle / weights, ahead.normalized()


def below(point):
    """The ground under a place."""
    graph = bpy.context.evaluated_depsgraph_get()
    hit, where, *_ = bpy.context.scene.ray_cast(graph, point + Vector((0, 0, 30)), Vector((0, 0, -1)))
    return where if hit else Vector((point.x, point.y, 0))


def raiders(way):
    """Figures as tall as a raider beside the way, always the same distance apart."""
    look = material("raider", (0.75, 0.72, 0.62), 0.8)
    places, walked = [], 0.0
    for start, end in zip(way, way[1:]):
        length = (end - start).length
        along = (end - start) / max(length, 1e-6)
        while walked < length and len(places) < 60:
            aside = start + along * walked + Vector((-along.y, along.x, 0)).normalized() * RAIDERS_ASIDE
            if all((aside - other).length > 0.7 * RAIDERS_APART for other in places):
                places.append(aside)
            walked += RAIDERS_APART
        walked -= length
    places = [below(one) for one in places]
    parts = [("leg", spindle("leg", [(0.0, 0.07, 0.07), (0.9, 0.09, 0.09)]), 0, 0.11), ("leg", None, 0, -0.11),
             ("torso", spindle("torso", [(0.85, 0.17, 0.12), (1.2, 0.2, 0.13), (1.5, 0.22, 0.12)]), 0, 0),
             ("arm", spindle("arm", [(0.75, 0.05, 0.05), (1.45, 0.07, 0.07)]), 0, 0.29), ("arm", None, 0, -0.29)]
    meshes = {name: mesh for name, mesh, *_ in parts if mesh}
    meshes["head"] = ball("head", 0.14)
    for mesh in meshes.values():
        mesh.materials.append(look)
    for at in places:
        for name, _, ahead, side in parts:
            made = add(name, meshes[name])
            made.location = at + Vector((ahead, side, 0))
            # The part lies along X: up it goes.
            made.rotation_euler = (0, -math.pi / 2, 0)
        add("head", meshes["head"]).location = at + Vector((0, 0, RAIDER_HEIGHT - 0.14))


class Arrow:
    """Shows from which side a push comes, for as long as the label says so."""

    def __init__(self, scene):
        self.pushes, self.step = scene["pushes"] if scene["pushable"] else [], scene["stepSeconds"]
        self.made = add("push", spindle("push", [(0.0, 0.1, 0.1), (1.3, 0.1, 0.1), (1.3, 0.3, 0.3), (2.0, 0.01, 0.01)]), material("push", (0.9, 0.02, 0.02), glow=0.8))

    def show(self, moment, body, ahead):
        now = [push for push in self.pushes if 0 <= (moment - push["at"]) * self.step < 1]
        self.made.hide_render = not now
        if now:
            toward = Vector((ahead.y, -ahead.x, 0)) * math.copysign(1, now[0]["right"])
            # Over its knees, where no leg hides it.
            self.made.location = body - toward * 1.0 + Vector((0, 0, 2.3))
            self.made.rotation_euler = (0, 0, math.atan2(toward.y, toward.x))


class Labels:
    """What is written on the picture, fixed to the camera."""

    def __init__(self, scene, camera, color):
        self.camera, self.size = camera, SENSOR / camera.data.lens
        self.pushes, self.pushable, self.step = scene["pushes"], scene["pushable"], scene["stepSeconds"]
        white = material("white", (1, 1, 1), glow=1.0)
        self.strip("name strip", 0.5, 0.455, 1.0, 0.09, material("strip", tuple(0.35 * part for part in color), glow=0.6))
        self.text(scene["walk"], 0.02, 0.437, 0.052, white)
        self.strip("title strip", 0.5, -0.4675, 1.0, 0.065, material("dark", (0.02, 0.02, 0.02), 1.0))
        self.text(scene["title"], 0.02, -0.479, 0.033, white)
        self.text("grid: 1 m, figures: 1.8 m", 0.98, -0.477, 0.024, white, "RIGHT")
        self.clock = self.text("", 0.98, 0.441, 0.036, white, "RIGHT")
        self.pushed = self.text("", 0.5, 0.36, 0.05, material("red", (0.9, 0.02, 0.02), glow=1.0), "CENTER")

    # A place on the picture: from 0 to 1 to the right, and from -0.5 to 0.5 upward; sizes as shares of its height.
    def fix(self, made, right, up, far):
        high = self.size * HEIGHT / WIDTH
        made.parent = self.camera
        made.location = ((right - 0.5) * self.size * far, up * high * far, -far)
        made.visible_shadow = False
        return made

    def text(self, words, right, up, size, look, align="LEFT"):
        curve = bpy.data.curves.new("text", "FONT")
        curve.body, curve.align_x = words, align
        curve.size = size * self.size * HEIGHT / WIDTH * 1.35
        made = bpy.data.objects.new("text", curve)
        curve.materials.append(look)
        bpy.context.scene.collection.objects.link(made)
        return self.fix(made, right, up, 1.0)

    def strip(self, name, right, up, wide, high, look):
        half_wide, half_high = wide * self.size * 1.01 / 2 * 1.02, high * self.size * HEIGHT / WIDTH * 1.02 / 2
        mesh = bpy.data.meshes.new(name)
        mesh.from_pydata([(-half_wide, -half_high, 0), (half_wide, -half_high, 0), (half_wide, half_high, 0), (-half_wide, half_high, 0)], [], [(0, 1, 2, 3)])
        self.fix(add(name, mesh, look), right, up, 1.02)

    def show(self, moment, seconds):
        self.clock.data.body = f"{seconds:.1f} s"
        now = [push for push in self.pushes if 0 <= (moment - push["at"]) * self.step < 1]
        self.pushed.data.body = "" if not now else "a push has no effect on this one" if not self.pushable else "pushed"


def stage(scene):
    """Ground, light and figures."""
    setup = bpy.context.scene
    look = ground_material()
    floor = [block for block in scene["blocks"] if block["half"]["x"] > 2000]
    others = [block for block in scene["blocks"] if block["half"]["x"] <= 2000]
    if floor:
        # Wider than what it walks on where it goes on for long, so that no edge looks like a tilted horizon.
        wide = [{**block, "half": {**block["half"], "y": 30000}} if block["half"]["x"] > 5000 else block for block in floor]
        add("floor", boxes("floor", wide), look)
    elif scene.get("relief"):
        add("relief", relief(scene["relief"]), look)
    elif not others:
        mesh = bpy.data.meshes.new("floor")
        mesh.from_pydata([(-300, -300, 0), (300, -300, 0), (300, 300, 0), (-300, 300, 0)], [], [(0, 1, 2, 3)])
        add("floor", mesh, look)
    if others:
        random.seed(1)
        shades = [material(f"stone {index}", (shade, shade * 0.93, shade * 0.82), 0.95) for index, shade in enumerate((0.20, 0.27, 0.34))]
        mesh = boxes("blocks", others)
        add("blocks", mesh, *shades)
        for face in mesh.polygons:
            face.material_index = (face.index // 6) % len(shades)
    bpy.context.view_layer.update()
    raiders([place(corner) for corner in scene["way"]])

    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy, sun.data.angle = 3.2, math.radians(2)
    # Nearly from above, so that the shadow of a foot is under it.
    sun.rotation_euler = (math.radians(9), math.radians(7), 0)
    setup.collection.objects.link(sun)
    setup.world = bpy.data.worlds.new("sky")
    setup.world.use_nodes = True
    sky = setup.world.node_tree.nodes["Background"]
    sky.inputs["Color"].default_value, sky.inputs["Strength"].default_value = (0.62, 0.72, 0.82, 1), 0.75


def main(make=Arc):
    arguments = sys.argv[sys.argv.index("--") + 1:]
    with open(arguments[0], encoding="utf-8") as file:
        scene = json.load(file)
    folder, color = arguments[1], COLORS[int(arguments[2]) % len(COLORS)]
    frames = round(scene["seconds"] * scene["slower"] * FPS)
    chosen = range(int(arguments[3]), int(arguments[3]) + int(arguments[4])) if len(arguments) > 4 else range(frames)

    bpy.ops.wm.read_factory_settings(use_empty=True)
    setup = bpy.context.scene
    setup.render.engine = "BLENDER_EEVEE"
    setup.eevee.taa_render_samples = 16
    setup.render.resolution_x, setup.render.resolution_y = WIDTH, HEIGHT
    setup.render.image_settings.file_format = "PNG"
    setup.render.image_settings.compression = 15
    setup.view_settings.view_transform = "Standard"

    stage(scene)
    walk, arc = Walk(scene), make(scene, color)
    camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    camera.data.lens, camera.data.sensor_width, camera.data.clip_start, camera.data.clip_end = scene["camera"]["lens"], SENSOR, 0.1, 400
    setup.collection.objects.link(camera)
    setup.camera = camera
    labels, arrow = Labels(scene, camera, color), Arrow(scene)
    os.makedirs(folder, exist_ok=True)

    straight = place(scene["way"][1]) - place(scene["way"][0])
    straight.z = 0
    straight.normalize()
    usual = sorted(moment[0].z - min(foot.z for foot in feet) for moment, feet in zip(walk.moments, walk.feet))[len(walk.moments) // 2]
    for frame in chosen:
        seconds = frame / (FPS * scene["slower"])
        moment = scene["from"] + seconds / walk.step
        arc.pose(*walk.at(moment))
        middle, ahead = walk.smooth(moment)
        ahead = ahead if scene["camera"]["turns"] else straight
        base = middle - Vector((0, 0, usual))
        right = Vector((ahead.y, -ahead.x, 0))
        camera.location = base + ahead * scene["camera"]["ahead"] + right * scene["camera"]["right"] + Vector((0, 0, scene["camera"]["up"]))
        back = (camera.location - base - Vector((0, 0, 1.45))).normalized()
        level = Vector((-back.y, back.x, 0)).normalized()
        camera.rotation_euler = Matrix((level, back.cross(level), back)).transposed().to_euler()
        labels.show(moment, seconds)
        arrow.show(moment, middle, straight)
        setup.render.filepath = os.path.join(folder, f"{frame:05d}.png")
        bpy.ops.render.render(write_still=True)


if __name__ == "__main__":
    main()
