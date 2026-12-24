#include "SpawnedPeds.h"

#include <algorithm>

#include "Log.h"
#include "PedActions.h"
#include "natives.h"
#include "types.h"

namespace
{
    std::vector<SpawnedPed> g_peds;
    bool g_hints = false;

    const int HintBlipSprite = 1;   // standard dot
    const int HintBlipColour = 2;   // green

    void AttachBlip(SpawnedPed& ped)
    {
        if (!g_hints) return;
        if (ped.Blip != 0) return;
        if (!ENTITY::DOES_ENTITY_EXIST(ped.Ped)) return;

        Blip blip = UI::ADD_BLIP_FOR_ENTITY(ped.Ped);
        if (blip == 0) return;

        UI::SET_BLIP_SPRITE(blip, HintBlipSprite);
        UI::SET_BLIP_COLOUR(blip, HintBlipColour);
        ped.Blip = blip;
    }

    void DetachBlip(SpawnedPed& ped)
    {
        if (ped.Blip == 0) return;
        UI::REMOVE_BLIP(&ped.Blip);
        ped.Blip = 0;
    }

    bool Exists(int ped)
    {
        return ped != 0 && ENTITY::DOES_ENTITY_EXIST(ped);
    }
}

namespace SpawnedPeds
{
    void Add(int ped, uint32_t model, const std::string& display, bool companion)
    {
        if (ped == 0) return;

        SpawnedPed entry;
        entry.Ped = ped;
        entry.Model = model;
        entry.Display = display;
        entry.Companion = companion;
        g_peds.push_back(entry);

        AttachBlip(g_peds.back());
        Log::Info("Tracking spawned ped %s (0x%08X), %d tracked.", display.c_str(), model,
            static_cast<int>(g_peds.size()));
    }

    void Remove(int ped, bool deleteEntity)
    {
        for (auto it = g_peds.begin(); it != g_peds.end(); ++it)
        {
            if (it->Ped != ped) continue;

            DetachBlip(*it);

            if (deleteEntity && Exists(ped))
            {
                PED::DELETE_PED(&it->Ped);
            }

            Log::Info("Removed tracked ped %s (0x%08X).", it->Display.c_str(), it->Model);
            g_peds.erase(it);
            return;
        }
    }

    void RemoveAll(bool deleteEntity)
    {
        auto copy = g_peds;
        for (auto& ped : copy)
        {
            Remove(ped.Ped, deleteEntity);
        }
        g_peds.clear();
    }

    int Count() { return static_cast<int>(g_peds.size()); }

    const std::vector<SpawnedPed>& All() { return g_peds; }

    void SetHintsVisible(bool visible)
    {
        g_hints = visible;

        for (auto& ped : g_peds)
        {
            if (visible) AttachBlip(ped);
            else DetachBlip(ped);
        }

        Log::Info("Ped hints %s.", visible ? "enabled" : "disabled");
    }

    bool HintsVisible() { return g_hints; }

    void Tick()
    {
        for (size_t i = 0; i < g_peds.size();)
        {
            auto& ped = g_peds[i];

            // Dead peds lose their blip and drop out of the list, so a corpse can
            // never be selected for the preview camera.
            if (!Exists(ped.Ped) || ENTITY::IS_ENTITY_DEAD(ped.Ped) != 0)
            {
                DetachBlip(ped);
                Log::Info("Spawned ped %s %s.", ped.Display.c_str(),
                    Exists(ped.Ped) ? "died" : "is gone");
                g_peds.erase(g_peds.begin() + i);
                continue;
            }

            if (g_hints && ped.Blip == 0) AttachBlip(ped);

            PedActions::Tick(ped.Ped, ped.Invincible);

            i++;
        }
    }

    void SetInvincible(int ped, bool invincible)
    {
        for (auto& entry : g_peds)
        {
            if (entry.Ped != ped) continue;
            entry.Invincible = invincible;
            return;
        }
    }

    bool IsInvincible(int ped)
    {
        for (const auto& entry : g_peds)
        {
            if (entry.Ped == ped) return entry.Invincible;
        }
        return false;
    }

    void Reset()
    {
        for (auto& ped : g_peds) DetachBlip(ped);
        g_peds.clear();
    }
}
