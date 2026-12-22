"""방울펭귄의 분리된 부품과 32개 포즈를 만들고 Unity용 RGBA 시트를 렌더링한다."""
import json
import math
import sys
from pathlib import Path
import bpy
from mathutils import Vector

argv = sys.argv[sys.argv.index('--') + 1:]
folder = Path(argv[0]).resolve()
scene = bpy.context.scene


def add(name, data=None, parent=None):
    obj = bpy.data.objects.new(name, data)
    scene.collection.objects.link(obj)
    obj.parent = parent
    return obj


def light(name, position, energy, size, color):
    data = bpy.data.lights.new(name, 'AREA')
    data.energy, data.shape, data.size, data.color = energy, 'DISK', size, color
    obj = add(name, data)
    obj.location = position
    obj.rotation_euler = (Vector((0, 0, 1.9)) - obj.location).to_track_quat('-Z', 'Y').to_euler()


def build():
    bpy.ops.object.select_all(action='SELECT')
    bpy.ops.object.delete()
    data = json.loads((folder / 'penguin.json').read_text())
    # 웹 시안의 Y축 높이를 Blender의 Z축으로 옮긴다.
    axis = add('Stage')
    axis.rotation_euler.x = math.pi / 2
    parts = []
    materials = {}
    for part in data['parts']:
        name = part['name']
        geo = None
        if 'geometry' in part:
            raw = data['meshes'][part['geometry']]
            v, f = raw['points'], raw['faces']
            geo = bpy.data.meshes.new(name)
            geo.from_pydata([v[i:i+3] for i in range(0,len(v),3)], [],
                            [f[i:i+3] for i in range(0,len(f),3)])
            geo.update()
            geo.polygons.foreach_set('use_smooth', [True]*len(geo.polygons))
            color = tuple(part['color'])
            if color not in materials:
                mat = bpy.data.materials.new(name)
                mat.use_nodes = True
                shader = mat.node_tree.nodes.get('Principled BSDF')
                mat.diffuse_color = shader.inputs['Base Color'].default_value = (*color, 1)
                shader.inputs['Roughness'].default_value = .76 if part['shine']==8 else .32
                shader.inputs['Specular IOR Level'].default_value = .14 if part['shine']==8 else .32
                if max(color)<.05 and part['shine']>=26:
                    shader.inputs['Roughness'].default_value = .62
                    shader.inputs['Specular IOR Level'].default_value = .13
                if max(part['glow']) > 0:
                    shader.inputs['Emission Color'].default_value = (*part['glow'], 1)
                    shader.inputs['Emission Strength'].default_value = .65
                materials[color] = mat
            geo.materials.append(materials[color])
        parent = part['parent']
        obj = add(name, geo, axis if parent < 0 else parts[parent])
        parts.append(obj)
        obj.rotation_mode = 'QUATERNION'
        poses = [frame[len(parts)-1] for frame in data['poses']]
        if name=='Launcher':
            # 머리와 총구가 겹치는 측면에서도 발사 방향을 읽을 수 있도록 앞으로 내민다.
            for pose in poses:
                pose[2] += .29
                pose[1] -= .065
        for frame, pose in enumerate(poses,1):
            obj.location = pose[:3]
            obj.rotation_quaternion = (pose[6],*pose[3:6])
            obj.scale = pose[7:10] if pose[10] else (0,0,0)
            for path, start, stop in [('location',0,3),('rotation_quaternion',3,7),('scale',7,11)]:
                if any(p[start:stop]!=poses[0][start:stop] for p in poses):
                    obj.keyframe_insert(data_path=path, frame=frame)
    for frame in range(32):
        action = ['Idle','Walk','Attack','Special'][frame//8]
        direction = ['S','SE','E','NE','N','NW','W','SW'][frame%8]
        scene.timeline_markers.new(action+'_'+direction,frame=frame+1)
    scene.frame_start, scene.frame_end = 1,32
    camera = add('Orthographic',bpy.data.cameras.new('Orthographic'))
    camera.data.type = 'ORTHO'
    camera.data.ortho_scale = 4.91
    camera.location = (0,-12,3.66)
    camera.rotation_euler = (math.pi/2-.141,0,0)
    scene.camera = camera
    scene.world.use_nodes = True
    scene.world.node_tree.nodes['Background'].inputs[0].default_value = (.42,.44,.56,1)
    light('Key',(-4,-5,8),630,5,(1,.94,.86))
    light('Fill',(4,-4,4),240,4,(.82,.91,1))
    light('Edge',(2,3,6),535,4,(.88,.93,1))
    scene.view_settings.view_transform = 'Standard'
    scene.render.engine = 'CYCLES'
    scene.cycles.samples = 12
    scene.cycles.use_denoising = True
    scene.cycles.max_bounces = 3
    scene.render.resolution_x = scene.render.resolution_y = 256
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = 'PNG'
    scene.render.image_settings.color_mode = 'RGBA'
    scene.frame_set(2)
    bpy.context.preferences.filepaths.save_version = 0
    bpy.ops.wm.save_as_mainfile(filepath=str(folder/'PenguinBubble.blend'),compress=True)


if 'build' in argv:
    build()
if 'sheet' in argv or 'test' in argv:
    import numpy as np
    pixels = np.zeros((1024,2048,4),dtype=np.float32)
    scene.render.use_persistent_data = True
    for i in (range(32) if 'sheet' in argv else [1,17,25]):
        scene.frame_set(i+1)
        if i>=24:
            from bpy_extras.object_utils import world_to_camera_view
            tip = bpy.data.objects['Launcher'].matrix_world @ Vector((0,0,.55))
            uv = world_to_camera_view(scene,scene.camera,tip)
            print('muzzle',i,round(uv.x-.5,3),round(uv.y-.5,3))
        target = folder/f'pose{i:02}.png'
        scene.render.filepath = str(target)
        bpy.ops.render.render(write_still=True)
        img = bpy.data.images.load(str(target),check_existing=False)
        rgba = np.array(img.pixels[:]).reshape(256,256,4)
        y,x = np.nonzero(rgba[:,:,3]>.05)
        print('bounds',i,x.min(),x.max(),y.min(),y.max(),flush=True)
        assert 0<x.min()<x.max()<255 and 0<y.min()<y.max()<255
        row,col = (3-i//8)*256,(i%8)*256
        pixels[row:row+256,col:col+256]=rgba
        bpy.data.images.remove(img)
    if 'sheet' in argv:
        result=bpy.data.images.new('PenguinBubble',2048,1024,alpha=True)
        result.pixels.foreach_set(pixels.ravel())
        result.filepath_raw=str(folder/'PenguinBubble.png')
        result.save()
