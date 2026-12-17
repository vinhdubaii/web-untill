// Magic Lamp (genie) pixel shader, run by Direct2D through Win2D.
// Every pixel on screen works out which point of the window picture lands on it,
// so there are no slices, no seams and no stair steps. All positions are physical pixels.
// The side curve must stay the same as Genie.Sides in Core/Motion.cs.

Texture2D picture : register(t0); // the window, at the top left corner of the texture
SamplerState pictureSampler : register(s0);

cbuffer constants : register(b0)
{
    float4 windowRect; // x, y, width, height of the real window
    float4 slotRect;   // x, y, width, height of its place on the Dock
    float2 span;       // top and bottom of the poured window right now
    float pinch;       // 0 = straight sides, 1 = full funnel
    float opacity;
};

static const float Pi = 3.14159265f;

float4 main(float4 clipPosition : SV_POSITION, float4 scene : SCENE_POSITION, float4 input : TEXCOORD0) : SV_Target
{
    float2 pixel = scene.xy;

    // Where the two sides of the funnel are on this row.
    float depthRange = max(slotRect.y - windowRect.y, 1.0f);
    float depth = saturate((pixel.y - windowRect.y) / depthRange);
    float pull = pinch * (1.0f - cos(Pi * depth)) * 0.5f;
    float left = lerp(windowRect.x, slotRect.x, pull);
    float right = lerp(windowRect.x + windowRect.z, slotRect.x + slotRect.z, pull);

    // Anti-aliasing: a slanted side is closer to the pixel than the distance straight across,
    // so divide by the slope to fade over exactly one pixel.
    float bend = pinch * Pi * 0.5f * sin(Pi * depth) / depthRange;
    float leftSlope = (slotRect.x - windowRect.x) * bend;
    float rightSlope = (slotRect.x + slotRect.z - windowRect.x - windowRect.z) * bend;

    float coverage =
        saturate((pixel.x - left) / sqrt(1.0f + leftSlope * leftSlope) + 0.5f) *
        saturate((right - pixel.x) / sqrt(1.0f + rightSlope * rightSlope) + 0.5f) *
        saturate(pixel.y - span.x + 0.5f) *
        saturate(span.y - pixel.y + 0.5f);

    // Which point of the window picture belongs here (0..1 across and down).
    float2 size = max(float2(right - left, span.y - span.x), 1.0f);
    float2 uv = (pixel - float2(left, span.x)) / size;

    // A squeezed picture packs many texels into one pixel: average a few so text does not shimmer.
    // At rest this is a single sample, so the first frame looks exactly like the real window.
    float2 texels = windowRect.zw / size;
    int columns = (int)clamp(ceil(texels.x - 0.01f), 1.0f, 8.0f);
    int rows = (int)clamp(ceil(texels.y - 0.01f), 1.0f, 4.0f);

    float2 halfTexel = 0.5f / windowRect.zw;
    float4 color = 0;
    [loop]
    for (int row = 0; row < rows; row++)
    {
        [loop]
        for (int column = 0; column < columns; column++)
        {
            float2 part = (float2(column, row) + 0.5f) / float2(columns, rows) - 0.5f;
            float2 at = clamp(uv + part / size, halfTexel, 1.0f - halfTexel);
            float2 source = at * windowRect.zw;
            color += picture.SampleLevel(pictureSampler, input.xy + input.zw * (source - scene.xy), 0);
        }
    }

    // Colours are premultiplied by alpha, so fading scales all four channels.
    return color / (columns * rows) * (coverage * opacity);
}
