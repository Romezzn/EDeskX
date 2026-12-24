// Cristal líquido, adaptado del motor de Monix (MIT). Unidades: píxeles independientes de escala; `scale` los pasa a píxeles.
// Fuera de la pieza la ventana es transparente; dentro se ve el fondo real del escritorio, curvado y desenfocado.
struct Liquid { float4 rect; float4 par; float4 a; float4 b; };   // centro + mitad; radio, nivel, energía, 1 = hacia la derecha; superficie; fondo (b.a = reloj de las olas)
struct Lens { float4 rect; float4 par; };   // centro + mitad; radio, presencia, blancura, altura desde la que se ve
cbuffer Scene : register(b0) {
    float4 view;    // tiempo, escala, corrientes, presencia 0..1
    float4 back_;   // desfase del recorte (px), tamaño del recorte (px)
    float4 rect;    // pieza: centro + mitad
    float4 par;     // radio, desenfoque, refracción, opacidad del cristal
    float4 tint;
    float4 misc;    // sombra, líquidos, ángulo de la luz, vaivén
    float4 rip[4];  // x, y, edad, fuerza
    Liquid liquid[12];
    float4 more;    // número de lentes, cuánto se oscurece lo claro
    Lens drops[40];
};
Texture2D backTex : register(t0);
SamplerState smp : register(s0);

float4 vs(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3 : -1, i == 2 ? -3 : 1, 0, 1); }

float hash(float n) { return frac(sin(n * 91.3458) * 47453.5453); }
float box(float2 p, float4 r, float rad) {
    rad = min(rad, min(r.z, r.w));
    float2 q = abs(p - r.xy) - r.zw + rad;
    return min(max(q.x, q.y), 0) + length(max(q, 0)) - rad;
}
float2 current(float2 p, float t) {
    float2 q = p / 150, o = q;
    [unroll] for (int i = 0; i < 4; i++)
        q += 0.42 * float2(sin(q.y * 1.35 + t * 0.23 + i * 1.7), cos(q.x * 1.15 - t * 0.19 + i * 2.3));
    return (q - o) * 13 * view.z;
}
float2 ripples(float2 p) {
    float2 o = 0;
    [unroll] for (int i = 0; i < 4; i++) {
        float2 v = p - rip[i].xy;
        float d = length(v) + 1e-3, age = rip[i].z;
        o += v / d * sin(d * 0.085 - age * 11) * exp(-age * 1.7 - abs(d - age * 330) * 0.016) * 15 * rip[i].w;
    }
    return o;
}
float3 back(float2 p, float lod) { return backTex.SampleLevel(smp, (p * view.y + back_.xy) / back_.zw, lod).rgb; }
float3 blurred(float2 p, float r, float spin) {
    float lod = max(0, log2(max(r, 0.5) * view.y * 0.55));
    float3 c = 0;
    [unroll] for (int i = 0; i < 9; i++) {
        float a = i * 2.39996 + spin;
        c += back(p + float2(cos(a), sin(a)) * sqrt((i + 0.5) / 9) * r, lod);
    }
    return c / 9;
}
float2 normalAt(float2 p, float4 r, float rad) {
    float2 e = float2(0.7, 0);
    float2 n = float2(box(p + e.xy, r, rad) - box(p - e.xy, r, rad), box(p + e.yx, r, rad) - box(p - e.yx, r, rad));
    return n / max(length(n), 1e-3);
}

