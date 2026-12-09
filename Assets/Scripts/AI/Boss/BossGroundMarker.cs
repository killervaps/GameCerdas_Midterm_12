using System.Collections.Generic;
using UnityEngine;

// Penanda lantai untuk telegraph serangan boss, dibangun dari kode tanpa tekstur:
//   Disc  lingkaran area (Ground Slam, titik summon). Isian tumbuh dari tengah sampai penuh saat serangan mendarat.
//   Lane  jalur lurus (Charge, jalur aman lewat celah Shockwave). Isian tumbuh dari pangkal ke ujung.
//   Ring  cincin bercelah (gelombang Shockwave dan dorongan Phase Shift).
// Mesh dibangun ulang setiap dipanggil (puluhan vertex), warna lewat vertex color dengan shader Sprites/Default.
// Vertex di koordinat dunia, objek penanda selalu di titik asal tanpa rotasi.
[DisallowMultipleComponent]
public class BossGroundMarker : MonoBehaviour
{
    private const int CircleSegments = 72;
    // Tinggi di atas lantai supaya tidak berkedip bertumpuk dengan lantai.
    private const float Lift = 0.05f;

    private static Material material;

    private readonly List<Vector3> vertices = new List<Vector3>();
    private readonly List<Color> colors = new List<Color>();
    private readonly List<int> triangles = new List<int>();

    private Mesh mesh;
    private MeshRenderer meshRenderer;

    public bool IsVisible => meshRenderer != null && meshRenderer.enabled;

    public static BossGroundMarker Create(string name)
    {
        GameObject go = new GameObject(name);
        BossGroundMarker marker = go.AddComponent<BossGroundMarker>();
        marker.Build();
        return marker;
    }

    private void Build()
    {
        mesh = new Mesh { name = name + "_Mesh" };
        mesh.MarkDynamic();

        gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
        meshRenderer = gameObject.AddComponent<MeshRenderer>();
        meshRenderer.sharedMaterial = SharedMaterial;
        meshRenderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        meshRenderer.receiveShadows = false;
        meshRenderer.enabled = false;
    }

    private static Material SharedMaterial
    {
        get
        {
            if (material != null)
                return material;

            Shader shader = Shader.Find("Sprites/Default");
            material = new Material(shader) { name = "BossGroundMarker", hideFlags = HideFlags.DontSave };
            material.renderQueue = 3050;
            return material;
        }
    }

    // Tinggi lantai di bawah titik ini (raycast ke layer lantai), atau y titik itu sendiri.
    public static Vector3 OnGround(Vector3 point)
    {
        if (Physics.Raycast(point + Vector3.up * 2f, Vector3.down, out RaycastHit hit, 8f, GameLayers.GroundMask, QueryTriggerInteraction.Ignore))
            point.y = hit.point.y;

        return point;
    }

    // Arah datar dari sudut kompas (derajat, 0 = +Z, searah jarum jam dilihat dari atas).
    public static Vector3 Direction(float angle)
    {
        float radians = angle * Mathf.Deg2Rad;
        return new Vector3(Mathf.Sin(radians), 0f, Mathf.Cos(radians));
    }

    public static float Angle(Vector3 direction)
    {
        return Mathf.Atan2(direction.x, direction.z) * Mathf.Rad2Deg;
    }

    public void Hide()
    {
        if (meshRenderer != null)
            meshRenderer.enabled = false;
    }

    // Lingkaran area. fill 0-1 = isian dari tengah, alpha = pengali kecerahan (dipakai untuk kedip).
    public void Disc(Vector3 center, float radius, float fill, Color color, float alpha = 1f)
    {
        Begin();
        center.y += Lift;
        fill = Mathf.Clamp01(fill);

        AddAnnulus(center, 0f, radius, WithAlpha(color, 0.10f * alpha), WithAlpha(color, 0.22f * alpha), 0f, 360f);

        if (fill > 0.001f)
        {
            float fillRadius = radius * fill;
            AddAnnulus(center, 0f, fillRadius, WithAlpha(color, 0.22f * alpha), WithAlpha(color, 0.42f * alpha), 0f, 360f);
            AddAnnulus(center, Mathf.Max(0f, fillRadius - 0.07f), fillRadius, WithAlpha(color, 0.45f * alpha), WithAlpha(color, 0.85f * alpha), 0f, 360f);
        }

        AddAnnulus(center, radius - 0.12f, radius, WithAlpha(color, 0.55f * alpha), WithAlpha(color, 0.95f * alpha), 0f, 360f);
        AddAnnulus(center, radius, radius + 0.22f, WithAlpha(color, 0.5f * alpha), WithAlpha(color, 0f), 0f, 360f);
        End();
    }

