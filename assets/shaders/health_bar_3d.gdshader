shader_type spatial;
render_mode unshaded, depth_test_disabled, cull_disabled;

uniform float fill_ratio : hint_range(0.0, 1.0) = 1.0;
uniform vec4 fill_color : source_color = vec4(0.88, 0.24, 0.24, 1.0);
uniform vec4 bg_color : source_color = vec4(0.10, 0.10, 0.12, 0.85);
uniform vec4 border_color : source_color = vec4(0.04, 0.04, 0.05, 0.95);
uniform float aspect = 3.0;
uniform float corner_radius = 0.28;
uniform float border_thickness = 0.09;

float sd_rounded_box(vec2 p, vec2 b, float r) {
    vec2 q = abs(p) - b + vec2(r);
    return length(max(q, 0.0)) + min(max(q.x, q.y), 0.0) - r;
}

void vertex() {
    // Camera-facing billboard preserving mesh scale.
    vec3 scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
        INV_VIEW_MATRIX[0] * scale.x,
        INV_VIEW_MATRIX[1] * scale.y,
        INV_VIEW_MATRIX[2] * scale.z,
        MODEL_MATRIX[3]
    );
}

void fragment() {
    // Map UV to [-aspect, aspect] x [-1, 1] for exact rounded corners.
    vec2 p = (UV - 0.5) * 2.0;
    p.x *= aspect;

    vec2 half_extents = vec2(aspect, 1.0);
    float outer_d = sd_rounded_box(p, half_extents, corner_radius);
    if (outer_d > 0.0) {
        discard;
    }

    float inner_d = sd_rounded_box(p, half_extents - vec2(border_thickness), max(0.05, corner_radius - border_thickness));
    if (inner_d > 0.0) {
        ALBEDO = border_color.rgb;
        ALPHA = border_color.a;
    } else {
        float inner_x = (p.x + (aspect - border_thickness)) / (2.0 * (aspect - border_thickness));
        if (inner_x <= fill_ratio) {
            // Subtle top highlight for crisp cartoon polish.
            float highlight = smoothstep(-0.3, 0.9, -p.y) * 0.14;
            ALBEDO = fill_color.rgb + vec3(highlight);
            ALPHA = fill_color.a;
        } else {
            ALBEDO = bg_color.rgb;
            ALPHA = bg_color.a;
        }
    }
}