float3 liquidIn(float3 c, float2 p, Liquid s, float d, float t) {
    float2 v = p - s.rect.xy;
    bool up = s.par.w < 0.5;
    float len = (up ? s.rect.w : s.rect.z) * 2, wide = (up ? s.rect.z : s.rect.w) * 2;
    float along = up ? s.rect.w - v.y : v.x + s.rect.z;
    float across = up ? v.x : v.y;
    float lv = s.par.y, e = s.par.z, seed = s.rect.x * 0.013 + s.rect.y * 0.021;
    float calm = 1 - pow(abs(lv * 2 - 1), 8);
    float amp = clamp(wide * 0.034, 1.3, 7) * (0.45 + e) * calm;
    float f = 6.5 / max(wide, 60);
    float w1 = sin(across * f + t * 1.7 + s.b.a + seed) + 0.55 * sin(across * f * 1.9 - t * 1.25 + seed * 3);
    float w2 = sin(across * f * 1.2 - t * 1.35 + 2.1 + seed) + 0.5 * sin(across * f * 2.3 + t * 1.6);
    float edge = lv * len, soft = 0.8;
    float g1 = edge + w1 * amp - along, g2 = edge + w2 * amp * 1.15 + amp * 0.7 - along;
    float gone = smoothstep(0.0, 0.012, lv);
    float back2 = smoothstep(-soft, soft, g2) * gone, front = smoothstep(-soft, soft, g1) * gone;
    float k = saturate(along / max(edge, 1));
    float3 body = lerp(s.b.rgb, s.a.rgb, k);
    float2 q = p * 0.045 + float2(0, up ? t * 0.35 : 0) - float2(up ? 0 : t * 0.35, 0);
    float ca = sin(q.x + sin(q.y * 1.4 + t * 0.5)) * sin(q.y * 1.2 + sin(q.x * 1.3 - t * 0.4));
    body *= 0.86 + 0.20 * ca;
    body += s.a.rgb * exp(-max(g1, 0) / (len * 0.10 + 4)) * 0.42;
    c = lerp(c, lerp(s.b.rgb, s.a.rgb, 0.5) * 0.75, back2 * 0.5);
    c = lerp(c, body, front * 0.86);
    [unroll] for (int i = 0; i < 7; i++) {
        float h = hash(i + seed * 17), h2 = hash(i * 3.7 + seed * 29);
        float n = frac(h + (t * 0.6 + s.b.a) * (0.05 + 0.10 * h2));
        float a = n * edge, r = min(1.2 + 2.6 * h2, wide * 0.10) * smoothstep(0, 0.15, n);
        float x = (h2 - 0.5) * wide * 0.62 + sin(t * 1.3 + i * 2) * wide * 0.02;
        float bd = length(float2(across - x, along - a)) - r;
        c += (smoothstep(1.1, 0, abs(bd)) * 0.45 + smoothstep(0.8, -0.8, bd) * 0.10) * front * smoothstep(0, 5, g1) * smoothstep(0, -4, d) * saturate(wide / 70);   // en las cápsulas pequeñas no deben tapar el número
    }
    c += lerp(s.a.rgb, 1, 0.65) * smoothstep(1.6, 0, abs(g1)) * gone * 0.75 * calm;
    return c;
}

