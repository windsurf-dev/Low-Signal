// The LIGHT ability's visible beam: a cone of light in the murky water, so the beam shows even where it hits nothing.
// Additive and two-sided. It is brightest at the lens and fades along its length, softens toward the cone's silhouette
// edges so it has no hard outline, fades out where it meets the seabed or a wall (no hard line where it cuts into
// them) and near the camera, and shimmers faintly as if lighting drifting silt. Lives in Resources so builds keep it.
Shader "Low Signal/Light Beam"
{
    Properties
    {
        _Color ("Color", Color) = (0.78, 0.94, 1, 1)
        _Intensity ("Intensity", Range(0, 1)) = 0.14
        _Falloff ("Falloff along the beam", Range(0.3, 4)) = 1.4
        _EdgeSoftness ("Edge softness", Range(0.2, 4)) = 1.3
        _DepthFade ("Fade into surfaces (m)", Range(0.05, 4)) = 1.2
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "RenderType" = "Transparent" "IgnoreProjector" = "True" }
        Pass
        {
            Blend SrcAlpha One
            ZWrite Off
            ZTest LEqual
            Cull Off

            CGPROGRAM
            #pragma vertex vert
            #pragma fragment frag
            #include "UnityCG.cginc"

            fixed4 _Color;
            float _Intensity;
            float _Falloff;
            float _EdgeSoftness;
            float _DepthFade;
            UNITY_DECLARE_DEPTH_TEXTURE(_CameraDepthTexture);

            struct appdata
            {
                float4 vertex : POSITION;
                float3 normal : NORMAL;
                float2 uv : TEXCOORD0;
            };

            struct v2f
            {
                float4 pos : SV_POSITION;
                float2 uv : TEXCOORD0;
                float3 normal : TEXCOORD1;
                float3 viewDir : TEXCOORD2;
                float4 screen : TEXCOORD3;
                float3 world : TEXCOORD4;
            };

            v2f vert (appdata v)
            {
                v2f o;
                o.pos = UnityObjectToClipPos(v.vertex);
                o.uv = v.uv;
                o.normal = UnityObjectToWorldNormal(v.normal);
                o.world = mul(unity_ObjectToWorld, v.vertex).xyz;
                o.viewDir = _WorldSpaceCameraPos - o.world;
                o.screen = ComputeScreenPos(o.pos);
                COMPUTE_EYEDEPTH(o.screen.z);
                return o;
            }

            fixed4 frag (v2f i) : SV_Target
            {
                // uv.y runs 0 at the lens to 1 at the end of the beam.
                float along = i.uv.y;
                float beam = pow(saturate(1.0 - along), _Falloff) * smoothstep(0.0, 0.04, along);
                // Faces seen straight on are the middle of the cone; ones seen edge-on are its outline.
                float facing = abs(dot(normalize(i.normal), normalize(i.viewDir)));
                float edge = pow(facing, _EdgeSoftness);
                // No hard line where the cone cuts into the seabed or a wall.
                float scene = LinearEyeDepth(SAMPLE_DEPTH_TEXTURE_PROJ(_CameraDepthTexture, UNITY_PROJ_COORD(i.screen)));
                float soft = saturate((scene - i.screen.z) / _DepthFade);
                // Not in the camera's face.
                float near = saturate((i.screen.z - _ProjectionParams.y) / 1.5);
                // A faint shimmer, as if drifting silt catches the light.
                float t = _Time.y;
                float silt = 0.85 + 0.15 * sin(i.world.x * 1.7 + t * 0.6) * sin(i.world.y * 1.3 - t * 0.45) * sin(i.world.z * 1.9 + t * 0.5);
                float a = _Intensity * beam * edge * soft * near * silt;
                return fixed4(_Color.rgb, saturate(a));
            }
            ENDCG
        }
    }
}
