"""Generates Shaders/SG_HiFiIdleSpriteLit.shadergraph from URP's own "2D Sprite Lit" graph template.

Re-runnable (deterministic ids). Usage, from UnityProject/:
    py Assets/Kagura/Experiments/HiFiIdle/Editor/ShaderGraphGen~/make_sg.py
Changes made to the template:
  * Vertex Position  <- Custom Function KgDeformVertex(Position(Object), UV0, _KgMask)
  * Base Color/Alpha <- Custom Function KgShadeFragment(template colour chain, UV0, Position(World), _KgMask)
  * Colour sample uses the texture's own sampler (point/bilinear follows the import setting), like Sprite-Lit-Default.
Both functions live in Shaders/HiFiIdleDeformSG.hlsl (File mode, referenced by GUID).
"""
import glob, hashlib, json, os, re, uuid

HERE = os.path.dirname(os.path.abspath(__file__))
EXP = os.path.normpath(os.path.join(HERE, '..', '..'))
PROJECT = os.path.normpath(os.path.join(EXP, '..', '..', '..', '..'))
TEMPLATE = glob.glob(os.path.join(PROJECT, 'Library', 'PackageCache', 'com.unity.render-pipelines.universal@*',
                                  'Editor', 'ShaderGraph', 'GraphTemplates', '2D', '0_2D Sprite Lit.shadergraph'))[0]
OUT = os.path.join(EXP, 'Shaders', 'SG_HiFiIdleSpriteLit.shadergraph')
SG_HLSL_META = os.path.join(EXP, 'Shaders', 'HiFiIdleDeformSG.hlsl.meta')


def load(path):
    s = open(path, encoding='utf-8').read()
    dec = json.JSONDecoder(); i = 0; objs = []
    while i < len(s):
        while i < len(s) and s[i].isspace():
            i += 1
        if i >= len(s):
            break
        o, j = dec.raw_decode(s, i); objs.append(o); i = j
    return objs


def oid(name):
    return hashlib.md5(('kagura-hifi-idle/' + name).encode()).hexdigest()


def slot(kind, name, sid, slot_type, display=None):
    base = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph." + kind, "m_ObjectId": oid(name),
            "m_Id": sid, "m_DisplayName": display or name.split('/')[-1], "m_SlotType": slot_type, "m_Hidden": False,
            "m_ShaderOutputName": display or name.split('/')[-1], "m_StageCapability": 3}
    zero = {"Vector1MaterialSlot": 0.0, "Vector2MaterialSlot": {"x": 0.0, "y": 0.0},
            "Vector3MaterialSlot": {"x": 0.0, "y": 0.0, "z": 0.0},
            "Vector4MaterialSlot": {"x": 0.0, "y": 0.0, "z": 0.0, "w": 0.0}}
    if kind in zero:
        base.update({"m_Value": zero[kind], "m_DefaultValue": zero[kind], "m_Labels": []})
    elif kind == "Texture2DInputMaterialSlot":
        base.update({"m_BareResource": False, "m_Texture": {"m_SerializedTexture": "", "m_Guid": ""}, "m_DefaultType": 0})
    elif kind == "Texture2DMaterialSlot":
        base.update({"m_BareResource": False})
    return base


def node(kind, name, slots, x, y, **extra):
    n = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph." + kind, "m_ObjectId": oid(name), "m_Group": {"m_Id": ""},
         "m_Name": name.split('/')[-1],
         "m_DrawState": {"m_Expanded": True, "m_Position": {"serializedVersion": "2", "x": x, "y": y, "width": 220.0, "height": 160.0}},
         "m_Slots": [{"m_Id": s["m_ObjectId"]} for s in slots], "synonyms": [], "m_Precision": 0, "m_PreviewExpanded": False,
         "m_DismissedVersion": 0, "m_PreviewMode": 0, "m_CustomColors": {"m_SerializableColors": []}}
    n.update(extra)
    return n


def edge(out_node, out_slot, in_node, in_slot):
    return {"m_OutputSlot": {"m_Node": {"m_Id": out_node}, "m_SlotId": out_slot},
            "m_InputSlot": {"m_Node": {"m_Id": in_node}, "m_SlotId": in_slot}}


