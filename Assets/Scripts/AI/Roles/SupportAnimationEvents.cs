using UnityEngine;

// Penerus animation event dari objek model (Visual, pemegang Animator) ke SupportBrain di parent.
// Event OnHealRelease dipasang di klip Magic Heal pada saat tangan melepas sihir.
public class SupportAnimationEvents : MonoBehaviour
{
    private SupportBrain brain;

    private void Awake()
    {
        brain = GetComponentInParent<SupportBrain>();
    }

    // Dipanggil Animator lewat animation event di klip Magic Heal.
    public void OnHealRelease()
    {
        if (brain != null)
            brain.HandleHealReleaseEvent();
    }
}