float4 ps(float4 pos : SV_Position) : SV_Target {
    float t = view.x, aa = 0.7 / view.y;
    float2 p = pos.xy / view.y, rp = ripples(p), flow = current(p, t) + rp;
    float2 gp = p + rp * 0.2 + misc.w * float2(sin(p.y * 0.021 + t * 0.8), cos(p.x * 0.017 - t * 0.7));
    float2 light = float2(cos(misc.z), sin(misc.z));
    float d = box(gp, rect, par.x);
    float4 o = 0;
    if (d > 0 && misc.x > 0) o.a = 0.22 * smoothstep(misc.x, 0, box(gp - float2(0, misc.x * 0.25), rect, par.x));

    if (d < 1) {
        float2 n = normalAt(gp, rect, par.x);
        float in_ = max(-d, 0);
        float rim = clamp(min(rect.z, rect.w) * 0.7, 6, 30);
        float bend = pow(saturate(1 - in_ / rim), 2.6);
        float2 lens = -n * bend * 46 * par.z;
        float spin = hash(dot(floor(pos.xy), float2(1, 57)) * 0.013) * 1.2;
        float br = par.y * (1 - 0.65 * bend);
        float2 bp = p + rp + (flow - rp) * 0.5;
        float3 k;
        [branch] if (bend > 0.004) {           // dispersión: cada color se curva a su manera
            k.r = blurred(bp + lens * 0.86, br, spin).r;
            k.g = blurred(bp + lens, br, spin).g;
            k.b = blurred(bp + lens * 1.14, br, spin).b;
        } else k = blurred(bp, br, spin);
        float l = dot(k, float3(0.3, 0.59, 0.11));
        k = max(lerp(l, k, 1.12), 0);
        k *= lerp(1, 0.66, smoothstep(0.35, 0.95, l) * more.y);   // el texto blanco tiene que leerse
        k = lerp(k, tint.rgb, tint.a);

        [loop] for (int j = 0; j < (int)misc.y; j++) {
            Liquid s = liquid[j];
            float2 v = p + rp * 0.3;
            float ld = box(v, s.rect, s.par.x);
            if (ld > 1) continue;
            float2 ln = normalAt(v, s.rect, s.par.x);
            float li = max(-ld, 0), size = min(s.rect.z, s.rect.w), edge = saturate(1 - li / (size * 0.45));
            float3 q = blurred(p + flow - ln * pow(edge, 2) * size * 0.5, 3, 0) * 0.62;
            q = liquidIn(q, v, s, ld, t);
            q *= 1 - 0.38 * pow(edge, 3);
            float lf = dot(ln, light);
            q += pow(edge, 4) * 0.30 * saturate(-lf) * lerp(s.a.rgb, 1, 0.3);
            q += smoothstep(1.9, 0.1, abs(li - 0.8)) * (0.16 + 0.62 * pow(abs(lf), 2)) * saturate(size / 24 + 0.35);
            float2 h = (v - s.rect.xy) / s.rect.zw;
            q += smoothstep(0.90, 0.35, length((h - float2(-0.10, -0.62)) * float2(0.85, 2.3))) * 0.13;
            k = lerp(k, q, smoothstep(aa, -aa, ld) * s.a.a);
        }
        // Piezas de cristal sobre el cristal (botones, carpetas, selección): más nítidas que lo de alrededor y con su propio canto.
        [loop] for (int m = 0; m < (int)more.x; m++) {
            Lens z = drops[m];
            float ld = box(gp, z.rect, z.par.x), show = z.par.y * smoothstep(z.par.w - 14, z.par.w + 6, p.y);
            if (ld > 16 || show < 0.004) continue;
            k *= 1 - 0.20 * show * smoothstep(16, 0, box(gp - float2(0, 4), z.rect, z.par.x)) * smoothstep(-1, 1, ld);
            if (ld > 1) continue;
            float2 zn = normalAt(gp, z.rect, z.par.x);
            float size = min(z.rect.z, z.rect.w), zi = max(-ld, 0), zr = clamp(size * 0.75, 7, 26);
            float zb = pow(saturate(1 - zi / zr), 2.2);
            float2 off = -zn * zb * min(size * 1.5, 52);
            // Un punto de aumento hacia el centro, como una gota gruesa.
            float2 zp = p + rp + (flow - rp) * 0.4 - (p - z.rect.xy) * 0.06;
            float3 g = float3(blurred(zp + off * 0.84, 2.4, spin).r, blurred(zp + off, 2.4, spin).g, blurred(zp + off * 1.16, 2.4, spin).b);
            float gl = dot(g, float3(0.3, 0.59, 0.11));
            g = max(lerp(gl, g, 1.18), 0) * lerp(1, 0.62, smoothstep(0.35, 0.95, gl));
            g = lerp(g, tint.rgb, tint.a * 0.35) * 1.08 + 0.055;
            g = lerp(g, float3(0.97, 0.98, 1), z.par.z);
            float zf = dot(zn, light), zs = pow(abs(zf), 2.2) * (zf > 0 ? 1 : 0.65);
            g += pow(saturate(1 - zi / (zr * 0.8)), 2) * (0.05 + 0.16 * saturate(zf));
            float2 zh = (p - z.rect.xy) / z.rect.zw;
            g += 0.055 * smoothstep(0.2, -1, zh.y);
            g += smoothstep(2.0, 0.2, abs(zi - 0.8)) * (0.12 + 0.62 * zs);
            k = lerp(k, g, smoothstep(aa, -aa, ld) * show);
        }
        float facing = dot(n, light);
        k += pow(saturate(1 - in_ / (rim * 0.9)), 2) * (0.05 + 0.10 * saturate(facing));
        k += 0.02 * smoothstep(1, -1, (gp.y - rect.y) / rect.w);
        float shine = pow(abs(facing), 2.5) * (facing > 0 ? 1 : 0.6);
        k += smoothstep(2.4, 0.2, abs(in_ - 0.9)) * (0.13 + 0.72 * shine);
        k += (hash(dot(pos.xy, float2(0.0671, 0.0583))) - 0.5) / 255;
        float cover = smoothstep(aa, -aa, d) * par.w;
        o = float4(saturate(k) * cover, cover + o.a * (1 - cover));
    }
    return o * view.w;
}
