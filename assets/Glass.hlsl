// Liquid glass. Compiled to assets\Glass.ps by tools\compile-shader.ps1 (ps_3_0).
sampler2D Back : register(s0);      // blurred picture of what is behind the window
float4 Area  : register(c0);        // element width, height
float4 Box   : register(c1);        // left, top, right, bottom of the glass body
float4 Look  : register(c2);        // corner radius, tint amount, bezel width, refraction in units

float Shape(float2 p)
{
    float2 mid = (Box.xy + Box.zw) * 0.5, half2 = (Box.zw - Box.xy) * 0.5;
    float2 q = abs(p - mid) - half2 + Look.x;
    return length(max(q, 0)) + min(max(q.x, q.y), 0) - Look.x;      // below zero inside
}

float4 main(float2 uv : TEXCOORD) : COLOR
{
    float2 p = uv * Area.xy;
    float d = Shape(p);
    float2 n = float2(Shape(p + float2(1, 0)) - Shape(p - float2(1, 0)), Shape(p + float2(0, 1)) - Shape(p - float2(0, 1)));
    n /= max(length(n), 0.001);

    // The rim bends light like the rounded edge of a thick lens, red a touch less than blue.
    float edge = saturate(1 + d / Look.z);
    float bend = edge * edge * edge * Look.w;
    float2 o = n * bend / Area.xy;
    float3 c;
    c.r = tex2D(Back, uv + o * 0.90).r;
    c.g = tex2D(Back, uv + o).g;
    c.b = tex2D(Back, uv + o * 1.10).b;

    float grey = dot(c, float3(0.30, 0.59, 0.11));
    c = saturate(grey + (c - grey) * 1.45);
    c = lerp(c, float3(0.030, 0.034, 0.046), Look.y);

    // Light from the upper left, with a weaker reflection opposite it.
    float facing = dot(n, float2(-0.55, -0.83));
    float light = 0.30 + 0.70 * abs(facing);
    c += edge * edge * edge * 0.10 * light;
    c += (1 - smoothstep(0.0, 1.6, abs(d + 0.9))) * 0.42 * light;
    return float4(saturate(c), 1);
}
