import sys,os,time
import bpy
sys.path.insert(0,r'E:/project2/WhiteModel/BaoTimePreviz90')
import b9_blender as M
sc=bpy.context.scene; sc.camera=bpy.data.objects['BT_Cam']
S=M.Splats(); S.load(); sc.eevee.taa_render_samples=14
print('OBJ',len(bpy.data.objects),'polys',sum(len(o.data.polygons) for o in bpy.data.objects if o.type=='MESH'), 'mods',sum(len(o.modifiers) for o in bpy.data.objects),'mats',len(bpy.data.materials),'shadowpool',sc.eevee.shadow_pool_size)
def go(tag,n=4):
    T=[];U=[]
    for f in range(300,300+n):
        a=time.time(); sc.frame_set(f); S.update(f/24); U.append(round(time.time()-a,2)); b=time.time()
        sc.render.filepath=os.path.abspath('bench/%s%d.png'%(tag,f)); bpy.ops.render.render(write_still=True); T.append(round(time.time()-b,2))
    print('BENCH',tag,U,T,flush=True)

e=sc.eevee; L=bpy.data.objects['BT_Sun'].data
print('OBJ', e.shadow_ray_count, e.shadow_step_count, e.shadow_resolution_scale, L.shadow_maximum_resolution, getattr(L,'use_shadow_jitter',None), L.angle, [ (o.name,o.hide_render) for o in bpy.data.objects if o.type=='LIGHT'], e.use_raytracing)
go('base')
bpy.data.objects['BT_Flood'].hide_render=True; go('noflood')
e.shadow_ray_count=1; go('ray1')
e.shadow_step_count=2; go('step2')
e.shadow_resolution_scale=.5; go('res5')
L.shadow_maximum_resolution=max(L.shadow_maximum_resolution,.004); go('max4mm')
