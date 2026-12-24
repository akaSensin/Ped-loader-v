#pragma once

#include <cstdint>
#include <string>
#include <vector>

#include "Config.h"

enum class SpawnAction
{
    SpawnNpc,
    PlayAs
};

namespace Spawn
{
    void Request(uint32_t hash, const std::string& display, SpawnAction action, float distance,
                 bool naked = false, CompanionRole role = CompanionRole::None,
                 const std::string& voice = std::string());

    /// Handles model streaming plus the queued spawn.
    void Tick();

    /// Applies the safety limits from the config. Called once at startup.
    void SetLimits(int maxSpawned);

    /// True when a model failed earlier in this session and is refused from now on.
    bool IsKnownBad(uint32_t hash);

    /// Spawns the peds listed under AutoSpawn once the player is in game. Runs once.
    void TickAutoSpawn(const PedLoaderConfig& config);

    void SetStatus(const char* text, bool error);
    const char* StatusText();
    bool StatusIsError();
    bool StatusVisible();

    bool Busy();
}