def main():
    objs = load(TEMPLATE)
    by = {o['m_ObjectId']: o for o in objs}
    graph = objs[0]

    def find(pred):
        r = [o for o in objs if pred(o)]
        assert len(r) == 1, r
        return r[0]

    blk = lambda d: find(lambda o: o.get('m_SerializedDescriptor') == d)['m_ObjectId']
    vpos, base_color, alpha = blk('VertexDescription.Position'), blk('SurfaceDescription.BaseColor'), blk('SurfaceDescription.Alpha')
    main_prop = find(lambda o: o.get('m_OverrideReferenceName') == '_MainTex')['m_ObjectId']
    keyword_node = find(lambda o: o['m_Type'].endswith('KeywordNode'))['m_ObjectId']
    sampler_node = find(lambda o: o['m_Type'].endswith('SamplerStateNode'))['m_ObjectId']
    # colour sample = SampleTexture2D fed by the _MainTex property node
    main_prop_node = find(lambda o: o['m_Type'].endswith('PropertyNode') and o['m_Property']['m_Id'] == main_prop)['m_ObjectId']
    color_sample = [e['m_InputSlot']['m_Node']['m_Id'] for e in graph['m_Edges'] if e['m_OutputSlot']['m_Node']['m_Id'] == main_prop_node][0]

    # Remove: template colour chain -> BaseColor/Alpha, and the forced sampler on the colour sample.
    def keep(e):
        i = e['m_InputSlot']['m_Node']['m_Id']; o = e['m_OutputSlot']['m_Node']['m_Id']
        if i in (base_color, alpha):
            return False
        if o == sampler_node and i == color_sample:
            return False
        return True
    graph['m_Edges'] = [e for e in graph['m_Edges'] if keep(e)]

    hlsl_guid = re.search(r'guid:\s*([0-9a-f]{32})', open(SG_HLSL_META).read()).group(1)

    new = []
    # Property _KgMask
    prop = {"m_SGVersion": 0, "m_Type": "UnityEditor.ShaderGraph.Internal.Texture2DShaderProperty", "m_ObjectId": oid('prop/KgMask'),
            "m_Guid": {"m_GuidSerialized": str(uuid.UUID(oid('prop/KgMask-guid')))}, "promotedFromAssetID": "",
            "promotedFromCategoryName": "", "promotedOrdering": -1, "m_Name": "Part Mask", "m_DefaultRefNameVersion": 1,
            "m_RefNameGeneratedByDisplayName": "Part Mask", "m_DefaultReferenceName": "_Part_Mask", "m_OverrideReferenceName": "_KgMask",
            "m_GeneratePropertyBlock": True, "m_UseCustomSlotLabel": False, "m_CustomSlotLabel": "", "m_DismissedVersion": 0,
            "m_Precision": 0, "overrideHLSLDeclaration": False, "hlslDeclarationOverride": 0, "m_Hidden": False,
            "m_PerRendererData": False, "m_customAttributes": [], "m_Value": {"m_SerializedTexture": "", "m_Guid": ""},
            "isMainTexture": False, "useTilingAndOffset": False, "useTexelSize": False, "m_Modifiable": True, "m_DefaultType": 0}
    new.append(prop)
    graph['m_Properties'].append({"m_Id": prop['m_ObjectId']})
    propW = json.loads(json.dumps(prop))
    propW.update({"m_ObjectId": oid('prop/KgWeights'), "m_Guid": {"m_GuidSerialized": str(uuid.UUID(oid('prop/KgWeights-guid')))},
                  "m_Name": "Part Weights", "m_RefNameGeneratedByDisplayName": "Part Weights",
                  "m_DefaultReferenceName": "_Part_Weights", "m_OverrideReferenceName": "_KgWeights"})
    new.append(propW)
    graph['m_Properties'].append({"m_Id": propW['m_ObjectId']})
    for c in objs:
        if c['m_Type'].endswith('CategoryData'):
            c['m_ChildObjectList'].append({"m_Id": prop['m_ObjectId']})
            c['m_ChildObjectList'].append({"m_Id": propW['m_ObjectId']})

    s_prop = slot('Texture2DMaterialSlot', 'pnode/KgMask/Out', 0, 1, 'Out')
    n_prop = node('PropertyNode', 'pnode/Part Mask', [s_prop], -1500.0, 700.0, m_Property={"m_Id": prop['m_ObjectId']})
    s_propW = slot('Texture2DMaterialSlot', 'pnode/KgWeights/Out', 0, 1, 'Out')
    n_propW = node('PropertyNode', 'pnode/Part Weights', [s_propW], -1500.0, 800.0, m_Property={"m_Id": propW['m_ObjectId']})
    s_uv = slot('Vector4MaterialSlot', 'uv/Out', 0, 1, 'Out')
    n_uv = node('UVNode', 'uv/UV', [s_uv], -1500.0, 500.0, m_OutputChannel=0)
    s_pos = slot('Vector3MaterialSlot', 'posos/Out', 0, 1, 'Out')
    n_pos = node('PositionNode', 'posos/Position', [s_pos], -1500.0, -300.0, m_Space=0, m_PositionSource=0)
    n_pos['m_SGVersion'] = 1
    s_pws = slot('Vector3MaterialSlot', 'posws/Out', 0, 1, 'Out')
    n_pws = node('PositionNode', 'posws/Position', [s_pws], -1500.0, 900.0, m_Space=2, m_PositionSource=0)
    n_pws['m_SGVersion'] = 1

    v_in0 = slot('Vector3MaterialSlot', 'kgv/PositionOS', 0, 0, 'PositionOS')
    v_in1 = slot('Vector2MaterialSlot', 'kgv/UV', 1, 0, 'UV')
    v_in2 = slot('Texture2DInputMaterialSlot', 'kgv/Mask', 2, 0, 'Mask')
    v_in3 = slot('Texture2DInputMaterialSlot', 'kgv/Weights', 3, 0, 'Weights')
    v_out = slot('Vector3MaterialSlot', 'kgv/Out', 4, 1, 'Out')
    n_v = node('CustomFunctionNode', 'kgv/KgDeformVertex (Custom Function)', [v_in0, v_in1, v_in2, v_in3, v_out], -600.0, -300.0,
               m_SourceType=0, m_FunctionName='KgDeformVertex', m_FunctionSource=hlsl_guid, m_FunctionBody='')
    n_v['m_SGVersion'] = 1

    f_in0 = slot('Vector4MaterialSlot', 'kgf/Color', 0, 0, 'Color')
    f_in1 = slot('Vector2MaterialSlot', 'kgf/UV', 1, 0, 'UV')
    f_in2 = slot('Vector3MaterialSlot', 'kgf/PositionWS', 2, 0, 'PositionWS')
    f_in3 = slot('Texture2DInputMaterialSlot', 'kgf/Mask', 3, 0, 'Mask')
    f_in4 = slot('Texture2DInputMaterialSlot', 'kgf/Weights', 4, 0, 'Weights')
    f_out0 = slot('Vector3MaterialSlot', 'kgf/RGB', 5, 1, 'RGB')
    f_out1 = slot('Vector1MaterialSlot', 'kgf/Alpha', 6, 1, 'Alpha')
    n_f = node('CustomFunctionNode', 'kgf/KgShadeFragment (Custom Function)', [f_in0, f_in1, f_in2, f_in3, f_in4, f_out0, f_out1], -300.0, 300.0,
               m_SourceType=0, m_FunctionName='KgShadeFragment', m_FunctionSource=hlsl_guid, m_FunctionBody='')
    n_f['m_SGVersion'] = 1

    for n, ss in ((n_prop, [s_prop]), (n_propW, [s_propW]), (n_uv, [s_uv]), (n_pos, [s_pos]), (n_pws, [s_pws]),
                  (n_v, [v_in0, v_in1, v_in2, v_in3, v_out]), (n_f, [f_in0, f_in1, f_in2, f_in3, f_in4, f_out0, f_out1])):
        new.append(n); new.extend(ss)
        graph['m_Nodes'].append({"m_Id": n['m_ObjectId']})

    E = graph['m_Edges']
    E += [edge(n_pos['m_ObjectId'], 0, n_v['m_ObjectId'], 0), edge(n_uv['m_ObjectId'], 0, n_v['m_ObjectId'], 1),
          edge(n_prop['m_ObjectId'], 0, n_v['m_ObjectId'], 2), edge(n_v['m_ObjectId'], 4, vpos, 0),
          edge(keyword_node, 0, n_f['m_ObjectId'], 0), edge(n_uv['m_ObjectId'], 0, n_f['m_ObjectId'], 1),
          edge(n_pws['m_ObjectId'], 0, n_f['m_ObjectId'], 2), edge(n_prop['m_ObjectId'], 0, n_f['m_ObjectId'], 3),
          edge(n_f['m_ObjectId'], 5, base_color, 0), edge(n_f['m_ObjectId'], 6, alpha, 0),
          edge(n_propW['m_ObjectId'], 0, n_v['m_ObjectId'], 3), edge(n_propW['m_ObjectId'], 0, n_f['m_ObjectId'], 4)]

    # No _ST/_TexelSize on any texture property: URP's 2D SRP Batcher warns about them.
    for o in objs:
        if o['m_Type'].endswith('Texture2DShaderProperty'):
            o['useTilingAndOffset'] = False
            o['useTexelSize'] = False

    graph['m_Path'] = 'Kagura/Experiments'
    out = '\n\n'.join(json.dumps(o, indent=4) for o in objs + new) + '\n'
    open(OUT, 'w', encoding='utf-8', newline='\n').write(out)
    print('wrote', OUT, len(objs + new), 'objects')


if __name__ == '__main__':
    main()
