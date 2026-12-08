// The soft glow around a lure's bulb: a camera-facing disc, additive, bright in the middle and fading to nothing at its
// edge. It ignores the fog and fades by distance instead (fully bright out to _FadeStart, gone at _FadeEnd), so in the
// dark city a lure's light shows far beyond where the fog has swallowed the fish holding it. The quad's own size and
// rotation don't matter: it is drawn _Size metres across, facing the camera, at its object's position.
Shader "Low Signal/Lure Halo"
{
    Properties
    {
        [HDR] _Color ("Color", Color) = (0.45, 1, 0.85, 1)
        _Size ("Size (m)", Float) = 1.6
        _FadeStart ("Fade Start (m)", Float) = 40
        _FadeEnd ("Fade End (m)", Float) = 100
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" "DisableBatching" = "True" }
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
            float _Size;
            float _FadeStart;
            float _FadeEnd;

            struct appdata
            {
                float4 vertex : POSITION;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float fade : TEXCOORD1;
            };

            v2f vert (appdata v)
            {
                v2f o;
                float3 centre = UnityObjectToViewPos(float3(0, 0, 0));
                float distance = length(centre);
                // Drawn a little toward the camera, so walls and the bulb itself don't cut into it.
                float3 corner = centre + float3((v.uv - 0.5) * _Size, 0) + normalize(-centre) * min(_Size * 0.5, distance * 0.5);
                o.pos = mul(UNITY_MATRIX_P, float4(corner, 1));
                o.uv = v.uv;
                o.fade = saturate(1 - (distance - _FadeStart) / max(_FadeEnd - _FadeStart, 0.01));
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                float r = saturate(length(i.uv - 0.5) * 2);
                float glow = (1 - r) * (1 - r);
                return fixed4(_Color.rgb * glow * i.fade, 1);
            }
            ENDCG
        }
    }
}
