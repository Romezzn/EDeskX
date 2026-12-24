// Una ventana capturada, en su sitio, creciendo o colándose por el dock como un líquido.
// Cada píxel de pantalla calcula qué punto de la ventana le toca, así que los bordes salen suaves y no hay escalones.
cbuffer C : register(b0)
{
    float4 area;   // esquina de esta capa en la pantalla
    float4 win;    // al crecer: rectángulo actual (izquierda, arriba, derecha, abajo)
    float4 along;  // genio, hacia el dock: comienzo de la ventana, borde del dock, borde trasero y borde delantero actuales
    float4 across; // genio, a lo ancho: lados de la ventana y lados del icono
    float4 opt;    // cuánto se dobla, longitud, opacidad, genio (1) o crecer (0)
    float4 axis;   // dock horizontal (1) o vertical (0), sentido, radio de las esquinas
    float4 src;    // tamaño de la captura
};
Texture2D tex : register(t0); SamplerState smp : register(s0);

float4 vs(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1); }

float4 ps(float4 pos : SV_Position) : SV_Target
{
    float2 p = area.xy + pos.xy, uv; float cover;
    if (opt.w > .5)
    {
        float m = axis.y * (axis.x > .5 ? p.y : p.x), c = axis.x > .5 ? p.x : p.y, span = along.y - along.x;
        float t = saturate((m - along.x) / span), k = t * t * (3 - 2 * t) * opt.x, slope = 6 * t * (1 - t) * opt.x / span;
        float l = lerp(across.x, across.z, k), r = lerp(across.y, across.w, k);
        float sl = slope * (across.z - across.x), sr = slope * (across.w - across.y);
        cover = saturate((c - l) / sqrt(1 + sl * sl) + .5) * saturate((r - c) / sqrt(1 + sr * sr) + .5) * saturate(m - along.z + .5) * saturate(along.w - m + .5);
        float v = (m - along.z) / opt.y; if (axis.y < 0) v = 1 - v;
        float u = (c - l) / max(r - l, 1); uv = axis.x > .5 ? float2(u, v) : float2(v, u);
    }
    else
    {
        uv = (p - win.xy) / max(win.zw - win.xy, 1);
        float2 a = saturate(p - win.xy + .5) * saturate(win.zw - p + .5); cover = a.x * a.y;
    }
    float2 dx = ddx(uv), dy = ddy(uv);
    float4 color = tex.SampleGrad(smp, saturate(uv), dx, dy);
    if (axis.z > 0)
    {
        float2 q = abs(uv - .5) * src.xy - src.xy * .5 + axis.z; float d = length(max(q, 0)) + min(max(q.x, q.y), 0) - axis.z;
        cover *= saturate(.5 - d / max(max(length(dx * src.xy), length(dy * src.xy)), .001));
    }
    return color * cover * opt.z;
}
