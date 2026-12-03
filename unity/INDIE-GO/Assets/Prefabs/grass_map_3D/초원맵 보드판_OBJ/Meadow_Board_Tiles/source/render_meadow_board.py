import bpy,sys,math
from pathlib import Path
from mathutils import Vector
OUT=Path(__file__).resolve().parents[1]
bpy.ops.wm.open_mainfile(filepath=str(OUT/'Meadow_Board_Editable.blend'))
s=bpy.context.scene
for im in bpy.data.images:
    if im.source=='FILE':
        filename=im.filepath.replace('\\','/').rstrip('/').rsplit('/',1)[-1]
        im.filepath=str(OUT/'textures'/filename)
        assert Path(im.filepath).is_file(),(im.name,im.filepath)
        im.reload()

def camera(name,loc,target,scale):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);s.collection.objects.link(o)
    o.location=loc;o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler()
    d.type='ORTHO';d.ortho_scale=scale;return o
camera('Meadow_Preview',(0,-10,15),(0,0,0),11.9)
camera('Meadow_Top',(0,0,20),(0,0,0),10.05)
camera('Meadow_Three_Types',(0,-6,11),(0,0,.05),8.15)
camera('Meadow_Single',(1.8,-2.5,4.2),(0,0,.08),2.4)

# Lighting is preview-only. All delivered material PNGs remain unlit albedos.
s.world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.56,.61,.52,1)
s.world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.48
for name in ['Key','Fill']:
    if bpy.data.objects.get(name):
        ob=bpy.data.objects[name]
        if name=='Key':ob.data.energy=1100;ob.data.size=6;ob.location=(-3,2,8)
        else:ob.data.energy=430;ob.data.size=5;ob.location=(4,-3,6)
        ob.rotation_euler=(-ob.location).to_track_quat('-Z','Y').to_euler()
s.view_settings.view_transform='AgX';s.view_settings.look='AgX - Medium High Contrast'
s.view_settings.exposure=.0
s.cycles.use_denoising=True;s.cycles.max_bounces=5
floor_mat=bpy.data.materials.new('Preview_Backdrop_Only');floor_mat.use_nodes=True
p=floor_mat.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(.115,.13,.098,1);p.inputs['Roughness'].default_value=.9
bpy.ops.mesh.primitive_plane_add(size=200,location=(0,0,-.025))
floor=bpy.context.object;floor.name='Preview_Floor_Not_In_OBJ';floor.data.materials.append(floor_mat)
tiles=bpy.data.collections['Board_Layout_29_Independent_Tiles'];guides=bpy.data.collections['Placement_Guide_HIDE_FOR_GAME']
def render(cam,name,w,h,samples=96,transparent=False):
    s.camera=bpy.data.objects[cam];s.render.resolution_x=w;s.render.resolution_y=h;s.render.resolution_percentage=100
    s.cycles.samples=samples;s.render.film_transparent=transparent;s.render.image_settings.file_format='PNG';s.render.image_settings.color_mode='RGBA'
    s.render.filepath=str(OUT/'renders'/name);bpy.ops.render.render(write_still=True)
    print('RENDER_READY',name,flush=True)

draft='--draft' in sys.argv
if draft:
    floor.hide_render=True
    render('Meadow_Top','draft_board_top.png',1150,1150,40,True)
else:
    render('Meadow_Preview','01_meadow_board_lit.png',1800,1500,112)
    floor.hide_render=True
    render('Meadow_Top','02_meadow_board_top.png',1800,1800,96,True)
    guides.hide_render=False;guides.hide_viewport=False
    render('Meadow_Top','03_meadow_board_guides.png',1800,1800,72,True)
    tiles.hide_render=True
    render('Meadow_Top','04_placement_guide.png',1600,1600,64,True)
    guides.hide_render=True

# Three standalone pivoted templates in one true geometry inspection render.
tiles.hide_render=True;floor.hide_render=False
positions={'Normal':(-2.45,0,.008),'Corner':(-.35,0,.008),'Center':(2.15,0,.008)}
for kind,loc in positions.items():
    col=bpy.data.collections['Templates_'+kind];col.hide_render=False;col.hide_viewport=False
    for ob in col.objects:ob.location=loc
render('Meadow_Three_Types','draft_three_types.png' if draft else '05_three_tile_types.png',1600 if draft else 2100,800 if draft else 1050,48 if draft else 112)
for kind in positions:
    col=bpy.data.collections['Templates_'+kind];col.hide_render=True
    for ob in col.objects:ob.location=(0,0,0)
if not draft:
    for kind in positions:
        col=bpy.data.collections['Templates_'+kind];col.hide_render=False
        s.camera=bpy.data.objects['Meadow_Single'];s.camera.data.ortho_scale={'Normal':1.7,'Corner':2.3,'Center':3.2}[kind]
        floor.hide_render=True
        render('Meadow_Single','06_'+kind.lower()+'_tile.png',1200,1200,96,True)
        col.hide_render=True
print('MEADOW_RENDERS_DONE',flush=True)
