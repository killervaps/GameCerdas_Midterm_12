// Aksi yang dipakai bersama oleh semua "otak" enemy (Behavior Tree, Utility AI).
// Nilai numerik harus sama dengan parameter integer "State" pada Animator (EnemyAnimation mengirim nilai ini ke Animator).
// Nilai 0-5 berasal dari praktikum. Aksi baru ditambahkan di belakang supaya Animator lama tidak bergeser.
public enum EnemyAction
{
    Patrol = 0,
    Chase = 1,
    Attack = 2,
    Flee = 3,
    Dead = 4,
    Search = 5,
    Idle = 6,

    // Charger
    Windup = 7,
    Lunge = 8,
    Recover = 9,

    // Shooter
    Kite = 10,
    Reposition = 11,
    Hold = 12,

    // Guardian
    Guard = 13,
    Return = 14,
    Enraged = 15,

    // Bergerak ke atau menunggu di slot dari TacticalCoordinator (tanpa token).
    Flank = 16,

    // Objective bersama (Hold Zone). Charger masuk zona lalu berjaga, Shooter menekan zona dari sekitarnya.
    MoveToObjective = 17,
    PressZone = 18,

    // Support
    Heal = 19,
    FollowGroup = 20,

    // Boss (serangan terkunci di atas pohon Guardian)
    BossSlam = 21,
    BossCharge = 22,
    BossShockwave = 23,
    BossSummon = 24,
    PhaseShift = 25
}
