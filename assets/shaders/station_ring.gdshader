shader_type spatial;
render_mode unshaded, blend_mix, cull_disabled, depth_draw_never;

uniform vec4 ring_color : source_color = vec4(1.0, 0.82, 0.36, 0.55);
uniform float hover_amount : hint_range(0.0, 1.0) = 0.0;
uniform float active_amount : hint_range(0.0, 1.0) = 0.0;
uniform float visibility_alpha : hint_range(0.0, 1.0) = 1.0;

void fragment() {
    vec2 centered = UV * 2.0 - vec2(1.0);
    float r = length(centered);
    if (r > 1.0) {
        discard;
    }

    float angle = atan(centered.y, centered.x);
    float pulse = 0.5 + 0.5 * sin(TIME * 2.6);
    float dash = 0.55 + 0.45 * sin(angle * 8.0 - TIME * 1.4);

    // Outer crisp glowing ring + soft inner fill glow on hover/active.
    float outer_ring = smoothstep(0.76, 0.87, r) * (1.0 - smoothstep(0.91, 0.99, r));
    float inner_ring = smoothstep(0.66, 0.73, r) * (1.0 - smoothstep(0.75, 0.81, r));
    float soft_fill = (1.0 - smoothstep(0.15, 0.88, r)) * (0.08 + hover_amount * 0.16 + active_amount * 0.14);

    float intensity = outer_ring * mix(0.65 + pulse * 0.25, 1.0, max(hover_amount, active_amount))
                    + inner_ring * dash * (0.28 + hover_amount * 0.45 + active_amount * 0.50)
                    + soft_fill;

    float boost = 1.0 + hover_amount * 0.55 + active_amount * 0.65;
    float alpha = clamp(intensity * ring_color.a * mix(0.72, 1.25, max(hover_amount, active_amount)), 0.0, 0.95) * visibility_alpha;

    if (alpha <= 0.005) {
        discard;
    }

    ALBEDO = ring_color.rgb * boost;
    ALPHA = alpha;
}
