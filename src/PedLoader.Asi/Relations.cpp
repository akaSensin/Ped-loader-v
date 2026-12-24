#include "Relations.h"

#include <algorithm>

#include "Log.h"
#include "natives.h"
#include "types.h"

namespace
{
    std::vector<Companion> g_companions;

    const int GuardMaxHealth = 2000;
    const int GuardArmour = 100;
    const float GuardRange = 45.0f;

    // Indices from the game's eCombatAttribute enum, used by SET_PED_COMBAT_ATTRIBUTES.
    const int CA_CanUseCover = 0;
    const int CA_AlwaysFight = 5;
    const int CA_AlwaysFlee = 21;
    const int CA_CanFightArmedPedsWhenNotArmed = 46;
    const int CA_DisableFleeFromCombat = 58;

    // Refresh window for the combat profile. A ped can lose attributes when it is
    // re-tasked, so they are re-applied every few seconds instead of only on spawn.
    const DWORD CombatRefreshMs = 4000;
    DWORD g_nextCombatRefresh = 0;

    // Relationship values used by SET_RELATIONSHIP_BETWEEN_GROUPS.
    const int RelationshipCompanion = 0;
    const int RelationshipRespect = 1;
    const int RelationshipLike = 2;
    const int RelationshipNeutral = 3;
    const int RelationshipDislike = 4;
    const int RelationshipHate = 5;

    Hash g_companionGroup = 0;
    bool g_groupReady = false;

