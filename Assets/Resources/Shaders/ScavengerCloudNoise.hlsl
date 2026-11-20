#ifndef SCAVENGER_CLOUD_NOISE_INCLUDED
#define SCAVENGER_CLOUD_NOISE_INCLUDED

float CloudHash21(float2 p)
{
    float3 p3 = frac(float3(p.xyx) * float3(0.1031, 0.1030, 0.0973));
    p3 += dot(p3, p3.yzx + 33.33);
    return frac((p3.x + p3.y) * p3.z);
}

float CloudValueNoise(float2 p)
{
    float2 i = floor(p);
    float2 f = frac(p);
    float2 u = f * f * f * (f * (f * 6.0 - 15.0) + 10.0);

    float a = CloudHash21(i);
    float b = CloudHash21(i + float2(1.0, 0.0));
    float c = CloudHash21(i + float2(0.0, 1.0));
    float d = CloudHash21(i + float2(1.0, 1.0));
    return lerp(lerp(a, b, u.x), lerp(c, d, u.x), u.y);
}

float CloudFBM(float2 p)
{
    float v = 0.0;
    float amp = 0.5;
    const float2x2 rot = float2x2(0.80, 0.60, -0.60, 0.80);
    for (int i = 0; i < 4; i++)
    {
        v += amp * CloudValueNoise(p);
        p = mul(rot, p) * 2.03 + float2(11.3, 7.1);
        amp *= 0.5;
    }
    return v;
}

float SampleWarpedCloudDensity(float2 uv)
{
    float2 warp = float2(
        CloudFBM(uv * 0.65 + float2(3.7, 1.9)),
        CloudFBM(uv * 0.65 + float2(8.3, 5.1))
    ) - 0.5;
    float raw = CloudFBM(uv + warp * 0.65) / 0.9375;
    return saturate((raw - 0.5) * 2.4 + 0.5);
}

#endif
