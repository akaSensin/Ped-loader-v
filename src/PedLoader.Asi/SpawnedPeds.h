#pragma once

#include <cstdint>
#include <string>
#include <vector>

/// Every ped this mod spawned, so they can be listed, located and removed.
struct SpawnedPed
{
    int Ped = 0;
    uint32_t Model = 0;
    std::string Display;
    bool Companion = false;
    bool Invincible = false;
    bool Dead = false;
    int Blip = 0;
};

namespace SpawnedPeds
{
    void Add(int ped, uint32_t model, const std::string& display, bool companion);
    void Remove(int ped, bool deleteEntity);
    void RemoveAll(bool deleteEntity);
    int Count();

    /// Live list; entries whose entity no longer exists are dropped on Tick().
    const std::vector<SpawnedPed>& All();

    /// Adds/removes blips so the player can find peds that wandered off.
    void SetHintsVisible(bool visible);
    bool HintsVisible();

    void Tick();
    void Reset();

    /// Marks a ped as invincible for the list display.
    void SetInvincible(int ped, bool invincible);
    bool IsInvincible(int ped);
}
