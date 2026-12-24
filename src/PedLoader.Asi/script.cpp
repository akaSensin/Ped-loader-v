#include "script.h"

#include <windows.h>
#include <filesystem>
#include <string>

#include "Config.h"
#include "Animations.h"
#include "CamFocus.h"
#include "IniFile.h"
#include "Localization.h"
#include "Log.h"
#include "Menu.h"
#include "PedIndex.h"
#include "Relations.h"
#include "Spawn.h"
#include "SpawnedPeds.h"
#include "TextDraw.h"
#include "Version.h"

namespace
{
    bool g_initialized = false;
    PedLoaderConfig g_config;

    std::wstring GetModuleDirectory()
    {
        HMODULE module = nullptr;
        if (!GetModuleHandleExW(
                GET_MODULE_HANDLE_EX_FLAG_FROM_ADDRESS | GET_MODULE_HANDLE_EX_FLAG_UNCHANGED_REFCOUNT,
                reinterpret_cast<LPCWSTR>(&GetModuleDirectory),
                &module))
        {
            return L".";
        }

        wchar_t path[MAX_PATH];
        DWORD length = GetModuleFileNameW(module, path, MAX_PATH);
        if (length == 0 || length >= MAX_PATH) return L".";

        std::wstring full(path, length);
        auto pos = full.find_last_of(L"\\/");
        return pos == std::wstring::npos ? L"." : full.substr(0, pos);
    }

    void Initialize()
    {
        std::wstring moduleDirectory = GetModuleDirectory();
        std::wstring runtimeDirectory = moduleDirectory + L"\\PedLoader";

        Log::Init(runtimeDirectory, LogLevel::Info);
        g_config = Config::Load(runtimeDirectory + L"\\PedLoader.ini");
        Log::SetLevel(g_config.LogLevelValue);
        Localize::SetLanguage(g_config.Lang);

        Log::Info("PedLoader.asi %s (built %s) starting from %ls", PEDLOADER_VERSION, PEDLOADER_BUILD,
            moduleDirectory.c_str());
        Log::Info("Menu tabs: Peds / Spawned / Settings / Update (Left-Right). Overlay: %s.",
            TextDraw::UsingFallback() ? "game renderer (fallback)" : "gtaunitext");
        Log::Info("Language %s, accent %s, text %s, hints %s, auto-spawn %d ped(s).",
            Localize::LanguageName(g_config.Lang),
            Config::FormatColor(g_config.Accent).c_str(),
            Config::FormatColor(g_config.TextColor).c_str(),
            g_config.ShowHints ? "on" : "off",
            static_cast<int>(g_config.AutoSpawn.size()));

        IniFile::SetPath(runtimeDirectory + L"\\PedLoader.ini");
        SpawnedPeds::SetHintsVisible(g_config.ShowHints);
        Spawn::SetLimits(g_config.MaxSpawned);
        Animations::Load(runtimeDirectory);

        std::error_code ec;
        if (!std::filesystem::exists(std::filesystem::path(runtimeDirectory), ec))
        {
            Log::Error("The PedLoader folder is missing. Run PedLoader.Install.exe first.");
        }

        PedIndex::Load(runtimeDirectory + L"\\peds.index");

        if (g_config.MenuKey2 != 0)
        {
            Log::Info("Menu keys: 0x%02X and 0x%02X. Spawn distance %.2f.",
                g_config.MenuKey, g_config.MenuKey2, g_config.SpawnDistance);
        }
        else
        {
            Log::Info("Menu key: 0x%02X. Spawn distance %.2f.",
                g_config.MenuKey, g_config.SpawnDistance);
        }

        if (PedIndex::Empty())
        {
            Log::Error("No peds are indexed. Run PedLoader.Install.exe, then restart the game.");
        }

        g_initialized = true;
    }
}

void ScriptMain()
{
    if (!g_initialized)
    {
        Initialize();
    }

    while (true)
    {
        // Clear the overlay queue every tick so menu text disappears on close.
        TextDraw::BeginFrame();
        Menu::Tick(g_config);
        TextDraw::EndFrame();
        Spawn::Tick();
        Spawn::TickAutoSpawn(g_config);
        SpawnedPeds::Tick();
        Relations::Tick();
        Animations::Tick();
        WAIT(0);
    }
}
