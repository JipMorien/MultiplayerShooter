using System;
using UnityEngine;

// Vaste lijst van alle kits, op elke pc in dezelfde volgorde (op naam).
// Zo kan een client een kit als nummer sturen en zoekt de host
// zelf de wapenwaarden op, in plaats van de client te vertrouwen.
// De kits zijn geladen omdat de kit-knoppen in de scene ernaar verwijzen.
public static class KitRegistry
{
    private static KitData[] kits;

    public static KitData[] All
    {
        get
        {
            if (kits == null || kits.Length == 0)
            {
                kits = Resources.FindObjectsOfTypeAll<KitData>();
                Array.Sort(kits, (a, b) => string.CompareOrdinal(a.name, b.name));
            }

            return kits;
        }
    }

    public static int IndexOf(KitData kit)
    {
        return kit == null ? -1 : Array.IndexOf(All, kit);
    }

    public static KitData Get(int index)
    {
        KitData[] all = All;
        return index >= 0 && index < all.Length ? all[index] : null;
    }

    public static WeaponData GetWeapon(int kitIndex, int slotIndex)
    {
        KitData kit = Get(kitIndex);

        if (kit == null)
            return null;

        return slotIndex == 0 ? kit.mainWeapon : slotIndex == 1 ? kit.secondaryWeapon : null;
    }

    // Ook bij Play Mode zonder domain reload opnieuw opbouwen.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        kits = null;
    }
}
