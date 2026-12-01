namespace Engine;

internal static class ShaderSources
{
    public const string SceneVertex = """
        #version 330 core

        layout(location = 0) in vec3 aPosition;
        layout(location = 1) in vec3 aNormal;

        uniform mat4 uModel;
        uniform mat4 uViewProjection;
        uniform mat4 uLightViewProjection;

        out vec3 vWorldPosition;
        out vec3 vNormal;
        out vec4 vLightSpace;

        void main()
        {
            vec4 world = uModel * vec4(aPosition, 1.0);
            vWorldPosition = world.xyz;
            vNormal = mat3(uModel) * aNormal;
            vLightSpace = uLightViewProjection * world;
            gl_Position = uViewProjection * world;
        }
        """;

    public const string SceneFragment = """
        #version 330 core

        in vec3 vWorldPosition;
        in vec3 vNormal;
        in vec4 vLightSpace;

        out vec4 FragColor;

        uniform vec3 uCameraPosition;
        uniform vec3 uLightDirection;
        uniform vec3 uLightColor;
        uniform vec3 uAmbientSky;
        uniform vec3 uAmbientGround;
        uniform vec3 uFogColor;
        uniform float uFogDensity;

        uniform vec3 uAlbedo;
        uniform float uSpecular;
        uniform float uShininess;
        uniform float uEmissive;
        uniform int uPattern;

        uniform int uShadowsEnabled;
        uniform sampler2D uShadowMap;
        uniform float uShadowTexel;

        float ShadowFactor(vec3 normal, vec3 lightDirection)
        {
            if (uShadowsEnabled == 0) return 1.0;

            vec3 projected = vLightSpace.xyz / vLightSpace.w;
            projected = projected * 0.5 + 0.5;
            if (projected.x <= 0.0 || projected.x >= 1.0 ||
                projected.y <= 0.0 || projected.y >= 1.0 ||
                projected.z >= 1.0)
                return 1.0;

            float bias = max(0.0025 * (1.0 - dot(normal, lightDirection)), 0.0006);
            float shadow = 0.0;
            for (int x = -1; x <= 1; x++)
            {
                for (int y = -1; y <= 1; y++)
                {
                    vec2 offset = vec2(float(x), float(y)) * uShadowTexel;
                    float depth = texture(uShadowMap, projected.xy + offset).r;
                    shadow += projected.z - bias <= depth ? 1.0 : 0.0;
                }
            }
            return shadow / 9.0;
        }

        void main()
        {
            vec3 normal = normalize(vNormal);
            vec3 viewDir = normalize(uCameraPosition - vWorldPosition);
            float distanceToCamera = length(uCameraPosition - vWorldPosition);

            vec3 albedo = uAlbedo;

            if (uPattern == 1)
            {
                vec2 p = vWorldPosition.xz * 0.5;
                float checker = mod(floor(p.x) + floor(p.y), 2.0);
                vec3 checkerAlbedo = mix(albedo, albedo * 0.55, checker);

                // Distance fade suppresses far-field aliasing of the pattern.
                float fade = exp(-distanceToCamera * 0.045);
                albedo = mix(albedo * 0.72, checkerAlbedo, fade);

                vec2 grid = abs(fract(p) - 0.5);
                float line = 1.0 - smoothstep(0.0, 0.02, min(grid.x, grid.y));
                albedo = mix(albedo, albedo * 1.35 + 0.02, line * fade * 0.55);
            }

            vec3 lightDir = normalize(-uLightDirection);
            float ndl = max(dot(normal, lightDir), 0.0);
            float shadow = ShadowFactor(normal, lightDir);

            vec3 halfVector = normalize(lightDir + viewDir);
            float specular = pow(max(dot(normal, halfVector), 0.0), max(uShininess, 1.0)) * uSpecular;

            vec3 ambient = mix(uAmbientGround, uAmbientSky, normal.y * 0.5 + 0.5) * albedo;
            vec3 direct = (albedo * ndl + vec3(specular) * ndl) * uLightColor;

            vec3 color = ambient + direct * shadow;
            color += albedo * uEmissive;

            float fog = 1.0 - exp(-uFogDensity * uFogDensity * distanceToCamera * distanceToCamera);
            color = mix(color, uFogColor, clamp(fog, 0.0, 1.0));

            FragColor = vec4(pow(max(color, vec3(0.0)), vec3(1.0 / 2.2)), 1.0);
        }
        """;

