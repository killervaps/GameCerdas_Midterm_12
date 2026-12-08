using System;
using UnityEngine;

// Currency pemain (Koin), disimpan permanen di PlayerPrefs. Didapat sekali per run dari skor Aura akhir
// (AuraScore mengonversinya saat run berakhir). Belum ada yang memakainya. Toko atau upgrade menyusul.
public static class CurrencyWallet
{
    private const string BalanceKey = "currency_koin";

    public static int Balance => Mathf.Max(0, PlayerPrefs.GetInt(BalanceKey, 0));

    // Dikirim setiap saldo berubah. Argumen: perubahan (positif = didapat).
    public static event Action<int> Changed;

    public static void Add(int amount)
    {
        if (amount <= 0)
            return;

        PlayerPrefs.SetInt(BalanceKey, Balance + amount);
        PlayerPrefs.Save();
        Changed?.Invoke(amount);
    }

    // Untuk pemakaian nanti (toko). False jika saldo tidak cukup, saldo tidak berubah.
    public static bool TrySpend(int amount)
    {
        if (amount <= 0 || Balance < amount)
            return false;

        PlayerPrefs.SetInt(BalanceKey, Balance - amount);
        PlayerPrefs.Save();
        Changed?.Invoke(-amount);
        return true;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        Changed = null;
    }
}
