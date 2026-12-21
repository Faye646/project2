import bpy
print('NAMES',[o.name for o in bpy.data.objects if o.name.startswith('CH_')])
