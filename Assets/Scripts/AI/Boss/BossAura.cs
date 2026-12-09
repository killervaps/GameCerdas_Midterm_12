using UnityEngine;

// Aura boss berwarna rarity gate buff (BossData.auraRarity): Epik ungu, Legendaris emas, SIGMA berputar RGB.
// Empat lapis, semuanya dibuat dari kode dan shader sendiri (tanpa asset pihak ketiga):
//   Aura api       shader MathGate/BossAuraFlame pada dua quad tegak yang selalu menghadap kamera: selubung api yang
//                  menjilat ke atas mengelilingi tubuh, gaya aura energi anime. Lapis belakang ditaruh di belakang tubuh
//                  sehingga tertutup model (depth test), lapis depan hanya berisi tepi api (tengahnya kosong), jadi
//                  model tetap tidak berwarna. Quad ikut miring setengah dari sudut kamera supaya tidak gepeng dari atas.
//   Cincin lantai  shader MathGate/BossAuraRing pada quad mendatar: cincin bergelombang, energi yang mengalir keluar,
//                  dan riak berkala dari tengah.
//   Partikel       butir cahaya kecil yang naik dari sekitar kaki, bergoyang oleh modul Noise.
//   Point Light    menerangi lantai dan tubuh boss, terangnya ikut bernapas.
// Kedua shader memakai blend additive dengan warna HDR, jadi bersinar walau Bloom di Volume lemah.
// Status boss ikut terbaca: makin terang di tiap fase, berkedip putih saat kebal (Phase Shift), bergerak dua kali
// lebih cepat saat Enrage, memudar saat boss mati.
// Aura tidak ditempel ke tubuh boss supaya tidak ikut skala dan rotasi model. Objeknya mengikuti posisi boss
// dan menempel ke lantai, lalu dihapus bersama boss. Jika shader tidak ditemukan, cincin memakai tekstur sederhana.
[DisallowMultipleComponent]
public class BossAura : MonoBehaviour
{
    private static readonly int ColorId = Shader.PropertyToID("_Color");
    private static readonly int IntensityId = Shader.PropertyToID("_Intensity");
    private static readonly int AlphaId = Shader.PropertyToID("_Alpha");
    private static readonly int RadiusId = Shader.PropertyToID("_Radius");
    private static readonly int RainbowId = Shader.PropertyToID("_Rainbow");
    private static readonly int EnergyId = Shader.PropertyToID("_Energy");
    private static readonly int HollowId = Shader.PropertyToID("_Hollow");
    private static readonly int SeedId = Shader.PropertyToID("_Seed");
    private static readonly int TimeId = Shader.PropertyToID("_AuraTime");

    // Jari-jari cincin di dalam quad (0-1). Sisa quad di luar cincin untuk lidah energi.
    private const float RingFraction = 0.6f;

    [Header("Cincin lantai")]
    [SerializeField, Min(0f)] private float ringIntensity = 2.6f;

    [Header("Aura api")]
    [SerializeField] private bool useFlame = true;
    [SerializeField, Min(0f)] private float flameIntensity = 2.2f;
    // Lapis depan (tepi api di depan tubuh) dibanding lapis belakang.
    [SerializeField, Range(0f, 1f)] private float frontRatio = 0.45f;
    // Ukuran quad api = nilai ini x skala boss (meter).
    [SerializeField, Min(0.2f)] private float flameHeight = 2.0f;
    [SerializeField, Min(0.2f)] private float flameWidth = 1.6f;
    // Jarak lapis belakang ke belakang tubuh dan lapis depan ke depan tubuh (x skala boss).
    [SerializeField, Min(0f)] private float backOffset = 0.3f;
    [SerializeField, Min(0f)] private float frontOffset = 0.45f;
    // Bagian sudut pitch kamera yang diikuti quad (0 = tegak lurus, 1 = menghadap kamera penuh).
    [SerializeField, Range(0f, 1f)] private float followPitch = 0.5f;

    [Header("Partikel")]
    [SerializeField, Min(0f)] private float particleRate = 14f;

    [Header("Point Light")]
    [SerializeField] private bool useLight = true;
    [SerializeField] private float lightIntensity = 3.2f;
    [SerializeField] private float lightRange = 6f;

    [Header("Status")]
    // Tambahan energi per fase setelah fase 1.
    [SerializeField, Range(0f, 1f)] private float phaseBoost = 0.3f;
    [SerializeField] private float fadeInTime = 0.6f;
    [SerializeField] private float fadeOutTime = 0.9f;

    private static Texture2D fallbackRingTexture;
    private static Texture2D dotTexture;
    private static Mesh quadMesh;
    private static Mesh flameMesh;

    private BossController boss;
    private Transform root;
    private Transform ring;
    private Transform flameBack;
    private Transform flameFront;
    private Material ringMaterial;
    private Material flameBackMaterial;
    private Material flameFrontMaterial;
    private Camera cam;
    private Material particleMaterial;
    private bool ringUsesShader;
    private ParticleSystem motes;
    private Light glow;
    private float seed;
    private float fade;
    private float auraClock;

