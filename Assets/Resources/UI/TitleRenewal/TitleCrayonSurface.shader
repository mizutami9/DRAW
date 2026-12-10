Shader "NICO DRAW/Title Crayon Surface"
{
 Properties
 {
  _FillTex("Crayon fill",2D)="white" {}
  _EdgeTex("Crayon outline",2D)="white" {}
  _BaseColor("Base color",Color)=(.32,.66,.22,1)
  _OutlineColor("Outline",Color)=(.12,.39,.16,1)
 }
 SubShader
 {
  Tags { "Queue"="Transparent" "RenderType"="Transparent" "IgnoreProjector"="True" }
  Cull Off ZWrite Off Lighting Off Blend SrcAlpha OneMinusSrcAlpha
  Pass
  {
   CGPROGRAM
   #pragma target 3.0
   #pragma vertex vert
   #pragma fragment frag
   #include "UnityCG.cginc"
   sampler2D _FillTex, _EdgeTex;
   float4 _BaseColor,_OutlineColor,_Size,_EdgeRect;
   float _OutlineWidth,_ContourVariation,_StrokeSize,_OutlineStrokeLength,_Density,_Pressure,_Grain,_FillContrast,_OpaquePigment,_Bleed,_Variation;
   float _WorldPainting;
   int _JoinCount;
   float4 _JoinedEdges[32];
   struct a { float4 vertex:POSITION; float2 uv:TEXCOORD0; };
   struct v { float4 pos:SV_POSITION; float2 p:TEXCOORD0; float2 world:TEXCOORD1; };
   v vert(a i) { v o; o.pos=UnityObjectToClipPos(i.vertex);o.p=i.uv;o.world=mul(unity_ObjectToWorld,i.vertex).xy;return o; }
   float joined(float side,float along)
   {
    float mask=0;
    [loop]for(int n=0;n<_JoinCount;n++)
    {
     float4 edge=_JoinedEdges[n];
     if(abs(edge.z-side)<.1)mask=max(mask,step(edge.x-.012,along)*step(along,edge.y+.012));
    }
    return mask;
   }
   float2 mirror(float2 uv) { return 1-abs(frac(uv*.5)*2-1); }
   float luminance(float3 color) { return dot(color,float3(.299,.587,.114)); }
   float wax(float2 uv) { return saturate((1-luminance(tex2D(_FillTex,uv).rgb)) * 1.2); }
   float2 patchOffset(float2 cell)
   {
    float2 n=float2(dot(cell,float2(127.1,311.7)),dot(cell,float2(269.5,183.3)));
    return frac(sin(n+_Variation)*43758.5453);
   }
   float patchWax(float2 uv,float2 cell)
   {
    float2 h=patchOffset(cell);
    float angle=(h.x-.5)*.2;
    float c=cos(angle),s=sin(angle);
    uv=float2(c*uv.x-s*uv.y,s*uv.x+c*uv.y)*lerp(.92,1.08,h.y);
    return wax(uv+h*7.31);
   }
   float nonperiodicWax(float2 uv)
   {
    float2 cell=floor(uv),f=frac(uv);
    f=f*f*(3-2*f);
    float4 w=float4((1-f.x)*(1-f.y),f.x*(1-f.y),(1-f.x)*f.y,f.x*f.y);
    // A narrow crossfade between authored patches retains the long dry strokes.
    // Unlike equal averaging, one original sample dominates most of each patch.
    w=pow(w,6); w/=max(.00001,dot(w,float4(1,1,1,1)));
    float4 ink=float4(patchWax(uv,cell),patchWax(uv,cell+float2(1,0)),
       patchWax(uv,cell+float2(0,1)),patchWax(uv,cell+1));
    return dot(w,ink);
   }
   float brush(float along,float distance,float span,float seed)
   {
    float u=along / max(.3,_OutlineStrokeLength)+seed;
    float cell=floor(u);
    float2 h=lerp(patchOffset(float2(cell,seed)),patchOffset(float2(cell+1,seed)),smoothstep(0,1,frac(u)));
    // Adjacent segments meet at a mirrored texture endpoint; the pigment comes
    // from the scanned mark, including its actual dry gaps and uneven silhouette.
    float x=mirror(float2(u,0)).x;
    float pressure=lerp(.83,1.18,h.y);
    float y=.5+distance / max(.012,_OutlineWidth*2.25*pressure);
    if(y<0 || y>1)return 0;
    float4 ink=tex2D(_EdgeTex,_EdgeRect.xy+float2(x,y)*_EdgeRect.zw);
    float tail=1-smoothstep(span+_OutlineWidth*.05,span+_OutlineWidth*.65,abs(along));
    // Do not trim the texture into an analytic straight band: alpha is the
    // complete authored crayon silhouette, with paper gaps inside the mark.
    return ink.a*pow(saturate(1-luminance(ink.rgb)),.68)*tail;
   }
   float sideInk(float along,float distance,float span,float seed)
   {
    float pressure=wax(float2(along/max(.3,_OutlineStrokeLength)+seed,.49));
    float offset=(pressure-.5)*_ContourVariation;
    float first=brush(along,distance+offset,span,seed);
    float second=brush(along+.13,distance+offset+_OutlineWidth*.42,span,seed+2.71);
    float retrace=smoothstep(.25,.7,pressure)*.6;
    return 1-(1-first)*(1-second*retrace);
   }
   fixed4 frag(v i):SV_Target
   {
    float2 p=i.p, halfSize=_Size.xy*.5;
    float2 uv=lerp(p,i.world,_WorldPainting)/_StrokeSize+float2(_Variation,.37*_Variation);
    // Sample the accepted stroke asset at nonperiodic offsets, keeping its
    // direction and local contrast rather than adding grain or regular repeats.
    float rawInk=nonperiodicWax(uv);
    float textureInk=rawInk;
    // Stage profiles can lower the macro contrast without modifying either the
    // authored stroke asset or the independently drawn outline.
    textureInk=lerp(.5,textureInk,_FillContrast);
    // Authored wax mask controls pressure and paper-tooth gaps; no procedural noise texture.
    float pressure=lerp(1,pow(max(0,textureInk),.65),_Pressure);
    float tooth=lerp(1,smoothstep(.16,.44,rawInk),_Grain);
    float2 q=abs(p)-halfSize;
    float d=max(q.x,q.y);
    float horizontal=step(q.x,q.y);
    float along=lerp(p.y,p.x,horizontal);
    float guide=wax(float2(along/_StrokeSize,.26)+_Variation);
    float contour=(guide-.5)*_ContourVariation;
    float aa=max(fwidth(d),.003);
    float inside=1-smoothstep(-aa,aa,d+contour);
    float jt=joined(0,p.x),jb=joined(1,p.x),jl=joined(2,p.y),jr=joined(3,p.y);
    // Paint to the exact touching face and a tiny shared band; no collider moves.
    float seam=max(max(jt*step(abs(p.y-halfSize.y),.024),jb*step(abs(p.y+halfSize.y),.024)),
       max(jl*step(abs(p.x+halfSize.x),.024),jr*step(abs(p.x-halfSize.x),.024)));
    inside=max(inside,seam);
    float softBleed=(1-smoothstep(0,max(.001,_Bleed),max(0,d+contour))) * step(.54,textureInk)*.16;
    float strokeCoverage=smoothstep(.045,.58,textureInk);
    float fillAlpha=saturate(_Density*strokeCoverage*pressure*tooth)*max(inside,softBleed);
    // Four independent drawn sides overlap at corners like real crayon passes;
    // there is no perfect mathematical miter joining a single rectangular band.
    float top=sideInk(p.x,p.y-halfSize.y,halfSize.x,.17+_Variation)*(1-jt);
    float bottom=sideInk(p.x,-p.y-halfSize.y,halfSize.x,1.73+_Variation)*(1-jb);
    float left=sideInk(p.y,-p.x-halfSize.x,halfSize.y,3.11+_Variation)*(1-jl);
    float right=sideInk(p.y,p.x-halfSize.x,halfSize.y,4.61+_Variation)*(1-jr);
    float outline=1-(1-top)*(1-bottom)*(1-left)*(1-right);
    float3 fill=lerp(_BaseColor.rgb*1.15,_BaseColor.rgb*.74,textureInk);
    // A stage palette can place the authored wax on its own colored paper body.
    // This prevents blue-green scenery bleeding into the pigment. All palette
    // alternatives use identical coverage; only their explicit HSV differs.
    float3 solidFill=saturate(_BaseColor.rgb*(1+(.5-textureInk)*.24*_Density));
    float paperTooth=(1-tooth)*.32+(1-strokeCoverage)*.12*_Density;
    solidFill=lerp(solidFill,float3(1,.995,.96),paperTooth);
    fill=lerp(fill,solidFill,_OpaquePigment);
    fillAlpha=lerp(fillAlpha,inside,_OpaquePigment);
    float alpha=outline+fillAlpha*(1-outline);
    float3 rgb=(fill*fillAlpha*(1-outline)+_OutlineColor.rgb*outline)/max(.001,alpha);
    return fixed4(rgb,alpha);
   }
   ENDCG
  }
 }
}
