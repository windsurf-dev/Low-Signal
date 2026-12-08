// A fish's cone of vision (FishSightCone): a faint additive glow filling the cone it sees in, brightest near its eyes
// and fading out toward the limit of its sight, with the cone's edges drawn stronger than its middle so its outline
// reads. Drawn from both sides, so a robot inside the cone sees itself bathed in it. Like the lure halo it ignores the
// fog and fades by distance from the camera instead (full out to _FadeStart, gone at _FadeEnd). The mesh runs from the
// apex at the origin along +Z to its open end at z = 1, with uv.y going 0 to 1 along it.
// In a Resources folder so it is always included in builds: FishSightCone finds it by name.
Shader "Low Signal/Sight Cone"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.3, 0.55, 0.65, 1)
        _FadeStart ("Fade Start (m)", Float) = 30
        _FadeEnd ("Fade End (m)", Float) = 70
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend One One
            ZWrite Off
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            float4 _Color;
            float _FadeStart;
            float _FadeEnd;

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float along : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 toCamera : TEXCOORD2;
                float fade : TEXCOORD3;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.pos = UnityWorldToClipPos(world);
                o.along = v.uv.y;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.toCamera = _WorldSpaceCameraPos - world;
                o.fade = saturate(1 - (length(o.toCamera) - _FadeStart) / max(_FadeEnd - _FadeStart, 0.01));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // Strongest a little way out from the eyes, thinning to nothing at the limit of sight.
                float axial = smoothstep(0, 0.06, i.along) * pow(saturate(1 - i.along), 1.5);
                // Edge-on surfaces (the cone's outline) glow more than those facing the camera.
                float rim = 1 - abs(dot(normalize(i.normal), normalize(i.toCamera)));
                float edge = 0.2 + 0.8 * rim * rim;
                return fixed4(_Color.rgb * axial * edge * i.fade, 1);
            }
            ENDCG
        }
    }
}
