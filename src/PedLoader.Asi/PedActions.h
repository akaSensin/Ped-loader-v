#pragma once

/// Per-ped actions that are applied to an existing spawned ped.
namespace PedActions
{
    void SetInvincible(int ped, bool invincible);

    /// Gives a practical weapon set and the ammo to use it.
    void GiveAllWeapons(int ped);

    /// Removes clothing components & props if the ped model supports components.
    void RemoveClothes(int ped);

    /// Keeps an invincible ped's health topped up and restores weapons if needed.
    void Tick(int ped, bool invincible);
}
