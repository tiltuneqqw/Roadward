shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, cull_back;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap;
uniform int focus_count = 1;
uniform vec3 focus_points[8];
uniform vec3 cam_pos = vec3(17.9, 18.4, 17.9);
uniform float player_cutout_radius = 4.2;
uniform float mob_cutout_radius = 2.8;
uniform float cutout_softness = 1.8;
uniform float max_cutout_strength = 0.90;

varying vec3 v_world_pos;
varying float v_local_y;

float bayer4x4(ivec2 p) {
    int x = p.x & 3;
    int y = p.y & 3;
    int idx = x + y * 4;
    const float m[16] = float[16](
        0.0 / 16.0,  8.0 / 16.0,  2.0 / 16.0, 10.0 / 16.0,
       12.0 / 16.0,  4.0 / 16.0, 14.0 / 16.0,  6.0 / 16.0,
        3.0 / 16.0, 11.0 / 16.0,  1.0 / 16.0,  9.0 / 16.0,
       15.0 / 16.0,  7.0 / 16.0, 13.0 / 16.0,  5.0 / 16.0
    );
    return m[idx];
}

float eval_cutout(vec3 focus_pt, float radius) {
    vec3 ray_vec = focus_pt - cam_pos;
    float ray_len = length(ray_vec);
    vec3 ray_dir = ray_vec / max(ray_len, 0.001);

    vec3 to_frag = v_world_pos - cam_pos;
    float proj = dot(to_frag, ray_dir);

    if (proj <= 1.0 || proj >= ray_len - 0.5) {
        return 0.0;
    }

    float perp_dist = length(to_frag - ray_dir * proj);
    float radial_mask = 1.0 - smoothstep(radius - cutout_softness, radius, perp_dist);
    float depth_mask = smoothstep(ray_len - 0.5, ray_len - 2.6, proj);
    return radial_mask * depth_mask * max_cutout_strength;
}

void vertex() {
    v_world_pos = (MODEL_MATRIX * vec4(VERTEX, 1.0)).xyz;
    v_local_y = VERTEX.y;
}

void fragment() {
    float cut_amount = 0.0;
    for (int i = 0; i < 8; i++) {
        if (i >= focus_count) {
            break;
        }
        float radius = (i == 0) ? player_cutout_radius : mob_cutout_radius;
        cut_amount = max(cut_amount, eval_cutout(focus_points[i], radius));
    }

    if (cut_amount > 0.01 && bayer4x4(ivec2(FRAGCOORD.xy)) < cut_amount) {
        discard;
    }

    vec4 tex = texture(albedo_texture, UV);
    // Subtle base AO near tree roots so trunks sit solidly in the ground.
    float base_ao = mix(0.60, 1.0, smoothstep(0.0, 0.70, v_local_y));
    ALBEDO = tex.rgb * base_ao;
    ROUGHNESS = 0.62;
    METALLIC = 0.0;
}
