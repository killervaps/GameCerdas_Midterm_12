// Tujuan satu ronde. Dipilih PCG di Safezone bersama komposisi musuh.
public enum ObjectiveType
{
    // Habisi semua musuh.
    Exterminate,
    // Bertahan sampai waktu habis.
    Survival,
    // Kuasai zona sampai progres penuh.
    HoldZone,
    // Boss floor di arena: kalahkan boss.
    Boss
}

// Teks objective untuk HUD, preview Safezone, dan panel debug.
public static class ObjectiveInfo
{
    public static string Label(ObjectiveType type)
    {
        switch (type)
        {
            case ObjectiveType.Survival: return "Bertahan";
            case ObjectiveType.HoldZone: return "Rebut Zona";
            case ObjectiveType.Boss: return "Boss";
            default: return "Basmi";
        }
    }

    public static string Goal(ObjectiveType type)
    {
        switch (type)
        {
            case ObjectiveType.Survival: return "Bertahan sampai waktu habis";
            case ObjectiveType.HoldZone: return "Kuasai zona sampai 100%";
            case ObjectiveType.Boss: return "Kalahkan boss di arena";
            default: return "Habisi semua Brainrot";
        }
    }
}