    public const string SkyVertex = """
        #version 330 core

        out vec2 vNdc;

        void main()
        {
            vec2 corner = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
            vNdc = corner * 2.0 - 1.0;
            gl_Position = vec4(vNdc, 0.9999, 1.0);
        }
        """;

    public const string SkyFragment = """
        #version 330 core

        in vec2 vNdc;
        out vec4 FragColor;

        uniform vec3 uForward;
        uniform vec3 uRight;
        uniform vec3 uUp;
        uniform float uTanHalfFov;
        uniform float uAspect;
        uniform vec3 uSunDirection;
        uniform vec3 uZenithColor;
        uniform vec3 uHorizonColor;
        uniform vec3 uSunColor;

        void main()
        {
            vec3 direction = normalize(uForward
                + uRight * (vNdc.x * uTanHalfFov * uAspect)
                + uUp * (vNdc.y * uTanHalfFov));

            float height = clamp(direction.y * 0.5 + 0.5, 0.0, 1.0);
            vec3 color = mix(uHorizonColor, uZenithColor, pow(height, 1.15));

            float belowHorizon = 1.0 - smoothstep(-0.25, 0.0, direction.y);
            color = mix(color, uHorizonColor * 0.55, belowHorizon);

            float sunAmount = max(dot(direction, -uSunDirection), 0.0);
            color += uSunColor * (pow(sunAmount, 1200.0) * 2.0
                + pow(sunAmount, 24.0) * 0.15
                + pow(sunAmount, 4.0) * 0.04);

            FragColor = vec4(pow(max(color, vec3(0.0)), vec3(1.0 / 2.2)), 1.0);
        }
        """;

    public const string RayTraceVertex = """
        #version 330 core

        out vec2 vNdc;

        void main()
        {
            vec2 corner = vec2(float((gl_VertexID << 1) & 2), float(gl_VertexID & 2));
            vNdc = corner * 2.0 - 1.0;
            gl_Position = vec4(vNdc, 0.0, 1.0);
        }
        """;

