Shader "DrawBody/CharacterJuice"
{
 Properties {
  [PerRendererData] _MainTex ("Sprite", 2D) = "white" {}
  _Color ("Tint", Color) = (1,1,1,1)
  _PigmentTint ("Keep graphite", Float) = 0
  _JuiceScale ("Visual scale and shear", Vector) = (1,1,0,0)
  _JuicePivot ("World foot pivot", Vector) = (0,0,0,0)
  [HideInInspector] _RendererColor ("Renderer", Color) = (1,1,1,1)
  [HideInInspector] _Flip ("Flip", Vector) = (1,1,1,1)
  [PerRendererData] _AlphaTex ("Alpha", 2D) = "white" {}
  [PerRendererData] _EnableExternalAlpha ("Use alpha", Float) = 0
 }
 SubShader {
  Tags {"Queue"="Transparent" "RenderType"="Transparent" "CanUseSpriteAtlas"="True"}
  Cull Off Lighting Off ZWrite Off Blend One OneMinusSrcAlpha
  Pass {
   CGPROGRAM
   #pragma vertex vert
   #pragma fragment frag
   #pragma multi_compile_instancing
   #pragma multi_compile _ ETC1_EXTERNAL_ALPHA
   #include "UnitySprites.cginc"
   float4 _JuiceScale, _JuicePivot;
   float _PigmentTint;
   v2f vert(appdata_t input) {
    v2f output = SpriteVert(input);
    float4 vertex = input.vertex; vertex.xy *= _Flip;
    float4 world = mul(unity_ObjectToWorld, vertex);
    float2 relative = world.xy - _JuicePivot.xy;
    world.xy = _JuicePivot.xy + relative * _JuiceScale.xy;
    world.x += relative.y * _JuiceScale.z;
    output.vertex = mul(UNITY_MATRIX_VP, world);
    return output;
   }
   fixed4 frag(v2f input) : SV_Target {
    fixed4 source = SampleSpriteTexture(input.texcoord);
    float high = max(source.r, max(source.g, source.b));
    float low = min(source.r, min(source.g, source.b));
    float saturation = (high-low)/max(.001,high);
    fixed3 pigment = lerp(fixed3(1,1,1),input.color.rgb,saturation)*high;
    fixed3 graphite = lerp(source.rgb,pigment,smoothstep(.04,.22,high-low));
    fixed4 output = fixed4(lerp(source.rgb*input.color.rgb,graphite,_PigmentTint),source.a*input.color.a);
    output.rgb *= output.a;
    return output;
   }
   ENDCG
  }
 }
}
