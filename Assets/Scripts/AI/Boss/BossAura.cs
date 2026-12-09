using UnityEngine;

// Aura boss berwarna rarity gate buff (BossData.auraRarity): Epik ungu, Legendaris emas, SIGMA berputar RGB.
// Tiga lapis, semuanya dibuat dari kode (tanpa asset pihak ketiga):
//   Cincin lantai  dua lapis cincin bertepi lembut di bawah kaki boss. Tepinya digerus noise sehingga tidak berupa
//                  garis kaku, kedua lapis berputar berlawanan arah dan "bernapas" dengan Perlin noise (bukan sinus),
//                  jadi bentuk dan terangnya terus bergeser pelan.
//   Partikel       butir cahaya kecil yang naik dari sekitar kaki, bergoyang oleh modul Noise.
//   Point Light    menerangi lantai dan tubuh boss, terangnya ikut bernapas. Warna di atas 1 supaya kena Bloom.
// Status boss ikut terbaca: makin terang di tiap fase, berkedip putih saat kebal (Phase Shift), denyut lebih cepat
// saat Enrage, memudar saat boss mati.
// Aura tidak ditempel ke tubuh boss supaya tidak ikut skala dan rotasi model. Objeknya mengikuti posisi boss
// dan menempel ke lantai, lalu dihapus bersama boss.
[DisallowMultipleComponent]
public class BossAura : MonoBehaviour
{
    [Header("Cincin lantai")]
    [SerializeField, Range(0f, 1f)] private float ringAlpha = 0.6f;
    [SerializeField, Range(0f, 1f)] private float wispAlpha = 0.45f;
    // Putaran cincin (derajat per detik). Lapis kedua berputar berlawanan, 0,7 kali lebih lambat.
    [SerializeField] private float ringSpin = 12f;
    // Ukuran cincin bergeser ± nilai ini (0,06 = ±6%).
    [SerializeField, Range(0f, 0.3f)] private float breathe = 0.07f;
    [SerializeField] private float breatheSpeed = 0.5f;
    // Pengali warna di atas 1 supaya ikut Bloom.
    [SerializeField, Min(1f)] private float glowBoost = 1.5f;

    [Header("Partikel")]
    [SerializeField, Min(0f)] private float particleRate = 14f;

    [Header("Point Light")]
    [SerializeField] private bool useLight = true;
    [SerializeField] private float lightIntensity = 2.2f;
    [SerializeField] private float lightRange = 5f;

    [Header("Status")]
    // Tambahan terang per fase setelah fase 1.
    [SerializeField, Range(0f, 1f)] private float phaseBoost = 0.3f;
    [SerializeField] private float fadeInTime = 0.6f;
    [SerializeField] private float fadeOutTime = 0.9f;

    private static Texture2D ringTexture;
    private static Texture2D wispTexture;
    private static Texture2D dotTexture;
    private static Mesh quadMesh;

    private BossController boss;
    private Transform root;
    private Transform ring;
    private Transform wisp;
    private Material ringMaterial;
    private Material wispMaterial;
    private Material particleMaterial;
    private ParticleSystem motes;
    private Light glow;
    private float seed;
    private float fade;
    private float pulseClock;

    // Warna aura saat ini (sudah termasuk kedip kebal), untuk UI dan debug.
    public Color CurrentColor { get; private set; } = Color.white;

    public void Bind(BossController owner)
    {
        boss = owner;
        seed = Random.value * 100f;
        fade = 0f;

        if (root == null)
            Build();

        CurrentColor = BaseColor();
    }

    private Color BaseColor()
    {
        return boss != null && boss.Data != null ? boss.Data.AuraColor : GateRarityStyle.Color(GateRarity.Epic);
    }

    private float Radius => boss != null && boss.Data != null ? boss.Data.auraRadius : 1.7f;

    // ---------- Build ----------

    private void Build()
    {
        root = new GameObject("BossAura_" + name).transform;

        ringMaterial = CreateMaterial(RingTexture);
        wispMaterial = CreateMaterial(WispTexture);
        ring = CreateQuad("Ring", ringMaterial, 0.035f);
        wisp = CreateQuad("Wisp", wispMaterial, 0.045f);

        CreateMotes();

        if (useLight)
        {
            GameObject lightObject = new GameObject("Glow");
            lightObject.transform.SetParent(root, false);
            float height = boss != null && boss.Data != null ? 0.8f * boss.Data.scale : 1.2f;
            lightObject.transform.localPosition = Vector3.up * height;
            glow = lightObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = lightRange;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
        }

        Follow();
    }

    private static Material CreateMaterial(Texture2D texture)
    {
        Shader shader = Shader.Find("Sprites/Default");

        if (shader == null)
            return null;

        return new Material(shader) { mainTexture = texture, renderQueue = 3010 };
    }

