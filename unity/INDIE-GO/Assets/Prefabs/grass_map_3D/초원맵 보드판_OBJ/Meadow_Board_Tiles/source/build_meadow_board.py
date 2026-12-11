import bpy,math,json,random,sys,bmesh,hashlib
from pathlib import Path
from mathutils import Vector,Matrix,noise
R=Path(__file__).resolve().parents[2];OUT=Path(__file__).resolve().parents[1]
PI=math.pi;random.seed(872)
bpy.ops.wm.read_factory_settings(use_empty=True)
scene=bpy.context.scene
def collection(name):
    c=bpy.data.collections.get(name)
    if c is None:c=bpy.data.collections.new(name);scene.collection.children.link(c)
    return c
def srgb(c):return tuple(v/3294.6 if v<=10.31475 else ((v/255+.055)/1.055)**2.4 for v in c)
def material(name,color,metal=0,rough=.4):
    m=bpy.data.materials.new(name);m.use_nodes=True;m.diffuse_color=(*srgb(color),1)
    p=m.node_tree.nodes.get('Principled BSDF');p.inputs['Base Color'].default_value=(*srgb(color),1)
    p.inputs['Metallic'].default_value=metal;p.inputs['Roughness'].default_value=rough
    m['source_rgb']=list(color);m['metallic']=metal;m['roughness']=rough
    return m

gold=material('Meadow_Antique_Gold',(226,170,72),.64,.32)
edge=material('Meadow_Gold_Edge',(255,224,141),.60,.27)
bronze=material('Meadow_Gold_Side',(153,108,42),.62,.37)
petalgold=material('Meadow_Leaf_Gold',(220,168,63),.52,.34)
petallight=material('Meadow_Leaf_Highlight',(250,211,114),.50,.30)
fern=material('Meadow_Fern_Olive',(146,153,55),.23,.43)
fernlight=material('Meadow_Fern_Light',(195,194,89),.30,.36)
ferndark=material('Meadow_Fern_Groove',(70,82,24),.12,.60)
engrave=material('Meadow_Engraved_Umber',(112,73,21),.36,.46)
stone=material('Meadow_Ivory_Stone',(255,255,255),0,.56)
field=material('Meadow_Moss_Field',(255,255,255),.12,.61)
amber=material('Meadow_Honey_Gold_Field',(255,255,255),.53,.40)

def image_material(m,path):
    im=bpy.data.images.load(str(OUT/'textures'/path))
    nt=m.node_tree;t=nt.nodes.new('ShaderNodeTexImage');t.image=im
    nt.links.new(t.outputs['Color'],nt.nodes.get('Principled BSDF').inputs['Base Color'])
    m['basecolor_texture']=path
image_material(stone,'meadow_ivory_albedo.png')

# Bake authored, nondirectional material variation into portable PNG albedos.
# No illumination, highlights or shadows are included in these textures.
def baked_field(name,base,dark,light):
    image=bpy.data.images.new(name,width=512,height=512,alpha=False)
    pixels=[]
    for iy in range(512):
        y=iy/512
        for ix in range(512):
            x=ix/512
            w=.5+.35*noise.noise(Vector((x*5,y*5,.37)))+.20*noise.noise(Vector((x*17,y*17,4.11)))+.09*noise.noise(Vector((x*71,y*71,2.71)))+.04*noise.noise(Vector((x*199,y*199,9.2)))
            w=max(0,min(1,w));a=dark if w<.5 else base;b=base if w<.5 else light;t=w*2 if w<.5 else (w-.5)*2
            pixels.extend([(a[k]*(1-t)+b[k]*t)/255 for k in range(3)]+[1])
    image.pixels.foreach_set(pixels)
    image.filepath_raw=str(OUT/'textures'/name);image.file_format='PNG';image.save()
    return name
image_material(field,baked_field('meadow_moss_albedo.png',(112,121,43),(85,96,30),(145,148,61)))
image_material(amber,baked_field('meadow_honeygold_albedo.png',(205,157,66),(192,144,54),(224,178,84)))
guide=material('Guide_Cyan',(12,199,215),0,.65)
guide.node_tree.nodes.get('Principled BSDF').inputs['Emission Color'].default_value=(*srgb((12,199,215)),1)
guide.node_tree.nodes.get('Principled BSDF').inputs['Emission Strength'].default_value=.25
labelmat=material('Guide_Ink',(12,70,96),0,.8)
materials=[gold,edge,bronze,petalgold,petallight,fern,fernlight,ferndark,engrave,stone,field,amber,guide,labelmat]