    public const string RayTraceFragment = """
        #version 330 core

        in vec2 vNdc;
        out vec4 FragColor;

        const int MAX_INSTANCES = 64;
        const int MAX_BOUNCES = 3;

        uniform vec3 uCameraPosition;
        uniform vec3 uForward;
        uniform vec3 uRight;
        uniform vec3 uUp;
        uniform float uTanHalfFov;
        uniform float uAspect;
        uniform vec2 uResolution;
        uniform float uFrame;
        uniform int uSamples;

        uniform vec3 uSunDirection;
        uniform vec3 uSunColor;
        uniform vec3 uZenithColor;
        uniform vec3 uHorizonColor;

        uniform samplerBuffer uNodes;
        uniform samplerBuffer uTriangles;

        uniform int uInstanceCount;
        uniform mat4 uInstInv[MAX_INSTANCES];
        uniform mat4 uInstNormal[MAX_INSTANCES];
        uniform vec4 uInstBoundsMin[MAX_INSTANCES];
        uniform vec4 uInstBoundsMax[MAX_INSTANCES];
        uniform vec3 uInstAlbedo[MAX_INSTANCES];
        uniform vec4 uInstMaterial[MAX_INSTANCES];
        uniform float uInstEmissive[MAX_INSTANCES];
        uniform int uInstNodeStart[MAX_INSTANCES];
        uniform int uInstTriStart[MAX_INSTANCES];

        struct RayHit
        {
            float t;
            vec3 position;
            vec3 normal;
            vec3 albedo;
            float roughness;
            float metallic;
            float transmission;
            float ior;
            float emissive;
            int pattern;
        };

        float Rand(inout uint state)
        {
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return float(state) * (1.0 / 4294967295.0);
        }

        vec3 SafeInv(vec3 direction)
        {
            return 1.0 / mix(direction, vec3(1e-8), lessThan(abs(direction), vec3(1e-8)));
        }

        bool Aabb(vec3 origin, vec3 invDir, vec3 bmin, vec3 bmax, float tmax)
        {
            vec3 t0 = (bmin - origin) * invDir;
            vec3 t1 = (bmax - origin) * invDir;
            vec3 near = min(t0, t1);
            vec3 far = max(t0, t1);
            float tNear = max(max(near.x, near.y), near.z);
            float tFar = min(min(far.x, far.y), far.z);
            return tFar >= max(tNear, 0.0) && tNear < tmax;
        }

        bool IntersectTriangle(vec3 origin, vec3 direction, vec3 p0, vec3 p1, vec3 p2,
                               out float t, out float u, out float v)
        {
            vec3 e1 = p1 - p0;
            vec3 e2 = p2 - p0;
            vec3 pvec = cross(direction, e2);
            float det = dot(e1, pvec);
            if (abs(det) < 1e-9) return false;

            float invDet = 1.0 / det;
            vec3 tvec = origin - p0;
            u = dot(tvec, pvec) * invDet;
            if (u < 0.0 || u > 1.0) return false;

            vec3 qvec = cross(tvec, e1);
            v = dot(direction, qvec) * invDet;
            if (v < 0.0 || u + v > 1.0) return false;

            t = dot(e2, qvec) * invDet;
            return t > 1e-4;
        }

        bool TraceMesh(int nodeStart, int triStart, vec3 origin, vec3 direction, float tmax,
                       out float bestT, out vec3 bestNormal)
        {
            bestT = tmax;
            bestNormal = vec3(0.0, 1.0, 0.0);
            bool found = false;
            vec3 invDir = SafeInv(direction);

            int stack[48];
            int stackSize = 0;
            stack[stackSize++] = 0;

            while (stackSize > 0)
            {
                int node = stack[--stackSize];
                int base = nodeStart + node * 3;
                vec4 a = texelFetch(uNodes, base);
                vec4 b = texelFetch(uNodes, base + 1);
                vec4 c = texelFetch(uNodes, base + 2);

                if (!Aabb(origin, invDir, a.xyz, b.xyz, bestT)) continue;

                if (a.w >= 0.0)
                {
                    stack[stackSize++] = int(a.w + 0.5);
                    stack[stackSize++] = int(b.w + 0.5);
                    continue;
                }

                int first = int(c.x + 0.5);
                int count = int(c.y + 0.5);
                int triBase = triStart + first * 6;
                for (int i = 0; i < count; i++)
                {
                    int o = triBase + i * 6;
                    vec4 p0 = texelFetch(uTriangles, o);
                    vec4 n0 = texelFetch(uTriangles, o + 1);
                    vec4 p1 = texelFetch(uTriangles, o + 2);
                    vec4 n1 = texelFetch(uTriangles, o + 3);
                    vec4 p2 = texelFetch(uTriangles, o + 4);
                    vec4 n2 = texelFetch(uTriangles, o + 5);

                    float t;
                    float u;
                    float v;
                    if (IntersectTriangle(origin, direction, p0.xyz, p1.xyz, p2.xyz, t, u, v) && t < bestT)
                    {
                        bestT = t;
                        bestNormal = normalize((1.0 - u - v) * n0.xyz + u * n1.xyz + v * n2.xyz);
                        found = true;
                    }
                }
            }

            return found;
        }

        bool TraceScene(vec3 origin, vec3 direction, out RayHit hit)
        {
            hit.t = 1e30;
            hit.position = vec3(0.0);
            hit.normal = vec3(0.0, 1.0, 0.0);
            hit.albedo = vec3(0.0);
            hit.roughness = 1.0;
            hit.metallic = 0.0;
            hit.transmission = 0.0;
            hit.ior = 1.5;
            hit.emissive = 0.0;
            hit.pattern = 0;

            bool found = false;
            vec3 invDir = SafeInv(direction);

            for (int i = 0; i < MAX_INSTANCES; i++)
            {
                if (i >= uInstanceCount) break;
                if (!Aabb(origin, invDir, uInstBoundsMin[i].xyz, uInstBoundsMax[i].xyz, hit.t)) continue;

                mat4 inv = uInstInv[i];
                vec3 localOrigin = (inv * vec4(origin, 1.0)).xyz;
                vec3 localDir = (inv * vec4(direction, 0.0)).xyz;

                float t;
                vec3 normal;
                if (TraceMesh(uInstNodeStart[i], uInstTriStart[i], localOrigin, localDir, hit.t, t, normal)
                    && t < hit.t)
                {
                    hit.t = t;
                    hit.position = origin + direction * t;
                    hit.normal = normalize(mat3(uInstNormal[i]) * normal);
                    hit.albedo = uInstAlbedo[i];
                    vec4 material = uInstMaterial[i];
                    hit.roughness = material.x;
                    hit.metallic = material.y;
                    hit.transmission = material.z;
                    hit.ior = material.w;
                    hit.emissive = uInstEmissive[i];
                    hit.pattern = int(uInstBoundsMax[i].w + 0.5);
                    found = true;
                }
            }

            return found;
        }

        bool Occluded(vec3 origin, vec3 direction)
        {
            RayHit hit;
            return TraceScene(origin, direction, hit);
        }

        vec3 SampleSky(vec3 direction)
        {
            float up = clamp(direction.y, 0.0, 1.0);
            return mix(uHorizonColor, uZenithColor, pow(up, 0.5));
        }

        vec3 CosineHemisphere(vec3 normal, inout uint state)
        {
            float u1 = Rand(state);
            float u2 = Rand(state);
            float radius = sqrt(u1);
            float phi = 6.2831853 * u2;
            vec3 tangent = normalize(abs(normal.y) < 0.99
                ? cross(normal, vec3(0.0, 1.0, 0.0))
                : cross(normal, vec3(1.0, 0.0, 0.0)));
            vec3 bitangent = cross(normal, tangent);
            return normalize(tangent * (radius * cos(phi))
                + bitangent * (radius * sin(phi))
                + normal * sqrt(max(0.0, 1.0 - u1)));
        }

        vec3 GlossyReflection(vec3 direction, vec3 normal, float roughness, inout uint state)
        {
            vec3 reflection = reflect(direction, normal);
            float spread = max(roughness * roughness, 0.0002);
            vec3 tangent = normalize(abs(reflection.y) < 0.99
                ? cross(reflection, vec3(0.0, 1.0, 0.0))
                : cross(reflection, vec3(1.0, 0.0, 0.0)));
            vec3 bitangent = cross(reflection, tangent);
            float angle = 6.2831853 * Rand(state);
            float radius = sqrt(Rand(state)) * spread;
            return normalize(reflection + (tangent * cos(angle) + bitangent * sin(angle)) * radius);
        }

        float Schlick(float cosTheta, float f0)
        {
            return f0 + (1.0 - f0) * pow(1.0 - cosTheta, 5.0);
        }

        void main()
        {
            uint state = uint(gl_FragCoord.x) + uint(gl_FragCoord.y) * 1973u
                + uint(uFrame) * 9277u + 1u;

            vec3 total = vec3(0.0);
            int sampleCount = max(uSamples, 1);

            for (int s = 0; s < 8; s++)
            {
                if (s >= sampleCount) break;
                if (s >= uSamples) break;

                vec2 ndc = ((gl_FragCoord.xy + vec2(Rand(state), Rand(state))) / uResolution) * 2.0 - 1.0;
                vec3 direction = normalize(uForward
                    + uRight * ndc.x * uTanHalfFov * uAspect
                    + uUp * ndc.y * uTanHalfFov);

                vec3 origin = uCameraPosition;
                vec3 throughput = vec3(1.0);
                vec3 radiance = vec3(0.0);

                for (int bounce = 0; bounce < MAX_BOUNCES; bounce++)
                {
                    RayHit hit;
                    if (!TraceScene(origin, direction, hit))
                    {
                        radiance += throughput * SampleSky(direction);
                        break;
                    }

                    vec3 normal = hit.normal;
                    float facing = dot(normal, direction);
                    vec3 shadingNormal = facing < 0.0 ? normal : -normal;
                    vec3 albedo = hit.albedo;

                    if (hit.pattern == 1)
                    {
                        vec2 p = hit.position.xz * 0.5;
                        float checker = mod(floor(p.x) + floor(p.y), 2.0);
                        albedo *= mix(1.0, 0.55, checker);
                    }

                    if (hit.emissive > 0.0)
                    {
                        radiance += throughput * albedo * hit.emissive;
                        break;
                    }

                    if (hit.transmission > 0.5)
                    {
                        bool entering = facing < 0.0;
                        vec3 glassNormal = entering ? normal : -normal;
                        float etaI = entering ? 1.0 : hit.ior;
                        float etaT = entering ? hit.ior : 1.0;
                        float eta = etaI / etaT;
                        float cosI = clamp(dot(-direction, glassNormal), 0.0, 1.0);
                        float f0 = pow((etaT - etaI) / (etaT + etaI), 2.0);
                        float fresnel = Schlick(cosI, f0);

                        if (Rand(state) < fresnel)
                        {
                            direction = reflect(direction, glassNormal);
                        }
                        else
                        {
                            vec3 refracted = refract(direction, glassNormal, eta);
                            direction = dot(refracted, refracted) < 1e-6
                                ? reflect(direction, glassNormal)
                                : normalize(refracted);
                        }

                        throughput *= mix(vec3(1.0), albedo, 0.35);
                        origin = hit.position + direction * 0.001;
                        continue;
                    }

                    vec3 sunDirection = normalize(-uSunDirection);
                    float ndl = dot(shadingNormal, sunDirection);
                    if (ndl > 0.0 && hit.metallic < 0.5
                        && !Occluded(hit.position + shadingNormal * 0.002, sunDirection))
                    {
                        radiance += throughput * albedo * ndl * uSunColor;
                    }

                    if (hit.metallic > 0.5)
                    {
                        direction = GlossyReflection(direction, shadingNormal, hit.roughness, state);
                        throughput *= albedo;
                    }
                    else
                    {
                        direction = CosineHemisphere(shadingNormal, state);
                        throughput *= albedo;
                    }

                    origin = hit.position + shadingNormal * 0.002;
                }

                total += radiance;
            }

            FragColor = vec4(total / float(max(uSamples, 1)), 1.0);
        }
        """;