    /// Creates a dedicated relationship group for companions and makes it friendly
    /// with the player and with itself. Without this, armed companions treat the
    /// player and each other as targets once a weapon is drawn.
    void EnsureCompanionGroup()
    {
        if (g_groupReady) return;
        g_groupReady = true;

        Hash group = 0;
        PED::ADD_RELATIONSHIP_GROUP(const_cast<char*>("PEDLOADER_COMPANION"), &group);
        if (group == 0)
        {
            Log::Warn("Could not create the companion relationship group.");
            return;
        }

        Hash player = GAMEPLAY::GET_HASH_KEY(const_cast<char*>("PLAYER"));

        // Friendly both ways, and never hostile to each other.
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipCompanion, group, player);
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipCompanion, player, group);
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipCompanion, group, group);
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipRespect, group, GAMEPLAY::GET_HASH_KEY(const_cast<char*>("COP")));
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipRespect, GAMEPLAY::GET_HASH_KEY(const_cast<char*>("COP")), group);
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipDislike, group, GAMEPLAY::GET_HASH_KEY(const_cast<char*>("GANG_1")));
        PED::SET_RELATIONSHIP_BETWEEN_GROUPS(RelationshipDislike, GAMEPLAY::GET_HASH_KEY(const_cast<char*>("GANG_1")), group);

        g_companionGroup = group;
        Log::Info("Companion relationship group 0x%08X ready.", static_cast<unsigned>(group));
    }

    // Combat ability: 2 is "professional" level accuracy/behaviour.
    const int CombatAbilityProfessional = 2;

    /// One place that decides how a companion behaves in a fight. Without
    /// DisableFleeFromCombat the ped runs off as soon as police arrive, and
    /// without AlwaysFight it stands still while the player is being shot.
    void ApplyCombatProfile(int ped, CompanionRole role)
    {
        const bool guard = role == CompanionRole::Guard;

        PED::SET_PED_COMBAT_ATTRIBUTES(ped, CA_AlwaysFight, TRUE);
        PED::SET_PED_COMBAT_ATTRIBUTES(ped, CA_AlwaysFlee, FALSE);
        PED::SET_PED_COMBAT_ATTRIBUTES(ped, CA_CanFightArmedPedsWhenNotArmed, TRUE);
        PED::SET_PED_COMBAT_ATTRIBUTES(ped, CA_DisableFleeFromCombat, TRUE);
        PED::SET_PED_COMBAT_ATTRIBUTES(ped, CA_CanUseCover, TRUE);

        PED::SET_PED_COMBAT_MOVEMENT(ped, 2);            // offensive: push forward
        PED::SET_PED_COMBAT_RANGE(ped, guard ? 2 : 1);   // near / medium
        PED::SET_PED_TARGET_LOSS_RESPONSE(ped, 1);       // do not give up at once
        PED::SET_PED_FLEE_ATTRIBUTES(ped, 0, FALSE);     // clear every flee reason
        PED::SET_PED_ALERTNESS(ped, guard ? 3 : 2);
        PED::SET_PED_SEEING_RANGE(ped, guard ? GuardRange : 30.0f);
        PED::SET_PED_HEARING_RANGE(ped, guard ? GuardRange : 30.0f);
    }

    void ApplyGuardStats(int ped)
    {
        PED::SET_PED_MAX_HEALTH(ped, GuardMaxHealth);
        ENTITY::SET_ENTITY_HEALTH(ped, GuardMaxHealth);
        PED::SET_PED_ARMOUR(ped, GuardArmour);

        PED::SET_PED_COMBAT_ABILITY(ped, CombatAbilityProfessional);
        PED::SET_PED_ACCURACY(ped, 60);
        PED::SET_PED_CAN_BE_TARGETTED(ped, TRUE);
    }

    void ApplyFollowBehaviour(int ped, CompanionRole role)
    {
        const Player player = PLAYER::PLAYER_ID();
        int group = PLAYER::GET_PLAYER_GROUP(player);

        if (group == 0)
        {
            group = PED::CREATE_GROUP(0);
            if (group == 0)
            {
                Log::Warn("Could not create a group; the ped will not follow.");
                return;
            }
        }

        EnsureCompanionGroup();

        PED::SET_PED_AS_GROUP_MEMBER(ped, group);
        PED::SET_PED_NEVER_LEAVES_GROUP(ped, TRUE);
        PED::SET_PED_KEEP_TASK(ped, TRUE);
        PED::SET_GROUP_FORMATION(group, 0);            // default "behind", roomier than 1
        PED::SET_GROUP_SEPARATION_RANGE(group, 3.0f);

        // Own relationship group: friendly to the player and to other companions,
        // which is what stops armed companions shooting the player and each other.
        if (g_companionGroup != 0)
        {
            PED::SET_PED_RELATIONSHIP_GROUP_HASH(ped, g_companionGroup);
        }

        PED::SET_PED_CAN_BE_TARGETTED_BY_PLAYER(ped, PLAYER::PLAYER_ID(), FALSE);
        PED::SET_CAN_ATTACK_FRIENDLY(ped, FALSE, FALSE);
        PED::SET_BLOCKING_OF_NON_TEMPORARY_EVENTS(ped, TRUE);

        // Fight, do not run, and defend the player.
        ApplyCombatProfile(ped, role);
        Log::Info("Combat profile applied to ped %d as %s.", ped,
            role == CompanionRole::Guard ? "guard" : "follower");

        if (role == CompanionRole::Guard)
        {
            ApplyGuardStats(ped);
        }
        else
        {
            PED::SET_PED_COMBAT_ABILITY(ped, 1);
            PED::SET_PED_ACCURACY(ped, 45);
        }
    }

    /// Re-attaches the ped to the player's group, keeps the combat profile fresh
    /// and, if the player is in a fight, orders the companion to attack the
    /// hostiles around him.
    void MaintainCompanion(const Companion& companion, bool refreshCombat)
    {
        const Ped playerPed = PLAYER::PLAYER_PED_ID();
        if (playerPed == 0) return;

        int group = PLAYER::GET_PLAYER_GROUP(PLAYER::PLAYER_ID());
        if (group == 0) return;

        if (!PED::IS_PED_IN_GROUP(companion.Ped) || PED::GET_PED_GROUP_INDEX(companion.Ped) != group)
        {
            PED::SET_PED_AS_GROUP_MEMBER(companion.Ped, group);
        }

        if (refreshCombat)
        {
            ApplyCombatProfile(companion.Ped, companion.Role);
        }

        if (ENTITY::IS_ENTITY_DEAD(playerPed)) return;

        // Already fighting: leave the task alone.
        if (PED::IS_PED_IN_COMBAT(companion.Ped, 0)) return;

        // The player is being attacked: find whoever is shooting at him and go for
        // them. Attacking the nearby hated peds also handles cops and gangs, which
        // is the case where the companion used to simply run away.
        const BOOL playerInCombat = PED::IS_PED_IN_COMBAT(playerPed, 0);

        for (const auto& other : Relations::All())
        {
            if (other.Ped == companion.Ped) continue;
            if (!ENTITY::DOES_ENTITY_EXIST(other.Ped)) continue;
            if (ENTITY::IS_ENTITY_DEAD(other.Ped)) continue;
            if (PED::IS_PED_IN_COMBAT(other.Ped, 0))
            {
                // A companion is already handling it; join the fight.
                AI::TASK_COMBAT_HATED_TARGETS_AROUND_PED(companion.Ped, 60.0f, 0);
                return;
            }
        }

        // GTA V x64 writes 8-byte slots starting at nearby[2] (size at nearby[0]),
        // so size the buffer to maxNearby * 2 + 2 to prevent stack buffer overflow.
        const int maxNearby = 32;
        int nearby[maxNearby * 2 + 2] = { 0 };
        nearby[0] = maxNearby;
        int found = PED::GET_PED_NEARBY_PEDS(playerPed, nearby, -1);

        for (int i = 0; i < found && i < maxNearby; i++)
        {
            int other = nearby[i * 2 + 2];
            if (other == 0 || other == companion.Ped || other == playerPed) continue;
            if (!ENTITY::DOES_ENTITY_EXIST(other)) continue;
            if (ENTITY::IS_ENTITY_DEAD(other)) continue;
            if (PED::IS_PED_IN_GROUP(other)) continue;

            if (PED::IS_PED_IN_COMBAT(other, playerPed))
            {
                AI::TASK_COMBAT_PED(companion.Ped, other, 0, 16);
                return;
            }
        }

        if (playerInCombat && !PED::IS_PED_IN_VEHICLE(playerPed, 0, FALSE))
        {
            AI::TASK_COMBAT_HATED_TARGETS_AROUND_PED(companion.Ped, 60.0f, 0);
        }
    }

    bool IsUsable(int ped)
    {
        if (ped == 0) return false;
        if (!ENTITY::DOES_ENTITY_EXIST(ped)) return false;
        if (ENTITY::IS_ENTITY_DEAD(ped)) return false;
        return true;
    }
}