def mesh(name,verts,faces,mat,col,ids=None,smooth=False,uvscale=1.2):
    me=bpy.data.meshes.new(name);me.from_pydata(verts,[],faces);me.update()
    ob=bpy.data.objects.new(name,me);collection(col).objects.link(ob)
    mats=mat if isinstance(mat,list) else [mat]
    for m in mats:me.materials.append(m)
    uv=me.uv_layers.new(name='UVMap')
    for i,p in enumerate(me.polygons):
        p.use_smooth=smooth
        if ids:p.material_index=ids[i]
        for li in p.loop_indices:
            co=me.vertices[me.loops[li].vertex_index].co;uv.data[li].uv=(co.x/uvscale+.5,co.y/uvscale+.5)
    return ob
def tube(name,pts,r,mat,col,closed=False):
    cu=bpy.data.curves.new(name,'CURVE');cu.dimensions='3D';cu.bevel_depth=r;cu.bevel_resolution=1 if any(k in name for k in ['Engraved_Ribs','Spiral_Seam','Basal_Rachis','Golden_Midrib']) else 3
    sp=cu.splines.new('POLY');sp.points.add(len(pts)-1)
    for p,v in zip(sp.points,pts):p.co=(*v,1)
    sp.use_cyclic_u=closed;ob=bpy.data.objects.new(name,cu);collection(col).objects.link(ob);cu.materials.append(mat);return ob
def profile(name,outline,layers,mats,col):
    n=len(outline);verts=[(x*s,y*s,z) for z,s in layers for x,y in outline]
    faces=[tuple(reversed(range(n)))];ids=[0]
    for j in range(len(layers)-1):
        for i in range(n):faces.append((j*n+i,j*n+(i+1)%n,(j+1)*n+(i+1)%n,(j+1)*n+i));ids.append(min(j,len(mats)-1))
    faces.append(tuple((len(layers)-1)*n+i for i in range(n)));ids.append(len(mats)-1)
    return mesh(name,verts,faces,mats,col,ids)
def circle(n,r,c=(0,0)):
    return [(c[0]+r*math.cos(i*2*PI/n),c[1]+r*math.sin(i*2*PI/n)) for i in range(n)]
def annulus(name,c,ri,ro,z,h,mat,col,n=128):
    # Closed annular bezel, true hole and volume.
    verts=[]
    for radius,height in [(ro,z),(ro,z+h),(ri,z+h),(ri,z)]:
        verts.extend((c[0]+radius*math.cos(i*2*PI/n),c[1]+radius*math.sin(i*2*PI/n),height) for i in range(n))
    faces=[]
    for j in range(4):
        for i in range(n):faces.append((j*n+i,j*n+(i+1)%n,((j+1)%4)*n+(i+1)%n,((j+1)%4)*n+i))
    ob=mesh(name,verts,faces,mat,col,smooth=True)
    mod=ob.modifiers.new('Soft_bezel_edges','BEVEL');mod.width=.006;mod.segments=3
    return ob
def leaf_relief(name,origin,angle,length,halfwidth,z,col,materials_pair=None,ridge=.028):
    mats=materials_pair or [petalgold,petallight]
    d=Vector((math.cos(angle),math.sin(angle)));across=Vector((-d.y,d.x));origin=Vector(origin)
    verts=[];faces=[];ids=[];N=18 if length>=.15 else 10 if length>=.08 else 7;M=6 if length>=.15 else 4
    for i in range(N+1):
        t=.003+.994*i/N;w=halfwidth*math.sin(PI*t)**.85*(.83+.17*t)
        for j in range(M+1):
            s=-1+2*j/M;p=origin+d*(length*t)+across*(s*w)
            height=z+.006+math.sin(PI*t)*(.012+ridge*(1-abs(s)))
            verts.append((p.x,p.y,height))
    for i in range(N):
        for j in range(M):
            a=i*(M+1)+j;faces.append((a,a+M+1,a+M+2,a+1));ids.append(0 if j<M/2 else 1)
    ob=mesh(name,verts,faces,mats,col,ids,smooth=True)
    so=ob.modifiers.new('Solid_relief_back','SOLIDIFY');so.thickness=.007
    return ob