    // Warna aura saat ini (sudah termasuk kedip kebal), untuk UI dan debug.
    public Color CurrentColor { get; private set; } = Color.white;

    public void Bind(BossController owner)
    {
        boss = owner;
        seed = Random.value * 100f;
        auraClock = Random.value * 10f;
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

    private float Scale => boss != null && boss.Data != null ? boss.Data.scale : 1.5f;

    private bool Rainbow => boss != null && boss.Data != null && GateRarityStyle.IsAnimated(boss.Data.auraRarity);

    // ---------- Build ----------

    private void Build()
    {
        root = new GameObject("BossAura_" + name).transform;

        Shader ringShader = Shader.Find("MathGate/BossAuraRing");
        ringUsesShader = ringShader != null;

        if (ringUsesShader)
        {
            ringMaterial = new Material(ringShader);
            ringMaterial.SetFloat(RadiusId, RingFraction);
        }
        else
        {
            Debug.LogWarning("BossAura: shader MathGate/BossAuraRing tidak ditemukan, cincin memakai tekstur cadangan.", this);
            ringMaterial = CreateSpriteMaterial(FallbackRingTexture);
        }

        ring = CreateMeshObject("Ring", QuadMesh, ringMaterial, 0.04f);
        ring.localScale = Vector3.one * (ringUsesShader ? Radius * 2f / RingFraction : Radius * 2f);

        Shader flameShader = useFlame ? Shader.Find("MathGate/BossAuraFlame") : null;

        if (flameShader != null)
        {
            flameBackMaterial = new Material(flameShader);
            flameFrontMaterial = new Material(flameShader);
            flameBackMaterial.SetFloat(SeedId, seed);
            flameFrontMaterial.SetFloat(SeedId, seed + 23.7f);
            flameFrontMaterial.SetFloat(HollowId, 1f);
            flameBack = CreateMeshObject("FlameBack", FlameMesh, flameBackMaterial, 0f);
            flameFront = CreateMeshObject("FlameFront", FlameMesh, flameFrontMaterial, 0f);
            Vector3 flameScale = new Vector3(flameWidth * Scale, flameHeight * Scale, 1f);
            flameBack.localScale = flameScale;
            flameFront.localScale = flameScale;
        }
        else if (useFlame)
        {
            Debug.LogWarning("BossAura: shader MathGate/BossAuraFlame tidak ditemukan, aura api tidak ditampilkan.", this);
        }

        CreateMotes();

        if (useLight)
        {
            GameObject lightObject = new GameObject("Glow");
            lightObject.transform.SetParent(root, false);
            lightObject.transform.localPosition = Vector3.up * 0.7f * Scale;
            glow = lightObject.AddComponent<Light>();
            glow.type = LightType.Point;
            glow.range = lightRange;
            glow.intensity = 0f;
            glow.shadows = LightShadows.None;
        }

        Follow();
    }

    private static Material CreateSpriteMaterial(Texture2D texture)
    {
        Shader shader = Shader.Find("Sprites/Default");
        return shader != null ? new Material(shader) { mainTexture = texture, renderQueue = 3010 } : null;
    }

    private Transform CreateMeshObject(string objectName, Mesh mesh, Material material, float height)
    {
        GameObject meshObject = new GameObject(objectName);
        meshObject.transform.SetParent(root, false);
        meshObject.transform.localPosition = Vector3.up * height;
        meshObject.AddComponent<MeshFilter>().sharedMesh = mesh;

        MeshRenderer renderer = meshObject.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = UnityEngine.Rendering.LightProbeUsage.Off;
        renderer.reflectionProbeUsage = UnityEngine.Rendering.ReflectionProbeUsage.Off;
        return meshObject.transform;
    }

    private void CreateMotes()
    {
        GameObject moteObject = new GameObject("Motes");
        moteObject.transform.SetParent(root, false);
        moteObject.transform.localPosition = Vector3.up * 0.1f;

        motes = moteObject.AddComponent<ParticleSystem>();
        motes.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

        float size = Scale / 1.5f;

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
        particleMaterial = CreateSpriteMaterial(DotTexture);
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

        // Enrage: seluruh gerak aura dua kali lebih cepat. Jam dikirim ke shader, jadi kecepatan bisa berubah tanpa lompatan.
        float speed = boss.IsEnraged ? 2f : 1f;
        auraClock += Time.deltaTime * speed;

        float flicker = Mathf.PerlinNoise(seed, auraClock * 0.9f);
        float energy = 1f + phaseBoost * (boss.Phase - 1);

        Color color = BaseColor();

        if (boss.IsImmune)
            color = Color.Lerp(color, Color.white, 0.45f + 0.45f * Mathf.Sin(Time.time * 18f));

        CurrentColor = color;

        if (ringUsesShader)
            SetShaderProperties(ringMaterial, color, ringIntensity, energy);
        else if (ringMaterial != null)
            ringMaterial.color = new Color(color.r * 1.5f, color.g * 1.5f, color.b * 1.5f, 0.6f * fade);

        if (flameBackMaterial != null)
        {
            SetShaderProperties(flameBackMaterial, color, flameIntensity, energy);
            SetShaderProperties(flameFrontMaterial, color, flameIntensity * frontRatio, energy);
            FaceCamera();
        }

        if (motes != null)
        {
            ParticleSystem.MainModule main = motes.main;
            main.startColor = color * 1.5f;
            ParticleSystem.EmissionModule emission = motes.emission;
            emission.rateOverTime = dead ? 0f : particleRate * energy * speed;
        }

        if (glow != null)
        {
            glow.color = color;
            glow.intensity = lightIntensity * energy * fade * (0.8f + 0.35f * flicker);
        }
    }

    private void SetShaderProperties(Material material, Color color, float intensity, float energy)
    {
        material.SetColor(ColorId, color);
        material.SetFloat(IntensityId, intensity);
        material.SetFloat(AlphaId, fade);
        material.SetFloat(RainbowId, Rainbow && !boss.IsImmune ? 1f : 0f);
        material.SetFloat(EnergyId, energy);
        material.SetFloat(TimeId, auraClock);
    }

    // Quad api tegak menghadap kamera (yaw penuh, pitch sebagian), pangkalnya di kaki. Lapis belakang digeser menjauhi
    // kamera supaya tertutup tubuh, lapis depan digeser mendekati kamera.
    private void FaceCamera()
    {
        if (cam == null || !cam.isActiveAndEnabled)
            cam = Camera.main;

        if (cam == null)
            return;

        Vector3 center = root.position + Vector3.up * (flameHeight * Scale * 0.5f - 0.1f);
        Vector3 toCamera = cam.transform.position - center;
        Vector3 flat = new Vector3(toCamera.x, 0f, toCamera.z);

        if (flat.sqrMagnitude < 0.0001f)
            flat = -cam.transform.forward;

        float pitch = Mathf.Atan2(toCamera.y, flat.magnitude) * Mathf.Rad2Deg * followPitch;
        Quaternion rotation = Quaternion.LookRotation(flat.normalized) * Quaternion.Euler(-pitch, 0f, 0f);
        Vector3 forward = rotation * Vector3.forward;

        flameBack.SetPositionAndRotation(center - forward * backOffset * Scale, rotation);
        flameFront.SetPositionAndRotation(center + forward * frontOffset * Scale, rotation);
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

        if (flameBackMaterial != null)
            Destroy(flameBackMaterial);

        if (flameFrontMaterial != null)
            Destroy(flameFrontMaterial);

        if (particleMaterial != null)
            Destroy(particleMaterial);
    }

    // ---------- Mesh dan tekstur ----------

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

    // Quad tegak 1 x 1 berpusat di titik asal, menghadap +Z. UV y naik.
    private static Mesh FlameMesh
    {
        get
        {
            if (flameMesh != null)
                return flameMesh;

            flameMesh = new Mesh { name = "BossAuraFlameQuad", hideFlags = HideFlags.DontSave };
            flameMesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(-0.5f, 0.5f, 0f),
                new Vector3(0.5f, 0.5f, 0f), new Vector3(0.5f, -0.5f, 0f)
            };
            flameMesh.uv = new[] { new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(1f, 0f) };
            flameMesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            flameMesh.RecalculateNormals();
            flameMesh.RecalculateBounds();
            return flameMesh;
        }
    }

    // Cadangan tanpa shader: pita lembut di r 0,74 dengan pendar redup di dalam.
    private static Texture2D FallbackRingTexture => fallbackRingTexture != null ? fallbackRingTexture
        : fallbackRingTexture = CreatePolar("BossAuraRingFallback", 256, r =>
            Mathf.Exp(-Mathf.Pow((r - 0.74f) / 0.085f, 2f)) + 0.2f * Mathf.Pow(1f - Mathf.Clamp01(r / 0.78f), 1.5f));

    private static Texture2D DotTexture => dotTexture != null ? dotTexture : dotTexture = CreatePolar("BossAuraDot", 64, r =>
        Mathf.Pow(Mathf.Clamp01(1f - r), 2f));

    // Tekstur putih dengan alpha dari fungsi jarak ke tengah (0 di tengah, 1 di tepi). Tepi luar selalu 0.
    private static Texture2D CreatePolar(string textureName, int size, System.Func<float, float> alpha)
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
                float value = r >= 1f ? 0f : Mathf.Clamp01(alpha(r)) * Mathf.Clamp01((1f - r) * 12f);
                pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(value * 255f));
            }
        }

        texture.SetPixels32(pixels);
        texture.Apply(true);
        return texture;
    }
}
