#include "PedActions.h"

#include <windows.h>

#include "Log.h"
#include "natives.h"
#include "types.h"

namespace
{
    const int InvincibleHealth = 5000;

    const char* g_weapons[] =
    {
        "WEAPON_PISTOL",
        "WEAPON_MICROSMG",
        "WEAPON_CARBINERIFLE",
        "WEAPON_PUMPSHOTGUN",
        "WEAPON_SNIPERRIFLE",
        "WEAPON_ASSAULTRIFLE"
    };

    const int AmmoPerWeapon = 5000;

    bool Exists(int ped)
    {
        return ped != 0 && ENTITY::DOES_ENTITY_EXIST(ped);
    }
}

namespace PedActions
{
    void SetInvincible(int ped, bool invincible)
    {
        if (!Exists(ped)) return;

        ENTITY::SET_ENTITY_INVINCIBLE(ped, invincible ? TRUE : FALSE);

        if (invincible)
        {
            PED::SET_PED_MAX_HEALTH(ped, InvincibleHealth);
            ENTITY::SET_ENTITY_HEALTH(ped, InvincibleHealth);
            PED::SET_PED_ARMOUR(ped, 100);
            PED::SET_PED_SUFFERS_CRITICAL_HITS(ped, FALSE);
        }

        Log::Info("Ped %d invincible %s.", ped, invincible ? "on" : "off");
    }

    void GiveAllWeapons(int ped)
    {
        if (!Exists(ped)) return;

        int count = static_cast<int>(sizeof(g_weapons) / sizeof(g_weapons[0]));
        for (int i = 0; i < count; i++)
        {
            Hash hash = GAMEPLAY::GET_HASH_KEY(const_cast<char*>(g_weapons[i]));
            if (hash == 0) continue;

            // p4 = hidden, equipNow only for the first weapon
            WEAPON::GIVE_WEAPON_TO_PED(ped, hash, AmmoPerWeapon, FALSE, i == 0 ? TRUE : FALSE);
        }

        PED::SET_PED_ACCURACY(ped, 70);
        Log::Info("Gave %d weapons to ped %d.", count, ped);
    }

    void RemoveClothes(int ped)
    {
        if (!Exists(ped)) return;

        PED::CLEAR_ALL_PED_PROPS(ped);
        const int components[] = { 1, 3, 4, 5, 6, 8, 11 };
        for (int component : components)
        {
            PED::SET_PED_COMPONENT_VARIATION(ped, component, 0, 0, 0);
        }
        Log::Info("Cleared clothing components/props on ped %d (if supported).", ped);
    }

    void Tick(int ped, bool invincible)
    {
        if (!invincible || !Exists(ped)) return;

        if (ENTITY::GET_ENTITY_HEALTH(ped) < InvincibleHealth / 2)
        {
            ENTITY::SET_ENTITY_HEALTH(ped, InvincibleHealth);
        }
    }
}