def cubic(p0,p1,p2,p3,n=32):
    return [tuple((1-t)**3*p0[k]+3*(1-t)**2*t*p1[k]+3*(1-t)*t*t*p2[k]+t**3*p3[k] for k in range(2)) for t in [i/(n-1) for i in range(n)]]

def ribbon(name,points,widths,z,bulge,mat,col,segments=10):
    # Continuous solid raised crozier; ridged sections follow the spiral tangent.
    verts=[];faces=[];ids=[]
    for i,p in enumerate(points):
        prev=Vector(points[max(0,i-1)]);nxt=Vector(points[min(len(points)-1,i+1)])
        tangent=(nxt-prev).normalized();ac=Vector((-tangent.y,tangent.x))
        for j in range(segments+1):
            a=PI*j/segments;side=math.cos(a);rise=math.sin(a)
            q=Vector(p)+ac*(widths[i]*side)
            verts.append((q.x,q.y,z+bulge*rise*(.92+.08*math.cos(i*.65))))
    for i in range(len(points)-1):
        for j in range(segments):
            a=i*(segments+1)+j;faces.append((a,a+1,a+segments+2,a+segments+1));ids.append(0 if j<segments//2 else 1)
    ob=mesh(name,verts,faces,mat,col,ids,smooth=True)
    so=ob.modifiers.new('Closed_Sculpted_Back','SOLIDIFY');so.thickness=.008
    return ob

def fern_head(c,r,base,angle0,col,name):
    # Main stalk joins the coiled head tangentially, then gradually narrows inward.
    a0=angle0;start=(c[0]+r*math.cos(a0),c[1]+r*math.sin(a0))
    tangent=(math.sin(a0),-math.cos(a0))
    stem=cubic(base,(base[0]-.015,base[1]+.14),(start[0]-.11*tangent[0],start[1]-.11*tangent[1]),start,32)
    spiral=[]
    for i in range(151):
        t=i/150;a=a0-2*PI*1.22*t;radius=r*(1-.91*t)
        spiral.append((c[0]+radius*math.cos(a),c[1]+radius*math.sin(a)))
    points=stem[:-1]+spiral
    widths=[.025+.027*i/31 for i in range(31)]+[.052*(1-.67*i/150)*(r/.17)**.55 for i in range(151)]
    ribbon(name+'_Curl_Sculpt',points,widths,.133,.040,[fern,fernlight],col)
    # Sculpted curled leaf segments feather outward from the spiral, not a flat icon.
    for i in range(3,141,7):
        t=i/150;a=a0-2*PI*1.22*t
        p=spiral[i];length=.085*(r/.17)*(1-.60*t)
        leaf_relief(name+'_Rolled_Leaflet',p,a+.55,length,.035*(1-.45*t),.154,col,[fern,fernlight],.022)
    for i in range(9,29,4):
        p=stem[i];d=Vector(stem[min(i+1,31)])-Vector(stem[i-1]);a=math.atan2(d.y,d.x)
        for side in [-1,1]:
            leaf_relief(name+'_Stalk_Pinna',p,a+side*.8,.055,.013,.137,col,[fern,fernlight],.010)
    # Narrow dark spiral seam reads like the reference's recessed unfurling curl.
    seam=[]
    for i,p in enumerate(spiral):
        if i==0 or i==len(spiral)-1:continue
        d=(Vector(spiral[i+1])-Vector(spiral[i-1])).normalized();ac=Vector((-d.y,d.x))
        q=Vector(p)-ac*(widths[31+i]*1.05);seam.append((q.x,q.y,.137))
    tube(name+'_Spiral_Seam',seam,.0024,ferndark,col)

def fern_medallion(c,col):
    def off(p):return (p[0]+c[0],p[1]+c[1])
    fern_head(off((.015,.285)),.169,off((-.015,-.45)),PI,col,'Tall_Fiddlehead')
    fern_head(off((-.265,-.035)),.137,off((-.035,-.43)),1.72*PI,col,'Left_Fiddlehead')
    fern_head(off((.27,.025)),.148,off((.025,-.435)),1.28*PI,col,'Right_Fiddlehead')
    # A dense rooted cluster of slender basal fronds inside the circular field.
    for a,length in [(PI*.12,.19),(PI*.28,.23),(PI*.43,.21),(PI*.58,.19),(PI*.73,.23),(PI*.9,.19)]:
        origin=off((0,-.44));end=(origin[0]+math.cos(a)*length,origin[1]+math.sin(a)*length)
        tube('Fern_Basal_Rachis',[(origin[0]*(1-t)+end[0]*t,origin[1]*(1-t)+end[1]*t,.135) for t in [i/16 for i in range(17)]],.005,fernlight,col)
        for j in range(2,7):
            t=j/8;p=(origin[0]*(1-t)+end[0]*t,origin[1]*(1-t)+end[1]*t)
            for side in [-1,1]:leaf_relief('Fern_Basal_Leaf',p,a+side*.65,.038*(1-.35*t),.009,.135,col,[fern,fernlight],.006)
    # Faint overlapping leaf impressions in the darker olive field.
    for i in range(42):
        a=i*2.39996;r=.39+.12*math.sin(i*2.7);p=off((r*math.cos(a),r*math.sin(a)))
        leaf_relief('Moss_Field_Leaf_Impression',p,a+1.0,.11,.026,.120,col,[field,field],.0015)

def golden_leaf_rosette(col):
    # Eight ribbed leaves, no blue gemstone: an aged-gold botanical compass.
    for k in range(8):
        a=PI/2+k*PI/4;origin=(.035*math.cos(a),.035*math.sin(a));length=.607
        leaf_relief('Eight_Leaf_Rosette',origin,a,length,.066,.143,col,[petalgold,petallight],.021)
        dx,dy=math.cos(a),math.sin(a);nx,ny=-dy,dx
        # Dark narrow rib grooves alternate on either side of a raised central vein.
        for j in range(2,18):
            t=j/20;w=.066*math.sin(PI*t)**.85*(.83+.17*t)
            for side in [-1,1]:
                p=[]
                for n in range(9):
                    u=n/8;s=side*u*.88;tt=t+.035*u
                    ww=.066*math.sin(PI*tt)**.85*(.83+.17*tt)
                    h=.143+.006+math.sin(PI*tt)*(.012+.021*(1-abs(s)))+.0009
                    p.append((origin[0]+dx*length*tt+nx*s*ww,origin[1]+dy*length*tt+ny*s*ww,h))
                tube('Leaf_Engraved_Ribs',p,.0019,engrave,col)
        ridge=[]
        for j in range(31):
            t=.02+.96*j/30;ridge.append((origin[0]+dx*length*t,origin[1]+dy*length*t,.150+math.sin(PI*t)*.034))
        tube('Leaf_Golden_Midrib',ridge,.0031,edge,col)
    profile('Rosette_Central_Knot',circle(48,.044),[(.145,1),(.173,.72),(.184,.25)],[gold,petallight],col)

def corner_scroll(sx,sy,col):
    # Three tapered acanthus lobes and a curved stem in the square's unused corner.
    p=(sx*.655,sy*.655);a=math.atan2(-sy,-sx)
    for d,length in [(-.65,.20),(0,.28),(.65,.20)]:leaf_relief('Corner_Acanthus',p,a+d,length,.03,.111,col,[gold,edge],.012)
    pts=[]
    for i in range(30):
        t=i/29;pts.append((sx*(.72-.09*t+.015*math.sin(t*PI)),sy*(.46+.24*t),.125))
    tube('Corner_Engraved_Scroll',pts,.008,edge,col)
    tube('Corner_Engraved_Scroll_Return',[(sx*abs(y),sy*abs(x),z) for x,y,z in pts],.008,edge,col)

normal_outline=[(.56,.232),(.232,.56),(-.232,.56),(-.56,.232),(-.56,-.232),(-.232,-.56),(.232,-.56),(.56,-.232)]
corner_outline=[(-.81,-.81),(.39,-.81),(.81,-.39),(.81,.81),(-.81,.81)]
center_outline=[]
for q in range(4):
    section=[(1.25,0),(1.03,.135),(.85,.225)]+[(.84*math.cos(a),.84*math.sin(a)) for a in [math.radians(18+i*54/16) for i in range(17)]]+[(.225,.85),(.135,1.03)]
    a=q*PI/2;c=math.cos(a);s=math.sin(a)
    center_outline.extend((c*x-s*y,s*x+c*y) for x,y in section)
outlines={'Normal':normal_outline,'Corner':corner_outline,'Center':center_outline}

col='Templates_Normal'
profile('Octagon_Stratified_Gold_Base',normal_outline,[(0,.975),(.009,1),(.047,1),(.07,.98),(.087,.958)],[bronze,gold,bronze,gold],col)
profile('Warm_Marble_Inset',normal_outline,[(.077,.921),(.087,.921),(.108,.898)],[stone,stone],col)
tube('Fine_Outer_Gold_Lip',[(x*.972,y*.972,.09) for x,y in normal_outline],.0055,edge,col,True)
tube('Lower_Hairline_Moulding',[(x*.999,y*.999,.022) for x,y in normal_outline],.0035,edge,col,True)

col='Templates_Corner'
profile('Clipped_Corner_Gold_Plinth',corner_outline,[(0,.975),(.011,1),(.058,1),(.082,.977),(.10,.954)],[bronze,gold,bronze,gold],col)
profile('Corner_Ivory_Stone_Inset',corner_outline,[(.096,.883),(.109,.883)],[stone],col)
tube('Corner_Outer_Raised_Frame',[(x*.972,y*.972,.106) for x,y in corner_outline],.012,edge,col,True)
tube('Corner_Inner_Fine_Frame',[(x*.89,y*.89,.116) for x,y in corner_outline],.007,gold,col,True)
cc=(-.018,.018)
profile('Round_Olive_Fern_Field',circle(128,.635,cc),[(.108,1),(.118,1)],[field],col)
annulus('Circular_Royal_Gold_Bezel',cc,.603,.680,.109,.022,gold,col)
tube('Circular_Bezel_Glint',[(x,y,.134) for x,y in circle(160,.645,cc)],.006,edge,col,True)
fern_medallion(cc,col)
for sx,sy in [(-1,1),(1,1),(-1,-1)]:corner_scroll(sx,sy,col)

col='Templates_Center'
profile('Four_Pointed_Center_Plinth',center_outline,[(0,.98),(.012,1),(.067,1),(.09,.978),(.106,.958)],[bronze,gold,bronze,gold],col)
profile('Four_Pointed_Honey_Gold',center_outline,[(.099,.904),(.113,.904)],[amber],col)
tube('Center_Outer_Gold_Moulding',[(x*.976,y*.976,.111) for x,y in center_outline],.009,edge,col,True)
tube('Center_Inner_Gold_Outline',[(x*.916,y*.916,.117) for x,y in center_outline],.006,gold,col,True)
profile('Center_Circular_Honey_Gold',circle(160,.748),[(.11,1),(.127,1)],[amber],col)
annulus('Center_Round_Gold_Bezel',(0,0),.719,.788,.116,.028,gold,col,160)
tube('Center_Rim_Highlight',[(x,y,.146) for x,y in circle(192,.768)],.006,edge,col,True)
golden_leaf_rosette(col)
for q in range(4):
    a=q*PI/2
    for da,length in [(0,.17),(-.7,.12),(.7,.12)]:
        leaf_relief('Point_Fleur_De_Lis',(.935*math.cos(a),.935*math.sin(a)),a+da,length,.024,.121,col,[gold,edge],.014)
    # curled gold shoulder accents around every blue extension
    for side in [-1,1]:
        coords=[]
        for i in range(30):
            t=i/29;x=.80+.16*t;y=side*(.16-.08*math.sin(t*PI))
            coords.append((x*math.cos(a)-y*math.sin(a),x*math.sin(a)+y*math.cos(a),.126))
        tube('Point_Gold_Scroll',coords,.006,gold,col)

def join_collection(name,new_name):
    obs=list(collection(name).objects);bpy.ops.object.select_all(action='DESELECT')
    for o in obs:o.select_set(True)
    bpy.context.view_layer.objects.active=obs[0];bpy.ops.object.convert(target='MESH');bpy.ops.object.join()
    o=bpy.context.object;o.name=new_name
    # Weld collapsed lathe tips; remove only zero-area faces before triangulating.
    bm=bmesh.new();bm.from_mesh(o.data);bmesh.ops.remove_doubles(bm,verts=list(bm.verts),dist=1e-6)
    bmesh.ops.dissolve_degenerate(bm,edges=list(bm.edges),dist=1e-7);bmesh.ops.recalc_face_normals(bm,faces=list(bm.faces));bm.to_mesh(o.data);bm.free()
    o.data.update();o['pivot']='bottom center';o['type']=new_name.replace('Tile_','')
    return o
templates={kind:join_collection('Templates_'+kind,'Tile_'+kind) for kind in outlines}
baseline=json.loads((OUT/'source/original_layout_reference.json').read_text())
for kind in ['Corner','Center']:
    ob=templates[kind]
    oldmax=max(v.co.z for v in ob.data.vertices)
    target=baseline['templates'][kind]['dimensions_obj_xyz'][1]
    # Only the relief above the bezel changes height; base profiles stay identical.
    threshold=.151 if kind=='Corner' else .153
    assert oldmax>threshold
    for v in ob.data.vertices:
        if v.co.z>threshold:v.co.z=threshold+(v.co.z-threshold)*(target-threshold)/(oldmax-threshold)
    ob.data.update()


def export(filename,objects):
    bpy.ops.object.select_all(action='DESELECT')
    for o in objects:o.hide_set(False);o.select_set(True)
    bpy.context.view_layer.objects.active=objects[0]
    bpy.ops.wm.obj_export(filepath=str(OUT/filename),export_selected_objects=True,apply_modifiers=True,forward_axis='NEGATIVE_Z',up_axis='Y',export_uv=True,export_normals=True,export_materials=True,export_pbr_extensions=True,path_mode='RELATIVE',export_triangulated_mesh=True)
    p=(OUT/filename).with_suffix('.mtl');lines=[]
    for line in p.read_text().splitlines():
        if line.startswith('map_'):
            key=line.split()[0];name=Path(line.split()[-1].replace('\\','/')).name
            assert (OUT/'textures'/name).is_file(),name
            if key=='map_Kd':lines.append('Kd 1.000000 1.000000 1.000000')
            line=key+' textures/'+name
        lines.append(line)
    p.write_text('\n'.join(lines)+'\n')
for kind,o in templates.items():export('Tile_'+kind+'.obj',[o])

# Regular grid topology copied from the board reference: 16 perimeter ordinary spaces,
# 8 ordinary diagonal spaces, 4 corners and one center. Slot transforms are independent.
slots=[]
def slot(id,kind,x,y,rotation=0):
    slots.append({'id':id,'type':kind,'obj_file':'Tile_'+kind+'.obj','position':[x,.008,-y],'rotation_y':rotation,'blender_xy':[x,y]})
d=3.85
slot('K01','Corner',-d,d,0);slot('K02','Corner',d,d,-90);slot('K03','Corner',d,-d,180);slot('K04','Corner',-d,-d,90)
n=1
for edge_name in ['Back','Right','Front','Left']:
    for t in [-2.31,-.77,.77,2.31]:
        x,y={'Back':(t,d),'Right':(d,-t),'Front':(-t,-d),'Left':(-d,t)}[edge_name]
        slot(f'N{n:02}','Normal',x,y);n+=1
for sx,sy in [(-1,1),(1,1),(1,-1),(-1,-1)]:
    for a in [2.50,1.25]:slot(f'N{n:02}','Normal',sx*a,sy*a);n+=1
slot('C01','Center',0,0)
assert n==25 and len(slots)==29
placed=[]
for s in slots:
    o=templates[s['type']].copy();o.data=templates[s['type']].data;collection('Board_Layout_29_Independent_Tiles').objects.link(o)
    o.name=s['id']+'_'+s['type'];o.location=(s['blender_xy'][0],s['blender_xy'][1],.008);o.rotation_euler.z=math.radians(s['rotation_y']);o['slot_id']=s['id'];placed.append(o)

# Editing guide is fully separate, removable and never present in the clean layout.
gcol='Placement_Guide_HIDE_FOR_GAME';gz=.0058
for s in slots:
    outline=outlines[s['type']];a=math.radians(s['rotation_y']);cx,cy=s['blender_xy']
    points=[(cx+1.035*(x*math.cos(a)-y*math.sin(a)),cy+1.035*(x*math.sin(a)+y*math.cos(a)),gz) for x,y in outline]
    tube('Guide_Outline_'+s['id'],points,.005,guide,gcol,True)
    for axis in [0,1]:
        points=[(cx+(-.12 if j==0 else .12)*(1-axis),cy+(-.12 if j==0 else .12)*axis,gz) for j in [0,1]]
        tube('Guide_Center_'+s['id'],points,.004,guide,gcol)
    cu=bpy.data.curves.new('Label_'+s['id'],'FONT');cu.body=s['id'];cu.size=.105;cu.align_x='CENTER';cu.extrude=.0005
    ob=bpy.data.objects.new('Guide_Label_'+s['id'],cu);collection(gcol).objects.link(ob);ob.location=(cx,cy-.20,gz);cu.materials.append(labelmat)
for route in [[(-d,d),(d,d),(d,-d),(-d,-d),(-d,d)],[(-d,d),(d,-d)],[(d,d),(-d,-d)]]:
    tube('Guide_Route',[(x,y,gz) for x,y in route],.008,guide,gcol)
for side in range(4):
    for k in range(25):
        t0=-5+k*.4;t1=t0+.22
        a,b=[(-5,t0),(-5,t1)] if side==0 else [(5,t0),(5,t1)] if side==1 else [(t0,-5),(t1,-5)] if side==2 else [(t0,5),(t1,5)]
        tube('Guide_10x10_Boundary',[(a[0],a[1],gz),(b[0],b[1],gz)],.006,guide,gcol)
guide_obj=join_collection(gcol,'Placement_Guide_10x10')
export('Board_Layout_NoGuides.obj',placed)
export('Board_Placement_Guide.obj',[guide_obj])
export('Board_Layout_WithGuides.obj',placed+[guide_obj])

# Bounds and actual 2D convex footprint separation (do not assume bounding boxes).
bpy.context.view_layer.update()
def hull(points):
    p=sorted(set((round(x,6),round(y,6)) for x,y in points))
    def cross(o,a,b):return (a[0]-o[0])*(b[1]-o[1])-(a[1]-o[1])*(b[0]-o[0])
    lower=[]
    for x in p:
        while len(lower)>1 and cross(lower[-2],lower[-1],x)<=0:lower.pop()
        lower.append(x)
    upper=[]
    for x in reversed(p):
        while len(upper)>1 and cross(upper[-2],upper[-1],x)<=0:upper.pop()
        upper.append(x)
    return lower[:-1]+upper[:-1]
def overlaps(a,b):
    for poly in [a,b]:
        for i in range(len(poly)):
            p,q=poly[i],poly[(i+1)%len(poly)];n=(-(q[1]-p[1]),q[0]-p[0])
            aa=[x*n[0]+y*n[1] for x,y in a];bb=[x*n[0]+y*n[1] for x,y in b]
            if max(aa)<=min(bb)+1e-6 or max(bb)<=min(aa)+1e-6:return False
    return True
footprints=[];bounds=[]
for o in placed:
    vs=[o.matrix_world@v.co for v in o.data.vertices];footprints.append(hull([(v.x,v.y) for v in vs]));bounds.extend(vs)
    assert max(abs(v.x) for v in vs)<5 and max(abs(v.y) for v in vs)<5,o.name
conflicts=[]
for i in range(29):
    for j in range(i):
        if overlaps(footprints[i],footprints[j]):conflicts.append([placed[i].name,placed[j].name])
assert not conflicts,conflicts
stats={}
for kind,o in templates.items():
    vv=[v.co for v in o.data.vertices];dims=[max(v[i] for v in vv)-min(v[i] for v in vv) for i in range(3)]
    assert abs(min(v.z for v in vv))<1e-6
    stats[kind]={'vertices':len(vv),'triangles':sum(len(p.vertices)-2 for p in o.data.polygons),'dimensions_obj_xyz':[dims[0],dims[2],dims[1]],'pivot':[0,0,0],'bottom_y':0}
layout={'schema':1,'board_surface_y':.004,'tile_base_y':.008,'square_guide_size':10,'obj_axes':'Y up, X right; Blender (x,y,z) -> OBJ (x,z,-y)','reference':'Grassland image botanical redesign on exact Royal Board dimensions, base silhouettes and 29 original slot transforms; relief is reconstructed, not a pixel-exact image copy','counts':{'Normal':24,'Corner':4,'Center':1},'canonical_corner_cut':'local +X,+Z (inner corner for back-left K01)','templates':stats,'slots':slots,'overlapping_tile_pairs':conflicts,'layout_footprint_xy':[max(p.x for p in bounds)-min(p.x for p in bounds),max(p.y for p in bounds)-min(p.y for p in bounds)]}
(OUT/'board_layout.json').write_text(json.dumps(layout,indent=2))
with (OUT/'placement.csv').open('w',encoding='utf-8-sig') as f:
    f.write('slot,type,obj_file,x,y,z,rotation_y\n')
    for s in slots:f.write(','.join(map(str,[s['id'],s['type'],s['obj_file'],*s['position'],s['rotation_y']]))+'\n')
manifest=[]
for m in materials:
    manifest.append({'name':m.name,'basecolor_srgb':[v/255 for v in m['source_rgb']]+[1],'metallic':m['metallic'],'roughness':m['roughness'],'basecolor_texture':m.get('basecolor_texture',None)})
(OUT/'material_manifest.json').write_text(json.dumps(manifest,indent=2))
for c in ['Templates_Normal','Templates_Corner','Templates_Center',gcol]:collection(c).hide_render=True;collection(c).hide_viewport=True

# A self-contained editable asset scene. Map is loaded only into a separate preview.
world=bpy.data.worlds.new('Meadow_Studio_World');world.use_nodes=True;scene.world=world
world.node_tree.nodes.get('Background').inputs['Color'].default_value=(.65,.73,.85,1);world.node_tree.nodes.get('Background').inputs['Strength'].default_value=.7
def camera(name,loc,target,ortho):
    d=bpy.data.cameras.new(name);o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=loc;o.rotation_euler=(Vector(target)-o.location).to_track_quat('-Z','Y').to_euler();d.type='ORTHO';d.ortho_scale=ortho;return o
camera('Board_Top',(0,0,20),(0,0,0),10.6)
camera('Board_Overview',(10,-13,15),(0,0,0),14)
for name,loc,power,size in [('Key',(-4,3,9),1000,7),('Fill',(5,-2,7),650,5)]:
    d=bpy.data.lights.new(name,'AREA');d.energy=power;d.shape='DISK';d.size=size;o=bpy.data.objects.new(name,d);scene.collection.objects.link(o);o.location=loc;o.rotation_euler=(-o.location).to_track_quat('-Z','Y').to_euler()
scene.camera=bpy.data.objects['Board_Overview'];scene.render.engine='CYCLES';scene.cycles.samples=80;scene.cycles.use_denoising=True
prefs=bpy.context.preferences.addons['cycles'].preferences;prefs.compute_device_type='HIP';prefs.refresh_devices()
for dev in prefs.devices:dev.use=('9070' in dev.name)
scene.cycles.device='GPU';scene.cycles.max_bounces=5
scene.view_settings.view_transform='AgX';scene.view_settings.look='AgX - Medium High Contrast';scene.view_settings.exposure=0
scene.render.image_settings.file_format='PNG';scene.render.image_settings.color_mode='RGBA';scene.render.film_transparent=True
scene.render.resolution_x=1600;scene.render.resolution_y=1600;scene.render.resolution_percentage=100
for im in bpy.data.images:
    if im.source=='FILE':im.filepath='//textures/'+Path(im.filepath).name
bpy.ops.wm.save_as_mainfile(filepath=str(OUT/'Meadow_Board_Editable.blend'),compress=True,relative_remap=False)
print('MEADOW_BOARD_BUILT',json.dumps({'templates':stats,'tiles':len(slots),'footprint':layout['layout_footprint_xy']}),flush=True)
