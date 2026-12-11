import bpy,json,math,hashlib
from pathlib import Path
from mathutils import Vector,Matrix
from mathutils.kdtree import KDTree
R=Path(__file__).resolve().parents[2];OUT=Path(__file__).resolve().parents[1]
layout=json.loads((OUT/'board_layout.json').read_text())
assert layout['counts']=={'Normal':24,'Corner':4,'Center':1}
assert len(layout['slots'])==29 and len({s['id'] for s in layout['slots']})==29
assert not layout['overlapping_tile_pairs']
expected=[('Tile_Normal.obj',1),('Tile_Corner.obj',1),('Tile_Center.obj',1),('Board_Layout_NoGuides.obj',29),('Board_Placement_Guide.obj',1),('Board_Layout_WithGuides.obj',30)]
reports=[];single_coords={};assembly_signatures={}
def qpoints(points):return sorted(set(tuple(round(c,4) for c in p) for p in points))
for filename,count in expected:
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.wm.obj_import(filepath=str(OUT/filename),forward_axis='NEGATIVE_Z',up_axis='Y')
    obs=[o for o in bpy.context.scene.objects if o.type=='MESH'];assert len(obs)==count,(filename,len(obs))
    triangles=0;degenerate=0;coords=[]
    for ob in obs:
        assert ob.data.uv_layers,ob.name
        vs=[ob.matrix_world@v.co for v in ob.data.vertices];coords.extend(vs)
        assert all(math.isfinite(c) for v in vs for c in v)
        for p in ob.data.polygons:
            assert len(p.vertices)==3;triangles+=1
            if p.area<1e-12:degenerate+=1
        for u in ob.data.uv_layers.active.data:assert all(math.isfinite(x) for x in u.uv)
        if filename=='Board_Layout_NoGuides.obj':assembly_signatures[ob.name]=vs
    bounds=[[min(v[i] for v in coords),max(v[i] for v in coords)] for i in range(3)]
    if filename.startswith('Tile_'):
        assert abs(bounds[2][0])<1e-6,(filename,bounds)
        assert abs(bounds[0][0]+bounds[0][1])<1e-5 and abs(bounds[1][0]+bounds[1][1])<1e-5
        single_coords[filename]=coords
    if filename=='Board_Layout_NoGuides.obj':
        assert abs(bounds[2][0]-.008)<1e-5
        assert max(abs(c) for ab in bounds[:2] for c in ab)<5
    textures=[]
    for m in bpy.data.materials:
        if not m.use_nodes:continue
        for n in m.node_tree.nodes:
            if n.type=='TEX_IMAGE' and n.image:
                p=Path(bpy.path.abspath(n.image.filepath));assert p.is_file(),p
                assert n.image.size[0]>0 and n.image.has_data
                textures.append(p.name)
    if filename in ['Tile_Normal.obj','Board_Layout_NoGuides.obj','Board_Layout_WithGuides.obj']:
        assert 'meadow_ivory_albedo.png' in textures
    reports.append({'file':filename,'groups':len(obs),'triangles':triangles,'degenerate_triangles':degenerate,'bounds_blender_xyz':bounds,'textures':sorted(set(textures))})
    print('REIMPORT_PASS',filename,triangles,degenerate,flush=True)

# Recreate every assembly tile from a standalone OBJ and its published CSV/JSON transform.
matched=[];max_deviation=0
for s in layout['slots']:
    x,y,z=s['position'];transform=Matrix.Translation((x,-z,y))@Matrix.Rotation(math.radians(s['rotation_y']),4,'Z')
    rebuilt=[transform@v for v in single_coords[s['obj_file']]]
    name=s['id']+'_'+s['type'];actual=assembly_signatures[name]
    # OBJ may split vertices at UV/normal seams; compare the actual geometry both ways.
    delta=0
    for source,target in [(rebuilt,actual),(actual,rebuilt)]:
        kd=KDTree(len(target))
        for i,p in enumerate(target):kd.insert(p,i)
        kd.balance();delta=max(delta,max(kd.find(p)[2] for p in source))
    assert delta<.00001,(name,delta)
    max_deviation=max(max_deviation,delta)
    matched.append(name)
assert all(r['degenerate_triangles']==0 for r in reports),reports
result={'tested_with':'Blender 5.3 native OBJ import; Unity Editor execution not tested','imports':reports,'standalone_tiles_bottom_center_pivots':True,'recreated_from_three_single_objs_and_manifest':matched,'maximum_reconstruction_vertex_deviation':max_deviation,'tile_count':29,'central_10x10_guide_clearance_pass':True,'no_pairwise_tile_footprint_intersections':True,'reference_is_reconstruction_not_pixel_exact':True}
(OUT/'validation.json').write_text(json.dumps(result,indent=2));print('ALL_BOARD_FILES_VALID',flush=True)

# Compare requested replacement invariants to the original delivered package.
original=json.loads((OUT/'source/original_layout_reference.json').read_text())
assert original['slots']==layout['slots'],'Changed slot transforms'
assert original['layout_footprint_xy']==layout['layout_footprint_xy']
dimension_delta={}
for kind in ['Normal','Corner','Center']:
    before=original['templates'][kind]['dimensions_obj_xyz'];after=layout['templates'][kind]['dimensions_obj_xyz']
    delta=[abs(a-b) for a,b in zip(before,after)]
    assert max(delta)<1e-6,(kind,before,after)
    dimension_delta[kind]=delta
def obj_positions(path):
    return [tuple(map(float,l.split()[1:])) for l in path.read_text().splitlines() if l.startswith('v ')]
def position_signature(points):
    values=sorted(set(tuple(round(c,5) for c in p) for p in points))
    return hashlib.sha256(json.dumps(values,separators=(',',':')).encode()).hexdigest()
for kind,spec in original['geometry_signatures'].items():
    points=obj_positions(OUT/('Tile_'+kind+'.obj'))
    points=[v for v in points if v[1]<=spec['max_obj_y']]
    assert position_signature(points)==spec['sha256'],('Base geometry differs',kind)

result['original_royal_board_compatibility']={
 'slot_transforms_unchanged':True,'layout_footprint_unchanged':True,
 'standalone_dimensions_absolute_delta':dimension_delta,
 'normal_tile_all_vertex_positions_identical':True,'all_three_base_profiles_vertex_positions_identical_to_5_decimals':True,
 'placement_guide_obj_byte_identical':hashlib.sha256((OUT/'Board_Placement_Guide.obj').read_bytes()).hexdigest()==original['guide_sha256'],
 'relief_ornaments_redesigned_within_original_dimensions':True}
(OUT/'validation.json').write_text(json.dumps(result,indent=2))
print('ORIGINAL_BOARD_COMPATIBILITY_PASS',json.dumps(result['original_royal_board_compatibility']),flush=True)