namespace Relations
{
    bool AddFollower(int ped, uint32_t model, const std::string& display, CompanionRole role)
    {
        if (!IsUsable(ped)) return false;
        if (role == CompanionRole::None) role = CompanionRole::Follower;

        Dismiss(ped);

        ApplyFollowBehaviour(ped, role);

        Companion companion;
        companion.Ped = ped;
        companion.Model = model;
        companion.Display = display;
        companion.Role = role;
        g_companions.push_back(companion);

        Log::Info("Ped 0x%08X (%s) is now a %s.", model, display.c_str(),
            role == CompanionRole::Guard ? "guard" : "follower");
        return true;
    }

    void Dismiss(int ped)
    {
        if (ped == 0) return;

        for (auto it = g_companions.begin(); it != g_companions.end(); ++it)
        {
            if (it->Ped != ped) continue;

            if (ENTITY::DOES_ENTITY_EXIST(ped))
            {
                PED::SET_PED_NEVER_LEAVES_GROUP(ped, FALSE);
                PED::REMOVE_PED_FROM_GROUP(ped);
                AI::TASK_WANDER_STANDARD(ped, 10.0f, 10);
            }

            Log::Info("Ped 0x%08X was dismissed.", it->Model);
            g_companions.erase(it);
            return;
        }
    }

    void DismissAll()
    {
        auto copy = g_companions;
        for (const auto& companion : copy) Dismiss(companion.Ped);
        g_companions.clear();
    }

    void DismissModel(uint32_t model)
    {
        auto copy = g_companions;
        for (const auto& companion : copy)
        {
            if (companion.Model == model) Dismiss(companion.Ped);
        }
    }

    const Companion* Find(int ped)
    {
        for (const auto& companion : g_companions)
        {
            if (companion.Ped == ped) return &companion;
        }
        return nullptr;
    }

    const std::vector<Companion>& All() { return g_companions; }

    void Tick()
    {
        const DWORD now = GetTickCount();
        const bool refreshCombat = static_cast<int>(now - g_nextCombatRefresh) >= 0;
        if (refreshCombat) g_nextCombatRefresh = now + CombatRefreshMs;

        for (size_t i = 0; i < g_companions.size();)
        {
            auto& companion = g_companions[i];

            if (!IsUsable(companion.Ped))
            {
                Log::Info("Companion 0x%08X is gone.", companion.Model);
                g_companions.erase(g_companions.begin() + i);
                continue;
            }

            if (companion.Role == CompanionRole::Guard)
            {
                // Guards get their health and armour topped back up so they stay useful.
                if (PED::GET_PED_MAX_HEALTH(companion.Ped) != GuardMaxHealth)
                {
                    PED::SET_PED_MAX_HEALTH(companion.Ped, GuardMaxHealth);
                }
                if (ENTITY::GET_ENTITY_HEALTH(companion.Ped) < GuardMaxHealth / 2)
                {
                    ENTITY::SET_ENTITY_HEALTH(companion.Ped, GuardMaxHealth);
                }
            }

            MaintainCompanion(companion, refreshCombat);

            i++;
        }
    }

    void Reset()
    {
        g_companions.clear();
    }
}
