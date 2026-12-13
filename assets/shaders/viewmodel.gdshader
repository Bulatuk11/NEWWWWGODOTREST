shader_type spatial;
render_mode blend_mix, depth_draw_opaque, cull_back, diffuse_burley, specular_schlick_ggx;

uniform vec4 albedo_color : source_color = vec4(1.0);
uniform float roughness_val : hint_range(0.0, 1.0) = 0.5;
uniform float metallic_val : hint_range(0.0, 1.0) = 0.0;
uniform vec3 emission_color : source_color = vec3(0.0);
uniform float emission_energy = 0.0;
uniform sampler2D albedo_tex : source_color, hint_default_white;
uniform sampler2D normal_tex : hint_normal;
uniform bool use_albedo_tex = false;
uniform bool use_normal_tex = false;

void vertex() {
	// Compress viewmodel depth into near 30% of clip range to prevent wall clipping
	vec4 pos = PROJECTION_MATRIX * MODELVIEW_MATRIX * vec4(VERTEX, 1.0);
	pos.z = pos.z * 0.25 + pos.w * 0.002;
	POSITION = pos;
}

void fragment() {
	vec3 alb = albedo_color.rgb;
	if (use_albedo_tex) {
		alb *= texture(albedo_tex, UV).rgb;
	}
	ALBEDO = alb;
	ROUGHNESS = roughness_val;
	METALLIC = metallic_val;
	EMISSION = emission_color * emission_energy;
	if (use_normal_tex) {
		NORMAL_MAP = texture(normal_tex, UV).rgb;
	}
}
