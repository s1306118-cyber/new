Shader "DrivingClass/Sky"
{
    SubShader
    {
        Tags { "Queue"="Background" "RenderType"="Background" "PreviewType"="Skybox" }
        Cull Off ZWrite Off
        Pass
        {
            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"
            struct v2f { float4 pos : SV_POSITION; float3 dir : TEXCOORD0; };
            v2f vert(appdata_base v) { v2f o; o.pos = UnityObjectToClipPos(v.vertex); o.dir = v.vertex.xyz; return o; }
            float hash(float2 p) { return frac(sin(dot(p, float2(127.1, 311.7))) * 43758.5453); }
            float noise(float2 p)
            {
                float2 i = floor(p), f = frac(p); f = f * f * (3 - 2 * f);
                return lerp(lerp(hash(i), hash(i + float2(1, 0)), f.x), lerp(hash(i + float2(0, 1)), hash(i + 1), f.x), f.y);
            }
            fixed4 frag(v2f i) : SV_Target
            {
                float3 d = normalize(i.dir);
                float h = saturate(d.y);
                float3 col = lerp(float3(0.78, 0.87, 0.96), float3(0.22, 0.48, 0.86), pow(h, 0.5));
                float2 p = d.xz / (d.y + 0.15) * 1.6;
                float n = noise(p) * 0.6 + noise(p * 2.3) * 0.28 + noise(p * 5.1) * 0.12;
                col = lerp(col, float3(1, 1, 1), smoothstep(0.52, 0.78, n) * saturate(d.y * 6));
                return fixed4(col, 1);
            }
            ENDCG
        }
    }
}
