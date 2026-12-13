shader_type sky;

uniform vec3 day_top_color : source_color = vec3(0.16, 0.43, 0.78);
uniform vec3 day_horizon_color : source_color = vec3(0.62, 0.78, 0.90);
uniform vec3 night_top_color : source_color = vec3(0.015, 0.025, 0.065);
uniform vec3 night_horizon_color : source_color = vec3(0.04, 0.06, 0.11);
uniform vec3 sunset_color : source_color = vec3(0.95, 0.45, 0.20);
uniform float sun_height = 0.5;
uniform float cloud_cover = 0.25;
uniform float overcast = 0.0;

float hash21(vec2 p) {
	p = fract(p * vec2(123.34, 456.21));
	p += dot(p, p + 45.32);
	return fract(p.x * p.y);
}

float noise2(vec2 p) {
	vec2 i = floor(p);
	vec2 f = fract(p);
	f = f * f * (3.0 - 2.0 * f);
	float a = hash21(i);
	float b = hash21(i + vec2(1.0, 0.0));
	float c = hash21(i + vec2(0.0, 1.0));
	float d = hash21(i + vec2(1.0, 1.0));
	return mix(mix(a, b, f.x), mix(c, d, f.x), f.y);
}

void sky() {
	vec3 dir = normalize(EYEDIR);
	float y = clamp(dir.y, -1.0, 1.0);
	float up = clamp(y, 0.0, 1.0);
	float day_f = smoothstep(-0.15, 0.25, sun_height);
	float dusk_f = smoothstep(0.28, 0.0, abs(sun_height)) * smoothstep(-0.22, 0.05, sun_height);

	vec3 top = mix(night_top_color, day_top_color, day_f);
	vec3 hor = mix(night_horizon_color, day_horizon_color, day_f);
	hor = mix(hor, sunset_color, dusk_f * 0.65);

	vec3 sky_col = mix(hor, top, pow(up, 0.55));
	sky_col = mix(sky_col, vec3(0.34, 0.38, 0.42) * mix(0.22, 1.0, day_f), overcast * 0.72);

	// Procedural clouds
	if (dir.y > 0.02) {
		vec2 cuv = dir.xz / (dir.y + 0.25) * 1.4 + vec2(TIME * 0.008, TIME * 0.003);
		float n = noise2(cuv) * 0.6 + noise2(cuv * 2.3) * 0.3 + noise2(cuv * 5.1) * 0.1;
		float c_mask = smoothstep(0.68 - cloud_cover * 0.38, 0.85, n) * smoothstep(0.02, 0.25, dir.y);
		vec3 cloud_col = mix(vec3(0.18, 0.20, 0.26), vec3(0.96, 0.97, 0.99), day_f);
		cloud_col = mix(cloud_col, sunset_color * 1.1, dusk_f * 0.5);
		cloud_col = mix(cloud_col, vec3(0.32, 0.35, 0.39), overcast * 0.65);
		sky_col = mix(sky_col, cloud_col, c_mask * 0.82);
	}

	// Stars at night
	if (day_f < 0.35 && dir.y > 0.05) {
		vec2 suv = floor(dir.xz / (dir.y + 0.4) * 180.0);
		float st = hash21(suv);
		if (st > 0.994) {
			sky_col += vec3(0.85, 0.90, 1.0) * (1.0 - day_f / 0.35) * (1.0 - overcast) * 0.9;
		}
	}

	// Sun disc
	vec3 sun_dir = normalize(LIGHT0_DIRECTION);
	float sun_dot = max(dot(dir, sun_dir), 0.0);
	float sun_disc = smoothstep(0.9993, 0.99985, sun_dot) * LIGHT0_ENERGY;
	float sun_glow = pow(sun_dot, 24.0) * 0.32 * day_f;
	sky_col += LIGHT0_COLOR * (sun_disc * 2.0 + sun_glow) * (1.0 - overcast * 0.8);

	COLOR = sky_col;
}
