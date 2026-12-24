#pragma once

#include <cstdint>
#include <string>
#include <vector>

#include "Config.h"

struct Companion
{
    int Ped = 0;
    uint32_t Model = 0;
    std::string Display;
    CompanionRole Role = CompanionRole::None;
};

namespace Relations
{
    /// Makes an existing ped follow the player. Returns false if the ped is invalid.
    bool AddFollower(int ped, uint32_t model, const std::string& display, CompanionRole role);

    /// Removes follow behaviour and stops tracking the ped. Does not delete it.
    void Dismiss(int ped);
    void DismissAll();

    /// Dismisses by model, used when the same ped is spawned again.
    void DismissModel(uint32_t model);

    const Companion* Find(int ped);
    const std::vector<Companion>& All();

    /// Keeps group membership, health and combat state healthy. Call once per tick.
    void Tick();

    void Reset();
}
