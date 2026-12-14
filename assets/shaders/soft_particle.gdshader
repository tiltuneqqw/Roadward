shader_type spatial;
render_mode unshaded, cull_disabled, depth_draw_never;

uniform vec4 tint_color : source_color = vec4(1.0, 0.95, 0.8, 0.45);
uniform float emission_boost = 1.0;

void vertex() {
    // Billboard particle quad facing the camera while preserving instance scale.
    vec3 scale = vec3(length(MODEL_MATRIX[0].xyz), length(MODEL_MATRIX[1].xyz), length(MODEL_MATRIX[2].xyz));
    MODELVIEW_MATRIX = VIEW_MATRIX * mat4(
        INV_VIEW_MATRIX[0] * scale.x,
        INV_VIEW_MATRIX[1] * scale.y,
        INV_VIEW_MATRIX[2] * scale.z,
        MODEL_MATRIX[3]
    );
}

void fragment() {
    float dist = length(UV - vec2(0.5));
    float circle = smoothstep(0.5, 0.12, dist);
    if (circle <= 0.01) {
        discard;
    }

    ALBEDO = COLOR.rgb * tint_color.rgb * emission_boost;
    ALPHA = COLOR.a * tint_color.a * circle;
}