    public const string ResolveFragment = """
        #version 330 core

        in vec2 vNdc;
        out vec4 FragColor;

        uniform sampler2D uColor;
        uniform float uExposure;

        vec3 Aces(vec3 x)
        {
            const float a = 2.51;
            const float b = 0.03;
            const float c = 2.43;
            const float d = 0.59;
            const float e = 0.14;
            return clamp((x * (a * x + b)) / (x * (c * x + d) + e), 0.0, 1.0);
        }

        void main()
        {
            vec3 color = texture(uColor, vNdc * 0.5 + 0.5).rgb * uExposure;
            FragColor = vec4(pow(Aces(color), vec3(1.0 / 2.2)), 1.0);
        }
        """;

    public const string DenoiseFragment = """
        #version 330 core

        in vec2 vNdc;
        out vec4 FragColor;

        uniform sampler2D uColor;
        uniform vec2 uTexelSize;
        uniform float uStep;
        uniform float uEdgeStrength;

        float Luminance(vec3 c)
        {
            return dot(c, vec3(0.2126, 0.7152, 0.0722));
        }

        // B3-spline 5-tap weights (separable).
        float Kernel(int i)
        {
            if (i == 0 || i == 4) return 1.0 / 16.0;
            if (i == 1 || i == 3) return 1.0 / 4.0;
            return 3.0 / 8.0;
        }

        void main()
        {
            vec2 uv = vNdc * 0.5 + 0.5;
            vec3 center = texture(uColor, uv).rgb;
            float centerLum = Luminance(center);

            vec3 sum = vec3(0.0);
            float weightSum = 0.0;

            // A-trous (wavelet) pass: a 5x5 B3-spline kernel with a luminance
            // edge-stopping term. Run with increasing uStep for a large radius.
            for (int y = -2; y <= 2; y++)
            {
                for (int x = -2; x <= 2; x++)
                {
                    vec3 sampleColor = texture(uColor, uv + vec2(x, y) * uStep * uTexelSize).rgb;
                    float sampleLum = Luminance(sampleColor);

                    float kernel = Kernel(x + 2) * Kernel(y + 2);
                    float edge = exp(-abs(sampleLum - centerLum) * uEdgeStrength);
                    float weight = kernel * edge;

                    sum += sampleColor * weight;
                    weightSum += weight;
                }
            }

            FragColor = vec4(sum / max(weightSum, 1e-5), 1.0);
        }
        """;

    public const string DepthVertex = """
        #version 330 core

        layout(location = 0) in vec3 aPosition;
        uniform mat4 uModel;
        uniform mat4 uLightViewProjection;

        void main()
        {
            gl_Position = uLightViewProjection * uModel * vec4(aPosition, 1.0);
        }
        """;

    public const string DepthFragment = """
        #version 330 core

        void main()
        {
        }
        """;
}
