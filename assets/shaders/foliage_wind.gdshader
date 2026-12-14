shader_type spatial;
render_mode diffuse_burley, specular_schlick_ggx, cull_disabled;

uniform sampler2D albedo_texture : source_color, filter_linear_mipmap;
uniform vec3 color_tint : source_color = vec3(1.0, 1.0, 1.0);
uniform float wind_strength = 0.08;
uniform float wind_speed = 1.65;
uniform float wind_scale = 0.28;

varying float v_local_y;

void vertex() {
    v_local_y = VERTEX.y;
    vec3 world_origin = (MODEL_MATRIX * vec4(0.0, 0.0, 0.0, 1.0)).xyz;
    float phase = world_origin.x * wind_scale + world_origin.z * wind_scale * 0.7;
    float sway = sin(TIME * wind_speed + phase) * 0.65
               + sin(TIME * wind_speed * 1.7 + phase * 1.9) * 0.35;

    // Keep roots anchored at y = 0; bend upper blades smoothly.
    float bend = max(0.0, VERTEX.y) * max(0.0, VERTEX.y);
    VERTEX.x += sway * wind_strength * bend;
    VERTEX.z += sway * wind_strength * 0.6 * bend;
}

void fragment() {
    vec4 tex = texture(albedo_texture, UV);
    // Fake root AO so grass tufts visually embed into the soil.
    float root_ao = mix(0.56, 1.0, smoothstep(0.0, 0.32, v_local_y));
    ALBEDO = tex.rgb * color_tint * root_ao;
    ROUGHNESS = 0.78;
    SPECULAR = 0.15;
    METALLIC = 0.0;
}
