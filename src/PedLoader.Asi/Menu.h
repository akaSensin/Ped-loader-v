#pragma once

#include "Config.h"

namespace Menu
{
    /// In-game settings are persisted through this so the menu and the running
    /// state never disagree (a stale copy was why colour changes did nothing).
    void Tick(PedLoaderConfig& config);
    bool IsOpen();
}