    // Jalur lurus dari start sepanjang length. fill 0-1 = isian dari pangkal.
    public void Lane(Vector3 start, Vector3 direction, float length, float width, float fill, Color color, float alpha = 1f)
    {
        direction.y = 0f;

        if (direction.sqrMagnitude < 0.0001f || length <= 0.01f)
        {
            Hide();
            return;
        }

        Begin();
        start.y += Lift;
        direction.Normalize();
        Vector3 right = Vector3.Cross(Vector3.up, direction);
        float half = width * 0.5f;
        fill = Mathf.Clamp01(fill);

        AddStrip(start, direction, right, 0f, length, -half, half, WithAlpha(color, 0.12f * alpha), WithAlpha(color, 0.12f * alpha));

        if (fill > 0.001f)
            AddStrip(start, direction, right, 0f, length * fill, -half, half, WithAlpha(color, 0.38f * alpha), WithAlpha(color, 0.2f * alpha));

        // Tepi kiri, kanan, dan ujung yang terang.
        AddStrip(start, direction, right, 0f, length, -half, -half + 0.1f, WithAlpha(color, 0.9f * alpha), WithAlpha(color, 0.9f * alpha));
        AddStrip(start, direction, right, 0f, length, half - 0.1f, half, WithAlpha(color, 0.9f * alpha), WithAlpha(color, 0.9f * alpha));
        AddStrip(start, direction, right, length - 0.12f, length, -half, half, WithAlpha(color, 0.9f * alpha), WithAlpha(color, 0.9f * alpha));
        End();
    }

    // Cincin antara inner dan outer, dengan celah selebar gapWidth (derajat) berpusat di gapAngle. gapWidth 0 = tanpa celah.
    public void Ring(Vector3 center, float inner, float outer, float gapAngle, float gapWidth, Color color, float alpha = 1f)
    {
        Begin();
        center.y += Lift;
        inner = Mathf.Max(0f, inner);
        outer = Mathf.Max(inner + 0.01f, outer);

        float sweep = 360f - Mathf.Clamp(gapWidth, 0f, 359f);
        float startAngle = gapAngle + (360f - sweep) * 0.5f;
        float middle = (inner + outer) * 0.5f;

        AddAnnulus(center, inner, middle, WithAlpha(color, 0.05f * alpha), WithAlpha(color, 0.95f * alpha), startAngle, sweep);
        AddAnnulus(center, middle, outer, WithAlpha(color, 0.95f * alpha), WithAlpha(color, 0.15f * alpha), startAngle, sweep);
        AddAnnulus(center, outer, outer + 0.25f, WithAlpha(color, 0.3f * alpha), WithAlpha(color, 0f), startAngle, sweep);
        End();
    }

    private void Begin()
    {
        vertices.Clear();
        colors.Clear();
        triangles.Clear();
    }

    private void End()
    {
        mesh.Clear();
        mesh.SetVertices(vertices);
        mesh.SetColors(colors);
        mesh.SetTriangles(triangles, 0);
        mesh.RecalculateBounds();
        meshRenderer.enabled = true;
    }

    private void AddAnnulus(Vector3 center, float inner, float outer, Color innerColor, Color outerColor, float startAngle, float sweep)
    {
        if (outer <= inner || sweep <= 0f)
            return;

        int segments = Mathf.Max(3, Mathf.CeilToInt(CircleSegments * sweep / 360f));
        int first = vertices.Count;

        for (int i = 0; i <= segments; i++)
        {
            Vector3 direction = Direction(startAngle + sweep * i / segments);
            vertices.Add(center + direction * inner);
            colors.Add(innerColor);
            vertices.Add(center + direction * outer);
            colors.Add(outerColor);
        }

        for (int i = 0; i < segments; i++)
        {
            int a = first + i * 2;
            triangles.Add(a);
            triangles.Add(a + 1);
            triangles.Add(a + 3);
            triangles.Add(a);
            triangles.Add(a + 3);
            triangles.Add(a + 2);
        }
    }

    // Persegi panjang di sepanjang arah, dari jarak from ke to, menyamping dari left ke right.
    private void AddStrip(Vector3 start, Vector3 forward, Vector3 right, float from, float to, float left, float rightOffset,
        Color startColor, Color endColor)
    {
        if (to <= from)
            return;

        int first = vertices.Count;
        vertices.Add(start + forward * from + right * left);
        vertices.Add(start + forward * from + right * rightOffset);
        vertices.Add(start + forward * to + right * rightOffset);
        vertices.Add(start + forward * to + right * left);
        colors.Add(startColor);
        colors.Add(startColor);
        colors.Add(endColor);
        colors.Add(endColor);

        triangles.Add(first);
        triangles.Add(first + 2);
        triangles.Add(first + 1);
        triangles.Add(first);
        triangles.Add(first + 3);
        triangles.Add(first + 2);
    }

    private static Color WithAlpha(Color color, float alpha)
    {
        color.a = Mathf.Clamp01(alpha);
        return color;
    }

    private void OnDestroy()
    {
        if (mesh != null)
            Destroy(mesh);
    }
}
