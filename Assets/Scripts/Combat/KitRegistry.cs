using System;
using UnityEngine;

// Fixed list of all kits, in the same order on every PC (by name).
// That way a client can send a kit as a number and the host looks up
// the weapon values itself, instead of trusting the client.
// The kits are loaded because the kit buttons in the scene reference them.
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

    // Rebuild in Play Mode without domain reload too.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetStatics()
    {
        kits = null;
    }
}
