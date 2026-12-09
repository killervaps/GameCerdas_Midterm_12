using UnityEngine;

// Cincin yang melebar dari satu titik di lantai. Dipakai tiga hal:
//   Shockwave     berdamage, dengan satu celah. MC lolos lewat celah atau berada di luar jangkauan maksimal.
//   Phase Shift   tanpa damage, hanya mendorong MC menjauh.
//   Gempa slam    tanpa damage dan dorongan, hanya efek mendarat.
// Mengenai MC paling banyak sekali. Berjalan sendiri setelah dilepas, jadi boss sudah boleh bergerak lagi.
// Hilang sendiri saat mencapai jangkauan maksimal atau saat pemiliknya mati.
public class BossWave : MonoBehaviour
{
    // Kelonggaran badan MC terhadap tebal cincin (meter).
    private const float PlayerRadius = 0.35f;
    private const float FadeOutTime = 0.18f;

    private BossGroundMarker marker;
    private EnemyHealth owner;
    private Vector3 center;
    private float radius;
    private float speed;
    private float maxRadius;
    private float thickness;
    private float gapAngle;
    private float gapWidth;
    private float damage;
    private float pushSpeed;
    private Color color;
    private bool hasHit;
    private float fadeStart = -1f;

    public static BossWave Spawn(EnemyHealth owner, Vector3 center, float startRadius, float speed, float maxRadius,
        float thickness, float gapAngle, float gapWidth, float damage, float pushSpeed, Color color)
    {
        BossGroundMarker marker = BossGroundMarker.Create("BossWave");
        BossWave wave = marker.gameObject.AddComponent<BossWave>();
        wave.marker = marker;
        wave.owner = owner;
        wave.center = BossGroundMarker.OnGround(center);
        wave.radius = Mathf.Max(0.1f, startRadius);
        wave.speed = Mathf.Max(0.1f, speed);
        wave.maxRadius = Mathf.Max(wave.radius + 0.1f, maxRadius);
        wave.thickness = Mathf.Max(0.1f, thickness);
        wave.gapAngle = gapAngle;
        wave.gapWidth = gapWidth;
        wave.damage = damage;
        wave.pushSpeed = pushSpeed;
        wave.color = color;
        wave.Draw();
        return wave;
    }

    public bool InGap(Vector3 point)
    {
        if (gapWidth <= 0f)
            return false;

        Vector3 offset = point - center;
        offset.y = 0f;

        return Mathf.Abs(Mathf.DeltaAngle(BossGroundMarker.Angle(offset), gapAngle)) <= gapWidth * 0.5f;
    }

    private void Update()
    {
        if (owner == null || owner.IsDead)
        {
            Destroy(gameObject);
            return;
        }

        if (fadeStart >= 0f)
        {
            if (Time.time - fadeStart >= FadeOutTime)
            {
                Destroy(gameObject);
                return;
            }

            Draw();
            return;
        }

        radius = Mathf.Min(maxRadius, radius + speed * Time.deltaTime);

        if (!hasHit)
            CheckPlayer();

        if (radius >= maxRadius)
            fadeStart = Time.time;

        Draw();
    }

    private void CheckPlayer()
    {
        PlayerHealth player = PlayerHealth.Current;

        if (player == null || player.IsDead)
            return;

        Vector3 offset = player.transform.position - center;
        offset.y = 0f;
        float distance = offset.magnitude;

        if (distance > radius + PlayerRadius || distance < radius - thickness - PlayerRadius || InGap(player.transform.position))
            return;

        hasHit = true;

        if (damage > 0f)
            player.TakeDamage(new DamageInfo(damage, owner.gameObject, player.AimPoint, DamageKind.Generic));

        if (pushSpeed > 0f)
        {
            PlayerMotor motor = player.GetComponent<PlayerMotor>();
            Vector3 direction = distance > 0.01f ? offset / distance : player.transform.forward;

            if (motor != null)
                motor.Push(direction * pushSpeed);
        }
    }

    private void Draw()
    {
        float alpha = 1f;

        if (fadeStart >= 0f)
            alpha = 1f - Mathf.Clamp01((Time.time - fadeStart) / FadeOutTime);
        else
            alpha = Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(maxRadius * 0.6f, maxRadius, radius));

        marker.Ring(center, radius - thickness, radius, gapAngle, gapWidth, color, alpha);
    }
}