    private Transform CreateQuad(string quadName, Material material, float height)
    {
        GameObject quad = new GameObject(quadName);
        quad.transform.SetParent(root, false);
        quad.transform.localPosition = Vector3.up * height;
        quad.AddComponent<MeshFilter>().sharedMesh = QuadMesh;

        MeshRenderer renderer = quad.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return quad.transform;
    }

    private void CreateMotes()
    {
        GameObject moteObject = new GameObject("Motes");
        moteObject.transform.SetParent(root, false);
        moteObject.transform.localPosition = Vector3.up * 0.1f;

        motes = moteObject.AddComponent<ParticleSystem>();
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float size = boss != null && boss.Data != null ? boss.Data.scale / 1.5f : 1f;

        ParticleSystem.MainModule main = motes.main;
        main.loop = true;
        main.duration = 5f;
        main.playOnAwake = false;
        main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
        main.startSpeed = new ParticleSystem.MinMaxCurve(0.05f, 0.25f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.07f * size, 0.18f * size);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 120;

        ParticleSystem.EmissionModule emission = motes.emission;
        emission.rateOverTime = particleRate;

        ParticleSystem.ShapeModule shape = motes.shape;
        shape.shapeType = ParticleSystemShapeType.Circle;
        shape.radius = Radius * 0.85f;
        shape.radiusThickness = 0.6f;
        shape.rotation = new Vector3(90f, 0f, 0f);

        // Ketiga sumbu harus memakai mode kurva yang sama.
        ParticleSystem.VelocityOverLifetimeModule velocity = motes.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);
        velocity.y = new ParticleSystem.MinMaxCurve(0.6f * size, 1.3f * size);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.1f, 0.1f);

        ParticleSystem.NoiseModule noise = motes.noise;
        noise.enabled = true;
        noise.strength = 0.35f;
        noise.frequency = 0.6f;
        noise.scrollSpeed = 0.3f;

        Gradient alpha = new Gradient();
        alpha.SetKeys(
            new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
            new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.2f), new GradientAlphaKey(0.7f, 0.7f), new GradientAlphaKey(0f, 1f) });
        ParticleSystem.ColorOverLifetimeModule color = motes.colorOverLifetime;
        color.enabled = true;
        color.color = alpha;

        ParticleSystem.SizeOverLifetimeModule sizeOverLifetime = motes.sizeOverLifetime;
        sizeOverLifetime.enabled = true;
        sizeOverLifetime.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0.3f));

        ParticleSystemRenderer renderer = moteObject.GetComponent<ParticleSystemRenderer>();
        particleMaterial = CreateMaterial(DotTexture);
        renderer.sharedMaterial = particleMaterial;
        renderer.renderMode = ParticleSystemRenderMode.Billboard;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;

        motes.Play();
    }

    // ---------- Update ----------

    private void LateUpdate()
    {
        if (root == null || boss == null)
            return;

        bool dead = boss.Health == null || boss.Health.IsDead;
        fade = Mathf.MoveTowards(fade, dead ? 0f : 1f, Time.deltaTime / Mathf.Max(0.01f, dead ? fadeOutTime : fadeInTime));

        Follow();

        // Enrage: napas dan putaran dua kali lebih cepat.
        float speed = boss.IsEnraged ? 2f : 1f;
        pulseClock += Time.deltaTime * speed;

        float breath = Mathf.PerlinNoise(seed, pulseClock * breatheSpeed) * 2f - 1f;
        float breath2 = Mathf.PerlinNoise(seed + 31.7f, pulseClock * breatheSpeed * 0.8f) * 2f - 1f;
        float flicker = Mathf.PerlinNoise(seed + 57.3f, pulseClock * 1.7f);
        float phaseFactor = 1f + phaseBoost * (boss.Phase - 1);

        Color color = BaseColor();

        if (boss.IsImmune)
            color = Color.Lerp(color, Color.white, 0.45f + 0.45f * Mathf.Sin(Time.time * 18f));

        CurrentColor = color;

        float diameter = Radius * 2f;
        ring.localScale = Vector3.one * diameter * (1f + breathe * breath);
        wisp.localScale = Vector3.one * diameter * 1.14f * (1f + breathe * 1.3f * breath2);
        ring.localRotation = Quaternion.Euler(0f, pulseClock * ringSpin, 0f);
        wisp.localRotation = Quaternion.Euler(0f, -pulseClock * ringSpin * 0.7f + 40f, 0f);

        float intensity = glowBoost * Mathf.Min(1.6f, phaseFactor);
        SetMaterialColor(ringMaterial, color, intensity, ringAlpha * fade * (0.78f + 0.22f * flicker));
        SetMaterialColor(wispMaterial, color, intensity, wispAlpha * fade * (0.65f + 0.35f * (breath2 * 0.5f + 0.5f)));

        if (motes != null)
        {
            ParticleSystem.MainModule main = motes.main;
            main.startColor = color * intensity;
            ParticleSystem.EmissionModule emission = motes.emission;
            emission.rateOverTime = dead ? 0f : particleRate * phaseFactor * speed;
        }

        if (glow != null)
        {
            glow.color = color;
            glow.intensity = lightIntensity * phaseFactor * fade * (0.8f + 0.35f * flicker);
        }
    }

    private static void SetMaterialColor(Material material, Color color, float intensity, float alpha)
    {
        if (material == null)
            return;

        material.color = new Color(color.r * intensity, color.g * intensity, color.b * intensity, Mathf.Clamp01(alpha));
    }

    // Menempel ke lantai tepat di bawah boss.
    private void Follow()
    {
        if (root == null || boss == null)
            return;

        Vector3 position = boss.transform.position;

        if (Physics.Raycast(position + Vector3.up * 1.5f, Vector3.down, out RaycastHit hit, 4f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
            position.y = hit.point.y;

        root.position = position;
    }

    private void OnDestroy()
    {
        if (root != null)
            Destroy(root.gameObject);

        if (ringMaterial != null)
            Destroy(ringMaterial);

        if (wispMaterial != null)
            Destroy(wispMaterial);

        if (particleMaterial != null)
            Destroy(particleMaterial);
    }

    // ---------- Tekstur prosedural ----------

    private static Mesh QuadMesh
    {
        get
        {
            if (quadMesh != null)
                return quadMesh;

            quadMesh = new Mesh { name = "BossAuraQuad", hideFlags = HideFlags.DontSave };
            quadMesh.vertices = new[]
            {
                new Vector3(-0.5f, 0f, -0.5f), new Vector3(-0.5f, 0f, 0.5f),
                new Vector3(0.5f, 0f, 0.5f), new Vector3(0.5f, 0f, -0.5f)
            };
            quadMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            quadMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            quadMesh.RecalculateNormals();
            quadMesh.RecalculateBounds();
            return quadMesh;
        }
    }

    // Cincin utama: pita lembut (gaussian) di r 0,74, terangnya digerus noise sepanjang keliling, plus pendar redup
    // di dalam lingkaran. Noise diambil di koordinat (cos, sin) supaya tidak ada sambungan di sudut 0/360.
    private static Texture2D RingTexture => ringTexture != null ? ringTexture : ringTexture = CreatePolar("BossAuraRing", 256, (r, a) =>
    {
        float band = Gauss(r, 0.74f, 0.085f);
        float noise = Mathf.PerlinNoise(10f + Mathf.Cos(a) * 1.6f + r * 0.9f, 10f + Mathf.Sin(a) * 1.6f);
        float inner = 0.2f * Mathf.Pow(1f - Mathf.Clamp01(r / 0.78f), 1.5f);
        return band * (0.55f + 0.45f * noise) + inner;
    });

    // Lapis kedua: pita lebih lebar yang terputus-putus jadi lengkung tipis seperti asap, dengan lebar pita yang ikut
    // berubah di sepanjang keliling.
    private static Texture2D WispTexture => wispTexture != null ? wispTexture : wispTexture = CreatePolar("BossAuraWisp", 256, (r, a) =>
    {
        float n1 = Mathf.PerlinNoise(40f + Mathf.Cos(a) * 3.2f, 40f + Mathf.Sin(a) * 3.2f);
        float n2 = Mathf.PerlinNoise(70f + Mathf.Cos(a) * 1.4f + r * 2f, 70f + Mathf.Sin(a) * 1.4f);
        float width = Mathf.Lerp(0.05f, 0.13f, n2);
        float band = Gauss(r, 0.78f + (n2 - 0.5f) * 0.06f, width);
        return band * Mathf.SmoothStep(0.25f, 0.75f, n1);
    });

    private static Texture2D DotTexture => dotTexture != null ? dotTexture : dotTexture = CreatePolar("BossAuraDot", 64, (r, a) =>
        Mathf.Pow(Mathf.Clamp01(1f - r), 2f));

    private static float Gauss(float x, float center, float width)
    {
        float d = (x - center) / Mathf.Max(0.0001f, width);
        return Mathf.Exp(-d * d);
    }

    // Tekstur putih dengan alpha dari fungsi (r 0 di tengah sampai 1 di tepi, a sudut radian). Tepi luar selalu 0.
    private static Texture2D CreatePolar(string textureName, int size, System.Func<float, float, float> alpha)
    {
        Texture2D texture = new Texture2D(size, size, TextureFormat.RGBA32, true)
        {
            name = textureName,
            wrapMode = TextureWrapMode.Clamp,
            filterMode = FilterMode.Bilinear,
            hideFlags = HideFlags.DontSave
        };

        Color32[] pixels = new Color32[size * size];
        float half = (size - 1) * 0.5f;

        for (int y = 0; y < size; y++)
        {
            for (int x = 0; x < size; x++)
            {
                float dx = (x - half) / half;
                float dy = (y - half) / half;
                float r = Mathf.Sqrt(dx * dx + dy * dy);
                float value = r >= 1f ? 0f : Mathf.Clamp01(alpha(r, Mathf.Atan2(dy, dx))) * Mathf.Clamp01((1f - r) * 12f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(value * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(true);
        return texture;
    }
}
