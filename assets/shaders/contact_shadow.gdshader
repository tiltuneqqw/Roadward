shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

uniform vec4 shadow_color : source_color = vec4(0.05, 0.07, 0.11, 0.46);
uniform float opacity_scale = 1.0;

void fragment() {
    float dist = length(UV - vec2(0.5)) * 2.0;
    float falloff = smoothstep(1.0, 0.15, dist);
    float alpha = falloff * falloff * shadow_color.a * opacity_scale;
    if (alpha <= 0.005) {
        discard;
    }

    ALBEDO = shadow_color.rgb;
    ALPHA = alpha;
}
