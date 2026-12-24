#pragma once

#include <windows.h>
#include <string>
#include <vector>

#include "Localization.h"
#include "Log.h"

enum class CompanionRole
{
    None = 0,
    Follower = 1,
    Guard = 2
};

struct PedLoaderConfig
{
    DWORD MenuKey = 'L';
    DWORD MenuKey2 = 0;
    LogLevel LogLevelValue = LogLevel::Info;
    float SpawnDistance = 2.0f;

    Language Lang = Language::English;

    // Pure black panel with white text by default.
    COLORREF Accent = RGB(255, 255, 255);
    COLORREF TextColor = RGB(255, 255, 255);
    bool ShowHints = false;
    bool CameraBob = false;      // false = static framing (default)
    float CameraDistance = 1.0f;
    COLORREF Background = RGB(0, 0, 0);

    std::vector<std::string> AutoSpawn;
    CompanionRole AutoSpawnRole = CompanionRole::None;
    bool AutoSpawnNaked = false;

    // Hard cap on simultaneously spawned peds. GTA V has a fixed ped pool; filling it
    // crashes the game with no message, so refusing is the safer failure.
    int MaxSpawned = 12;
};

namespace Config
{
    PedLoaderConfig Load(const std::wstring& path);
    bool TryParseColor(const std::string& text, COLORREF& color);
    std::string FormatColor(COLORREF color);
}

DWORD VirtualKeyFromName(const std::string& name);
