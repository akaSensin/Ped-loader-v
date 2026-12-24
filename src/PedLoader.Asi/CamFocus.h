#pragma once

namespace CamFocus
{
    /// Points a smoothed scripted camera at the given ped, framed so the whole
    /// body is visible. Options come from PedLoader.ini.
    void FocusOn(int ped, float distanceScale, bool bob);

    /// Re-aims the active camera. Call once per tick while focusing.
    void Tick(int ped, float distanceScale, bool bob);

    /// Stops the scripted camera and hands control back to the game.
    void Release();

    bool IsActive();
}
