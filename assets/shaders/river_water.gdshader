shader_type spatial;
render_mode blend_mix, diffuse_burley, specular_schlick_ggx, cull_disabled;

uniform vec3 shallow_color : source_color = vec3(0.29, 0.66, 0.71);
uniform vec3 deep_color : source_color = vec3(0.12, 0.38, 0.46);
uniform vec3 foam_color : source_color = vec3(0.86, 0.95, 0.97);
uniform float flow_speed = 0.45;

float hash21(vec2 p) {
    p = fract(p * vec2(127.1, 311.7));
    p += dot(p, p + 34.5);
    return fract(p.x * p.y);
}

float noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);
    return mix(
        mix(hash21(i), hash21(i + vec2(1.0, 0.0)), u.x),
        mix(hash21(i + vec2(0.0, 1.0)), hash21(i + vec2(1.0, 1.0)), u.x),
        u.y
    );
}

void fragment() {
    // UV.x goes 0..1 across river width; UV.y goes along the flow direction.
    float edge_dist = min(UV.x, 1.0 - UV.x) * 2.0; // 0 at shore, 1 at center

    vec2 flow_uv1 = vec2(UV.x * 3.8, UV.y * 1.15 - TIME * flow_speed);
    vec2 flow_uv2 = vec2(UV.x * 6.2 + 2.7, UV.y * 2.1 - TIME * flow_speed * 1.45);
    float r1 = noise(flow_uv1);
    float r2 = noise(flow_uv2);
    float ripple = r1 * 0.6 + r2 * 0.4;

    // Smooth depth transition from shallow banks to deeper center.
    float depth_t = smoothstep(0.08, 0.78, edge_dist);
    vec3 water = mix(shallow_color, deep_color, depth_t);

    // Subtle stylized flowing current streaks.
    float streak = smoothstep(0.62, 0.86, ripple) * smoothstep(0.15, 0.45, edge_dist);
    water = mix(water, shallow_color * 1.28, streak * 0.42);

    // Animated shoreline foam along both banks.
    float foam_edge = 1.0 - smoothstep(0.05, 0.24 + (r1 - 0.5) * 0.10, edge_dist);
    float foam_speck = smoothstep(0.35, 0.72, r2);
    float foam_mask = foam_edge * mix(0.55, 1.0, foam_speck);
    water = mix(water, foam_color, foam_mask * 0.78);

    // Soft alpha fade at extreme bank edge so it blends seamlessly with wet sand.
    float alpha = smoothstep(0.0, 0.11, edge_dist) * mix(0.84, 0.94, depth_t);

    ALBEDO = water;
    ALPHA = alpha;
    ROUGHNESS = mix(0.24, 0.14, depth_t) + foam_mask * 0.35;
    SPECULAR = 0.65;
    METALLIC = 0.05;
}
