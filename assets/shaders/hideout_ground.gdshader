shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx;

uniform vec3 grass_color_a : source_color = vec3(0.28, 0.52, 0.16);
uniform vec3 grass_color_b : source_color = vec3(0.41, 0.63, 0.20);
uniform vec3 rim_grass_color : source_color = vec3(0.52, 0.69, 0.24);
uniform vec3 path_color_a : source_color = vec3(0.76, 0.61, 0.38);
uniform vec3 path_color_b : source_color = vec3(0.65, 0.50, 0.30);
uniform vec3 hub_clearing_color : source_color = vec3(0.62, 0.48, 0.31);
uniform vec3 bank_sand_color : source_color = vec3(0.72, 0.63, 0.42);
uniform vec3 riverbed_color : source_color = vec3(0.17, 0.29, 0.31);

uniform vec2 hub_center = vec2(0.0, 0.0);
uniform float hub_radius = 4.4;
uniform float spoke_half_width = 1.45;

uniform int spoke_count = 0;
uniform vec2 spoke_targets[6];
uniform float spoke_pad_radii[6];

uniform int river_count = 0;
uniform vec2 river_centers[6];
uniform vec2 river_flow_dirs[6];
uniform vec2 river_road_dirs[6];
// x = halfWidth, y = bankWidth, z = meanderPhase, w = meanderAmp
uniform vec4 river_params[6];
uniform float river_arc_away[6];

varying vec3 v_world_pos;

float hash21(vec2 p) {
    p = fract(p * vec2(123.34, 456.21));
    p += dot(p, p + 45.32);
    return fract(p.x * p.y);
}

float value_noise(vec2 p) {
    vec2 i = floor(p);
    vec2 f = fract(p);
    vec2 u = f * f * (3.0 - 2.0 * f);

    float a = hash21(i);
    float b = hash21(i + vec2(1.0, 0.0));
    float c = hash21(i + vec2(0.0, 1.0));
    float d = hash21(i + vec2(1.0, 1.0));

    return mix(mix(a, b, u.x), mix(c, d, u.x), u.y);
}

float fbm(vec2 p) {
    float v = 0.0;
    v += 0.65 * value_noise(p);
    v += 0.35 * value_noise(p * 2.3 + vec2(7.1, 3.7));
    return v;
}

float dist_to_segment(vec2 p, vec2 a, vec2 b) {
    vec2 ab = b - a;
    float len_sq = dot(ab, ab);
    if (len_sq < 0.0001) {
        return length(p - a);
    }
    float t = clamp(dot(p - a, ab) / len_sq, 0.0, 1.0);
    return length(p - (a + ab * t));
}

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
}

void fragment() {
    vec2 xz = v_world_pos.xz;
    float macro_noise = fbm(xz * 0.09);
    float detail_noise = fbm(xz * 0.42);
    float organic = (detail_noise - 0.5) * 1.45 + (macro_noise - 0.5) * 0.95;

    vec3 grass = mix(grass_color_a, grass_color_b, smoothstep(0.28, 0.72, macro_noise));
    grass = mix(grass, grass * 1.08, detail_noise * 0.35);

    // Signed distance to campfire hub, radial spokes, and station pads.
    float hub_sd = length(xz - hub_center) - hub_radius;
    float min_sd = hub_sd;

    for (int i = 0; i < 6; i++) {
        if (i >= spoke_count) {
            break;
        }
        float seg_sd = dist_to_segment(xz, hub_center, spoke_targets[i]) - spoke_half_width;
        float pad_sd = length(xz - spoke_targets[i]) - spoke_pad_radii[i];
        min_sd = min(min_sd, min(seg_sd, pad_sd));
    }

    float noisy_sd = min_sd + organic;
    float rim_mask = 1.0 - smoothstep(0.0, 2.2, noisy_sd);
    float path_mask = 1.0 - smoothstep(-0.85, 0.75, noisy_sd);
    float hub_mask = 1.0 - smoothstep(hub_radius * 0.55, hub_radius + 0.9, length(xz - hub_center) + (detail_noise - 0.5) * 1.2);

    vec3 path_col = mix(path_color_a, path_color_b, detail_noise);
    vec3 col = mix(grass, rim_grass_color, rim_mask * 0.52);
    col = mix(col, path_col, path_mask * 0.88);
    col = mix(col, hub_clearing_color, hub_mask * 0.45);

    // Subtle scorched earth ring immediately beneath the campfire.
    float ash_mask = 1.0 - smoothstep(0.95, 1.85, length(xz - hub_center) + (detail_noise - 0.5) * 0.35);
    col = mix(col, vec3(0.22, 0.17, 0.13), ash_mask * 0.65);

    // River banks and riverbed matching RiverBuilder geometry.
    float bank_mask = 0.0;
    float bed_mask = 0.0;
    for (int r = 0; r < 6; r++) {
        if (r >= river_count) {
            break;
        }
        vec2 rel = xz - river_centers[r];
        float along = dot(rel, river_flow_dirs[r]);
        float across = dot(rel, river_road_dirs[r]);
        float meander_blend = smoothstep(4.0, 11.0, abs(along));
        float curve = sin(along * 0.095 + river_params[r].z) * river_params[r].w * meander_blend
                    + along * along * river_arc_away[r];
        float dist_center = abs(across - curve) + (detail_noise - 0.5) * 0.55;

        float hw = river_params[r].x;
        float bw = river_params[r].y;
        bank_mask = max(bank_mask, 1.0 - smoothstep(hw * 0.85, hw + bw, dist_center));
        bed_mask = max(bed_mask, 1.0 - smoothstep(hw * 0.65, hw * 1.08, dist_center));
    }

    vec3 sand = mix(bank_sand_color, bank_sand_color * 0.86, detail_noise);
    col = mix(col, sand, bank_mask * 0.92);
    col = mix(col, riverbed_color, bed_mask * 0.95);

    ALBEDO = col;
    ROUGHNESS = mix(0.92, 0.72, bed_mask);
    SPECULAR = mix(0.12, 0.25, bed_mask);
}
